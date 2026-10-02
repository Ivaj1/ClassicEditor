using System.Runtime.InteropServices;

namespace Ivaj.ClassicEditor
{
    // The Windows-only native plugin (Plugins/ClassicEditorNative.dll, source in Native~). Every call is made from the
    // editor main thread; callers check the platform and catch load failures.
    internal static class Native
    {
        private const string Dll = "ClassicEditorNative";

        [StructLayout(LayoutKind.Sequential)]
        public struct Rect
        {
            public int left, top, right, bottom;
        }

        // Dark title bars, menus and dialogs: first call applies, later calls re-enable after Disable
        [DllImport(Dll, EntryPoint = "ClassicEditor_Init")]
        public static extern int Init();

        // Back to Windows' own light chrome
        [DllImport(Dll, EntryPoint = "ClassicEditor_Disable")]
        public static extern int Disable();

        // The main window's menu bar (screen pixels) and where its last menu item ends
        [DllImport(Dll, EntryPoint = "ClassicEditor_GetMenuBarRect")]
        public static extern int GetMenuBarRect(out Rect bar, out int itemsEnd);

        // Makes the popup window with this title a child-like overlay of the menu bar
        [DllImport(Dll, EntryPoint = "ClassicEditor_AttachToolbar", CharSet = CharSet.Unicode)]
        public static extern int AttachToolbar(string title);

        [DllImport(Dll, EntryPoint = "ClassicEditor_GetToolbarCenterFraction")]
        public static extern float GetToolbarCenterFraction();

        [DllImport(Dll, EntryPoint = "ClassicEditor_UpdateToolbar")]
        public static extern int UpdateToolbar();

        // Removes the Windows title bar of the floating window at this position (points), keeping resizing
        [DllImport(Dll, EntryPoint = "ClassicEditor_MakeFrameless")]
        public static extern int MakeFrameless(float x, float y, float width, float height, float pixelsPerPoint);

        // Gives every floating window its title bar back
        [DllImport(Dll, EntryPoint = "ClassicEditor_RestoreFrames")]
        public static extern int RestoreFrames();

        // Starts moving the window under the mouse, as dragging a title bar does
        [DllImport(Dll, EntryPoint = "ClassicEditor_BeginWindowDrag")]
        public static extern void BeginWindowDrag();
    }
}
