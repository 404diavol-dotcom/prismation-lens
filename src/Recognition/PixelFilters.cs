using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;

// Keep one byte per pixel for each OCR filter.
sealed class PixelFilters : IDisposable
{
    const int ColumnsPerTask = 64;

    const int EdgeAroundWord = 3;

    readonly int width, height;
    readonly ParallelOptions work;
    readonly byte[] brightness;

    public readonly Bitmap Bright, Dark, White;

    public PixelFilters(Bitmap frame, ParallelOptions work)
    {
        this.work = work;
        width = frame.Width;
        height = frame.Height;
        int count = checked(width * height);
        var highest = new byte[count];
        var lowest = new byte[count];
        ReadChannels(frame, highest, lowest);
        brightness = highest;

        int radius = Math.Max(4, height / 200);
        var rows = new byte[count];
        var intermediate = new byte[count];
        var background = new byte[count];
        try
        {
            // Opening removes bright strokes. Closing removes dark strokes.
            Filter(highest, rows, intermediate, radius, true);
            Filter(intermediate, rows, background, radius, false);
            Bright = Draw(i => (highest[i] - background[i]) * Limit(highest[i] - 100, 80) / 50);
            White = Draw(i => Limit((lowest[i] - 130) * 3, 255) * Math.Min(60, highest[i] - background[i]) / 60);

            Filter(highest, rows, intermediate, radius, false);
            Filter(intermediate, rows, background, radius, true);
            Dark = Draw(i => (background[i] - highest[i]) * Limit(170 - highest[i], 80) / 50);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    // Letters make the box of a word darker or lighter than the paper right around it.
    public bool IsDarkText(Rectangle word)
    {
        Rectangle outer = Rectangle.Inflate(word, EdgeAroundWord, EdgeAroundWord);
        long inside = SumOfBrightness(word), around = SumOfBrightness(outer) - inside;
        long insideArea = AreaOf(word), aroundArea = AreaOf(outer) - insideArea;
        return inside * aroundArea < around * insideArea;
    }

    long SumOfBrightness(Rectangle box)
    {
        box.Intersect(new Rectangle(0, 0, width, height));
        long sum = 0;
        for (int y = box.Top; y < box.Bottom; y++)
        for (int x = box.Left; x < box.Right; x++)
        {
            sum += brightness[y * width + x];
        }
        return sum;
    }

    long AreaOf(Rectangle box)
    {
        box.Intersect(new Rectangle(0, 0, width, height));
        return box.Width * box.Height;
    }

    unsafe void ReadChannels(Bitmap frame, byte[] highest, byte[] lowest)
    {
        var bounds = new Rectangle(Point.Empty, frame.Size);
        var data = frame.LockBits(bounds, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            Parallel.For(0, height, work, y =>
            {
                byte* pixel = (byte*)data.Scan0 + y * data.Stride;
                for (int i = y * width; i < (y + 1) * width; i++, pixel += 4)
                {
                    highest[i] = Math.Max(pixel[0], Math.Max(pixel[1], pixel[2]));
                    lowest[i] = Math.Min(pixel[0], Math.Min(pixel[1], pixel[2]));
                }
            });
        }
        finally { frame.UnlockBits(data); }
    }

    unsafe Bitmap Draw(Func<int, int> ink)
    {
        var paper = new Bitmap(width, height, PixelFormat.Format8bppIndexed);
        try
        {
            var palette = paper.Palette;
            for (int i = 0; i < 256; i++) palette.Entries[i] = Color.FromArgb(i, i, i);
            paper.Palette = palette;
            var bounds = new Rectangle(Point.Empty, paper.Size);
            var data = paper.LockBits(bounds, ImageLockMode.WriteOnly, paper.PixelFormat);
            try
            {
                Parallel.For(0, height, work, y =>
                {
                    byte* row = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < width; x++)
                        row[x] = (byte)(255 - Math.Min(255, ink(y * width + x)));
                });
            }
            finally { paper.UnlockBits(data); }
            return paper;
        }
        catch
        {
            paper.Dispose();
            throw;
        }
    }

    // Inverting the samples lets both passes use the same sliding maximum.
    void Filter(byte[] source, byte[] rows, byte[] result, int radius, bool minimum)
    {
        int invert = minimum ? 255 : 0;
        Parallel.For(0, height, work, () => new SlidingWindow(width, radius), (y, state, window) =>
        {
            int start = y * width;
            for (int x = 0; x < width; x++)
                window.Line[radius + x] = (byte)(source[start + x] ^ invert);
            window.Slide();
            for (int x = 0; x < width; x++)
                rows[start + x] = window.Maximum(x);
            return window;
        }, window => { });

        int tasks = (width + ColumnsPerTask - 1) / ColumnsPerTask;
        Parallel.For(0, tasks, work, () => new SlidingWindow(height, radius), (task, state, window) =>
        {
            int last = Math.Min(width, (task + 1) * ColumnsPerTask);
            for (int x = task * ColumnsPerTask; x < last; x++)
            {
                for (int y = 0; y < height; y++)
                    window.Line[radius + y] = rows[y * width + x];
                window.Slide();
                for (int y = 0; y < height; y++)
                    result[y * width + x] = (byte)(window.Maximum(y) ^ invert);
            }
            return window;
        }, window => { });
    }

    public void Dispose()
    {
        if (Bright != null) Bright.Dispose();
        if (White != null) White.Dispose();
        if (Dark != null) Dark.Dispose();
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
