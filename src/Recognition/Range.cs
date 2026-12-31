using System.Drawing;

// A part of a line from left to right.
class Range
{
    public int Left, Right;

    public Range(int left, int right)
    {
        Left = left;
        Right = right;
    }

    public Range(Rectangle box) : this(box.Left, box.Right)
    {
    }

    public bool Touches(Range other)
    {
        return other.Right > Left && other.Left < Right;
    }

    public bool Contains(Rectangle box)
    {
        return box.Left >= Left && box.Right <= Right;
    }
}
