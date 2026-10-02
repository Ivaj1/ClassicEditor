// Classic Editor native plugin (Windows, x64) for the Unity Editor:
//  - dark Win32 chrome: title bars, menu bar, context menus and native dialogs (ClassicEditor_Init / _Disable)
//  - the compact top bar: keeps a popup window glued over the free part of the main menu bar (ClassicEditor_*Toolbar*)
//  - floating windows without the Windows title bar, as in Unity 2022 (ClassicEditor_MakeFrameless / _RestoreFrames)
// Loaded as an editor-only native plugin; every export is called from C# on the editor main thread.
// Build with build.bat (Visual Studio C++ tools).

#include <windows.h>
#include <dwmapi.h>
#include <uxtheme.h>
#include <vssym32.h>
#include <commctrl.h>
#include <math.h>

#pragma comment(lib, "dwmapi.lib")
#pragma comment(lib, "uxtheme.lib")
#pragma comment(lib, "comctl32.lib")

// Undocumented messages Windows sends to let the owner draw the menu bar
#define WM_UAHDRAWMENU      0x0091
#define WM_UAHDRAWMENUITEM  0x0092

struct UahMenu
{
    HMENU hmenu;
    HDC   hdc;
    DWORD flags;
};

struct UahMenuItem
{
    int   position;
    DWORD metrics[8];
    DWORD popupMetrics[5];
};

struct UahDrawMenuItem
{
    DRAWITEMSTRUCT dis;
    UahMenu        um;
    UahMenuItem    umi;
};

// Colours from the Unity 6 dark skin
static const COLORREF ColorText         = RGB(210, 210, 210);
static const COLORREF ColorTextDisabled = RGB(128, 128, 128);
static const COLORREF ColorBackground   = RGB(25, 25, 25);
static const COLORREF ColorHot          = RGB(66, 66, 66);
static const COLORREF ColorPressed      = RGB(90, 90, 90);
static const COLORREF ColorDialog       = RGB(56, 56, 56);

static HBRUSH g_backgroundBrush;
static HBRUSH g_hotBrush;
static HBRUSH g_pressedBrush;
static HBRUSH g_dialogBrush;
static HTHEME g_menuTheme;
static HHOOK  g_cbtHook;
static bool   g_initialized;
static bool   g_darkEnabled; // dark chrome currently applied (can be turned off again without a restart)

enum PreferredAppMode { AppModeDefault, AppModeAllowDark, AppModeForceDark, AppModeForceLight };

typedef BOOL (WINAPI *AllowDarkModeForWindowFn)(HWND, BOOL);
typedef int  (WINAPI *SetPreferredAppModeFn)(int);
typedef void (WINAPI *VoidFn)();

static AllowDarkModeForWindowFn g_allowDarkModeForWindow;
static SetPreferredAppModeFn    g_setPreferredAppMode;
static VoidFn                   g_refreshColorPolicy;
static VoidFn                   g_flushMenuThemes;

static bool ClassIs(HWND hwnd, const wchar_t* name)
{
    wchar_t buffer[128];
    GetClassNameW(hwnd, buffer, 128);
    return lstrcmpiW(buffer, name) == 0;
}

static bool IsDialog(HWND hwnd)
{
    return ClassIs(hwnd, L"#32770");
}

static bool IsUnityContainer(HWND hwnd)
{
    wchar_t buffer[128];
    GetClassNameW(hwnd, buffer, 128);
    return wcsstr(buffer, L"UnityContainer") != nullptr;
}

static void ResolveUxThemeOrdinals()
{
    HMODULE uxtheme = LoadLibraryExW(L"uxtheme.dll", nullptr, LOAD_LIBRARY_SEARCH_SYSTEM32);
    if (!uxtheme)
        return;

    // Stable since Windows 10 1903
    g_refreshColorPolicy     = (VoidFn)GetProcAddress(uxtheme, MAKEINTRESOURCEA(104));
    g_allowDarkModeForWindow = (AllowDarkModeForWindowFn)GetProcAddress(uxtheme, MAKEINTRESOURCEA(133));
    g_setPreferredAppMode    = (SetPreferredAppModeFn)GetProcAddress(uxtheme, MAKEINTRESOURCEA(135));
    g_flushMenuThemes        = (VoidFn)GetProcAddress(uxtheme, MAKEINTRESOURCEA(136));
}

static void ApplyDarkTitleBar(HWND hwnd)
{
    const DWORD DwmUseImmersiveDarkMode = 20;
    BOOL dark = TRUE;
    DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, &dark, sizeof(dark));

    if (g_allowDarkModeForWindow)
        g_allowDarkModeForWindow(hwnd, TRUE);
}

static void ApplyControlTheme(HWND hwnd)
{
    if (ClassIs(hwnd, L"Button") || ClassIs(hwnd, L"tooltips_class32") || ClassIs(hwnd, L"SysTreeView32") ||
        ClassIs(hwnd, L"SysListView32") || ClassIs(hwnd, L"ScrollBar") || ClassIs(hwnd, L"Edit"))
    {
        SetWindowTheme(hwnd, L"DarkMode_Explorer", nullptr);
    }
    else if (ClassIs(hwnd, L"ComboBox"))
    {
        SetWindowTheme(hwnd, L"DarkMode_CFD", nullptr);
    }
    else if (ClassIs(hwnd, L"SysHeader32"))
    {
        SetWindowTheme(hwnd, L"DarkMode_ItemsView", nullptr);
    }
}

// Paints the 1px light seam Windows leaves between the menu bar and the client area
static void PaintMenuBarSeam(HWND hwnd)
{
    MENUBARINFO info = { sizeof(info) };
    if (!GetMenuBarInfo(hwnd, OBJID_MENU, 0, &info))
        return;

    RECT client;
    GetClientRect(hwnd, &client);
    MapWindowPoints(hwnd, nullptr, (POINT*)&client, 2);

    RECT window;
    GetWindowRect(hwnd, &window);
    OffsetRect(&client, -window.left, -window.top);

    RECT line = client;
    line.bottom = line.top;
    line.top--;

    HDC hdc = GetWindowDC(hwnd);
    if (hdc)
    {
        FillRect(hdc, &line, g_backgroundBrush);
        ReleaseDC(hwnd, hdc);
    }
}

static void PaintMenuBarItem(HWND hwnd, UahDrawMenuItem* item)
{
    HBRUSH brush = g_backgroundBrush;
    if (item->dis.itemState & ODS_HOTLIGHT)
        brush = g_hotBrush;
    if (item->dis.itemState & ODS_SELECTED)
        brush = g_pressedBrush;

    FillRect(item->um.hdc, &item->dis.rcItem, brush);

    wchar_t text[256] = {};
    MENUITEMINFOW info = { sizeof(info) };
    info.fMask = MIIM_STRING;
    info.dwTypeData = text;
    info.cch = 255;
    GetMenuItemInfoW(item->um.hmenu, item->umi.position, TRUE, &info);

    if (!g_menuTheme)
        g_menuTheme = OpenThemeData(hwnd, L"Menu");
    if (!g_menuTheme)
        return;

    DTTOPTS options = { sizeof(options) };
    options.dwFlags = DTT_TEXTCOLOR;
    options.crText = (item->dis.itemState & (ODS_GRAYED | ODS_DISABLED)) ? ColorTextDisabled : ColorText;

    DWORD flags = DT_CENTER | DT_SINGLELINE | DT_VCENTER;
    if (item->dis.itemState & ODS_NOACCEL)
        flags |= DT_HIDEPREFIX;

    DrawThemeTextEx(g_menuTheme, item->um.hdc, MENU_BARITEM, MBI_NORMAL, text, -1, flags, &item->dis.rcItem, &options);
}

static void PositionToolbar();
static HWND g_toolbarOwner;

// ---------------------------------------------------------------------------
// Frameless floating windows: Unity 2023.1+ gives floating dock windows a native Windows title bar.
// For windows C# marks as frameless we drop the caption (Unity 2022 look) but keep resizable borders;
// C# draws the tab-bar drag area and the menu / maximize / close buttons.
// ---------------------------------------------------------------------------

static const LONG_PTR CaptionStyles = WS_CAPTION | WS_SYSMENU | WS_MAXIMIZEBOX | WS_MINIMIZEBOX;
static HWND g_framelessWindows[128];
static LONG_PTR g_framelessOriginalStyles[128];

static bool IsFrameless(HWND hwnd)
{
    for (HWND w : g_framelessWindows)
        if (w == hwnd)
            return true;
    return false;
}

static void SetFrameless(HWND hwnd, bool frameless, LONG_PTR originalStyle = 0)
{
    for (int i = 0; i < 128; i++)
    {
        if (frameless ? g_framelessWindows[i] == nullptr : g_framelessWindows[i] == hwnd)
        {
            g_framelessWindows[i] = frameless ? hwnd : nullptr;
            g_framelessOriginalStyles[i] = frameless ? originalStyle : 0;
            return;
        }
    }
}

// Returns true when the message was fully handled for a frameless window
static bool HandleFramelessMessage(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam, LRESULT* result)
{
    switch (msg)
    {
    // Activating the window (e.g. coming back from another app) makes Windows repaint the non-client frame, which
    // flashes the top resize border over the tab row for a frame. lParam -1 keeps the activation but skips that paint.
    case WM_NCACTIVATE:
        *result = DefSubclassProc(hwnd, msg, wParam, -1);
        return true;

    // Unity re-applies its styles at times; keep the caption off
    case WM_STYLECHANGING:
        if (wParam == (WPARAM)GWL_STYLE)
            ((STYLESTRUCT*)lParam)->styleNew &= ~(DWORD)CaptionStyles;
        return false;

    // Remove the top resize frame from the non-client area so the tab bar reaches the top edge
    case WM_NCCALCSIZE:
        if (wParam && !IsZoomed(hwnd))
        {
            NCCALCSIZE_PARAMS* params = (NCCALCSIZE_PARAMS*)lParam;
            LONG top = params->rgrc[0].top;
            *result = DefSubclassProc(hwnd, msg, wParam, lParam);
            params->rgrc[0].top = top;
            return true;
        }
        return false;

    // ...but keep resizing from the top edge
    case WM_NCHITTEST:
    {
        *result = DefSubclassProc(hwnd, msg, wParam, lParam);
        if (*result == HTCLIENT && !IsZoomed(hwnd))
        {
            RECT window;
            GetWindowRect(hwnd, &window);
            int border = MulDiv(4, (int)GetDpiForWindow(hwnd), 96);
            int x = (short)LOWORD(lParam);
            int y = (short)HIWORD(lParam);
            if (y < window.top + border)
                *result = x < window.left + border * 2 ? HTTOPLEFT : x >= window.right - border * 2 ? HTTOPRIGHT : HTTOP;
        }
        return true;
    }

    // Without a caption Windows would maximise over the taskbar
    case WM_GETMINMAXINFO:
    {
        *result = DefSubclassProc(hwnd, msg, wParam, lParam);
        MONITORINFO monitor = { sizeof(monitor) };
        if (GetMonitorInfoW(MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST), &monitor))
        {
            MINMAXINFO* info = (MINMAXINFO*)lParam;
            info->ptMaxPosition.x = monitor.rcWork.left - monitor.rcMonitor.left;
            info->ptMaxPosition.y = monitor.rcWork.top - monitor.rcMonitor.top;
            info->ptMaxSize.x = monitor.rcWork.right - monitor.rcWork.left;
            info->ptMaxSize.y = monitor.rcWork.bottom - monitor.rcWork.top;
        }
        return true;
    }

    case WM_NCDESTROY:
        SetFrameless(hwnd, false);
        return false;
    }

    return false;
}

static LRESULT CALLBACK SubclassProc(HWND hwnd, UINT msg, WPARAM wParam, LPARAM lParam, UINT_PTR, DWORD_PTR)
{
    if (IsFrameless(hwnd))
    {
        LRESULT result = 0;
        if (HandleFramelessMessage(hwnd, msg, wParam, lParam, &result))
            return result;
    }

    switch (msg)
    {
    case WM_UAHDRAWMENU:
    {
        if (!g_darkEnabled)
            break;
        UahMenu* menu = (UahMenu*)lParam;
        MENUBARINFO info = { sizeof(info) };
        if (GetMenuBarInfo(hwnd, OBJID_MENU, 0, &info))
        {
            RECT window;
            GetWindowRect(hwnd, &window);
            RECT bar = info.rcBar;
            OffsetRect(&bar, -window.left, -window.top);
            FillRect(menu->hdc, &bar, g_backgroundBrush);
        }
        return 0;
    }

    case WM_UAHDRAWMENUITEM:
        if (!g_darkEnabled)
            break;
        PaintMenuBarItem(hwnd, (UahDrawMenuItem*)lParam);
        return 0;

    case WM_NCPAINT:
    case WM_NCACTIVATE:
    {
        if (!g_darkEnabled)
            break;
        LRESULT result = DefSubclassProc(hwnd, msg, wParam, lParam);
        if (GetMenu(hwnd))
            PaintMenuBarSeam(hwnd);
        return result;
    }

    // Keep the menu bar toolbar glued to the main window while it is dragged or resized
    case WM_WINDOWPOSCHANGED:
    case WM_SIZE:
        if (hwnd == g_toolbarOwner)
        {
            LRESULT result = DefSubclassProc(hwnd, msg, wParam, lParam);
            PositionToolbar();
            return result;
        }
        break;

    case WM_THEMECHANGED:
        if (g_menuTheme)
        {
            CloseThemeData(g_menuTheme);
            g_menuTheme = nullptr;
        }
        break;

    // Native dialogs (message boxes, file dialogs' frames, etc.)
    case WM_CTLCOLORDLG:
    case WM_CTLCOLORSTATIC:
    case WM_CTLCOLORBTN:
    case WM_CTLCOLOREDIT:
    case WM_CTLCOLORLISTBOX:
        if (g_darkEnabled && IsDialog(hwnd))
        {
            HDC hdc = (HDC)wParam;
            SetTextColor(hdc, ColorText);
            SetBkColor(hdc, ColorDialog);
            return (LRESULT)g_dialogBrush;
        }
        break;

    case WM_ERASEBKGND:
        if (g_darkEnabled && IsDialog(hwnd))
        {
            RECT rect;
            GetClientRect(hwnd, &rect);
            FillRect((HDC)wParam, &rect, g_dialogBrush);
            return 1;
        }
        break;

    case WM_NCDESTROY:
        RemoveWindowSubclass(hwnd, SubclassProc, 0);
        break;
    }

    return DefSubclassProc(hwnd, msg, wParam, lParam);
}

static bool NeedsSubclass(HWND hwnd)
{
    return IsUnityContainer(hwnd) || IsDialog(hwnd) || GetMenu(hwnd) != nullptr;
}

static void PatchWindow(HWND hwnd)
{
    ApplyDarkTitleBar(hwnd);
    ApplyControlTheme(hwnd);

    if (NeedsSubclass(hwnd))
    {
        SetWindowSubclass(hwnd, SubclassProc, 0, 0);
        SetWindowPos(hwnd, nullptr, 0, 0, 0, 0, SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
        if (GetMenu(hwnd))
            DrawMenuBar(hwnd);
    }
}

static BOOL CALLBACK PatchChild(HWND hwnd, LPARAM)
{
    ApplyControlTheme(hwnd);
    return TRUE;
}

static BOOL CALLBACK PatchExistingWindow(HWND hwnd, LPARAM)
{
    DWORD pid = 0;
    GetWindowThreadProcessId(hwnd, &pid);
    if (pid == GetCurrentProcessId())
    {
        PatchWindow(hwnd);
        EnumChildWindows(hwnd, PatchChild, 0);
    }
    return TRUE;
}

static void SafePatchNewWindow(HWND hwnd)
{
    __try
    {
        PatchWindow(hwnd);
    }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        // Leave this window untouched rather than take the editor down
    }
}

static LRESULT CALLBACK CbtProc(int code, WPARAM wParam, LPARAM lParam)
{
    if (code == HCBT_CREATEWND && g_darkEnabled)
        SafePatchNewWindow((HWND)wParam);

    return CallNextHookEx(g_cbtHook, code, wParam, lParam);
}

static void InitInternal()
{
    g_backgroundBrush = CreateSolidBrush(ColorBackground);
    g_hotBrush        = CreateSolidBrush(ColorHot);
    g_pressedBrush    = CreateSolidBrush(ColorPressed);
    g_dialogBrush     = CreateSolidBrush(ColorDialog);

    ResolveUxThemeOrdinals();

    // Dark context menus for the whole process
    if (g_setPreferredAppMode)
        g_setPreferredAppMode(AppModeForceDark);
    if (g_refreshColorPolicy)
        g_refreshColorPolicy();
    if (g_flushMenuThemes)
        g_flushMenuThemes();

    EnumWindows(PatchExistingWindow, 0);

    // Windows created later on this (the editor main) thread
    g_cbtHook = SetWindowsHookExW(WH_CBT, CbtProc, nullptr, GetCurrentThreadId());
}

static void EnableDarkAgain()
{
    if (g_setPreferredAppMode)
        g_setPreferredAppMode(AppModeForceDark);
    if (g_refreshColorPolicy)
        g_refreshColorPolicy();
    if (g_flushMenuThemes)
        g_flushMenuThemes();

    EnumWindows(PatchExistingWindow, 0);
}

extern "C" __declspec(dllexport) int ClassicEditor_Init()
{
    __try
    {
        // Native state survives C# domain reloads: the first call initialises, later ones re-enable after a Disable
        if (!g_initialized)
        {
            g_darkEnabled = true;
            InitInternal();
            g_initialized = true;
        }
        else if (!g_darkEnabled)
        {
            g_darkEnabled = true;
            EnableDarkAgain();
        }
        return 1;
    }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        return 0;
    }
}

// ---------------------------------------------------------------------------
// Menu bar toolbar: a borderless Unity popup EditorWindow (real Unity IMGUI controls) that this plugin
// glues over the centre of the main menu bar. Native side only owns placement, z-order and activation.
// ---------------------------------------------------------------------------

static HWND g_toolbar;

static HWND FindMainEditorWindow()
{
    struct Search { HWND found; } search = { nullptr };

    EnumWindows([](HWND hwnd, LPARAM param) -> BOOL
    {
        DWORD pid = 0;
        GetWindowThreadProcessId(hwnd, &pid);
        if (pid == GetCurrentProcessId() && IsUnityContainer(hwnd) && GetMenu(hwnd) && IsWindowVisible(hwnd))
        {
            ((Search*)param)->found = hwnd;
            return FALSE;
        }
        return TRUE;
    }, (LPARAM)&search);

    return search.found;
}

static bool GetMenuBarLayout(HWND owner, RECT* bar, int* itemsEnd)
{
    MENUBARINFO info = { sizeof(info) };
    HMENU menu = GetMenu(owner);
    if (!menu || !GetMenuBarInfo(owner, OBJID_MENU, 0, &info))
        return false;

    *bar = info.rcBar;
    *itemsEnd = info.rcBar.left;

    int count = GetMenuItemCount(menu);
    RECT lastItem;
    if (count > 0 && GetMenuItemRect(owner, menu, count - 1, &lastItem))
        *itemsEnd = lastItem.right;

    return true;
}

// Stretches the toolbar over the free part of the menu bar, right of the menu items
static void PositionToolbar()
{
    if (!g_toolbar || !IsWindow(g_toolbar) || !IsWindow(g_toolbarOwner) || IsIconic(g_toolbarOwner))
        return;

    RECT bar;
    int itemsEnd;
    if (!GetMenuBarLayout(g_toolbarOwner, &bar, &itemsEnd))
        return;

    int dpi = (int)GetDpiForWindow(g_toolbarOwner);
    int x = itemsEnd + MulDiv(16, dpi, 96);
    int width = bar.right - MulDiv(4, dpi, 96) - x;
    if (width < 1)
        width = 1;

    SetWindowPos(g_toolbar, nullptr, x, bar.top, width, bar.bottom - bar.top, SWP_NOACTIVATE | SWP_NOZORDER | SWP_NOOWNERZORDER);
}

// Menu bar rect (physical pixels) so C# can open the popup roughly in place before attaching it
extern "C" __declspec(dllexport) int ClassicEditor_GetMenuBarRect(RECT* bar, int* itemsEnd)
{
    HWND owner = FindMainEditorWindow();
    return owner && GetMenuBarLayout(owner, bar, itemsEnd) ? 1 : 0;
}

// Finds the popup window C# just opened by its (unique) window title and attaches it to the main window.
// Matching by title instead of by rect keeps this independent of DPI scaling and multi-monitor setups.
extern "C" __declspec(dllexport) int ClassicEditor_AttachToolbar(const wchar_t* title)
{
    HWND owner = FindMainEditorWindow();
    if (!owner || !title || !title[0])
        return 0;

    struct Search { const wchar_t* title; HWND owner; HWND found; } search = { title, owner, nullptr };

    EnumWindows([](HWND hwnd, LPARAM param) -> BOOL
    {
        Search* s = (Search*)param;
        DWORD pid = 0;
        GetWindowThreadProcessId(hwnd, &pid);
        if (pid != GetCurrentProcessId() || hwnd == s->owner || !IsWindowVisible(hwnd))
            return TRUE;

        wchar_t text[256];
        GetWindowTextW(hwnd, text, 256);
        if (lstrcmpW(text, s->title) != 0)
            return TRUE;

        s->found = hwnd;
        return FALSE;
    }, (LPARAM)&search);

    if (!search.found)
        return 0;

    g_toolbar = search.found;
    g_toolbarOwner = owner;
    SetWindowSubclass(owner, SubclassProc, 0, 0);

    // Owned by the main window: stays above it, not above other apps. It must stay activatable: Windows only
    // shows menus / dropdowns whose owner is the foreground window, and clicking it has to bring Unity to the
    // front when another app is active (C# hands focus back to the previous editor window afterwards).
    SetWindowPos(g_toolbar, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    SetWindowLongPtrW(g_toolbar, GWLP_HWNDPARENT, (LONG_PTR)owner);
    SetWindowLongPtrW(g_toolbar, GWL_EXSTYLE, (GetWindowLongPtrW(g_toolbar, GWL_EXSTYLE) & ~(LONG_PTR)WS_EX_NOACTIVATE) | WS_EX_TOOLWINDOW);

    PositionToolbar();
    return 1;
}

// Horizontal centre of the whole menu bar as a fraction (0-1) of the toolbar window width.
// Unit-free, so C# can use it whatever DPI / points-per-pixel the toolbar view has.
extern "C" __declspec(dllexport) float ClassicEditor_GetToolbarCenterFraction()
{
    RECT bar;
    int itemsEnd;
    RECT toolbar;
    if (!g_toolbar || !IsWindow(g_toolbar) || !GetMenuBarLayout(g_toolbarOwner, &bar, &itemsEnd) || !GetWindowRect(g_toolbar, &toolbar))
        return 0.5f;

    int width = toolbar.right - toolbar.left;
    if (width <= 0)
        return 0.5f;

    return (float)((bar.left + bar.right) / 2 - toolbar.left) / (float)width;
}

// Called every editor update: re-centres and reports whether the attached window is still alive
extern "C" __declspec(dllexport) int ClassicEditor_UpdateToolbar()
{
    if (!g_toolbar || !IsWindow(g_toolbar))
    {
        g_toolbar = nullptr;
        return 0;
    }

    // Unity can recreate its main window on layout changes; drop the toolbar so C# reopens it
    if (FindMainEditorWindow() != g_toolbarOwner)
    {
        g_toolbar = nullptr;
        return 0;
    }

    PositionToolbar();
    return 1;
}

// Finds the floating container window matching a rect given in Unity screen points and makes it frameless.
// Unity's points-to-pixels factor and the window's own monitor DPI can differ on mixed-DPI setups,
// so both conversions are tried and the tolerance scales with them.
extern "C" __declspec(dllexport) int ClassicEditor_MakeFrameless(float x, float y, float width, float height, float pixelsPerPoint)
{
    struct Search { float x, y, width, height, pixelsPerPoint; HWND best; float bestScore; } search =
        { x, y, width, height, pixelsPerPoint > 0.f ? pixelsPerPoint : 1.f, nullptr, 1.f };

    EnumWindows([](HWND hwnd, LPARAM param) -> BOOL
    {
        Search* s = (Search*)param;
        DWORD pid = 0;
        GetWindowThreadProcessId(hwnd, &pid);
        if (pid != GetCurrentProcessId() || !IsWindowVisible(hwnd) || !IsUnityContainer(hwnd) || GetMenu(hwnd))
            return TRUE;

        RECT window;
        GetWindowRect(hwnd, &window);
        RECT client;
        GetClientRect(hwnd, &client);
        MapWindowPoints(hwnd, nullptr, (POINT*)&client, 2);

        float scales[2] = { s->pixelsPerPoint, (float)GetDpiForWindow(hwnd) / 96.f };
        RECT candidates[2] = { window, client };

        for (float scale : scales)
        {
            if (scale <= 0.f)
                continue;

            for (const RECT& rect : candidates)
            {
                float distance = fabsf(rect.left - s->x * scale) + fabsf(rect.top - s->y * scale) +
                                 fabsf(rect.right - (s->x + s->width) * scale) + fabsf(rect.bottom - (s->y + s->height) * scale);

                // Normalised: < 1 means within ~16 points in total, whatever the scale
                float score = distance / (16.f * scale);
                if (score < s->bestScore)
                {
                    s->best = hwnd;
                    s->bestScore = score;
                }
            }
        }
        return TRUE;
    }, (LPARAM)&search);

    HWND hwnd = search.best;
    if (!hwnd)
        return 0;

    if (!IsFrameless(hwnd))
    {
        SetWindowSubclass(hwnd, SubclassProc, 0, 0);
        SetFrameless(hwnd, true, GetWindowLongPtrW(hwnd, GWL_STYLE));
    }

    LONG_PTR style = GetWindowLongPtrW(hwnd, GWL_STYLE);
    if (style & WS_CAPTION)
    {
        SetWindowLongPtrW(hwnd, GWL_STYLE, (style & ~CaptionStyles) | WS_POPUP | WS_THICKFRAME);
        SetWindowPos(hwnd, nullptr, 0, 0, 0, 0, SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }
    return 1;
}

// Starts a native window drag of the top-level window under the cursor (call on mouse down)
extern "C" __declspec(dllexport) void ClassicEditor_BeginWindowDrag()
{
    POINT cursor;
    GetCursorPos(&cursor);
    HWND hwnd = GetAncestor(WindowFromPoint(cursor), GA_ROOT);
    if (!hwnd || !IsFrameless(hwnd))
        return;

    ReleaseCapture();
    SendMessageW(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, MAKELPARAM(cursor.x, cursor.y));
}

// ---------------------------------------------------------------------------
// Turning things off again without restarting the editor
// ---------------------------------------------------------------------------

static BOOL CALLBACK RevertChild(HWND hwnd, LPARAM)
{
    if (ClassIs(hwnd, L"Button") || ClassIs(hwnd, L"tooltips_class32") || ClassIs(hwnd, L"SysTreeView32") ||
        ClassIs(hwnd, L"SysListView32") || ClassIs(hwnd, L"ScrollBar") || ClassIs(hwnd, L"Edit") ||
        ClassIs(hwnd, L"ComboBox") || ClassIs(hwnd, L"SysHeader32"))
    {
        SetWindowTheme(hwnd, nullptr, nullptr); // back to the default visual style
    }
    return TRUE;
}

static BOOL CALLBACK RevertWindow(HWND hwnd, LPARAM)
{
    DWORD pid = 0;
    GetWindowThreadProcessId(hwnd, &pid);
    if (pid != GetCurrentProcessId())
        return TRUE;

    const DWORD DwmUseImmersiveDarkMode = 20;
    BOOL dark = FALSE;
    DwmSetWindowAttribute(hwnd, DwmUseImmersiveDarkMode, &dark, sizeof(dark));
    if (g_allowDarkModeForWindow)
        g_allowDarkModeForWindow(hwnd, FALSE);

    EnumChildWindows(hwnd, RevertChild, 0);

    SetWindowPos(hwnd, nullptr, 0, 0, 0, 0, SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    if (GetMenu(hwnd))
        DrawMenuBar(hwnd);
    RedrawWindow(hwnd, nullptr, nullptr, RDW_FRAME | RDW_INVALIDATE | RDW_ALLCHILDREN);
    return TRUE;
}

// Light title bars, menus and dialogs again (the subclasses stay but stop drawing anything dark)
extern "C" __declspec(dllexport) int ClassicEditor_Disable()
{
    if (!g_darkEnabled)
        return 1;

    __try
    {
        g_darkEnabled = false;

        if (g_setPreferredAppMode)
            g_setPreferredAppMode(AppModeDefault);
        if (g_refreshColorPolicy)
            g_refreshColorPolicy();
        if (g_flushMenuThemes)
            g_flushMenuThemes();

        if (g_menuTheme)
        {
            CloseThemeData(g_menuTheme);
            g_menuTheme = nullptr;
        }

        EnumWindows(RevertWindow, 0);
        return 1;
    }
    __except (EXCEPTION_EXECUTE_HANDLER)
    {
        return 0;
    }
}

// Gives every frameless floating window its original Windows title bar back
extern "C" __declspec(dllexport) int ClassicEditor_RestoreFrames()
{
    for (int i = 0; i < 128; i++)
    {
        HWND hwnd = g_framelessWindows[i];
        LONG_PTR style = g_framelessOriginalStyles[i];
        g_framelessWindows[i] = nullptr;
        g_framelessOriginalStyles[i] = 0;

        if (!hwnd || !IsWindow(hwnd) || !style)
            continue;

        SetWindowLongPtrW(hwnd, GWL_STYLE, style);
        SetWindowPos(hwnd, nullptr, 0, 0, 0, 0, SWP_FRAMECHANGED | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
    }
    return 1;
}

BOOL APIENTRY DllMain(HMODULE module, DWORD reason, LPVOID)
{
    if (reason == DLL_PROCESS_ATTACH)
        DisableThreadLibraryCalls(module);

    if (reason == DLL_PROCESS_DETACH)
    {
        if (g_cbtHook)
            UnhookWindowsHookEx(g_cbtHook);
    }

    return TRUE;
}
