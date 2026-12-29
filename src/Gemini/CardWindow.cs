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

        var picture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
        try
        {
            if (!PrintTo(picture))
            {
                picture.Dispose();
                return null;
            }
            RestoreAlpha(picture);
            return picture;
        }
        catch
        {
            picture.Dispose();
            throw;
        }
    }

    static unsafe void RestoreAlpha(Bitmap picture)
    {
        var bounds = new Rectangle(Point.Empty, picture.Size);
        var data = picture.LockBits(bounds, ImageLockMode.ReadWrite, picture.PixelFormat);
        try
        {
            for (int y = 0; y < bounds.Height; y++)
            {
                byte* pixel = (byte*)data.Scan0 + y * data.Stride;
                for (int x = 0; x < bounds.Width; x++, pixel += 4)
                    pixel[3] = Math.Max(pixel[0], Math.Max(pixel[1], pixel[2]));
            }
        }
        finally { picture.UnlockBits(data); }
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
