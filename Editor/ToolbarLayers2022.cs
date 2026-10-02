using System.Reflection;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ivaj.ClassicEditor
{
    // Unity 2022's "Layers" dropdown in the main toolbar. Unity 6 moved it into a Scene view overlay; Unity 2022 had it
    // right of the Layout dropdown ("Editor Utility/Layers" in DefaultMainToolbar). This adds the same control back: an
    // EditorToolbarDropdown with the 2022 text and tooltip that opens Unity's own LayerVisibilityWindow, exactly like
    // 2022's LayersDropdown did. The toolbar content is rebuilt at times (layout changes), so it is re-checked every tick.
    [InitializeOnLoad]
    internal static class ToolbarLayers2022
    {
        private const string PrefKey = "ClassicEditor.ToolbarLayers2022";
        private const string ElementName = "ClassicEditorLayersDropdown";

        private static readonly System.Type ToolbarType = typeof(Editor).Assembly.GetType("UnityEditor.Toolbar");
        private static readonly FieldInfo ToolbarInstanceField = ToolbarType?.GetField("get", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo ToolbarRootField = ToolbarType?.GetField("m_Root", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo ShowLayersMethod = typeof(Editor).Assembly.GetType("UnityEditor.LayerVisibilityWindow")?
            .GetMethod("ShowAtPosition", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(Rect) }, null);

        public static bool Available => EditorVersion.IsUnity6OrNewer;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set
            {
                if (value == Enabled)
                    return;
                EditorPrefs.SetBool(PrefKey, value);
                Update();
            }
        }

        static ToolbarLayers2022()
        {
            EditorApplication.update += Update;
        }

        private static void Update()
        {
            if (!Available || ToolbarInstanceField == null || !(ToolbarInstanceField.GetValue(null) is Object toolbar) || toolbar == null)
                return;
            if (!(ToolbarRootField?.GetValue(toolbar) is VisualElement root))
                return;

            VisualElement existing = root.Q(ElementName);
            if (!Enabled || ShowLayersMethod == null)
            {
                existing?.RemoveFromHierarchy();
                return;
            }
            if (existing != null)
                return;

            // Unity 2022 order: right after Layout (the right zone is laid out right to left)
            VisualElement layout = root.Q("LayoutDropdown");
            if (layout?.parent == null)
                return;

            EditorToolbarDropdown layers = null;
            layers = new EditorToolbarDropdown("Layers", () => ShowLayersMethod.Invoke(null, new object[] { layers.worldBound }))
            {
                name = ElementName,
                tooltip = "Which layers are visible in the Scene views"
            };
            layout.parent.Insert(layout.parent.IndexOf(layout) + 1, layers);
        }
    }
}
