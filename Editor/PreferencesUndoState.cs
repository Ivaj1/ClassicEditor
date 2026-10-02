using UnityEditor;
using UnityEngine;

namespace Ivaj.ClassicEditor
{
    // Makes Classic Editor changes undoable (Ctrl+Z / Ctrl+Y, Edit > Undo). The options are EditorPrefs, which Unity's
    // undo system can't record, so a hidden object mirrors them: every change is recorded on it, and after an undo / redo
    // whatever it holds is applied back to the real options.
    internal class PreferencesUndoState : ScriptableObject
    {
        public Presets.Options Options;

        private static PreferencesUndoState instance;

        [InitializeOnLoadMethod]
        private static void Register()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private static PreferencesUndoState Instance
        {
            get
            {
                if (instance != null)
                    return instance;

                // Survives domain reloads (the undo history refers to it), so look for the existing one first
                PreferencesUndoState[] existing = Resources.FindObjectsOfTypeAll<PreferencesUndoState>();
                instance = existing.Length > 0 ? existing[0] : CreateInstance<PreferencesUndoState>();
                instance.hideFlags = HideFlags.HideAndDontSave;
                return instance;
            }
        }

        // Applies "target" as one undoable step
        public static void Change(Presets.Options target, string undoName)
        {
            PreferencesUndoState state = Instance;
            state.Options = Presets.Current; // start from what is applied now (it may have changed outside undo)
            Undo.RecordObject(state, undoName);
            state.Options = target;
            Presets.Apply(target);
        }

        private static void OnUndoRedo()
        {
            if (instance == null && Resources.FindObjectsOfTypeAll<PreferencesUndoState>().Length == 0)
                return;

            PreferencesUndoState state = Instance;
            if (!state.Options.Equals(Presets.Current))
            {
                Presets.Apply(state.Options);
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
        }
    }
}
