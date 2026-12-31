using System;
using System.Collections.Generic;
using System.Linq;

// Where a page of handwriting should have one more line, although the recogniser has not noticed it.
class LinePlace
{
    const int FewestLines = 3;

    public List<Word> Neighbour;
    public int Middle;

    // Lines of a page stand at equal distances, so the place above and below each of them are known.
    // Paragraphs may have an empty line between them.
    public static List<LinePlace> WithoutLine(List<List<Word>> lines)
    {
        List<List<Word>> page = lines.Where(line => line.Any(x => x.Text == "")).ToList();
        if (page.Count < FewestLines)
        {
            return new List<LinePlace>();
        }

        return page
            .SelectMany(line => PlacesBeside(line, DistanceNear(line, page), lines))
            .ToList();
    }

    static IEnumerable<LinePlace> PlacesBeside(List<Word> line, int distance, List<List<Word>> lines)
    {
        return new[] { -1, 1, -2, 2 }
            .Where(step => distance > 0)
            .Select(step => new LinePlace { Neighbour = line, Middle = TextLine.MiddleOf(line) + step * distance })
            .Where(place => !lines.Any(x => IsTaken(place, x, distance)));
    }

    // The distance between lines with letters of this size, 0 if there is only one.
    // Larger distances have an empty or a missed line inside.
    static int DistanceNear(List<Word> line, List<List<Word>> page)
    {
        int height = TextLine.HeightOf(line);
        return page
            .Where(x => Math.Abs(TextLine.HeightOf(x) - height) < 0.3 * height)
            .Select(x => DistanceToNext(x, page))
            .Where(x => x > 0)
            .DefaultIfEmpty(0)
            .Min();
    }

    static int DistanceToNext(List<Word> line, List<List<Word>> page)
    {
        int middle = TextLine.MiddleOf(line);
        return page
            .Where(x => TextLine.MiddleOf(x) > middle + 0.8 * TextLine.HeightOf(line) && AreOneAboveAnother(line, x))
            .Select(x => TextLine.MiddleOf(x) - middle)
            .DefaultIfEmpty(0)
            .Min();
    }

    static bool IsTaken(LinePlace place, List<Word> line, int distance)
    {
        // The tail of a letter from the line above is sometimes read as a line too.
        bool isScrap = Boxes.Around(line).Width < distance / 2;
        return !isScrap && Math.Abs(TextLine.MiddleOf(line) - place.Middle) < 0.6 * distance && AreOneAboveAnother(place.Neighbour, line);
    }

    static bool AreOneAboveAnother(List<Word> a, List<Word> b)
    {
        return new Range(Boxes.Around(a)).Touches(new Range(Boxes.Around(b)));
    }
}
