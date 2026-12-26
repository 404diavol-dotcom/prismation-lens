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
    public PointF[] Path;
    public Rectangle Area;
}

// Draws the lines. They stop at the edge of the card and never lie on the glass.
class WordLinks
{
    const int DrawingMs = 420;
    const int DelayMs = 60;
    const int PathSteps = 40;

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

    public IEnumerable<Rectangle> Words { get { return links.SelectMany(x => x.Words); } }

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

    // Call after every movement of the card. Page is the part of the card where the answer is visible.
    public void Route(Rectangle card, Rectangle page, int screenWidth)
    {
        foreach (WordLink link in links)
        {
            RepaintPath(link);
            link.Path = null;
            link.Area = Rectangle.Empty;

            float y = page.Y + link.TranslationY;
            bool isScrolledAway = y < page.Y - 6 || y > page.Bottom + 6;
            if (!card.IsEmpty && !isScrolledAway)
            {
                link.Path = PathTo(link, card, y, screenWidth);
                link.Area = AreaOf(link.Path);
                RepaintPath(link);
            }
        }
    }

    static PointF[] PathTo(WordLink link, Rectangle card, float y, int screenWidth)
    {
        bool fromLeft = ComesFromLeft(Boxes.Around(link.Words), card, screenWidth);
        int direction = fromLeft ? 1 : -1;
        var end = new PointF(fromLeft ? card.X - 6 : card.Right + 5, y);

        Rectangle word = link.Words.OrderBy(x => Math.Abs(Boxes.Center(x).Y - y)).First();
        bool isBeside = fromLeft ? word.Right + 14 < card.X : word.X - 14 > card.Right;
        if (isBeside)
        {
            // Leaves the corner of the frame and runs along the row without crossing other words.
            float startY = y < Boxes.Center(word).Y ? word.Y - 5 : word.Bottom + 5;
            var start = new PointF(fromLeft ? word.Right + 1 : word.X - 1, startY);
            float gap = Math.Abs(end.X - start.X);
            var leave = new PointF(start.X + direction * gap * 0.5f, start.Y);
            var arrive = new PointF(end.X - direction * Math.Max(16, gap * 0.42f), end.Y);
            return Curve(start, leave, arrive, end);
        }

        // The word is above or below the card: go around its side.
        var side = new PointF(fromLeft ? word.X - 6 : word.Right + 6, Boxes.Center(word).Y);
        float turnX = fromLeft ? Math.Min(side.X - 30, end.X - 50) : Math.Max(side.X + 30, end.X + 50);
        return Curve(side, new PointF(turnX, side.Y), new PointF(end.X - direction * 54, end.Y), end);
    }

    // Usually the side nearest to the word, unless the card is too close to the edge of the screen.
    static bool ComesFromLeft(Rectangle words, Rectangle card, int screenWidth)
    {
        const int room = 70;
        bool isLeft = Boxes.Center(words).X < Boxes.Center(card).X;
        if (isLeft)
        {
            bool isTight = card.X < room && words.Right > card.X;
            return !isTight;
        }
        return screenWidth - card.Right < room && words.X < card.Right;
    }

    static PointF[] Curve(PointF start, PointF leave, PointF arrive, PointF end)
    {
        var points = new PointF[PathSteps + 1];
        for (int i = 0; i <= PathSteps; i++)
        {
            float t = i / (float)PathSteps;
            float rest = 1 - t;
            float a = rest * rest * rest;
            float b = 3 * rest * rest * t;
            float c = 3 * rest * t * t;
            float d = t * t * t;
            points[i] = new PointF(
                a * start.X + b * leave.X + c * arrive.X + d * end.X,
                a * start.Y + b * leave.Y + c * arrive.Y + d * end.Y);
        }
        return points;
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
            if (links[i].Path != null && IsVisible(links[i], clip))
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
        int steps = (int)Math.Round(PathSteps * Motion.SlowDown(progress));
        if (steps < 1)
        {
            return;
        }

        bool isComplete = steps == PathSteps;
        PointF[] visible = isComplete ? link.Path : link.Path.Take(steps + 1).ToArray();
        using (var shadow = Theme.RoundPen(Theme.Black(105), 5.5f))
        using (var glow = BeamPen(link.Path, color, 26, 62, 7f))
        using (var beam = BeamPen(link.Path, color, 225, 245, 2.4f))
        {
            g.DrawLines(shadow, visible);
            g.DrawLines(glow, visible);
            g.DrawLines(beam, visible);
        }
        foreach (Rectangle word in link.Words)
        {
            Color edge = Color.FromArgb((int)(170 * progress), color);
            Theme.OutlineRound(g, Rectangle.Inflate(word, 6, 5), 14, edge, 1.5f);
        }
        if (isComplete)
        {
            PaintEnd(g, link.Path[PathSteps], color);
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
