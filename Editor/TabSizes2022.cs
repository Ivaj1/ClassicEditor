using System;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // Unity 2022's tab sizes on Unity 6: 19px tab rows instead of 24px, plus the tab style values that go with them
    // (StyleSheets/TabSizes2022.uss). DockArea.kTabHeight is a const compiled into Unity's code, so the rows are patched with
    // Harmony: the patch lives in the Ivaj.ClassicEditor.Harmony assembly, which only compiles when Harmony is available
    // (e.g. with the VRChat SDK), and is found by reflection so nothing breaks without it. Patches don't survive domain
    // reloads, so it re-applies on load.
    [InitializeOnLoad]
    internal static class TabSizes2022
    {
        private const string PrefKey = "ClassicEditor.TabSizes2022";
        private const string CatalogSheetId = "2-tabsizes2022";
        private static readonly Type PatchType = Type.GetType("Ivaj.ClassicEditor.Patches.TabSizesPatch, Ivaj.ClassicEditor.Harmony");

        // Whether the tab style copies were ever changed this session (only then do they need updating after a re-skin)
        private static bool stylesTouched;

        // Anything the patch had to skip (e.g. a Unity version with different code), for Preferences to show
        public static string Report { get; private set; }

        public static bool HarmonyAvailable => PatchType != null;
        public static bool Available => EditorVersion.IsUnity6OrNewer && HarmonyAvailable;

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

        static TabSizes2022()
        {
            EditorStyleSheets.Applied += RefreshTabStyles;
            if (Available && Enabled)
                EditorApplication.delayCall += Sync;
        }

        private static void Sync()
        {
            if (!Available)
                return;

            try
            {
                // Patching compiles the target methods, which runs their classes' Styles constructors. Those look styles
                // up by name in the current GUI skin, which only exists inside OnGUI: run them first with the editor skin
                InitializeTabStylesWithEditorSkin();

                bool applied = (bool)PatchType.GetProperty("IsApplied").GetValue(null);
                if (Enabled && !applied)
                {
                    object[] args = { 0 };
                    Report = (string)PatchType.GetMethod("Apply").Invoke(null, args);
                }
                else if (!Enabled && applied)
                {
                    PatchType.GetMethod("Remove").Invoke(null, null);
                    Report = null;
                }
            }
            catch (Exception e)
            {
                Report = (e.InnerException ?? e).Message;
            }

            bool patchActive = false;
            try { patchActive = (bool)PatchType.GetProperty("IsApplied").GetValue(null); } catch { }

            // Re-skins the editor (and then RefreshTabStyles) when this changes the sheets
            stylesTouched |= patchActive;
            EditorStyleSheets.Set(CatalogSheetId, "TabSizes2022.uss", patchActive);
            RelayoutDockAreas();
        }

        // After a re-skin: updates the copies of "dragtab" that DockArea and PaneDragTab made when first used (static
        // new GUIStyle("dragtab") fields), which otherwise keep the old height/padding until a domain reload
        private static void RefreshTabStyles()
        {
            if (!EditorVersion.IsUnity6OrNewer || !stylesTouched)
                return;

            InitializeTabStylesWithEditorSkin();

            GUIStyle source = FindSkinStyle("dragtab");
            GUIStyle sourceFirst = FindSkinStyle("dragtab first") ?? source;
            if (source == null)
                return;

            Assembly editor = typeof(Editor).Assembly;
            CopyTabLayout(editor.GetType("UnityEditor.DockArea+Styles"), "dragTab", source);
            CopyTabLayout(editor.GetType("UnityEditor.DockArea+Styles"), "dragTabFirst", sourceFirst);
            CopyTabLayout(editor.GetType("UnityEditor.DockArea+Styles"), "tabLabel", source);
            CopyTabLayout(editor.GetType("UnityEditor.PaneDragTab+Styles"), "tabLabel", source);

            // The pane menu / lock offsets are style constants (SVC) cached on first read: make them read the new catalog
            foreach (string typeName in new[] { "UnityEditor.DockArea+Styles", "UnityEditor.MaximizedHostView+Styles" })
            {
                foreach (string fieldName in new[] { "genericMenuTopOffset", "genericMenuFloatingTopOffset" })
                {
                    object constant = editor.GetType(typeName)?.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
                    constant?.GetType().GetField("m_Initialized", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(constant, false);
                }
            }

            // DockArea reads the maximum tab width from the catalog once (static readonly): re-read it from the new catalog
            Type dockStyles = editor.GetType("UnityEditor.DockArea+Styles");
            FieldInfo tabMaxWidth = dockStyles?.GetField("tabMaxWidth", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            try
            {
                Type resources = editor.GetType("UnityEditor.Experimental.EditorResources") ?? editor.GetType("UnityEditor.EditorResources");
                Type keyword = editor.GetType("UnityEditor.StyleSheets.StyleCatalogKeyword");
                Type stateType = editor.GetType("UnityEditor.StyleSheets.StyleState");
                MethodInfo getStyle = resources?.GetMethod("GetStyle", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null,
                    new[] { typeof(string), stateType?.MakeArrayType() ?? typeof(object[]) }, null);
                object maxWidthKey = keyword?.GetField("maxWidth", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null);
                if (tabMaxWidth != null && getStyle != null && stateType != null && maxWidthKey != null)
                {
                    object block = getStyle.Invoke(null, new object[] { "tab", Array.CreateInstance(stateType, 0) });
                    MethodInfo getFloat = block.GetType().GetMethod("GetFloat", new[] { typeof(int), typeof(float) });
                    if (getFloat != null)
                        tabMaxWidth.SetValue(null, getFloat.Invoke(block, new[] { maxWidthKey, (object)150f }));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Classic Editor: couldn't update the maximum tab width: " + (e.InnerException ?? e).Message);
            }

            RelayoutDockAreas();
        }

        private static GUIStyle FindSkinStyle(string name)
        {
            return EditorSkin()?.FindStyle(name);
        }

        // The skin editor windows draw with (GUIUtility.GetDefaultSkin(1): 1 = editor skin mode)
        private static GUISkin EditorSkin()
        {
            MethodInfo getDefaultSkin = typeof(GUIUtility).GetMethod("GetDefaultSkin", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(int) }, null);
            GUISkin skin = null;
            try { skin = getDefaultSkin?.Invoke(null, new object[] { 1 }) as GUISkin; } catch { }
            return skin != null ? skin : EditorGUIUtility.GetBuiltinSkin(UnityEditor.EditorSkin.Inspector);
        }

        private static void InitializeTabStylesWithEditorSkin()
        {
            FieldInfo current = typeof(GUISkin).GetField("current", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (current == null)
                return;

            object previous = current.GetValue(null);
            try
            {
                if (previous == null)
                    current.SetValue(null, EditorSkin());

                Assembly editor = typeof(Editor).Assembly;
                foreach (string typeName in new[] { "UnityEditor.DockArea+Styles", "UnityEditor.MaximizedHostView+Styles", "UnityEditor.PaneDragTab+Styles" })
                {
                    Type type = editor.GetType(typeName);
                    if (type != null)
                        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Classic Editor: couldn't prepare the dock tab styles: " + (e.InnerException ?? e).Message);
            }
            finally
            {
                current.SetValue(null, previous);
            }
        }

        private static void CopyTabLayout(Type stylesType, string fieldName, GUIStyle source)
        {
            FieldInfo field = stylesType?.GetField(fieldName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
            if (!(field?.GetValue(null) is GUIStyle style) || style == source)
                return;

            style.fixedHeight = source.fixedHeight;
            style.padding = new RectOffset(source.padding.left, source.padding.right, source.padding.top, source.padding.bottom);
        }

        // The tab height changes where each pane's content starts: re-run every dock area's layout so it shows now
        private static void RelayoutDockAreas()
        {
            Assembly editor = typeof(Editor).Assembly;
            PropertyInfo position = editor.GetType("UnityEditor.View")?.GetProperty("position", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (position == null)
                return;

            foreach (string typeName in new[] { "UnityEditor.DockArea", "UnityEditor.MaximizedHostView" })
            {
                Type type = editor.GetType(typeName);
                if (type == null)
                    continue;

                foreach (UnityEngine.Object view in Resources.FindObjectsOfTypeAll(type))
                    position.SetValue(view, position.GetValue(view));
            }

            InternalEditorUtility.RepaintAllViews();
        }
    }
}
