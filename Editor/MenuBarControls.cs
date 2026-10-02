using UnityEditor;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // "Compact top bar": the main toolbar's controls (Play / Pause / Step, Undo History, Search, Layers, Layout) drawn in a
    // borderless popup that the native plugin glues over the free part of the main window's menu bar (Windows only)
    [InitializeOnLoad]
    internal static class MenuBarControls
    {
        // "Compact top bar": the main toolbar is hidden and its controls show in the menu bar. Both halves share one
        // per-user preference (see MainToolbarVisibility), so they can never get out of step.
        public static bool Enabled
        {
            get => MainToolbarVisibility.Hidden;
            set => MainToolbarVisibility.Hidden = value;
        }

        private static bool nativeAvailable = EditorVersion.IsWindows;
        private static MenuBarToolbarWindow window;
        private static bool attached;
        private static int attachAttempts;

        static MenuBarControls()
        {
            EditorApplication.update += OnUpdate;
            EditorApplication.playModeStateChanged += _ => RepaintToolbar();
            EditorApplication.pauseStateChanged += _ => RepaintToolbar();
        }

        // Where the centre of the whole menu bar falls inside the toolbar window, as a 0-1 fraction of its width (DPI independent)
        internal static float ToolbarCenterFraction()
        {
            try
            {
                return nativeAvailable ? Mathf.Clamp01(Native.GetToolbarCenterFraction()) : 0.5f;
            }
            catch (System.Exception)
            {
                return 0.5f;
            }
        }

        // Approximate menu bar rect in screen points, only used to open the popup roughly in place before the
        // native side takes over its placement (in physical pixels)
        private static bool TryGetMenuBar(out Rect bar, out float itemsEnd)
        {
            bar = default;
            itemsEnd = 0f;

            if (!nativeAvailable || Native.GetMenuBarRect(out Native.Rect native, out int nativeItemsEnd) == 0)
                return false;

            float scale = EditorGUIUtility.pixelsPerPoint;
            bar = Rect.MinMaxRect(native.left / scale, native.top / scale, native.right / scale, native.bottom / scale);
            itemsEnd = nativeItemsEnd / scale;
            return true;
        }

        private static void RepaintToolbar()
        {
            if (window != null)
                window.Repaint();
        }

        private static void OnUpdate()
        {
            if (!nativeAvailable)
                return;

            try
            {
                if (!Enabled)
                {
                    CloseToolbar();
                    return;
                }

                if (window == null)
                {
                    // Survive domain reloads: the popup window and the native attachment outlive the C# statics
                    MenuBarToolbarWindow[] existing = Resources.FindObjectsOfTypeAll<MenuBarToolbarWindow>();

                    // Exactly one live, attached instance can be reused; anything else (e.g. copies Unity restored
                    // from the saved layout on startup) is closed and a fresh one is opened
                    if (existing.Length == 1 && Native.UpdateToolbar() != 0)
                    {
                        window = existing[0];
                        attached = true;
                    }
                    else
                    {
                        foreach (MenuBarToolbarWindow stale in existing)
                            stale.Close();
                        attached = false;
                    }
                }

                if (attached)
                {
                    if (Native.UpdateToolbar() == 0)
                        CloseToolbar();
                    return;
                }

                if (window == null)
                {
                    OpenToolbar();
                    return;
                }

                // Popup is open but not attached yet: find its native window by its unique title (DPI independent)
                attached = Native.AttachToolbar(MenuBarToolbarWindow.WindowTitle) != 0 ||
                           Native.AttachToolbar(nameof(MenuBarToolbarWindow)) != 0;

                if (!attached && ++attachAttempts > 60)
                {
                    CloseToolbar();
                    nativeAvailable = false;
                    Debug.LogWarning("Classic Editor: couldn't place the compact top bar controls in the menu bar.");
                }
            }
            catch (System.Exception e)
            {
                nativeAvailable = false;
                Debug.LogWarning("Classic Editor: native plugin unavailable (" + e.Message + "). Restart Unity after updating the package.");
            }
        }

        private static void OpenToolbar()
        {
            if (!TryGetMenuBar(out Rect bar, out float itemsEnd))
                return;

            // Same span the native side keeps it at: from after the menu items to the right edge
            float x = itemsEnd + 16f;
            Rect rect = Rect.MinMaxRect(x, bar.yMin, bar.xMax - 4f, bar.yMax);

            window = ScriptableObject.CreateInstance<MenuBarToolbarWindow>();
            window.titleContent = new GUIContent(MenuBarToolbarWindow.WindowTitle);
            window.ShowPopup();
            window.position = rect;
            attached = false;
            attachAttempts = 0;
        }

        private static void CloseToolbar()
        {
            if (window != null)
                window.Close();
            window = null;
            attached = false;
        }
    }
}
