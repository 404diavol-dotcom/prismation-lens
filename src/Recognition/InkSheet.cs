using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;

// A filtered frame where text is dark ink on white paper.
class InkSheet
{
    // Pale letters are ink too.
    const byte Lightest = 205;

    readonly byte[] pixels;
    readonly int width, height, stride;

    public InkSheet(Bitmap paper)
    {
        width = paper.Width;
        height = paper.Height;
        BitmapData data = paper.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format8bppIndexed);
        try
        {
            stride = data.Stride;
            pixels = new byte[stride * height];
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
        }
        finally { paper.UnlockBits(data); }
    }

    // The share of the box covered with ink.
    public double InkIn(Rectangle box)
    {
        box = OnSheet(box);
        int ink = 0;
        for (int y = box.Top; y < box.Bottom; y++)
        for (int x = box.Left; x < box.Right; x++)
        {
            if (IsInk(x, y)) ink++;
        }
        return ink / (double)Math.Max(1, box.Width * box.Height);
    }

    // Small letters make the middle of a line darker than the space above and below it.
    public int InkiestMiddle(Range line, int expected, int lineHeight)
    {
        int reach = lineHeight / 2, band = lineHeight / 5;
        return Enumerable.Range(expected - reach, 2 * reach + 1)
            .OrderByDescending(y => InkIn(Rectangle.FromLTRB(line.Left, y - band, line.Right, y + band)))
            .ThenBy(y => Math.Abs(y - expected))
            .First();
    }

    // Columns with ink between two heights, neighbours are joined.
    public List<Range> Strokes(int top, int bottom)
    {
        var strokes = new List<Range>();
        for (int x = 0; x < width; x++)
        {
            if (!HasInkInColumn(x, top, bottom))
            {
                continue;
            }
            if (strokes.Count > 0 && strokes.Last().Right == x)
            {
                strokes.Last().Right = x + 1;
            }
            else
            {
                strokes.Add(new Range(x, x + 1));
            }
        }
        return strokes;
    }

    // Letters lean out of the middle of the line: takes in the ink that touches the word from the sides.
    public Range Widen(Range word, int middle, int lineHeight)
    {
        int reach = lineHeight / 2, top = middle - reach, bottom = middle + reach;
        int left = word.Left, right = word.Right;
        while (left > 0 && word.Left - left < reach && HasInkInColumn(left - 1, top, bottom)) left--;
        while (right < width && right - word.Right < reach && HasInkInColumn(right, top, bottom)) right++;
        return new Range(left, right);
    }

    // The box of a word without empty rows above and below the ink.
    public Rectangle Tight(Range word, int middle, int lineHeight)
    {
        int reach = lineHeight * 3 / 5;
        return WithoutEmptyRows(OnSheet(Rectangle.FromLTRB(word.Left, middle - reach, word.Right, middle + reach)));
    }

    Rectangle WithoutEmptyRows(Rectangle box)
    {
        int top = box.Top, bottom = box.Bottom;
        while (top < bottom && !HasInkInRow(box, top)) top++;
        while (bottom > top && !HasInkInRow(box, bottom - 1)) bottom--;
        return Rectangle.FromLTRB(box.Left, top, box.Right, bottom);
    }

    bool HasInkInColumn(int x, int top, int bottom)
    {
        for (int y = Math.Max(0, top); y < Math.Min(height, bottom); y++)
        {
            if (IsInk(x, y)) return true;
        }
        return false;
    }

    bool HasInkInRow(Rectangle box, int y)
    {
        for (int x = box.Left; x < box.Right; x++)
        {
            if (IsInk(x, y)) return true;
        }
        return false;
    }

    bool IsInk(int x, int y)
    {
        return pixels[y * stride + x] < Lightest;
    }

    Rectangle OnSheet(Rectangle box)
    {
        return Rectangle.Intersect(box, new Rectangle(0, 0, width, height));
    }
}
