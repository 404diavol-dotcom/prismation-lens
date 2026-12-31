using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Finds a way for a line from a phrase to the card between the words, never over them.
// The screen is a grid of small cells: cells with text are closed, cells near text are expensive.
class LinkRouter
{
    const int Cell = 6;
    const int TextMargin = 2;
    const int CardMargin = 10;
    const int EntryLength = 24;
    const int NearTextPrice = 3;
    const int UsedCellPrice = 8;
    const int StraightStep = 10;
    const int DiagonalStep = 14;
    const int Closed = 255;

    readonly int columns, rows;
    readonly byte[] prices;
    readonly Rectangle card;

    public LinkRouter(Size screen, IEnumerable<Rectangle> texts, Rectangle card)
    {
        this.card = card;
        columns = screen.Width / Cell + 1;
        rows = screen.Height / Cell + 1;
        prices = Enumerable.Repeat((byte)1, columns * rows).ToArray();
        var boxes = texts.ToList();
        boxes.ForEach(x => Fill(Rectangle.Inflate(x, 12, 12), NearTextPrice));
        boxes.ForEach(x => Fill(Rectangle.Inflate(x, TextMargin, TextMargin), Closed));
        Fill(Rectangle.Inflate(card, CardMargin, CardMargin), Closed);
    }

    // Returns the corners of the way, or null if every way would cross text or make a long detour.
    public List<PointF> Find(Rectangle[] phrase, float y)
    {
        Rectangle words = Boxes.Around(phrase);
        bool isLeftNearer = Boxes.Center(words).X < Boxes.Center(card).X;
        // Around the far side only if the phrase stands above or below the card.
        bool isBeside = words.Right < card.X || words.X > card.Right;
        return FindToSide(phrase, isLeftNearer, y) ?? (isBeside ? null : FindToSide(phrase, !isLeftNearer, y));
    }

    List<PointF> FindToSide(Rectangle[] phrase, bool isLeft, float y)
    {
        int direction = isLeft ? -1 : 1;
        var end = new PointF(isLeft ? card.X - 6 : card.Right + 5, y);
        var entry = new PointF(end.X + direction * EntryLength, y);
        int goal = IndexAt(entry);
        if (goal < 0 || prices[goal] == Closed)
        {
            return null;
        }

        int[] previous;
        int start = Search(phrase, goal, out previous);
        if (start < 0)
        {
            return null;
        }

        var cells = new List<int>();
        for (int at = start; at != goal; at = previous[at])
        {
            cells.Add(at);
        }
        cells.Add(goal);

        List<PointF> way = Straighten(cells);
        way[way.Count - 1] = entry;
        way[0] = EdgeOf(phrase, way[0]);
        way.Add(end);
        if (LengthOf(way) > 140 + 1.5 * Math.Abs(way[0].X - end.X) + 1.5 * Math.Abs(way[0].Y - end.Y))
        {
            return null;
        }
        // The next lines keep a distance from this one.
        cells.Where(x => prices[x] != Closed).ToList().ForEach(x => prices[x] = UsedCellPrice);
        return way;
    }

    // Goes from the card outwards until it touches the phrase, so "previous" leads back to the card.
    int Search(Rectangle[] phrase, int goal, out int[] previous)
    {
        previous = new int[prices.Length];
        var costs = Enumerable.Repeat(int.MaxValue, prices.Length).ToArray();
        var isTarget = new bool[prices.Length];
        foreach (Rectangle row in phrase)
        {
            ForCells(Rectangle.Inflate(row, 7, 6), x => isTarget[x] = true);
        }

        var queue = new SortedSet<long> { goal };
        costs[goal] = 0;
        while (queue.Count > 0)
        {
            long first = queue.Min;
            queue.Remove(first);
            int cell = (int)(first % prices.Length);
            if (isTarget[cell])
            {
                return cell;
            }
            int x = cell % columns, y = cell / columns;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int nextX = x + dx, nextY = y + dy;
                if ((dx == 0 && dy == 0) || nextX < 0 || nextY < 0 || nextX >= columns || nextY >= rows)
                {
                    continue;
                }
                int next = nextY * columns + nextX;
                if (prices[next] == Closed && !isTarget[next])
                {
                    continue;
                }
                int price = isTarget[next] ? 1 : prices[next];
                int cost = costs[cell] + (dx != 0 && dy != 0 ? DiagonalStep : StraightStep) * price;
                if (cost < costs[next])
                {
                    if (costs[next] != int.MaxValue)
                    {
                        queue.Remove((long)costs[next] * prices.Length + next);
                    }
                    costs[next] = cost;
                    previous[next] = cell;
                    queue.Add((long)cost * prices.Length + next);
                }
            }
        }
        return -1;
    }

    // Leaves only the corners that are really needed to pass the text.
    List<PointF> Straighten(List<int> cells)
    {
        var corners = new List<PointF> { CenterOf(cells[0]) };
        int from = 0;
        while (from < cells.Count - 1)
        {
            int to = cells.Count - 1;
            while (to > from + 1 && !IsFree(cells[from], cells[to]))
            {
                to = from + (to - from) / 2;
            }
            corners.Add(CenterOf(cells[to]));
            from = to;
        }
        return corners;
    }

    bool IsFree(int a, int b)
    {
        PointF start = CenterOf(a), end = CenterOf(b);
        int steps = (int)(Math.Max(Math.Abs(end.X - start.X), Math.Abs(end.Y - start.Y)) / (Cell / 2)) + 1;
        for (int i = 1; i < steps; i++)
        {
            float part = i / (float)steps;
            var point = new PointF(start.X + (end.X - start.X) * part, start.Y + (end.Y - start.Y) * part);
            if (prices[IndexAt(point)] == Closed)
            {
                return false;
            }
        }
        return true;
    }

    static PointF EdgeOf(Rectangle[] phrase, PointF near)
    {
        return phrase
            .Select(x => Rectangle.Inflate(x, 6, 5))
            .Select(x => new PointF(Math.Max(x.Left, Math.Min(x.Right, near.X)), Math.Max(x.Top, Math.Min(x.Bottom, near.Y))))
            .OrderBy(x => Math.Abs(x.X - near.X) + Math.Abs(x.Y - near.Y))
            .First();
    }

    static double LengthOf(List<PointF> way)
    {
        return way.Zip(way.Skip(1), (a, b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y))).Sum();
    }

    // ----- cells -----

    void Fill(Rectangle box, int price)
    {
        ForCells(box, x => prices[x] = (byte)price);
    }

    void ForCells(Rectangle box, Action<int> action)
    {
        int right = Math.Min(columns - 1, box.Right / Cell), bottom = Math.Min(rows - 1, box.Bottom / Cell);
        for (int y = Math.Max(0, box.Top / Cell); y <= bottom; y++)
        for (int x = Math.Max(0, box.Left / Cell); x <= right; x++)
        {
            action(y * columns + x);
        }
    }

    int IndexAt(PointF point)
    {
        int x = (int)Math.Floor(point.X / Cell), y = (int)Math.Floor(point.Y / Cell);
        return x < 0 || y < 0 || x >= columns || y >= rows ? -1 : y * columns + x;
    }

    PointF CenterOf(int cell)
    {
        return new PointF((cell % columns + 0.5f) * Cell, (cell / columns + 0.5f) * Cell);
    }
}
