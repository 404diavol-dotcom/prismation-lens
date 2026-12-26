using System;
using System.Collections.Generic;
using System.Drawing;

// One line of text as a single pass has read it. A higher score means more sensible words.
class TextRow
{
    public readonly List<Word> Words;
    public readonly Rectangle Box;
    public double Score;

    public TextRow(List<Word> words, Vocabulary vocabulary)
    {
        Words = words;
        Box = Boxes.Around(words);
        Score = vocabulary.Score(words);
    }

    public bool Overlaps(TextRow other)
    {
        var common = Rectangle.Intersect(Box, other.Box);
        return !common.IsEmpty
            && common.Height > 0.4 * Math.Min(Box.Height, other.Box.Height)
            && common.Width > 0.1 * Math.Min(Box.Width, other.Box.Width);
    }

    // Do two boxes hold the same word, read by different passes?
    public static bool IsSamePlace(Rectangle a, Rectangle b)
    {
        int commonWidth = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
        int commonHeight = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return commonHeight > 0 && commonWidth > 0.3 * Math.Min(a.Width, b.Width);
    }
}
