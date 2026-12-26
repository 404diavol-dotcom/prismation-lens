using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Shapes the Firefox window so that only its text lies on the glass card.
class CardWindow
{
    const int StyleIndex = -16;
    const int FrameStyles = 0x00CF0000;
    const int BackdropAttribute = 38;
    const uint WindowAbove = 3;
    const uint WholeContent = 2;
    const int MostWindows = 200;

    [StructLayout(LayoutKind.Sequential)]
    struct Margins
    {
        public int Left, Right, Top, Bottom;
    }

    [DllImport("user32.dll")]
    static extern int GetWindowLong(IntPtr window, int index);

    [DllImport("user32.dll")]
    static extern int SetWindowLong(IntPtr window, int index, int value);

    [DllImport("user32.dll")]
    static extern IntPtr GetWindow(IntPtr window, uint relation);

    [DllImport("user32.dll")]
    static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);

    [DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("dwmapi.dll")]
    static extern int DwmExtendFrameIntoClientArea(IntPtr window, ref Margins margins);

    public IntPtr Handle { get { return window; } }

    // How many answers belong to the open card. The page learns it from the window width, see CardStyles.
    public static volatile int VisibleAnswers;

    readonly IntPtr window;
    bool isCropped;

    public CardWindow(IntPtr window)
    {
        this.window = window;
    }

    // An active Firefox shows a strip of its frame, so the window is a bit larger and the edges are cut off.
    public static int HiddenEdge
    {
        get { return SystemInformation.FrameBorderSize.Width + 4; }
    }

    // Without a frame and a backdrop the transparent parts of the page become really transparent.
    public static void RemoveFrame(IntPtr window)
    {
        if (WindowTools.ClassOf(window) != Firefox.WindowClass)
        {
            return;
        }

        int noBackdrop = 1;
        Win32.DwmSetWindowAttribute(window, BackdropAttribute, ref noBackdrop, sizeof(int));
        int style = GetWindowLong(window, StyleIndex);
        if ((style & FrameStyles) != 0)
        {
            SetWindowLong(window, StyleIndex, style & ~FrameStyles);
        }
        var noMargins = new Margins();
        DwmExtendFrameIntoClientArea(window, ref noMargins);
    }

    // The page already gets the keyboard, but the frozen frame still hides it.
    public void PlaceBehindFrame(Rectangle content)
    {
        WindowTools.RestoreIfMinimized(window, Win32.Show.WithoutFocus);
        Place(content, Win32.NotOnTop);
    }

    public void PlaceInFront(Rectangle content)
    {
        Place(content, Win32.AlwaysOnTop);
    }

    void Place(Rectangle content, IntPtr order)
    {
        RemoveFrame(window);
        Rectangle area = WithEdges(content);
        var flags = Win32.Place.Show | Win32.Place.FrameChanged | Win32.Place.DoNotActivate;
        // Firefox recalculates its frame only when the size changes, so the size changes for a moment.
        Win32.SetWindowPos(window, order, area.X, area.Y, area.Width, area.Height - 1, flags);
        Win32.SetWindowPos(window, order, area.X, area.Y, area.Width, area.Height, flags);
        CutEdges(area.Size);
        WindowTools.Activate(window);
    }

    public void Move(Rectangle content)
    {
        Rectangle area = WithEdges(content);
        if (WindowTools.AreaOf(window).Size == area.Size)
        {
            // The size is the same: Firefox has nothing to redraw.
            var moveOnly = Win32.Place.KeepSize | Win32.Place.KeepOrder | Win32.Place.DoNotActivate | Win32.Place.DoNotNotify;
            Win32.SetWindowPos(window, IntPtr.Zero, area.X, area.Y, 0, 0, moveOnly);
            if (isCropped)
            {
                CutEdges(area.Size);
            }
            return;
        }

        CutEdges(area.Size);
        var resize = Win32.Place.KeepOrder | Win32.Place.DoNotActivate | Win32.Place.DoNotWait;
        Win32.SetWindowPos(window, IntPtr.Zero, area.X, area.Y, area.Width, area.Height, resize);
    }

    // Cuts the window to the card without resizing it, so the page does not recalculate anything.
    public void Crop(Size card)
    {
        Rectangle area = WindowTools.AreaOf(window);
        int edge = HiddenEdge;
        int right = Math.Min(area.Width - edge, edge + card.Width);
        int bottom = Math.Min(area.Height - edge, card.Height);
        SetWindowRgn(window, CreateRectRgn(edge, 0, right, bottom), true);
        isCropped = true;
    }

    public bool IsAbove(IntPtr other)
    {
        IntPtr next = GetWindow(other, WindowAbove);
        for (int i = 0; next != IntPtr.Zero && i < MostWindows; i++)
        {
            if (next == window)
            {
                return true;
            }
            next = GetWindow(next, WindowAbove);
        }
        return false;
    }

    // A picture of the page. A transparent window comes on black, so brightness becomes opacity.
    public Bitmap TakePicture()
    {
        Rectangle area = WindowTools.AreaOf(window);
        if (area.Width < 50 || area.Height < 50)
        {
            return null;
        }

        using (var picture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb))
        {
            if (!PrintTo(picture))
            {
                return null;
            }
            byte[] pixels = Pixels.Read(picture);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                pixels[i + 3] = Math.Max(pixels[i], Math.Max(pixels[i + 1], pixels[i + 2]));
            }
            return Pixels.ToBitmap(pixels, area.Width, area.Height, PixelFormat.Format32bppPArgb);
        }
    }

    bool PrintTo(Bitmap picture)
    {
        using (var g = Graphics.FromImage(picture))
        {
            IntPtr target = g.GetHdc();
            try
            {
                return PrintWindow(window, target, WholeContent);
            }
            finally
            {
                g.ReleaseHdc(target);
            }
        }
    }

    static Rectangle WithEdges(Rectangle content)
    {
        int edge = HiddenEdge;
        int width = content.Width + 2 * edge;
        int extra = (width - VisibleAnswers) % CardStyles.WidthStep;
        if (extra < 0)
        {
            extra += CardStyles.WidthStep;
        }
        return new Rectangle(content.X - edge, content.Y, width - extra, content.Height + edge);
    }

    void CutEdges(Size size)
    {
        isCropped = false;
        int edge = HiddenEdge;
        SetWindowRgn(window, CreateRectRgn(edge, 0, size.Width - edge, size.Height - edge), true);
    }
}
