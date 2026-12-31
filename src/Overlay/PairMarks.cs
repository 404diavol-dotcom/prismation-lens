using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

// Marks every phrase on the frame with the colour and the number of its translation on the card.
class PairMarks
{
    const int BadgeSize = 24;
    const int FramePadding = 6;
    const float QuietShare = 0.35f;

    static readonly Color DarkEdge = Color.FromArgb(150, 0, 0, 0);
    static readonly Color DarkNumber = Color.FromArgb(18, 20, 26);

    class Mark
    {
        public int Number;
        public Rectangle[] Frames;    // one for every line of the phrase
        public Rectangle Badge;
    }

    List<Mark> marks = new List<Mark>();

    // The phrase under the mouse, on the frame or on the card. 0 if there is none.
    public int Pointed;

    // Phrases are numbered in their order. A single one needs no number.
    public void Show(List<Phrase> phrases, List<Rectangle> occupied)
    {
        marks = phrases.Select((x, i) => new Mark { Number = i + 1, Frames = x.Rows.Select(Frame).ToArray() }).ToList();
        if (marks.Count < 2)
        {
            return;
        }
        foreach (Mark mark in marks)
        {
            mark.Badge = PlaceForBadge(mark.Frames[0], occupied);
            occupied.Add(mark.Badge);
        }
    }

    public int NumberAt(Point point)
    {
        Mark mark = marks.FirstOrDefault(x => x.Badge.Contains(point) || x.Frames.Any(frame => frame.Contains(point)));
        return mark == null ? 0 : mark.Number;
    }

    public bool Covers(Rectangle box)
    {
        return marks.Any(x => x.Frames.Any(frame => frame.Contains(box)));
    }

    // Everything that has to be repainted when a mark changes.
    public IEnumerable<Rectangle> Areas
    {
        get { return marks.SelectMany(x => x.Frames.Concat(new[] { x.Badge })).Select(x => Rectangle.Inflate(x, 4, 4)); }
    }

    static Rectangle Frame(Rectangle row)
    {
        return Rectangle.Inflate(row, FramePadding, FramePadding - 1);
    }

    // On a corner or beside the phrase, wherever it hides the least of the text.
    public static Rectangle PlaceForBadge(Rectangle frame, List<Rectangle> occupied)
    {
        int middle = frame.Y + frame.Height / 2;
        var centers = new[]
        {
            new Point(frame.Left, frame.Top),
            new Point(frame.Right, frame.Top),
            new Point(frame.Left - BadgeSize / 2, middle),
            new Point(frame.Right + BadgeSize / 2, middle),
            new Point(frame.Left, frame.Bottom),
            new Point(frame.Right, frame.Bottom)
        };
        return centers
            .Select(x => new Rectangle(x.X - BadgeSize / 2, x.Y - BadgeSize / 2, BadgeSize, BadgeSize))
            .OrderBy(place => occupied.Sum(x => HiddenArea(place, x)))
            .First();
    }

    static int HiddenArea(Rectangle place, Rectangle text)
    {
        Rectangle shared = Rectangle.Intersect(place, text);
        return shared.Width * shared.Height;
    }

    // ----- painting -----

    public void Paint(Graphics g, Rectangle clip)
    {
        foreach (Mark mark in marks.Where(x => x.Frames.Concat(new[] { x.Badge }).Any(clip.IntersectsWith)))
        {
            bool isPointed = mark.Number == Pointed;
            float strength = Pointed == 0 || isPointed ? 1 : QuietShare;
            Color color = PairColors.Of(mark.Number);
            foreach (Rectangle frame in mark.Frames)
            {
                Theme.FillRound(g, frame, 14, Faded(Color.FromArgb(isPointed ? 70 : 26, color), strength));
                Theme.OutlineRound(g, frame, 14, Faded(DarkEdge, strength), isPointed ? 6 : 4.5f);
                Theme.OutlineRound(g, frame, 14, Faded(color, strength), isPointed ? 3.4f : 2.2f);
            }
            if (!mark.Badge.IsEmpty)
            {
                PaintBadge(g, mark.Badge, mark.Number, Faded(color, strength), Faded(DarkNumber, strength));
            }
        }
    }

    public static void PaintBadge(Graphics g, Rectangle place, int number, Color color, Color numberColor)
    {
        using (var edge = new SolidBrush(Color.FromArgb(DarkEdge.A * color.A / 255, DarkEdge)))
        using (var fill = new SolidBrush(color))
        using (var ink = new SolidBrush(numberColor))
        using (var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
        {
            g.FillEllipse(edge, Rectangle.Inflate(place, 1, 1));
            g.FillEllipse(fill, place);
            var text = new RectangleF(place.X - 8, place.Y + 1, place.Width + 16, place.Height);
            g.DrawString(number.ToString(), Theme.StrongFont(14), ink, text, centered);
        }
    }

    static Color Faded(Color color, float strength)
    {
        return Color.FromArgb((int)(color.A * strength), color);
    }
}
