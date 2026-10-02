using System;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // The main toolbar row of the "Compact top bar" option: removes Unity's toolbar view from the main window (its
    // controls show in the menu bar instead, see MenuBarControls) and puts it back when the option is turned off.
    [InitializeOnLoad]
    internal static class MainToolbarVisibility
    {
        // Shared with MenuBarControls: hiding the toolbar and showing its controls in the menu bar are one option
        private const string PrefKey = "ClassicEditor.CompactTopBar";
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Assembly EditorAssembly = typeof(Editor).Assembly;
        private static readonly Type MainViewType = EditorAssembly.GetType("UnityEditor.MainView");
        private static readonly Type ViewType = EditorAssembly.GetType("UnityEditor.View");
        private static readonly Type ToolbarType = EditorAssembly.GetType("UnityEditor.Toolbar");
        private static readonly PropertyInfo ChildrenProperty = ViewType?.GetProperty("children", Instance);
        private static readonly PropertyInfo ParentProperty = ViewType?.GetProperty("parent", Instance);
        private static readonly PropertyInfo PositionProperty = ViewType?.GetProperty("position", Instance);
        private static readonly MethodInfo RemoveChildMethod = ViewType?.GetMethod("RemoveChild", Instance, null, new[] { ViewType }, null);
        private static readonly MethodInfo AddChildMethod = ViewType?.GetMethod("AddChild", Instance, null, new[] { ViewType, typeof(int) }, null);
        private static readonly MethodInfo CreateContentsMethod = ToolbarType?.GetMethod("CreateContents", Instance);
        private static readonly FieldInfo UseTopViewField = MainViewType?.GetField("m_UseTopView", Instance);
        private static readonly FieldInfo TopViewHeightField = MainViewType?.GetField("m_TopViewHeight", Instance);

        // Toolbar.k_ToolbarHeight
        private static readonly float ToolbarHeight = EditorVersion.IsUnity6OrNewer ? 36f : 30f;

        private static UnityEngine.Object hiddenToolbar;
        private static int attachRetries;
        private static bool warned;

        // Needs the menu bar controls, which are Windows only: otherwise Play etc. would be gone
        public static bool Available => EditorVersion.IsWindows;

        public static bool Hidden
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set
            {
                if (value == Hidden)
                    return;

                EditorPrefs.SetBool(PrefKey, value);
                if (value)
                    HideToolbar();
                else
                    ShowToolbar();
            }
        }

        static MainToolbarVisibility()
        {
            EditorApplication.delayCall += () =>
            {
                if (Hidden && Available)
                    HideToolbar();
                else
                    ShowToolbar();
            };

            // Unity saves the window layout on quit and when scripts reload: never let it save one without the toolbar
            AssemblyReloadEvents.beforeAssemblyReload += RestoreIfHidden;
            EditorApplication.quitting += RestoreIfHidden;
        }

        private static void RestoreIfHidden()
        {
            if (hiddenToolbar != null)
                ShowToolbar();
        }

        private static UnityEngine.Object FindMainView()
        {
            UnityEngine.Object[] mainViews = Resources.FindObjectsOfTypeAll(MainViewType);
            return mainViews.Length > 0 ? mainViews[0] : null;
        }

        private static UnityEngine.Object AttachedToolbar(UnityEngine.Object mainView)
        {
            if (!(ChildrenProperty.GetValue(mainView) is Array children))
                return null;

            foreach (object child in children)
            {
                if (child != null && ToolbarType.IsInstanceOfType(child))
                    return child as UnityEngine.Object;
            }
            return null;
        }

        private static void HideToolbar()
        {
            if (!ValidateReflection())
                return;

            UnityEngine.Object mainView = FindMainView();
            UnityEngine.Object toolbar = mainView != null ? AttachedToolbar(mainView) : null;
            if (toolbar == null)
                return;

            hiddenToolbar = toolbar;
            UseTopViewField.SetValue(mainView, false);
            TopViewHeightField.SetValue(mainView, 0f);
            RemoveChildMethod.Invoke(mainView, new object[] { toolbar });
            RefreshLayout(mainView);
        }

        private static void ShowToolbar()
        {
            if (!ValidateReflection())
                return;

            UnityEngine.Object mainView = FindMainView();
            if (mainView == null || AttachedToolbar(mainView) != null)
                return;

            // The toolbar removed earlier, or one left detached (e.g. by a domain reload while it was hidden)
            if (hiddenToolbar == null)
            {
                foreach (UnityEngine.Object toolbar in Resources.FindObjectsOfTypeAll(ToolbarType))
                {
                    if (ParentProperty?.GetValue(toolbar) == null)
                    {
                        hiddenToolbar = toolbar;
                        break;
                    }
                }
            }

            // It can be gone altogether: a layout saved while it was hidden comes back without it. Create a fresh one,
            // as Unity does for a default layout.
            if (hiddenToolbar == null)
                hiddenToolbar = ScriptableObject.CreateInstance(ToolbarType);

            TopViewHeightField.SetValue(mainView, ToolbarHeight);
            UseTopViewField.SetValue(mainView, true);
            AddChildMethod.Invoke(mainView, new object[] { hiddenToolbar, 0 });
            RefreshLayout(mainView);

            // A toolbar created this same frame sometimes isn't taken; keep it and try again on the next editor tick
            if (ParentProperty?.GetValue(hiddenToolbar) == null)
            {
                if (++attachRetries <= 10)
                    EditorApplication.delayCall += () => { if (!Hidden) ShowToolbar(); };
                return;
            }
            attachRetries = 0;

            // The toolbar builds its UI Toolkit content once (Toolbar.CreateContents, from OnEnable) into the view it had
            // then. Re-attached it gets a fresh, empty view, so its content has to be rebuilt or the row stays blank.
            UnityEngine.Object restored = hiddenToolbar;
            hiddenToolbar = null;
            EditorApplication.delayCall += () =>
            {
                if (restored == null)
                    return;
                CreateContentsMethod?.Invoke(restored, null);
                InternalEditorUtility.RepaintAllViews();
            };
        }

        private static void RefreshLayout(UnityEngine.Object view)
        {
            PositionProperty.SetValue(view, PositionProperty.GetValue(view));
            InternalEditorUtility.RepaintAllViews();
        }

        private static bool ValidateReflection()
        {
            if (MainViewType != null && ViewType != null && ToolbarType != null && ChildrenProperty != null && PositionProperty != null &&
                RemoveChildMethod != null && AddChildMethod != null && UseTopViewField != null && TopViewHeightField != null)
                return true;

            if (!warned)
                Debug.LogWarning("Classic Editor: this Unity version's main window works differently; the main toolbar can't be hidden.");
            warned = true;
            return false;
        }
    }
}
