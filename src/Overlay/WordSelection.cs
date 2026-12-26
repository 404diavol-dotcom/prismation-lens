using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// The recognised words and the ones the user has chosen.
class WordSelection
{
    public List<Word> All = new List<Word>();
    public List<Word> Chosen = new List<Word>();

    // A frame drawn by hand around something that was not recognised.
    public Rectangle Region;

    public bool IsEmpty { get { return Chosen.Count == 0 && Region.IsEmpty; } }

    public Rectangle Area { get { return Chosen.Count > 0 ? Boxes.Around(Chosen) : Region; } }

    // ----- finding -----

    public Word At(Point point)
    {
        return Nearest(point, 5, 5);
    }

    // A click slightly beside a word means this word.
    public Word Near(Point point)
    {
        return At(point) ?? Nearest(point, 25, 15);
    }

    Word Nearest(Point point, int marginX, int marginY)
    {
        return All
            .Where(x => Rectangle.Inflate(x.Box, marginX, marginY).Contains(point))
            .OrderBy(x => Boxes.Distance(x.Box, point))
            .FirstOrDefault();
    }

    Word NearestInRow(Point point)
    {
        return All
            .Where(x => point.Y >= x.Box.Top - 8 && point.Y <= x.Box.Bottom + 8)
            .OrderBy(x => Math.Abs(Boxes.Center(x.Box).X - point.X))
            .FirstOrDefault();
    }

    // ----- choosing -----

    public void Toggle(Word word)
    {
        if (!Chosen.Remove(word))
        {
            Chosen.Add(word);
        }
    }

    public void ChooseInside(Rectangle frame)
    {
        Chosen = All.Where(x => x.Box.IntersectsWith(frame)).ToList();
    }

    // Works like selecting text in a document: from the first word to the pointer.
    public void ChooseFrom(Word first, Point pointer)
    {
        Word last = At(pointer) ?? NearestInRow(pointer);
        if (last == null)
        {
            return;
        }
        Chosen = first.Line == last.Line ? BetweenInLine(first, last) : BetweenLines(first, last);
    }

    List<Word> BetweenInLine(Word a, Word b)
    {
        int left = Math.Min(a.Box.X, b.Box.X);
        int right = Math.Max(a.Box.X, b.Box.X);
        return InLine(a.Line).Where(x => x.Box.X >= left && x.Box.X <= right).ToList();
    }

    List<Word> BetweenLines(Word first, Word last)
    {
        if (first.Box.Y > last.Box.Y)
        {
            Word swap = first;
            first = last;
            last = swap;
        }

        return LinesBetween(first.Line, last.Line)
            .SelectMany(InLine)
            .Where(x => x.Line != first.Line || x.Box.X >= first.Box.X)
            .Where(x => x.Line != last.Line || x.Box.X <= last.Box.X)
            .ToList();
    }

    // Lines of the same column. Text beside it is not a part of the sentence.
    IEnumerable<int> LinesBetween(int upper, int lower)
    {
        Rectangle top = LineBox(upper);
        Rectangle bottom = LineBox(lower);
        Rectangle column = Rectangle.Union(top, bottom);
        Func<int, bool> isBetween = line =>
        {
            Rectangle box = LineBox(line);
            int middle = Boxes.Center(box).Y;
            return middle > top.Bottom && middle < bottom.Top && box.Left < column.Right && box.Right > column.Left;
        };
        return All
            .Select(x => x.Line)
            .Distinct()
            .Where(x => x == upper || x == lower || isBetween(x))
            .OrderBy(x => LineBox(x).Y)
            .ToList();
    }

    IEnumerable<Word> InLine(int line)
    {
        return All.Where(x => x.Line == line).OrderBy(x => x.Box.X);
    }

    Rectangle LineBox(int line)
    {
        return Boxes.Around(InLine(line));
    }

    // ----- showing -----

    // Neighbours in a line get one highlight instead of many small ones.
    public IEnumerable<Rectangle> Highlights()
    {
        foreach (var line in Chosen.GroupBy(x => x.Line))
        {
            Rectangle joined = Rectangle.Empty;
            foreach (Word word in InLine(line.Key))
            {
                if (line.Contains(word))
                {
                    joined = joined.IsEmpty ? word.Box : Rectangle.Union(joined, word.Box);
                }
                else if (!joined.IsEmpty)
                {
                    yield return joined;
                    joined = Rectangle.Empty;
                }
            }
            if (!joined.IsEmpty)
            {
                yield return joined;
            }
        }
    }
}
