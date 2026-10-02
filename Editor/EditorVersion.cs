using UnityEngine;

namespace Ivaj.ClassicEditor
{
    internal static class EditorVersion
    {
        // The "Unity 2022 look" options only make sense on Unity 6, where the editor changed; on Unity 2022 the editor
        // already looks like that and only the dark title bars, compact top bar and Scene view options apply.
#if UNITY_6000_0_OR_NEWER
        public static readonly bool IsUnity6OrNewer = true;
#else
        public static readonly bool IsUnity6OrNewer = false;
#endif

        public static readonly bool IsWindows = Application.platform == RuntimePlatform.WindowsEditor;
    }
}
