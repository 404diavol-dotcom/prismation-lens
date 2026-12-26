using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;

// Describes the windows under a form. A different description means the glass has to be drawn again.
static class WindowsBehind
{
    const int CloakedAttribute = 14;

    public static string Describe(Form form)
    {
        var description = new StringBuilder();
        IntPtr self = form.Handle;
        Rectangle bounds = form.Bounds;
        Win32.EnumWindows((window, unused) =>
        {
            if (window != self && IsShown(window))
            {
                Rectangle area = WindowTools.AreaOf(window);
                if (area.IntersectsWith(bounds))
                {
                    description.Append(window).Append(area).AppendLine(WindowTools.TitleOf(window));
                }
            }
            return true;
        }, IntPtr.Zero);
        return description.ToString();
    }

    // Windows keeps some windows "visible" but cloaked: sleeping apps, other desktops.
    static bool IsShown(IntPtr window)
    {
        if (!Win32.IsWindowVisible(window) || Win32.IsMinimized(window))
        {
            return false;
        }
        int cloaked;
        int result = Win32.DwmGetWindowAttribute(window, CloakedAttribute, out cloaked, sizeof(int));
        return result != 0 || cloaked == 0;
    }
}
