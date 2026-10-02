using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ivaj.ClassicEditor
{
    // Unity 2022 dark theme on Unity 6:
    //  - IMGUI colours, borders and radii (StyleSheets/Theme2022Dark.uss, merged into the editor style catalog)
    //  - the main toolbar at 2022's 30px height with 2022's button styles (StyleSheets/MainToolbar2022.uss)
    //  - overlay toolbar sizes (StyleSheets/Overlays2022.uss on every overlay canvas)
    [InitializeOnLoad]
    internal static class Theme2022
    {
        private const string PrefKey = "ClassicEditor.Theme2022";
        private const string CatalogSheetId = "1-theme2022";

        // Unity 2022 itself already looks like this; only the dark skin has 2022 values
        public static bool Available => EditorVersion.IsUnity6OrNewer && EditorGUIUtility.isProSkin;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set
            {
                if (value == Enabled)
                    return;
                EditorPrefs.SetBool(PrefKey, value);
                Sync();
            }
        }

        private static bool Active => Enabled && Available;

        static Theme2022()
        {
            EditorApplication.delayCall += Sync;
            EditorApplication.update += UpdateMainToolbar;
            EditorApplication.update += UpdateOverlays;
        }

        private static void Sync()
        {
            EditorStyleSheets.Set(CatalogSheetId, "Theme2022Dark.uss", Active);
            UpdateMainToolbar();
            nextOverlayCheck = 0;
            UpdateOverlays();
        }

        // Unity 2022 drew a grey "dockHeader" behind every tab row. Unity 6 still draws that style but its skin no longer
        // gives it a colour, so what shows behind the tabs is the "dockarea" background: the theme gives that the 2022
        // header grey. Overlays drawn over a tab row use the same colours.
        private static readonly Color TabHeaderColor = new Color32(0x28, 0x28, 0x28, 255);
        private static readonly Color TabHeaderLineColor = new Color32(0x23, 0x23, 0x23, 255);

        public static void DrawTabHeader(Rect rect)
        {
            EditorGUI.DrawRect(rect, TabHeaderColor);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), TabHeaderLineColor);
        }

        // -----------------------------------------------------------------------------------------------------------
        // Main toolbar: 30px tall (Unity 6: 36px, hard-coded in Toolbar.CalcHeight) with 2022's button styles

        private const float Toolbar2022Height = 30f;
        private const float Toolbar6Height = 36f;
        private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly System.Type ToolbarType = typeof(Editor).Assembly.GetType("UnityEditor.Toolbar");
        private static readonly FieldInfo ToolbarInstanceField = ToolbarType?.GetField("get", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo ToolbarRootField = ToolbarType?.GetField("m_Root", AnyInstance);
        private static readonly System.Type ViewType = typeof(Editor).Assembly.GetType("UnityEditor.View");
        private static readonly PropertyInfo ViewPositionProperty = ViewType?.GetProperty("position", AnyInstance);
        private static readonly PropertyInfo ViewParentProperty = ViewType?.GetProperty("parent", AnyInstance);
        private static readonly PropertyInfo ViewChildrenProperty = ViewType?.GetProperty("children", AnyInstance);

        private static StyleSheet toolbarSheet;
        private static StyleSheet ToolbarSheet => toolbarSheet != null ? toolbarSheet : toolbarSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(PackagePaths.StyleSheet("MainToolbar2022.uss"));

        private static void UpdateMainToolbar()
        {
            if (!EditorVersion.IsUnity6OrNewer || ToolbarInstanceField == null || ViewPositionProperty == null)
                return;

            Object toolbar = ToolbarInstanceField.GetValue(null) as Object;
            if (toolbar == null)
                return;

            bool use2022 = Active;

            // Style sheet on the toolbar's content root, after Unity's own sheets so it wins on equal selectors.
            // The content is rebuilt at times (e.g. scale changes), so this is re-checked every tick.
            if (ToolbarRootField?.GetValue(toolbar) is VisualElement root && root.childCount > 0 && ToolbarSheet != null)
                SetSheet(root[0], ToolbarSheet, use2022);

            // Height: MainView lays the toolbar out at 36px on every resize; move the views below it up to 30px after
            // that, and hand back to MainView's own layout when the option is off
            Rect toolbarRect = (Rect)ViewPositionProperty.GetValue(toolbar);
            float wanted = use2022 ? Toolbar2022Height : Toolbar6Height;
            if (Mathf.Abs(toolbarRect.height - wanted) < 0.5f)
                return;

            Object mainView = ViewParentProperty?.GetValue(toolbar) as Object;
            if (mainView == null || !(ViewChildrenProperty?.GetValue(mainView) is System.Array children) || children.Length < 2)
                return;

            Rect mainRect = (Rect)ViewPositionProperty.GetValue(mainView);
            if (!use2022)
            {
                ViewPositionProperty.SetValue(mainView, mainRect); // MainView.SetPosition: back to Unity's own layout
                return;
            }

            object dock = children.GetValue(1);
            float statusHeight = children.Length > 2 ? ((Rect)ViewPositionProperty.GetValue(children.GetValue(2))).height : 0f;
            ViewPositionProperty.SetValue(toolbar, new Rect(0, 0, mainRect.width, Toolbar2022Height));
            ViewPositionProperty.SetValue(dock, new Rect(0, Toolbar2022Height, mainRect.width, mainRect.height - Toolbar2022Height - statusHeight));
        }

        // -----------------------------------------------------------------------------------------------------------
        // Overlay toolbar sizes (Scene view tools etc.): a sheet on every overlay canvas, after Unity's own

        private static StyleSheet overlaysSheet;
        private static StyleSheet OverlaysSheet => overlaysSheet != null ? overlaysSheet : overlaysSheet = AssetDatabase.LoadAssetAtPath<StyleSheet>(PackagePaths.StyleSheet("Overlays2022.uss"));
        private static double nextOverlayCheck;
        private static bool overlaysChanged;

        // Windows (and their overlays) come and go; checked twice a second, which is cheap
        private static void UpdateOverlays()
        {
            if (!EditorVersion.IsUnity6OrNewer || EditorApplication.timeSinceStartup < nextOverlayCheck)
                return;
            nextOverlayCheck = EditorApplication.timeSinceStartup + 0.5;

            bool use2022 = Active;
            if (!use2022 && !overlaysChanged)
                return;

            StyleSheet sheet = OverlaysSheet;
            if (sheet == null)
                return;

            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window.rootVisualElement?.panel?.visualTree?.Q("unity-overlay-canvas") is VisualElement canvas)
                    SetSheet(canvas, sheet, use2022);
            }
            overlaysChanged = use2022;
        }

        private static void SetSheet(VisualElement element, StyleSheet sheet, bool wanted)
        {
            bool has = element.styleSheets.Contains(sheet);
            if (wanted && !has)
                element.styleSheets.Add(sheet);
            else if (!wanted && has)
                element.styleSheets.Remove(sheet);
        }
    }
}
