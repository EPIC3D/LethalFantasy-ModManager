using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace LFModManager.UI
{
    /// <summary>For every window: a dark title bar (older Windows versions ignore it), and never larger than the screen.</summary>
    static class DarkTitle
    {
        [DllImport("dwmapi.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static void Use(Window w)
        {
            var screen = SystemParameters.WorkArea;
            w.MinHeight = Math.Min(w.MinHeight, screen.Height);
            w.MinWidth = Math.Min(w.MinWidth, screen.Width);
            if (w.Height > screen.Height) w.Height = screen.Height; // not for windows that take the height of their text
            if (w.Width > screen.Width) w.Width = screen.Width;
            if (w.SizeToContent != SizeToContent.Manual) w.MaxHeight = Math.Min(w.MaxHeight, screen.Height);
            w.SourceInitialized += (s, e) => Darken(w);
        }

        static void Darken(Window w)
        {
            int on = 1;
            var handle = new WindowInteropHelper(w).Handle;
            if (DwmSetWindowAttribute(handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(handle, 19, ref on, 4); // 19: Windows 10 before 2004
        }
    }
}
