using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ivaj.ClassicEditor
{
    // Unity 2022-style floating windows on Unity 6: the native plugin drops the Windows title bar Unity 2023.1+ adds to
    // floating dock windows, and this draws what Unity 2022 had instead -- a draggable tab bar and ⋮ □ ✕ at the top right
    [InitializeOnLoad]
    internal static class FloatingWindowChrome
    {
        private const string PrefKey = "ClassicEditor.FloatingWindowChrome";
        internal const string AppliedThisSessionKey = "ClassicEditor.Session.FloatingWindowsApplied";
        private const string ElementName = "classic-editor-floating-chrome";
        private const int NormalWindowShowMode = 0;

        // Unity 2022 layout (ContainerWindow / HostView): 16x16 buttons, 2px right margin, no gap between them, and the
        // pane menu 18px left of the button stack -> close at width-18, maximise at width-34, pane menu at width-52
        private const float ButtonSize = 16f;
        private const float ButtonsRightMargin = 2f;
        private const float PaneMenuOffset = 18f;
        private const float ButtonStackWidth = ButtonSize * 2f + ButtonsRightMargin;

        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Assembly EditorAssembly = typeof(Editor).Assembly;
        private static readonly Type ContainerWindowType = EditorAssembly.GetType("UnityEditor.ContainerWindow");
        private static readonly Type ViewType = EditorAssembly.GetType("UnityEditor.View");
        private static readonly Type DockAreaType = EditorAssembly.GetType("UnityEditor.DockArea");

        private static readonly PropertyInfo WindowsProperty = ContainerWindowType?.GetProperty("windows", Static);
        private static readonly PropertyInfo ShowModeProperty = ContainerWindowType?.GetProperty("showMode", Instance);
        private static readonly PropertyInfo ContainerPositionProperty = ContainerWindowType?.GetProperty("position", Instance);
        private static readonly PropertyInfo MaximizedProperty = ContainerWindowType?.GetProperty("maximized", Instance);
        private static readonly MethodInfo ToggleMaximizeMethod = ContainerWindowType?.GetMethod("ToggleMaximize", Instance, null, Type.EmptyTypes, null);
        private static readonly MethodInfo CloseMethod = ContainerWindowType?.GetMethod("Close", Instance, null, Type.EmptyTypes, null);

        private static readonly PropertyInfo ViewWindowProperty = ViewType?.GetProperty("window", Instance);
        private static readonly PropertyInfo WindowPositionProperty = ViewType?.GetProperty("windowPosition", Instance);
        private static readonly PropertyInfo ViewPositionProperty = ViewType?.GetProperty("position", Instance);
        private static readonly PropertyInfo RootViewProperty = ContainerWindowType?.GetProperty("rootView", Instance);
        private static readonly PropertyInfo VisualTreeProperty = EditorAssembly.GetType("UnityEditor.GUIView")?.GetProperty("visualTree", Instance);
        private static readonly PropertyInfo BorderSizeProperty = EditorAssembly.GetType("UnityEditor.HostView")?.GetProperty("borderSize", Instance);
        private static readonly MethodInfo ExtraButtonsWidthMethod = EditorAssembly.GetType("UnityEditor.HostView")?.GetMethod("GetExtraButtonsWidth", Instance);
        private static readonly MethodInfo ShowGenericMenuMethod = EditorAssembly.GetType("UnityEditor.HostView")?.GetMethod("ShowGenericMenu", Instance, null, new[] { typeof(float), typeof(float) }, null);
        private static readonly FieldInfo TotalTabWidthField = DockAreaType?.GetField("m_TotalTabWidth", Instance);
        private static readonly FieldInfo ScrollOffsetField = DockAreaType?.GetField("m_ScrollOffset", Instance);

        private static readonly Color HeaderColor6 = new Color32(0x14, 0x14, 0x14, 255);

        private static readonly HashSet<int> framelessWindows = new HashSet<int>();
        private static bool available;
        private static double nextScan;

        static FloatingWindowChrome()
        {
            available = EditorVersion.IsUnity6OrNewer && EditorVersion.IsWindows && WindowsProperty != null && ShowModeProperty != null &&
                        DockAreaType != null && VisualTreeProperty != null && ShowGenericMenuMethod != null;

            if (available)
                EditorApplication.update += OnUpdate;
        }

        // Unity 6 on Windows (Unity 2022 floating windows already look like this)
        public static bool Available => available;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set
            {
                if (value == Enabled)
                    return;

                EditorPrefs.SetBool(PrefKey, value);
                if (!value)
                    RestoreTitleBars();
            }
        }

        // Gives the floating windows their Windows title bar back right away (the overlays remove themselves once the
        // option is off); only an older native plugin can't, and then Preferences asks for a restart instead
        private static void RestoreTitleBars()
        {
            framelessWindows.Clear();
            if (!available)
                return;

            try
            {
                if (Native.RestoreFrames() != 0)
                    SessionState.SetBool(AppliedThisSessionKey, false);
            }
            catch (Exception)
            {
            }
        }

        private static void OnUpdate()
        {
            if (!Enabled || EditorApplication.timeSinceStartup < nextScan)
                return;

            nextScan = EditorApplication.timeSinceStartup + 0.2;

            try
            {
                StripNativeTitleBars();
                InjectChrome();
            }
            catch (Exception e)
            {
                available = false;
                EditorApplication.update -= OnUpdate;
                Debug.LogWarning("Classic Editor: floating window title bars left as they are: " + e.Message);
            }
        }

        private static bool IsFloating(object containerWindow)
        {
            return containerWindow != null && Convert.ToInt32(ShowModeProperty.GetValue(containerWindow)) == NormalWindowShowMode;
        }

        private static void StripNativeTitleBars()
        {
            float scale = EditorGUIUtility.pixelsPerPoint;

            foreach (object containerWindow in (Array)WindowsProperty.GetValue(null))
            {
                UnityEngine.Object unityObject = containerWindow as UnityEngine.Object;
                if (unityObject == null || framelessWindows.Contains(unityObject.GetInstanceID()) || !IsFloating(containerWindow))
                    continue;

                // Rect stays in points: the native side tries both this scale and each window's own monitor DPI
                Rect rect = (Rect)ContainerPositionProperty.GetValue(containerWindow);
                if (Native.MakeFrameless(rect.x, rect.y, rect.width, rect.height, scale) != 0)
                {
                    framelessWindows.Add(unityObject.GetInstanceID());
                    SessionState.SetBool(AppliedThisSessionKey, true); // only a restart gives the title bars back
                }
            }
        }

        private static void InjectChrome()
        {
            foreach (UnityEngine.Object dockArea in Resources.FindObjectsOfTypeAll(DockAreaType))
            {
                if (!IsFloating(ViewWindowProperty.GetValue(dockArea)))
                    continue;

                VisualElement root = VisualTreeProperty.GetValue(dockArea) as VisualElement;
                if (root == null || root.Q(ElementName) != null)
                    continue;

                root.Add(new FloatingChrome(dockArea));
            }
        }

        // Overlay for one dock area: drag strip right of the tabs + ⋮ □ ✕ on the top-right pane
        private class FloatingChrome : VisualElement
        {
            private readonly UnityEngine.Object dockArea;
            private readonly IMGUIContainer dragArea;
            private readonly IMGUIContainer buttons;
            private bool wasMaximized;

            public FloatingChrome(UnityEngine.Object dockArea)
            {
                this.dockArea = dockArea;
                name = ElementName;
                pickingMode = PickingMode.Ignore;
                style.position = Position.Absolute;
                style.left = style.top = style.right = style.bottom = 0;

                dragArea = new IMGUIContainer(OnDragGUI);
                dragArea.style.position = Position.Absolute;
                Add(dragArea);

                buttons = new IMGUIContainer(OnButtonsGUI);
                buttons.style.position = Position.Absolute;
                buttons.RegisterCallback<PointerMoveEvent>(_ => buttons.MarkDirtyRepaint());
                buttons.RegisterCallback<PointerLeaveEvent>(_ => buttons.MarkDirtyRepaint());
                Add(buttons);

                schedule.Execute(UpdateLayout).Every(50);
            }

            private object ContainerWindow => dockArea != null ? ViewWindowProperty.GetValue(dockArea) : null;

            private void UpdateLayout()
            {
                object containerWindow = ContainerWindow;
                if (dockArea == null || !Enabled || !IsFloating(containerWindow))
                {
                    RemoveFromHierarchy();
                    return;
                }

                Rect windowPosition = (Rect)WindowPositionProperty.GetValue(dockArea);
                // Compare against the window's own content (root view): ContainerWindow.position can disagree with it once
                // the native title bar is gone (e.g. windows restored frameless at startup)
                object rootView = RootViewProperty?.GetValue(containerWindow);
                float contentWidth = rootView != null
                    ? ((Rect)ViewPositionProperty.GetValue(rootView)).width
                    : ((Rect)ContainerPositionProperty.GetValue(containerWindow)).width;
                bool isTop = windowPosition.yMin <= 0.5f;
                bool isTopRight = isTop && windowPosition.xMax >= contentWidth - 1f;

                if (!isTop)
                {
                    dragArea.style.display = buttons.style.display = DisplayStyle.None;
                    return;
                }

                float height = ((RectOffset)BorderSizeProperty.GetValue(dockArea)).top;
                float extra = (float)ExtraButtonsWidthMethod.Invoke(dockArea, null);
                float buttonsWidth = isTopRight ? extra + PaneMenuOffset + ButtonStackWidth : 0f;
                float rightReserved = isTopRight ? buttonsWidth : extra + 24f;

                float tabsEnd = (float)TotalTabWidthField.GetValue(dockArea) - (float)ScrollOffsetField.GetValue(dockArea);
                float dragLeft = Mathf.Max(tabsEnd + 2f, 0f);
                float dragWidth = windowPosition.width - rightReserved - dragLeft;

                dragArea.style.display = dragWidth > 4f ? DisplayStyle.Flex : DisplayStyle.None;
                dragArea.style.left = dragLeft;
                dragArea.style.top = 0;
                dragArea.style.width = Mathf.Max(dragWidth, 0f);
                dragArea.style.height = height;

                buttons.style.display = isTopRight ? DisplayStyle.Flex : DisplayStyle.None;
                buttons.style.left = windowPosition.width - buttonsWidth;
                buttons.style.top = 0;
                buttons.style.width = buttonsWidth;
                buttons.style.height = height;

                bool maximized = (bool)MaximizedProperty.GetValue(containerWindow);
                if (maximized != wasMaximized)
                {
                    wasMaximized = maximized;
                    buttons.MarkDirtyRepaint();
                }
            }

            private void OnDragGUI()
            {
                Event evt = Event.current;
                if (evt.type != EventType.MouseDown || evt.button != 0)
                    return;

                evt.Use();
                object containerWindow = ContainerWindow;

                if (evt.clickCount == 2)
                    EditorApplication.delayCall += () => ToggleMaximizeMethod?.Invoke(containerWindow, null);
                else
                    Native.BeginWindowDrag();
            }

            private void OnButtonsGUI()
            {
                Rect area = buttons.contentRect;

                // Same background as the tab header underneath (Unity 2022 grey header when that theme is on)
                if (Event.current.type == EventType.Repaint)
                {
                    if (Theme2022.Enabled && Theme2022.Available)
                        Theme2022.DrawTabHeader(new Rect(0, 0, area.width, area.height));
                    else
                        EditorGUI.DrawRect(new Rect(0, 0, area.width, area.height), HeaderColor6);
                }

                float y = Mathf.Floor((area.height - ButtonSize) * 0.5f);
                Rect closeRect = new Rect(area.width - ButtonsRightMargin - ButtonSize, y, ButtonSize, ButtonSize);
                Rect maximizeRect = new Rect(closeRect.x - ButtonSize, y, ButtonSize, ButtonSize);

                // Unity's own pane menu (and lock / data mode buttons to its left)
                try
                {
                    ShowGenericMenuMethod.Invoke(dockArea, new object[] { maximizeRect.x - PaneMenuOffset, y });
                }
                catch (TargetInvocationException e) when (e.InnerException is ExitGUIException)
                {
                    GUIUtility.ExitGUI();
                }

                object containerWindow = ContainerWindow;
                bool maximized = containerWindow != null && (bool)MaximizedProperty.GetValue(containerWindow);

                // Unity 2022's title bar buttons (its icons, bundled since Unity 6 no longer ships them) with its #505050 hover
                if (WindowButton(maximizeRect, WindowButtonIcons.Get(maximized ? WindowButtonIcons.Glyph.Restore : WindowButtonIcons.Glyph.Maximize)))
                    EditorApplication.delayCall += () => ToggleMaximizeMethod?.Invoke(containerWindow, null);

                if (WindowButton(closeRect, WindowButtonIcons.Get(WindowButtonIcons.Glyph.Close)))
                    EditorApplication.delayCall += () => CloseMethod?.Invoke(containerWindow, null);
            }

            private static readonly Color ButtonHoverColor = new Color32(0x50, 0x50, 0x50, 255);

            private static bool WindowButton(Rect rect, Texture icon)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    if (rect.Contains(Event.current.mousePosition))
                        EditorGUI.DrawRect(rect, ButtonHoverColor);
                    GUI.DrawTexture(rect, icon, ScaleMode.ScaleToFit);
                }

                return GUI.Button(rect, GUIContent.none, GUIStyle.none);
            }
        }
    }
}
