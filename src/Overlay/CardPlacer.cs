using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;

// Finds a place on the screen that hides as few words as possible and is close to the chosen one.
class CardPlacer
{
    // Any place that costs less than one covered word covers nothing.
    public const double CoveredWord = 1e5;

    const double CoveredChoice = 1e9;
    const double CrossedWord = 60;
    const double LineBesideCard = 160;
    const int Step = 12;
    const int ScreenMargin = 16;

    struct Obstacle
    {
        public Rectangle Box;
        public int Weight;
    }

    readonly Size screen;
    readonly Rectangle chosen;
    readonly List<Obstacle> obstacles = new List<Obstacle>();
    readonly List<Rectangle> linked = new List<Rectangle>();

    public bool CanCoverChosen;

    public CardPlacer(Size screen, Rectangle chosen)
    {
        this.screen = screen;
        this.chosen = chosen;
    }

    // Weight 20 means: better cover twenty words than this box.
    public void Avoid(IEnumerable<Rectangle> boxes, int weight = 1)
    {
        obstacles.AddRange(boxes.Select(x => new Obstacle { Box = Rectangle.Inflate(x, 6, 6), Weight = weight }));
    }

    // Lines from these boxes to the card should cross as few other boxes as possible.
    public void KeepLinesClear(IEnumerable<Rectangle> boxes)
    {
        linked.AddRange(boxes);
    }

    public Rectangle FindPlace(Size size, out double cost)
    {
        int[] tops = Positions(size.Height, screen.Height);
        int[] lefts = Positions(size.Width, screen.Width);
        var bestPlaces = new Rectangle[tops.Length];
        var bestCosts = new double[tops.Length];
        Parallel.For(0, tops.Length, row =>
        {
            bestCosts[row] = double.MaxValue;
            foreach (int left in lefts)
            {
                var place = new Rectangle(left, tops[row], size.Width, size.Height);
                double placeCost = CostOf(place);
                if (placeCost < bestCosts[row])
                {
                    placeCost += linked.Sum(x => CostOfLine(x, place));
                }
                if (placeCost < bestCosts[row])
                {
                    bestCosts[row] = placeCost;
                    bestPlaces[row] = place;
                }
            }
        });

        cost = bestCosts.Min();
        return bestPlaces[Array.IndexOf(bestCosts, cost)];
    }

    static int[] Positions(int length, int available)
    {
        var positions = new List<int>();
        for (int at = ScreenMargin; at + length <= available - ScreenMargin; at += Step)
        {
            positions.Add(at);
        }
        if (positions.Count == 0)
        {
            positions.Add(Math.Max(0, available - length));
        }
        return positions.ToArray();
    }

    double CostOf(Rectangle place)
    {
        Rectangle around = Rectangle.Inflate(chosen, 12, 12);
        double cost = CanCoverChosen ? 0 : CostOfCovering(place, around, CoveredChoice, 100);
        foreach (Obstacle obstacle in obstacles)
        {
            cost += obstacle.Weight * CostOfCovering(place, obstacle.Box, CoveredWord, 50);
        }

        double gapX = Math.Max(0, Math.Max(place.Left - around.Right, around.Left - place.Right));
        double gapY = Math.Max(0, Math.Max(place.Top - around.Bottom, around.Top - place.Bottom));
        return cost + Math.Sqrt(gapX * gapX + gapY * gapY) + 0.08 * Boxes.Distance(place, Boxes.Center(chosen));
    }

    // The real line goes around words, so every word on the straight way means a longer detour.
    double CostOfLine(Rectangle from, Rectangle place)
    {
        Point start = Boxes.Center(from);
        bool isAboveOrBelow = start.X > place.Left && start.X < place.Right;
        if (isAboveOrBelow)
        {
            return LineBesideCard;
        }
        int endX = start.X <= place.Left ? place.Left : place.Right;
        int endY = Math.Max(place.Top + 60, Math.Min(place.Bottom - 60, start.Y));
        return CrossedWord * obstacles.Count(x => x.Weight == 1 && !x.Box.Contains(start) && Crosses(x.Box, start, endX, endY));
    }

    static bool Crosses(Rectangle box, Point start, int endX, int endY)
    {
        int left = Math.Max(box.Left, Math.Min(start.X, endX));
        int right = Math.Min(box.Right, Math.Max(start.X, endX));
        if (left > right || start.X == endX)
        {
            return false;
        }
        double slope = (endY - start.Y) / (double)(endX - start.X);
        double a = start.Y + slope * (left - start.X);
        double b = start.Y + slope * (right - start.X);
        return Math.Max(a, b) >= box.Top && Math.Min(a, b) <= box.Bottom;
    }

    static double CostOfCovering(Rectangle place, Rectangle covered, double price, double pricePerPixel)
    {
        Rectangle shared = Rectangle.Intersect(place, covered);
        bool isCovered = shared.Width > 0 && shared.Height > 0;
        return isCovered ? price + pricePerPixel * shared.Width * shared.Height : 0;
    }
}
