using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Moves the window of the chat together with the glass card and takes its picture.
class CardWindow
{
    const uint WholeContent = 2;

    [DllImport("user32.dll")]
    static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);

    [DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);

    [DllImport("gdi32.dll")]
    static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    readonly IntPtr window;
    bool isCropped;

    public CardWindow(IntPtr window)
    {
        this.window = window;
    }

    public IntPtr Handle { get { return window; } }

    public void PlaceInFront(Rectangle area)
    {
        ShowWhole();
        var flags = Win32.Place.Show | Win32.Place.DoNotActivate;
        Win32.SetWindowPos(window, Win32.AlwaysOnTop, area.X, area.Y, area.Width, area.Height, flags);
        WindowTools.Activate(window);
    }

    public void Move(Rectangle area)
    {
        ShowWhole();
        var flags = Win32.Place.KeepOrder | Win32.Place.DoNotActivate;
        Win32.SetWindowPos(window, IntPtr.Zero, area.X, area.Y, area.Width, area.Height, flags);
    }

    // Cuts the window to the card without resizing it, so the page does not recalculate anything.
    public void Crop(Size card)
    {
        SetWindowRgn(window, CreateRectRgn(0, 0, card.Width, card.Height), true);
        isCropped = true;
    }

    void ShowWhole()
    {
        if (isCropped)
        {
            SetWindowRgn(window, IntPtr.Zero, true);
            isCropped = false;
        }
    }

    // A transparent window is printed on black, so brightness becomes opacity.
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
}
