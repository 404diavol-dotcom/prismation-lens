using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

// Windows functions shared by several files. Names and numbers come from the Windows SDK.
static class Win32
{
    public static readonly IntPtr AtBottom = new IntPtr(1);
    public static readonly IntPtr AlwaysOnTop = new IntPtr(-1);
    public static readonly IntPtr NotOnTop = new IntPtr(-2);

    public const int CloseMessage = 0x10;
    public const int HotkeyMessage = 0x0312;

    [Flags]
    public enum Place : uint
    {
        KeepSize = 0x0001,
        KeepPosition = 0x0002,
        KeepOrder = 0x0004,
        DoNotActivate = 0x0010,
        FrameChanged = 0x0020,
        Show = 0x0040,
        DoNotNotify = 0x0400,
        DoNotWait = 0x4000,
        OrderOnly = KeepSize | KeepPosition | DoNotActivate
    }

    public enum Show
    {
        Hide = 0,
        WithoutFocus = 4,
        Minimized = 7,
        Restored = 9
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;

        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }

        public Rectangle ToRectangle()
        {
            return Rectangle.FromLTRB(Left, Top, Right, Bottom);
        }
    }

    public delegate bool WindowVisitor(IntPtr window, IntPtr unused);

    // ----- windows -----

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    public static extern int GetWindowStyle(IntPtr window, int index);

    [DllImport("user32.dll")]
    public static extern bool IsWindow(IntPtr window);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr window);

    [DllImport("user32.dll", EntryPoint = "IsIconic")]
    public static extern bool IsMinimized(IntPtr window);

    [DllImport("user32.dll")]
    public static extern bool ShowWindowAsync(IntPtr window, Show command);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(WindowVisitor visitor, IntPtr unused);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr window, StringBuilder text, int capacity);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr window, out Rect area);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, Place flags);

    [DllImport("user32.dll")]
    public static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    // ----- desktop composition -----

    [DllImport("dwmapi.dll")]
    public static extern int DwmFlush();

    [DllImport("dwmapi.dll")]
    public static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    // ----- hotkeys and this process -----

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    public static extern bool UnregisterHotKey(IntPtr window, int id);

    [DllImport("user32.dll")]
    public static extern bool SetProcessDPIAware();

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    public static extern int SetCurrentProcessExplicitAppUserModelID(string id);
}
