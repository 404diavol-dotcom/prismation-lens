using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;

// A frame with its full brightness: four half-precision numbers per pixel, 1 means 80 nits (scRGB).
class HdrPicture
{
    // Up to this share of white the ordinary copy is exact, brighter parts are gently compressed.
    const double Knee = 0.92;

    public readonly int Width, Height;
    public readonly ushort[] Pixels;

    // How bright ordinary white is on this display.
    public readonly float White;

    public HdrPicture(int width, int height, float white)
    {
        Width = width;
        Height = height;
        White = white;
        Pixels = new ushort[width * height * 4];
    }

    // The ordinary copy is read by the text recogniser, Gemini and the glass.
    public unsafe Bitmap ToBitmap()
    {
        byte[] levels = LevelsFor(White);
        var picture = new Bitmap(Width, Height, PixelFormat.Format32bppRgb);
        var data = picture.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, picture.PixelFormat);
        try
        {
            Parallel.For(0, Height, y =>
            {
                fixed (ushort* pixels = Pixels)
                {
                    ushort* from = pixels + y * Width * 4;
                    byte* to = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < Width; x++, from += 4, to += 4)
                    {
                        to[0] = levels[from[2]];
                        to[1] = levels[from[1]];
                        to[2] = levels[from[0]];
                        to[3] = 255;
                    }
                }
            });
        }
        finally
        {
            picture.UnlockBits(data);
        }
        return picture;
    }

    // A half has only 65536 values, so the whole conversion fits into a table.
    static byte[] LevelsFor(float white)
    {
        var levels = new byte[65536];
        for (int bits = 0; bits < levels.Length; bits++)
        {
            double light = ToNumber((ushort)bits) / white;
            if (light > Knee)
            {
                light = Knee + (1 - Knee) * (1 - Math.Exp((Knee - light) / (1 - Knee) / 4));
            }
            double level = light <= 0.0031308 ? 12.92 * light : 1.055 * Math.Pow(light, 1 / 2.4) - 0.055;
            levels[bits] = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, level)));
        }
        return levels;
    }

    static double ToNumber(ushort half)
    {
        int exponent = (half >> 10) & 31;
        int fraction = half & 1023;
        bool isNegative = (half & 0x8000) != 0;
        if (isNegative || (exponent == 31 && fraction != 0))
        {
            return 0;
        }
        return exponent == 0 ? fraction / 16777216.0 : Math.Pow(2, exponent - 15) * (1 + fraction / 1024.0);
    }
}
