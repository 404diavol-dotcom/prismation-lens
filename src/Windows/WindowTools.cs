using System;
using System.Drawing;
using System.Text;

// Short, readable operations on windows of other programs.
static class WindowTools
{
    public static int ProcessIdOf(IntPtr window)
    {
        int processId;
        Win32.GetWindowThreadProcessId(window, out processId);
        return processId;
    }

    public static string TitleOf(IntPtr window)
    {
        var text = new StringBuilder(256);
        Win32.GetWindowText(window, text, text.Capacity);
        return text.ToString().Trim();
    }

    public static string ClassOf(IntPtr window)
    {
        var name = new StringBuilder(64);
        Win32.GetClassName(window, name, name.Capacity);
        return name.ToString();
    }

    public static Rectangle AreaOf(IntPtr window)
    {
        Win32.Rect area;
        return Win32.GetWindowRect(window, out area) ? area.ToRectangle() : Rectangle.Empty;
    }

    // An ordinary window stretched by its maximize button. Fullscreen games have no title bar.
    public static bool IsMaximizedWithTitle(IntPtr window)
    {
        const int styleIndex = -16;
        const int titleBar = 0x00C00000;
        return Win32.IsZoomed(window) && (Win32.GetWindowStyle(window, styleIndex) & titleBar) == titleBar;
    }

    // A game in exclusive fullscreen owns the screen itself, past Windows.
    public static bool IsScreenOwnedByGame()
    {
        const int runningFullscreenDirect3D = 3;
        int state;
        return Win32.SHQueryUserNotificationState(out state) == 0 && state == runningFullscreenDirect3D;
    }

    public static bool IsActive(IntPtr window)
    {
        return Win32.GetForegroundWindow() == window;
    }

    public static void Activate(IntPtr window)
    {
        // Windows lets a program change the active window only after some input.
        Keyboard.PressNothing();
        Win32.SetForegroundWindow(window);
    }

    public static void ChangeOrder(IntPtr window, IntPtr after)
    {
        Win32.SetWindowPos(window, after, 0, 0, 0, 0, Win32.Place.OrderOnly);
    }

    public static void RestoreIfMinimized(IntPtr window, Win32.Show how)
    {
        if (Win32.IsMinimized(window))
        {
            Win32.ShowWindowAsync(window, how);
        }
    }
}
