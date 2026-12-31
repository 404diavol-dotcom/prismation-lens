using System;
using System.Collections.Generic;
using System.Linq;

// Measures of the words that stand on one line.
static class TextLine
{
    // Many words have no tall letters, so the middle value would be too small.
    public static int HeightOf(List<Word> words)
    {
        List<int> heights = words.Select(x => x.Box.Height).OrderBy(x => x).ToList();
        return Math.Max(8, heights[heights.Count * 3 / 4]);
    }

    public static int MiddleOf(List<Word> words)
    {
        return Median(words.Select(x => x.Box.Y + x.Box.Height / 2));
    }

    public static int Median(IEnumerable<int> values)
    {
        List<int> sorted = values.OrderBy(x => x).ToList();
        return sorted[sorted.Count / 2];
    }
}
