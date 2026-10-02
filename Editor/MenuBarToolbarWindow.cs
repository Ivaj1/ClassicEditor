using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEditor.Search;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // The compact top bar's controls, drawn with the main toolbar's sizes and colours (Unity 6's, or Unity 2022's on 2022
    // and with the Unity 2022 theme). Everything is sized from the real menu bar height and snapped to physical pixels.
    internal class MenuBarToolbarWindow : EditorWindow
    {
        // Native window title the plugin uses to find this popup
        public const string WindowTitle = "Classic Editor Menu Bar";

        private const float MaxButtonHeight = 20f;
        private const float VerticalMargin = 2f;
        private const float Gap = 3f;
        private static float Radius => Style2022 ? 2f : 3f;

        // Bar colour: the dark menu bar, or the Windows theme's one
        private static readonly Color DarkBarColor = new Color32(0x19, 0x19, 0x19, 255);
        private static Color? lightBarColor;

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern System.IntPtr OpenThemeData(System.IntPtr hwnd, string classList);

        [DllImport("uxtheme.dll")]
        private static extern int GetThemeColor(System.IntPtr theme, int part, int state, int property, out int color);

        [DllImport("uxtheme.dll")]
        private static extern int CloseThemeData(System.IntPtr theme);

        [DllImport("user32.dll")]
        private static extern int GetSysColor(int index);

        // Same colour as the menu bar this sits on: the plugin's dark bar, or the Windows theme's menu bar
        private static Color BarColor()
        {
            if (SessionState.GetBool(DarkChrome.AppliedThisSessionKey, false))
                return DarkBarColor;

            if (lightBarColor == null)
            {
                const int MenuBarBackground = 7, MenuBarActive = 1, FillColor = 3802, ColorMenuBar = 30;
                int colorRef = -1;
                System.IntPtr theme = OpenThemeData(System.IntPtr.Zero, "MENU");
                if (theme != System.IntPtr.Zero)
                {
                    if (GetThemeColor(theme, MenuBarBackground, MenuBarActive, FillColor, out int themed) == 0)
                        colorRef = themed;
                    CloseThemeData(theme);
                }
                if (colorRef < 0)
                    colorRef = GetSysColor(ColorMenuBar);

                lightBarColor = new Color32((byte)(colorRef & 0xFF), (byte)((colorRef >> 8) & 0xFF), (byte)((colorRef >> 16) & 0xFF), 255);
            }
            return lightBarColor.Value;
        }

        // Unity 2022's toolbar look on Unity 2022 itself, or on Unity 6 with the Unity 2022 theme
        private static bool Style2022 => !EditorVersion.IsUnity6OrNewer || Theme2022.Enabled && Theme2022.Available;

        // Play mode buttons. Unity 6 #PlayMode: theme-background 201 / 202, button-background-pressed, theme-background 203.
        // Unity 2022: the toolbar buttons' #383838 / #424242 / #6A6A6A.
        private static Color PlayNormal => Style2022 ? new Color32(0x38, 0x38, 0x38, 255) : new Color32(0x50, 0x50, 0x50, 255);
        private static Color PlayHover => Style2022 ? new Color32(0x42, 0x42, 0x42, 255) : new Color32(0x78, 0x78, 0x78, 255);
        private static Color PlayPressed => Style2022 ? new Color32(0x6A, 0x6A, 0x6A, 255) : new Color32(0x46, 0x60, 0x7C, 255);
        private static Color PlayCheckedHover => Style2022 ? new Color32(0x6A, 0x6A, 0x6A, 255) : new Color32(0x55, 0x74, 0x96, 255);

        // Toolbar dropdowns (Layers / Layout) and icon buttons (Undo History / Search)
        private static readonly Color DropdownNormal = new Color32(0x38, 0x38, 0x38, 255);
        private static Color DropdownHover => Style2022 ? new Color32(0x42, 0x42, 0x42, 255) : new Color32(0x50, 0x50, 0x50, 255);
        private static readonly Color DropdownPressed = new Color32(0x6A, 0x6A, 0x6A, 255);
        private static Color DropdownBorderHover => Style2022 ? new Color32(0x42, 0x42, 0x42, 255) : new Color32(0x65, 0x65, 0x65, 255);

        private static readonly Color TextColor = new Color32(0xE4, 0xE4, 0xE4, 255);

        private static readonly System.Type LayersWindowType = typeof(Editor).Assembly.GetType("UnityEditor.LayerVisibilityWindow");
        private static readonly MethodInfo ShowLayersMethod =
            LayersWindowType?.GetMethod("ShowAtPosition", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LayersWindowInstanceField =
            LayersWindowType?.GetField("s_LayerVisibilityWindow", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo LayersLastClosedField =
            LayersWindowType?.GetField("s_LastClosedTime", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        // Whether the Layers popup was open on the last editor tick, i.e. before the current click was processed.
        // Unity may already have closed it (focus change) by the time the click reaches OnGUI, so this decides toggling.
        private static bool layersWasOpen;

        [InitializeOnLoadMethod]
        private static void TrackDropdowns()
        {
            EditorApplication.update += () =>
            {
                // Remember the last real editor window with focus, to hand focus back after using the bar
                EditorWindow focused = focusedWindow;
                if (focused != null && !(focused is MenuBarToolbarWindow) && focused.GetType() != LayersWindowType)
                    lastFocusedEditorWindow = focused;

                bool open = OpenLayersWindow() != null;
                if (open == layersWasOpen)
                    return;

                // Repaint so the Layers button shows / drops its "open" highlight
                layersWasOpen = open;
                foreach (MenuBarToolbarWindow toolbar in Resources.FindObjectsOfTypeAll<MenuBarToolbarWindow>())
                    toolbar.Repaint();

                if (!open)
                    RestoreFocus();
            };
        }

        private static EditorWindow OpenLayersWindow()
        {
            return LayersWindowInstanceField?.GetValue(null) as EditorWindow;
        }

        private static readonly Dictionary<string, Texture> iconCache = new Dictionary<string, Texture>();

        private GUIStyle textStyle;
        private float pixelsPerPoint = 1f;

        // Last editor window (other than this bar and its popups) that had keyboard focus
        private static EditorWindow lastFocusedEditorWindow;

        private void OnEnable()
        {
            wantsMouseMove = true;
        }

        // The main toolbar never keeps keyboard focus; this bar has to take it while clicked (Windows only shows menus
        // whose owner is the active window), so once an action is done focus goes back to the previous editor window.
        // Only if this bar still has it: windows opened by the action (Search, Undo History...) keep theirs.
        private static void RestoreFocus()
        {
            EditorApplication.delayCall += () =>
            {
                if (focusedWindow is MenuBarToolbarWindow && lastFocusedEditorWindow != null)
                    lastFocusedEditorWindow.Focus();
            };
        }

        private static Texture LoadIcon(string name)
        {
            if (iconCache.TryGetValue(name, out Texture cached) && cached != null)
                return cached;

            Texture icon = EditorGUIUtility.isProSkin ? EditorGUIUtility.FindTexture("d_" + name) : null;
            if (icon == null)
                icon = EditorGUIUtility.FindTexture(name);
            if (icon == null)
                icon = EditorGUIUtility.IconContent(name).image;

            iconCache[name] = icon;
            return icon;
        }

        // Snap to the physical pixel grid so edges and icons stay sharp at any display scale
        private float Snap(float value)
        {
            return Mathf.Round(value * pixelsPerPoint) / pixelsPerPoint;
        }

        private Rect SnapRect(float x, float y, float width, float height)
        {
            return Rect.MinMaxRect(Snap(x), Snap(y), Snap(x + width), Snap(y + height));
        }

        private void OnGUI()
        {
            Event evt = Event.current;
            if (evt.type == EventType.MouseMove || evt.type == EventType.MouseLeaveWindow || evt.type == EventType.MouseEnterWindow)
            {
                if (evt.type == EventType.MouseLeaveWindow)
                    pressedKey = null;
                Repaint();
                return;
            }

            // A press on this bar means nothing else can legitimately be held; release a stale global hot control
            // (e.g. left over by an earlier version) so IMGUI does not ignore the click
            if (evt.type == EventType.MouseDown && GUIUtility.hotControl != 0)
                GUIUtility.hotControl = 0;

            pixelsPerPoint = EditorGUIUtility.pixelsPerPoint;
            EditorGUI.DrawRect(new Rect(0, 0, position.width, position.height), BarColor());

            // Unity does not DPI-scale the main window's menu bar (~22px whatever the scale), so size everything from it
            float height = Snap(Mathf.Min(MaxButtonHeight, Mathf.Max(6f, position.height - VerticalMargin * 2f), position.height));
            float y = Snap((position.height - height) * 0.5f);
            float iconSize = Snap(Mathf.Clamp(height * 0.62f, 6f, 16f));

            if (textStyle == null)
            {
                textStyle = new GUIStyle(EditorStyles.label)
                {
                    padding = new RectOffset(),
                    margin = new RectOffset(),
                    clipping = TextClipping.Overflow,
                    alignment = TextAnchor.MiddleLeft
                };
            }
            textStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(height * 0.62f), 7, 12);
            textStyle.normal.textColor = TextColor;
            textStyle.hover.textColor = TextColor;

            // Right group first: the play group needs to know where it starts so it never overlaps it
            float rightGroupLeft = DrawRightGroup(y, height, iconSize);
            DrawPlayGroup(y, height, iconSize, rightGroupLeft);
        }

        // Centred on the whole menu bar, like the play controls in the main toolbar
        private void DrawPlayGroup(float y, float height, float iconSize, float rightGroupLeft)
        {
            float buttonWidth = Snap(height * 1.6f);
            float separator = 1f / pixelsPerPoint;
            float groupWidth = buttonWidth * 3f + separator * 2f;
            // Centred on the whole menu bar while there is room; when the window gets narrow it slides to stay between
            // the menus (left edge of this bar) and the right-hand buttons instead of going under either of them
            float centred = position.width * MenuBarControls.ToolbarCenterFraction() - groupWidth * 0.5f;
            float minX = Gap;
            float maxX = Mathf.Max(minX, rightGroupLeft - Gap * 3f - groupWidth);
            float x = Snap(Mathf.Clamp(centred, minX, maxX));

            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            if (PlayButton(SnapRect(x, y, buttonWidth, height), playing, playing ? "PlayButton On" : "PlayButton", "Play", iconSize, new Vector4(Radius, 0, 0, Radius)))
                EditorApplication.isPlaying = !playing;

            bool paused = EditorApplication.isPaused;
            if (PlayButton(SnapRect(x + buttonWidth + separator, y, buttonWidth, height), paused, paused ? "PauseButton On" : "PauseButton", "Pause", iconSize, Vector4.zero))
                EditorApplication.isPaused = !paused;

            if (PlayButton(SnapRect(x + (buttonWidth + separator) * 2f, y, buttonWidth, height), false, "StepButton", "Step", iconSize, new Vector4(0, Radius, Radius, 0)))
                EditorApplication.Step();
        }

        // Undo History, Search, Layers, Layout -- right aligned, same order as the main toolbar
        // Returns the left edge of the group
        private float DrawRightGroup(float y, float height, float iconSize)
        {
            float x = position.width - 4f;

            float layoutWidth = DropdownWidth("Layout", height);
            x -= layoutWidth;
            Rect layoutRect = SnapRect(x, y, layoutWidth, height);
            if (Dropdown(layoutRect, "Layout", "Select editor layout", false, iconSize))
            {
                // Native menu: modal, so it is closed again when this returns
                EditorUtility.DisplayPopupMenu(layoutRect, "Window/Layouts", null);
                RestoreFocus();
                GUIUtility.ExitGUI();
            }

            float layersWidth = DropdownWidth("Layers", height);
            x -= layersWidth + Gap;
            Rect layersRect = SnapRect(x, y, layersWidth, height);
            if (Dropdown(layersRect, "Layers", "Which layers are visible in the Scene views", layersWasOpen, iconSize) && ShowLayersMethod != null)
            {
                if (layersWasOpen)
                {
                    // Click while it was open: close it (if Unity has not already) and stop, like the native button
                    EditorWindow open = OpenLayersWindow();
                    if (open != null)
                        open.Close();
                    layersWasOpen = false;
                    RestoreFocus();
                }
                else
                {
                    // Unity's own Layers popup (visibility + picking). It refuses to open within 50ms of closing,
                    // which would swallow this click, so that guard is cleared first. It stays open after this
                    // returns; focus is handed back when it closes (see TrackDropdowns).
                    LayersLastClosedField?.SetValue(null, 0L);
                    bool shown = (bool)ShowLayersMethod.Invoke(null, new object[] { layersRect });

                    layersWasOpen = shown;
                    if (!shown)
                        RestoreFocus();
                }
                GUIUtility.ExitGUI();
            }

            float iconButtonWidth = Snap(height * 1.45f);
            x -= iconButtonWidth + Gap * 2f;
            if (IconButton(SnapRect(x, y, iconButtonWidth, height), "Search Icon", "Search", iconSize))
                SearchService.ShowWindow();

            x -= iconButtonWidth + Gap;
            if (IconButton(SnapRect(x, y, iconButtonWidth, height), "UndoHistory", "Undo History", iconSize))
                EditorApplication.ExecuteMenuItem("Edit/Undo History");

            return x;
        }

        private float DropdownWidth(string label, float height)
        {
            // Text + gap + arrow, never narrower than the main toolbar's dropdowns (80px at full size)
            float content = textStyle.CalcSize(new GUIContent(label)).x + height * 1.4f;
            return Snap(Mathf.Max(content, height * 3.6f));
        }

        // Control being held down in this window (by key). Kept per window instead of GUIUtility.hotControl: that one is
        // global to the whole editor, and this non-activating popup does not always receive the mouse-up (e.g. when the
        // button is released outside it), which would leave every later click ignored.
        private string pressedKey;

        // Button behaviour with explicit hover / pressed states. Fires on mouse up inside (or on mouse down for
        // dropdowns), like the native toolbar controls.
        private bool Interact(string key, Rect rect, string tooltip, bool fireOnMouseDown, out bool hover, out bool pressed)
        {
            Event evt = Event.current;
            hover = rect.Contains(evt.mousePosition);
            bool fired = false;

            if (evt.type == EventType.MouseDown && evt.button == 0 && hover)
            {
                if (fireOnMouseDown)
                    fired = true;
                else
                    pressedKey = key;
                evt.Use();
                Repaint();
            }
            else if (evt.type == EventType.MouseUp && pressedKey == key)
            {
                pressedKey = null;
                fired = hover && evt.button == 0;
                evt.Use();
                Repaint();
            }
            else if (evt.type == EventType.MouseDrag && pressedKey == key)
            {
                evt.Use();
                Repaint();
            }

            pressed = pressedKey == key && hover;

            // Registers the tooltip; Unity shows it like for any editor control
            if (!string.IsNullOrEmpty(tooltip))
                GUI.Label(rect, new GUIContent(string.Empty, tooltip), GUIStyle.none);

            return fired;
        }

        private bool PlayButton(Rect rect, bool on, string icon, string tooltip, float iconSize, Vector4 radius)
        {
            bool clicked = Interact(icon, rect, tooltip, false, out bool hover, out bool pressed);
            Color color = pressed ? PlayPressed : on ? (hover ? PlayCheckedHover : PlayPressed) : (hover ? PlayHover : PlayNormal);
            DrawBox(rect, color, radius);
            DrawIcon(rect, icon, iconSize);
            if (clicked)
                RestoreFocus();
            return clicked;
        }

        private bool IconButton(Rect rect, string icon, string tooltip, float iconSize)
        {
            // Boxed like the Layers / Layout dropdowns, with a larger icon, as in the main toolbar
            bool clicked = Interact(icon, rect, tooltip, false, out bool hover, out bool pressed);
            if (Event.current.type == EventType.Repaint)
            {
                if (pressed)
                    DrawBox(rect, DropdownPressed, Vector4.one * Radius);
                else if (hover)
                    DrawBorderedBox(rect, DropdownHover, DropdownBorderHover);
                else
                    DrawBox(rect, DropdownNormal, Vector4.one * Radius);
            }
            DrawIcon(rect, icon, Snap(Mathf.Clamp(rect.height * 0.8f, 6f, 16f)));
            if (clicked)
                RestoreFocus();
            return clicked;
        }

        // "open" keeps it highlighted while its popup is showing, like the native dropdowns
        private bool Dropdown(Rect rect, string label, string tooltip, bool open, float iconSize)
        {
            bool clicked = Interact(label, rect, tooltip, true, out bool hover, out _);

            if (Event.current.type == EventType.Repaint)
            {
                Color color = open ? DropdownPressed : hover ? DropdownHover : DropdownNormal;
                if (hover && !open)
                    DrawBorderedBox(rect, color, DropdownBorderHover);
                else
                    DrawBox(rect, color, Vector4.one * Radius);

                float padding = Snap(rect.height * 0.35f);
                textStyle.Draw(SnapRect(rect.x + padding, rect.y, rect.width - padding * 2f - iconSize, rect.height), new GUIContent(label), false, false, false, false);

                float arrowSize = Snap(iconSize * 0.8f);
                DrawIcon(SnapRect(rect.xMax - padding * 0.6f - arrowSize, rect.y, arrowSize, rect.height), "icon dropdown", arrowSize);
            }

            return clicked;
        }

        private void DrawBorderedBox(Rect rect, Color fill, Color border)
        {
            float pixel = 1f / pixelsPerPoint;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, border, Vector4.zero, Vector4.one * Radius);
            Rect inner = new Rect(rect.x + pixel, rect.y + pixel, rect.width - pixel * 2f, rect.height - pixel * 2f);
            GUI.DrawTexture(inner, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, fill, Vector4.zero, Vector4.one * Mathf.Max(0f, Radius - pixel));
        }

        private static void DrawBox(Rect rect, Color color, Vector4 radius)
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, Vector4.zero, radius);
        }

        private void DrawIcon(Rect rect, string name, float size)
        {
            if (Event.current.type != EventType.Repaint)
                return;

            Texture icon = LoadIcon(name);
            if (icon == null)
                return;

            GUI.DrawTexture(SnapRect(rect.center.x - size * 0.5f, rect.center.y - size * 0.5f, size, size), icon, ScaleMode.ScaleToFit);
        }
    }
}
