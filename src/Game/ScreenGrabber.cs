using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Takes a picture of the screen the game is on.
static class ScreenGrabber
{
    const int DarkestVisible = 12;

    public static Bitmap Grab(Screen screen)
    {
        Bitmap picture = Try("gdi", () => CopyFromScreen(screen.Bounds));
        if (picture != null && !IsBlack(picture))
        {
            return picture;
        }

        // Exclusive fullscreen gives a black picture, so ask the graphics card.
        Bitmap fromCard = Try("dxgi", () => DesktopDuplication.Grab(screen));
        if (fromCard != null)
        {
            Log.Write("capture: dxgi");
            if (picture != null)
            {
                picture.Dispose();
            }
            return fromCard;
        }

        return picture ?? new Bitmap(screen.Bounds.Width, screen.Bounds.Height, PixelFormat.Format32bppRgb);
    }

    public static Bitmap CopyFromScreen(Rectangle area)
    {
        var picture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        try
        {
            using (var g = Graphics.FromImage(picture))
                g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            return picture;
        }
        catch
        {
            picture.Dispose();
            throw;
        }
    }

    static Bitmap Try(string name, Func<Bitmap> grab)
    {
        try
        {
            return grab();
        }
        catch (Exception e)
        {
            Log.Write(name + ": " + e.Message);
            return null;
        }
    }

    // A sparse grid of points is enough to tell a scene from a black frame.
    static bool IsBlack(Bitmap picture)
    {
        int stepX = Math.Max(1, picture.Width / 60);
        int stepY = Math.Max(1, picture.Height / 40);
        for (int y = 5; y < picture.Height; y += stepY)
        {
            for (int x = 5; x < picture.Width; x += stepX)
            {
                Color color = picture.GetPixel(x, y);
                if (color.R + color.G + color.B > DarkestVisible)
                {
                    return false;
                }
            }
        }
        return true;
    }
}
