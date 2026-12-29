using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Graphics.Imaging;

// Write into the Windows OCR buffer without a full-size managed copy.
static class OcrImage
{
    static readonly object GraySurface = new object();

    [ComImport, Guid("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMemoryBufferByteAccess
    {
        void GetBuffer(out IntPtr address, out uint capacity);
    }

    public static void Fill(SoftwareBitmap target, Bitmap source, CancellationToken cancellation)
    {
        int width = target.PixelWidth, height = target.PixelHeight;
        bool gray = target.BitmapPixelFormat == BitmapPixelFormat.Gray8;
        using (var buffer = target.LockBuffer(BitmapBufferAccessMode.Write))
        using (var reference = buffer.CreateReference())
        {
            var plane = buffer.GetPlaneDescription(0);
            IntPtr address;
            uint capacity;
            ((IMemoryBufferByteAccess)reference).GetBuffer(out address, out capacity);
            int rowBytes = checked(width * (gray ? 1 : 4));
            if (address == IntPtr.Zero || plane.StartIndex < 0 || plane.Stride < rowBytes ||
                plane.StartIndex + (long)(height - 1) * plane.Stride + rowBytes > capacity)
                throw new InvalidOperationException("Invalid OCR buffer layout.");

            IntPtr first = address + plane.StartIndex;
            if (gray)
            {
                DrawGray(source, width, height, first, plane.Stride, cancellation);
                return;
            }
            using (var surface = new Bitmap(width, height, plane.Stride, PixelFormat.Format32bppRgb, first))
                Scale(source, surface);
            MakeOpaque(first, width, height, plane.Stride);
        }
    }

    // Only one worker needs a full-size color surface for grayscale conversion.
    static unsafe void DrawGray(Bitmap source, int width, int height, IntPtr first, int stride, CancellationToken cancellation)
    {
        lock (GraySurface)
        {
            cancellation.ThrowIfCancellationRequested();
            using (var surface = new Bitmap(width, height, PixelFormat.Format32bppRgb))
            {
                Scale(source, surface);
                var bounds = new Rectangle(0, 0, width, height);
                var data = surface.LockBits(bounds, ImageLockMode.ReadOnly, surface.PixelFormat);
                try
                {
                    for (int y = 0; y < height; y++)
                    {
                        byte* from = (byte*)data.Scan0 + y * data.Stride;
                        byte* to = (byte*)first + y * stride;
                        for (int x = 0; x < width; x++) to[x] = from[x * 4];
                    }
                }
                finally { surface.UnlockBits(data); }
            }
        }
    }

    static void Scale(Bitmap source, Bitmap target)
    {
        using (var g = Graphics.FromImage(target))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(source, new Rectangle(Point.Empty, target.Size),
                new Rectangle(Point.Empty, source.Size), GraphicsUnit.Pixel);
        }
    }

    static unsafe void MakeOpaque(IntPtr first, int width, int height, int stride)
    {
        for (int y = 0; y < height; y++)
        {
            byte* row = (byte*)first + y * stride;
            for (int x = 0; x < width; x++) row[4 * x + 3] = 255;
        }
    }
}
