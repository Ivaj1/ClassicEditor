using UnityEditor;

namespace Ivaj.ClassicEditor
{
    // Asset paths inside this package, wherever it is installed (VCC / Package Manager: Packages/com.ivaj.classiceditor)
    internal static class PackagePaths
    {
        private static string root;

        public static string Root
        {
            get
            {
                if (root != null)
                    return root;

                var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(PackagePaths).Assembly);
                if (package != null)
                    return root = package.assetPath;

                // Copied into Assets instead: the folder above this script's Editor folder
                string[] guids = AssetDatabase.FindAssets("PackagePaths t:MonoScript");
                string script = guids.Length > 0 ? AssetDatabase.GUIDToAssetPath(guids[0]) : "Packages/com.ivaj.classiceditor/Editor/PackagePaths.cs";
                return root = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(script))?.Replace('\\', '/');
            }
        }

        public static string StyleSheet(string fileName) => Root + "/Editor/StyleSheets/" + fileName;
    }
}
