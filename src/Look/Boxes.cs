using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Small questions about rectangles.
static class Boxes
{
    public static Rectangle Around(IEnumerable<Rectangle> boxes)
    {
        return boxes.Aggregate(Rectangle.Union);
    }

    public static Rectangle Around(IEnumerable<Word> words)
    {
        return Around(words.Select(x => x.Box));
    }

    public static Rectangle Between(Point a, Point b)
    {
        return Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    }

    public static Point Center(Rectangle box)
    {
        return new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
    }

    // Distance along streets, not in a straight line: cheap and good enough for "nearest".
    public static int Distance(Rectangle box, Point point)
    {
        Point center = Center(box);
        return Math.Abs(center.X - point.X) + Math.Abs(center.Y - point.Y);
    }
}
