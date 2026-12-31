using System.Drawing;
using System.Linq;

// A word on the screen and its translation on the card share a number and a colour.
static class PairColors
{
    const int MostNumbers = 60;

    // Neighbours are easy to tell apart, and a dark number is readable on each of them.
    static readonly Color[] Colors =
    {
        Color.FromArgb(92, 200, 222),
        Color.FromArgb(244, 166, 92),
        Color.FromArgb(178, 152, 244),
        Color.FromArgb(132, 210, 142),
        Color.FromArgb(242, 136, 160),
        Color.FromArgb(238, 214, 104),
        Color.FromArgb(124, 166, 246)
    };

    public static Color Of(int number)
    {
        return Colors[(number - 1) % Colors.Length];
    }

    // The same colours for the page, see card.css.
    public static string ForPage()
    {
        return string.Concat(Enumerable.Range(1, MostNumbers)
            .Select(x => "[data-number='" + x + "'] { --pair: " + ColorTranslator.ToHtml(Of(x)) + "; }\n"));
    }
}
