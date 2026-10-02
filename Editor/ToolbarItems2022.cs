using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ivaj.ClassicEditor
{
    // Unity 2022's main toolbar items on Unity 6, by rearranging Unity's own toolbar elements:
    //   2022 left:  Account, Cloud (+ toolbar buttons added by packages, e.g. version control as an icon)
    //   2022 right: Undo History, Search, Layers, Layout (text only)
    // Unity 6 added the product caption, Asset Store, Package Manager and AI buttons on the left, moved Cloud to the right
    // and gave Layout an icon (Unity 2022 / 6000.0 DefaultMainToolbar). The Layers dropdown is ToolbarLayers2022.
    // Elements are only hidden / moved, never replaced; turning it off rebuilds Unity's toolbar content as it was.
    [InitializeOnLoad]
    internal static class ToolbarItems2022
    {
        private const string PrefKey = "ClassicEditor.ToolbarItems2022";
        private const string ChangedClass = "classic-editor-toolbar-2022";
        private const string IconClass = "unity-editor-toolbar-element__icon";
        private const string LabelClass = "unity-editor-toolbar-element__label";

        // Unity 6 additions Unity 2022 didn't have
        private static readonly string[] HiddenTypes = { "StoreButton", "PackageManagerButton", "AIDropdown" };

        private static readonly System.Type ToolbarType = typeof(Editor).Assembly.GetType("UnityEditor.Toolbar");
        private static readonly FieldInfo ToolbarInstanceField = ToolbarType?.GetField("get", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly FieldInfo ToolbarRootField = ToolbarType?.GetField("m_Root", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo CreateContentsMethod = ToolbarType?.GetMethod("CreateContents", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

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

        static ToolbarItems2022()
        {
            EditorApplication.update += Update;
        }

        // The toolbar content is rebuilt at times (layout changes, scale changes), so this is re-checked every tick
        private static void Update()
        {
            if (!Available || ToolbarInstanceField == null || !(ToolbarInstanceField.GetValue(null) is Object toolbar) || toolbar == null)
                return;
            if (!(ToolbarRootField?.GetValue(toolbar) is VisualElement root))
                return;

            bool changed = root.Q(className: ChangedClass) != null;
            if (!Enabled)
            {
                // Back to Unity's own toolbar
                if (changed && CreateContentsMethod != null)
                {
                    CreateContentsMethod.Invoke(toolbar, null);
                    UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                }
                return;
            }

            VisualElement left = root.Q("ToolbarZoneLeftAlign");
            VisualElement right = root.Q("ToolbarZoneRightAlign");
            if (left == null || right == null)
                return;

            Hide(root.Q("ToolbarProductCaption"));
            foreach (VisualElement element in left.Children())
            {
                if (System.Array.IndexOf(HiddenTypes, element.GetType().Name) >= 0)
                    Hide(element);
            }

            // Cloud: right after Account on the left
            VisualElement cloud = right.Q("Cloud");
            VisualElement account = left.Q("AccountDropdown");
            if (cloud != null && cloud.parent == right)
            {
                left.Insert(account != null && account.parent == left ? left.IndexOf(account) + 1 : 0, cloud);
                cloud.AddToClassList(ChangedClass);
            }

            // Layout: text only
            VisualElement layoutIcon = right.Q("LayoutDropdown")?.Q(className: IconClass);
            if (layoutIcon != null && layoutIcon.style.display != DisplayStyle.None)
                Hide(layoutIcon);

            // Version control: an icon button, as the version control package showed it in 2022
            foreach (VisualElement element in left.Children())
            {
                if (!(element.Q(className: LabelClass) is TextElement label) || label.style.display == DisplayStyle.None)
                    continue;
                if (label.text == "Unity VCS" || label.text == "Version Control")
                {
                    Hide(label);
                    Hide(element.Q(className: "unity-icon-arrow"));
                }
            }
        }

        private static void Hide(VisualElement element)
        {
            if (element == null || element.style.display == DisplayStyle.None)
                return;
            element.style.display = DisplayStyle.None;
            element.AddToClassList(ChangedClass);
        }
    }
}
