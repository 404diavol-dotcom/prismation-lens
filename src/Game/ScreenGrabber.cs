using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

// Takes a picture of the screen the game is on.
static class ScreenGrabber
{
    // The graphics card knows what is really shown. The ordinary copy may be black or many minutes old
    // when a game owns the whole screen, so it is only a spare way.
    public static CapturedFrame Grab(Screen screen)
    {
        CapturedFrame frame = Try("dxgi", () => DesktopDuplication.Grab(screen));
        if (frame != null)
        {
            Log.Write("capture: " + (frame.Hdr == null ? "sdr" : "hdr, white=" + frame.Hdr.White));
            return frame;
        }
        frame = Try("gdi", () => new CapturedFrame(CopyFromScreen(screen.Bounds)));
        Log.Write("capture: gdi");
        return frame ?? new CapturedFrame(new Bitmap(screen.Bounds.Width, screen.Bounds.Height, PixelFormat.Format32bppRgb));
    }

    public static Bitmap CopyFromScreen(Rectangle area)
    {
        var picture = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        try
        {
            using (var g = Graphics.FromImage(picture))
            {
                g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            }
            return picture;
        }
        catch
        {
            picture.Dispose();
            throw;
        }
    }

    static CapturedFrame Try(string name, Func<CapturedFrame> grab)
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
}
