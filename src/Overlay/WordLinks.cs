using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;

// A line from a word on the screen to its translation on the card.
class WordLink
{
    public Rectangle[] Words;     // one box for every line of the phrase
    public float TranslationY;    // from the top of the page
    public long BornAt;
    public PointF? End;           // the dot at the edge of the card
    public PointF[] Path;
    public Rectangle Area;
}

// Draws the lines. They stop at the edge of the card and never lie on the glass or on other words.
// If there is no clean way, the frame of the phrase and the dot on the card still share a colour.
class WordLinks
{
    const int DrawingMs = 420;
    const int DelayMs = 60;
    const int PathSteps = 90;
    const int CornerRadius = 26;

    // Calm colours of a spectrum, neighbours are easy to tell apart.
    static readonly Color[] Colors =
    {
        Color.FromArgb(122, 196, 214),
        Color.FromArgb(126, 158, 224),
        Color.FromArgb(172, 142, 216),
        Color.FromArgb(222, 132, 138),
        Color.FromArgb(230, 168, 118),
        Color.FromArgb(226, 210, 138),
        Color.FromArgb(138, 202, 150)
    };

    readonly Action<Rectangle> repaint;
    readonly Stopwatch clock = Stopwatch.StartNew();
    List<WordLink> links = new List<WordLink>();

    public WordLinks(Action<Rectangle> repaint)
    {
        this.repaint = repaint;
    }

    public bool IsDrawing { get; private set; }

    // Returns false if nothing has changed.
    public bool Set(List<WordLink> fresh)
    {
        int added = 0;
        foreach (WordLink link in fresh)
        {
            WordLink old = links.FirstOrDefault(x => x.Words == link.Words);
            link.BornAt = old != null ? old.BornAt : clock.ElapsedMilliseconds + DelayMs * added++;
        }
        if (IsSameAs(fresh))
        {
            return false;
        }

        Repaint();
        links = fresh;
        IsDrawing |= added > 0;
        return true;
    }

    bool IsSameAs(List<WordLink> fresh)
    {
        return fresh.Count == links.Count
            && fresh.Zip(links, (a, b) => a.Words == b.Words && Math.Abs(a.TranslationY - b.TranslationY) < 1).All(x => x);
    }

    public void Clear()
    {
        Repaint();
        links.Clear();
        IsDrawing = false;
    }

    public void NextFrame()
    {
        if (IsDrawing)
        {
            IsDrawing = links.Any(x => clock.ElapsedMilliseconds < x.BornAt + DrawingMs + 40);
            Repaint();
        }
    }

    void Repaint()
    {
        foreach (WordLink link in links)
        {
            RepaintPath(link);
            foreach (Rectangle word in link.Words)
            {
                repaint(Rectangle.Inflate(word, 10, 10));
            }
        }
    }

    void RepaintPath(WordLink link)
    {
        if (!link.Area.IsEmpty)
        {
            repaint(link.Area);
        }
    }

    // ----- paths -----

    // While the card moves only the frames of the phrases stay.
    public void HidePaths()
    {
        foreach (WordLink link in links)
        {
            RepaintPath(link);
            link.Path = null;
            link.End = null;
            link.Area = Rectangle.Empty;
        }
    }

    // Call when the card has stopped. Page is the part of the card where the answer is visible.
    public void Route(Size screen, IEnumerable<Rectangle> texts, Rectangle card, Rectangle page)
    {
        HidePaths();
        if (links.Count == 0 || card.IsEmpty)
        {
            return;
        }
        var router = new LinkRouter(screen, texts, card);
        foreach (WordLink link in links)
        {
            float y = page.Y + link.TranslationY;
            bool isScrolledAway = y < page.Y - 6 || y > page.Bottom + 6;
            if (isScrolledAway)
            {
                continue;
            }
            List<PointF> corners = router.Find(link.Words, y);
            bool isLeft = Boxes.Center(Boxes.Around(link.Words)).X < Boxes.Center(card).X;
            link.Path = corners == null ? null : Smooth(corners);
            link.End = corners == null ? new PointF(isLeft ? card.X - 6 : card.Right + 5, y) : corners.Last();
            link.Area = AreaOf(link.Path ?? new[] { link.End.Value });
            RepaintPath(link);
        }
    }

    // Rounds the corners and divides the way into equal steps, so the line can be drawn gradually.
    static PointF[] Smooth(List<PointF> corners)
    {
        using (var shape = new GraphicsPath())
        {
            PointF start = corners[0];
            for (int i = 1; i < corners.Count - 1; i++)
            {
                PointF corner = corners[i];
                PointF before = Towards(corner, start, CornerRadius);
                PointF after = Towards(corner, corners[i + 1], CornerRadius);
                shape.AddLine(start, before);
                shape.AddBezier(before, Between(before, corner, 0.67f), Between(after, corner, 0.67f), after);
                start = after;
            }
            shape.AddLine(start, corners.Last());
            shape.Flatten();
            return EqualSteps(shape.PathPoints);
        }
    }

    static PointF[] EqualSteps(PointF[] line)
    {
        float[] passed = new float[line.Length];
        for (int i = 1; i < line.Length; i++)
        {
            passed[i] = passed[i - 1] + Length(line[i - 1], line[i]);
        }
        var points = new PointF[PathSteps + 1];
        int part = 1;
        for (int i = 0; i <= PathSteps; i++)
        {
            float wanted = passed[line.Length - 1] * i / PathSteps;
            while (part < line.Length - 1 && passed[part] < wanted)
            {
                part++;
            }
            float length = passed[part] - passed[part - 1];
            float share = length > 0 ? (wanted - passed[part - 1]) / length : 0;
            points[i] = Between(line[part - 1], line[part], share);
        }
        return points;
    }

    static PointF Towards(PointF from, PointF to, float distance)
    {
        float length = Length(from, to);
        return length < 1 ? from : Between(from, to, Math.Min(0.5f, distance / length));
    }

    static PointF Between(PointF a, PointF b, float share)
    {
        return new PointF(a.X + (b.X - a.X) * share, a.Y + (b.Y - a.Y) * share);
    }

    static float Length(PointF a, PointF b)
    {
        return (float)Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
    }

    static Rectangle AreaOf(PointF[] path)
    {
        var area = Rectangle.FromLTRB(
            (int)path.Min(p => p.X),
            (int)path.Min(p => p.Y),
            (int)path.Max(p => p.X) + 1,
            (int)path.Max(p => p.Y) + 1);
        return Rectangle.Inflate(area, 6, 6);
    }

    // ----- painting -----

    public void Paint(Graphics g, Rectangle clip, Rectangle card, int cardCorner)
    {
        if (links.Count == 0)
        {
            return;
        }

        var before = g.Save();
        using (var cardShape = Theme.RoundPath(card, cardCorner))
        {
            g.SetClip(cardShape, CombineMode.Exclude);
        }
        for (int i = 0; i < links.Count; i++)
        {
            if (IsVisible(links[i], clip))
            {
                PaintLink(g, links[i], Colors[i % Colors.Length]);
            }
        }
        g.Restore(before);
    }

    static bool IsVisible(WordLink link, Rectangle clip)
    {
        return link.Area.IntersectsWith(clip) || link.Words.Any(x => Rectangle.Inflate(x, 10, 10).IntersectsWith(clip));
    }

    void PaintLink(Graphics g, WordLink link, Color color)
    {
        double age = (clock.ElapsedMilliseconds - link.BornAt) / (double)DrawingMs;
        double progress = Math.Max(0, Math.Min(1, age));
        PaintFrames(g, link, Color.FromArgb((int)(200 * progress), color));
        int steps = (int)Math.Round(PathSteps * Motion.SlowDown(progress));
        if (link.Path != null && steps > 0)
        {
            PaintLine(g, link.Path, steps, color);
        }
        if (link.End != null && steps == PathSteps)
        {
            PaintEnd(g, link.End.Value, color);
        }
    }

    static void PaintFrames(Graphics g, WordLink link, Color color)
    {
        foreach (Rectangle word in link.Words)
        {
            Theme.OutlineRound(g, Rectangle.Inflate(word, 6, 5), 14, color, 1.8f);
        }
    }

    static void PaintLine(Graphics g, PointF[] path, int steps, Color color)
    {
        PointF[] visible = path.Take(steps + 1).ToArray();
        using (var shadow = Theme.RoundPen(Theme.Black(105), 5.5f))
        using (var glow = BeamPen(path, color, 26, 62, 7f))
        using (var beam = BeamPen(path, color, 225, 245, 2.4f))
        {
            g.DrawLines(shadow, visible);
            g.DrawLines(glow, visible);
            g.DrawLines(beam, visible);
        }
    }

    static void PaintEnd(Graphics g, PointF end, Color color)
    {
        using (var dot = new SolidBrush(color))
        using (var core = new SolidBrush(Theme.White(235)))
        {
            g.FillEllipse(dot, end.X - 4, end.Y - 4, 8, 8);
            g.FillEllipse(core, end.X - 1.5f, end.Y - 1.5f, 3, 3);
        }
    }

    // A beam is white at the word and takes its own colour on the way to the card.
    static Pen BeamPen(PointF[] path, Color color, int whiteAlpha, int colorAlpha, float width)
    {
        PointF start = path[0];
        PointF end = path[path.Length - 1];
        Color tinted = Color.FromArgb(colorAlpha, color);
        if (Math.Abs(start.X - end.X) < 40)
        {
            return Theme.RoundPen(tinted, width);
        }

        Color white = Color.FromArgb(whiteAlpha, 244, 246, 250);
        bool goesRight = end.X > start.X;
        var left = new PointF(Math.Min(start.X, end.X) - 1, 0);
        var right = new PointF(Math.Max(start.X, end.X) + 1, 0);
        using (var brush = new LinearGradientBrush(left, right, Color.Black, Color.Black))
        {
            brush.WrapMode = WrapMode.TileFlipXY;
            brush.InterpolationColors = new ColorBlend
            {
                Positions = goesRight ? new[] { 0f, 0.2f, 0.7f, 1f } : new[] { 0f, 0.3f, 0.8f, 1f },
                Colors = goesRight ? new[] { white, white, tinted, tinted } : new[] { tinted, tinted, white, white }
            };
            Pen pen = Theme.RoundPen(Color.White, width);
            pen.Brush = brush;
            return pen;
        }
    }
}
