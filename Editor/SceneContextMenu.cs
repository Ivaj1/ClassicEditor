using UnityEditor.ShortcutManagement;

namespace Ivaj.ClassicEditor
{
    // Optional: turns off the Scene view right-click menu Unity 2023.1+ added (it did not exist in Unity 2022).
    // That menu is the "Scene View/Menu" shortcut bound to the right mouse button, so this just unbinds it through the
    // Shortcut Manager (shortcut profiles are per user, never part of the project); re-enabling restores Unity's binding.
    internal static class SceneContextMenu
    {
        private const string ShortcutId = "Scene View/Menu";
        private const string ProfileId = "Classic Editor";

        public static bool Available
        {
            get
            {
                foreach (string id in ShortcutManager.instance.GetAvailableShortcutIds())
                    if (id == ShortcutId)
                        return true;
                return false;
            }
        }

        // Disabled = the shortcut is overridden with no key / mouse binding at all
        public static bool Disabled
        {
            get
            {
                IShortcutManager manager = ShortcutManager.instance;
                return Available && manager.IsShortcutOverridden(ShortcutId) &&
                       !manager.GetShortcutBinding(ShortcutId).keyCombinationSequence.GetEnumerator().MoveNext();
            }
            set
            {
                if (!Available || value == Disabled)
                    return;

                IShortcutManager manager = ShortcutManager.instance;
                if (!value)
                {
                    manager.ClearShortcutOverride(ShortcutId);
                    return;
                }

                // The built-in "Default" profile is read-only, so the override goes into a "Classic Editor" profile based on it
                if (manager.IsProfileReadOnly(manager.activeProfileId))
                {
                    bool exists = false;
                    foreach (string id in manager.GetAvailableProfileIds())
                        exists |= id == ProfileId;

                    if (!exists)
                        manager.CreateProfile(ProfileId);
                    manager.activeProfileId = ProfileId;
                }

                manager.RebindShortcut(ShortcutId, ShortcutBinding.empty);
            }
        }
    }
}
