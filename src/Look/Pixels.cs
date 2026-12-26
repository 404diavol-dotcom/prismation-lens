using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Moves pixels between bitmaps and arrays: four bytes per pixel, blue green red alpha.
static class Pixels
{
    public static byte[] Read(Bitmap picture)
    {
        var area = new Rectangle(Point.Empty, picture.Size);
        var pixels = new byte[area.Width * area.Height * 4];
        var data = picture.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        picture.UnlockBits(data);
        return pixels;
    }

    public static void Write(byte[] pixels, Bitmap picture)
    {
        var area = new Rectangle(Point.Empty, picture.Size);
        var data = picture.LockBits(area, ImageLockMode.WriteOnly, picture.PixelFormat);
        Marshal.Copy(pixels, 0, data.Scan0, area.Width * area.Height * 4);
        picture.UnlockBits(data);
    }

    public static Bitmap ToBitmap(byte[] pixels, int width, int height, PixelFormat format)
    {
        var picture = new Bitmap(width, height, format);
        Write(pixels, picture);
        return picture;
    }
}
