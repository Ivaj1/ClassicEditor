using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // Adds this package's IMGUI style sheets (Unity 2022 colours, tab sizes) to the editor's style catalog.
    //
    // Unity builds that catalog from its own sheets plus any "StyleSheets/Extensions/dark.uss" (or light / common) asset
    // in the project. Shipping sheets under that name would force them on everyone, and an installed package can't write
    // or delete files to switch them, so instead this rebuilds the catalog in memory with the enabled sheets appended
    // last (so they win), exactly as Unity builds it otherwise. The result is cached in Library like Unity's own
    // catalog, and rebuilt whenever Unity replaces the catalog (e.g. after importing a style sheet or switching skin).
    [InitializeOnLoad]
    internal static class EditorStyleSheets
    {
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private const string CacheFile = "Library/ClassicEditorStyle.catalog";

        private static readonly Assembly EditorAssembly = typeof(Editor).Assembly;
        private static readonly Type ResourcesType = EditorAssembly.GetType("UnityEditor.Experimental.EditorResources") ?? EditorAssembly.GetType("UnityEditor.EditorResources");
        private static readonly Type CatalogType = EditorAssembly.GetType("UnityEditor.StyleSheets.StyleCatalog");
        private static readonly FieldInfo CatalogField = ResourcesType?.GetField("s_StyleCatalog", Static);
        private static readonly MethodInfo DefaultPathsMethod = ResourcesType?.GetMethod("GetDefaultStyleCatalogPaths", Static);
        private static readonly MethodInfo IsExtensionSheetMethod = ResourcesType?.GetMethod("IsEditorStyleSheet", Static);
        private static readonly MethodInfo BuildCatalogMethod = ResourcesType?.GetMethod("BuildCatalog", Static);
        private static readonly MethodInfo RefreshSkinMethod = ResourcesType?.GetMethod("RefreshSkin", Static);
        private static readonly MethodInfo LoadPathsMethod = CatalogType?.GetMethod("Load", new[] { typeof(IEnumerable<string>) });
        private static readonly MethodInfo LoadCacheMethod = CatalogType?.GetMethod("Load", new[] { typeof(BinaryReader) });
        private static readonly MethodInfo SaveCacheMethod = CatalogType?.GetMethod("Save", new[] { typeof(BinaryWriter) });

        // Sheet id -> asset path, in the order they are applied
        private static readonly SortedDictionary<string, string> sheets = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private static object ourCatalog;
        private static bool warned;

        // Raised after the editor was re-skinned with a new set of sheets
        public static event Action Applied;

        public static bool Supported => CatalogField != null && DefaultPathsMethod != null && IsExtensionSheetMethod != null &&
                                        RefreshSkinMethod != null && LoadPathsMethod != null && CatalogType != null;

        static EditorStyleSheets()
        {
            EditorApplication.update += KeepApplied;
        }

        // Turns one of this package's sheets (path relative to the package's Editor/StyleSheets folder) on or off
        public static void Set(string id, string fileName, bool enabled)
        {
            string path = enabled ? PackagePaths.StyleSheet(fileName) : null;
            bool changed = enabled ? !sheets.TryGetValue(id, out string current) || current != path : sheets.Remove(id);
            if (enabled)
                sheets[id] = path;
            if (changed)
                Apply();
        }

        // Unity rebuilds its catalog at times (style sheet imports, skin changes): put the sheets back when it does
        private static void KeepApplied()
        {
            if (sheets.Count == 0 || CatalogField == null)
                return;
            if (!ReferenceEquals(CatalogField.GetValue(null), ourCatalog))
                Apply();
        }

        private static void Apply()
        {
            if (!Supported)
            {
                if (!warned)
                    Debug.LogWarning("Classic Editor: this Unity version builds its editor styles differently; the Unity 2022 theme can't be applied.");
                warned = true;
                return;
            }

            if (sheets.Count == 0)
            {
                // Back to Unity's own catalog
                if (ourCatalog != null && ReferenceEquals(CatalogField.GetValue(null), ourCatalog))
                {
                    ourCatalog = null;
                    BuildCatalogMethod?.Invoke(null, null);
                    Refresh();
                }
                ourCatalog = null;
                return;
            }

            try
            {
                // Same sources as EditorResources.BuildCatalog, then this package's sheets
                var paths = new List<string>((IEnumerable<string>)DefaultPathsMethod.Invoke(null, null));
                foreach (string path in AssetDatabase.GetAllAssetPaths())
                {
                    if ((bool)IsExtensionSheetMethod.Invoke(null, new object[] { path }))
                        paths.Add(path);
                }
                paths.AddRange(sheets.Values);

                object catalog = Activator.CreateInstance(CatalogType, true);
                string hash = Hash(paths);
                if (!LoadCache(catalog, hash))
                {
                    LoadPathsMethod.Invoke(catalog, new object[] { paths });
                    SaveCache(catalog, hash);
                }

                ourCatalog = catalog;
                CatalogField.SetValue(null, catalog);
                Refresh();
            }
            catch (Exception e)
            {
                Debug.LogWarning("Classic Editor: couldn't apply the editor style sheets: " + (e.InnerException ?? e).Message);
                sheets.Clear();
            }
        }

        private static void Refresh()
        {
            RefreshSkinMethod.Invoke(null, null);
            InternalEditorUtility.RepaintAllViews();
            Applied?.Invoke();
        }

        private static string Hash(List<string> paths)
        {
            var hash = new System.Text.StringBuilder(Application.unityVersion);
            foreach (string path in paths)
            {
                hash.Append('|').Append(path);
                var file = new FileInfo(path);
                if (file.Exists)
                    hash.Append(':').Append(file.Length).Append(':').Append(file.LastWriteTimeUtc.Ticks);
            }
            return hash.ToString();
        }

        private static bool LoadCache(object catalog, string hash)
        {
            if (LoadCacheMethod == null || !File.Exists(CacheFile))
                return false;

            try
            {
                using (var stream = new FileStream(CacheFile, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new BinaryReader(stream))
                {
                    return reader.ReadString() == hash && (bool)LoadCacheMethod.Invoke(catalog, new object[] { reader });
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static void SaveCache(object catalog, string hash)
        {
            if (SaveCacheMethod == null)
                return;

            try
            {
                using (var stream = new FileStream(CacheFile, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(hash);
                    SaveCacheMethod.Invoke(catalog, new object[] { writer });
                }
            }
            catch (Exception)
            {
                // Only a cache
            }
        }
    }
}
