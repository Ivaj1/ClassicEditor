using System;
using UnityEditor;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // Dark Windows title bars, menu bar, context menus and native dialogs (Windows only, native plugin).
    [InitializeOnLoad]
    internal static class DarkChrome
    {
        private const string PrefKey = "ClassicEditor.DarkChrome";
        internal const string AppliedThisSessionKey = "ClassicEditor.Session.DarkChromeApplied";

        public static bool Available => Application.platform == RuntimePlatform.WindowsEditor;

        public static bool Enabled
        {
            get => EditorPrefs.GetBool(PrefKey, false);
            set
            {
                if (value == Enabled)
                    return;

                EditorPrefs.SetBool(PrefKey, value);
                if (value)
                    Initialise();
                else
                    Revert();
            }
        }

        static DarkChrome()
        {
            if (Enabled)
                EditorApplication.delayCall += Initialise; // once the editor windows exist
        }

        // The native side ignores repeat calls (e.g. after domain reloads)
        private static void Initialise()
        {
            if (!Available)
                return;

            try
            {
                if (Native.Init() == 0)
                    Debug.LogWarning("Classic Editor: couldn't apply the dark title bars; the window chrome was left unchanged.");
                else
                    SessionState.SetBool(AppliedThisSessionKey, true);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Classic Editor: couldn't load the native plugin: " + e.Message);
            }
        }

        // Light chrome again right away. Only if that fails does the "applied this session" flag stay set, so
        // Preferences asks for a restart.
        private static void Revert()
        {
            if (!Available)
                return;

            try
            {
                if (Native.Disable() != 0)
                    SessionState.SetBool(AppliedThisSessionKey, false);
            }
            catch (Exception)
            {
            }
        }
    }
}
