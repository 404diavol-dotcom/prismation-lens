using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;

// Turns a game frame into black letters on white paper, which Windows reads much better.
class PixelFilters
{
    const int ColumnsPerTask = 64;

    readonly int width, height;
    readonly byte[] pixels;
    readonly byte[] brightness;
    readonly byte[] withoutBrightStrokes;
    readonly byte[] withoutDarkStrokes;

    public PixelFilters(Bitmap frame)
    {
        width = frame.Width;
        height = frame.Height;
        pixels = Pixels.Read(frame);
        brightness = BrightestChannel();

        // Strokes thinner than this window are letters, everything wider is the scene.
        int radius = Math.Max(4, height / 200);
        withoutBrightStrokes = Widen(Shrink(brightness, radius), radius);
        withoutDarkStrokes = Shrink(Widen(brightness, radius), radius);
    }

    public Bitmap BrightLetters()
    {
        return Draw(i =>
        {
            int contrast = brightness[i] - withoutBrightStrokes[i];
            return contrast * Limit(brightness[i] - 100, 80) / 50;
        });
    }

    public Bitmap DarkLetters()
    {
        return Draw(i =>
        {
            int contrast = withoutDarkStrokes[i] - brightness[i];
            return contrast * Limit(170 - brightness[i], 80) / 50;
        });
    }

    // Stricter than BrightLetters: leaves and glare almost disappear.
    public Bitmap WhiteLetters()
    {
        return Draw(i =>
        {
            int darkestChannel = Math.Min(pixels[i * 4], Math.Min(pixels[i * 4 + 1], pixels[i * 4 + 2]));
            int contrast = Math.Min(60, brightness[i] - withoutBrightStrokes[i]);
            return Math.Min(255, Math.Max(0, darkestChannel - 130) * 3) * contrast / 60;
        });
    }

    // The ink function gets the index of a pixel and returns how black it should be.
    Bitmap Draw(Func<int, int> ink)
    {
        var paper = new byte[width * height * 4];
        Parallel.For(0, height, y =>
        {
            for (int i = y * width; i < (y + 1) * width; i++)
            {
                byte shade = (byte)(255 - Math.Min(255, ink(i)));
                paper[i * 4] = shade;
                paper[i * 4 + 1] = shade;
                paper[i * 4 + 2] = shade;
                paper[i * 4 + 3] = 255;
            }
        });
        return Pixels.ToBitmap(paper, width, height, PixelFormat.Format32bppRgb);
    }

    byte[] BrightestChannel()
    {
        var result = new byte[width * height];
        Parallel.For(0, height, y =>
        {
            for (int i = y * width; i < (y + 1) * width; i++)
            {
                result[i] = Math.Max(pixels[i * 4], Math.Max(pixels[i * 4 + 1], pixels[i * 4 + 2]));
            }
        });
        return result;
    }

    byte[] Widen(byte[] source, int radius)
    {
        return SlidingMaximum(source, radius, 0);
    }

    // The minimum is the maximum of the inverted picture.
    byte[] Shrink(byte[] source, int radius)
    {
        return SlidingMaximum(source, radius, 255);
    }

    // The brightest value in a square window around every pixel: first along rows, then along columns.
    byte[] SlidingMaximum(byte[] source, int radius, int invert)
    {
        var rows = new byte[source.Length];
        Parallel.For(0, height, () => new SlidingWindow(width, radius), (y, state, window) =>
        {
            int start = y * width;
            for (int x = 0; x < width; x++)
            {
                window.Line[radius + x] = (byte)(source[start + x] ^ invert);
            }
            window.Slide();
            for (int x = 0; x < width; x++)
            {
                rows[start + x] = window.Maximum(x);
            }
            return window;
        }, window => { });

        var result = new byte[source.Length];
        int tasks = (width + ColumnsPerTask - 1) / ColumnsPerTask;
        Parallel.For(0, tasks, () => new SlidingWindow(height, radius), (task, state, window) =>
        {
            int last = Math.Min(width, (task + 1) * ColumnsPerTask);
            for (int x = task * ColumnsPerTask; x < last; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    window.Line[radius + y] = rows[y * width + x];
                }
                window.Slide();
                for (int y = 0; y < height; y++)
                {
                    result[y * width + x] = (byte)(window.Maximum(y) ^ invert);
                }
            }
            return window;
        }, window => { });
        return result;
    }

    static int Limit(int value, int most)
    {
        return Math.Max(0, Math.Min(most, value));
    }

    // Van Herk's method: the cost does not depend on the size of the window.
    class SlidingWindow
    {
        public readonly byte[] Line;
        readonly byte[] fromBlockStart, toBlockEnd;
        readonly int size;

        public SlidingWindow(int length, int radius)
        {
            size = 2 * radius + 1;
            Line = new byte[length + 2 * radius];
            fromBlockStart = new byte[Line.Length];
            toBlockEnd = new byte[Line.Length];
        }

        public void Slide()
        {
            for (int start = 0; start < Line.Length; start += size)
            {
                int end = Math.Min(start + size, Line.Length);
                byte most = 0;
                for (int i = start; i < end; i++)
                {
                    most = Math.Max(most, Line[i]);
                    fromBlockStart[i] = most;
                }
                most = 0;
                for (int i = end - 1; i >= start; i--)
                {
                    most = Math.Max(most, Line[i]);
                    toBlockEnd[i] = most;
                }
            }
        }

        public byte Maximum(int position)
        {
            return Math.Max(toBlockEnd[position], fromBlockStart[position + size - 1]);
        }
    }
}
