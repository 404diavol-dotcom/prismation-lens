using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Finds words by their ink, for fonts the recogniser cannot read, such as handwriting.
// Such words have no text: Gemini reads them from the picture.
class InkWords
{
    // Sizes are shares of the height of the line.
    const double RowGap = 3;
    const double NextWord = 2;
    const double SmallestGap = 0.12, UsualGap = 0.3, WidestGap = 0.6;
    const double PartsOfWord = 0.3;    // shapes that share so much are one word
    const double LowestWord = 0.35, WidestWord = 14, UsualWord = 1.5, ShortestLine = 3;

    const int SentenceLength = 5;
    const int FewestBadSentences = 2;
    const double HandwrittenShare = 0.45;
    const int SmallestLetters = 14;
    const double GoodReading = 0.7;
    const double SolidShape = 0.65;

    readonly PixelFilters filters;
    readonly InkSheet dark, bright;
    readonly Vocabulary vocabulary;

    public InkWords(PixelFilters filters, Vocabulary vocabulary)
    {
        this.filters = filters;
        dark = new InkSheet(filters.Dark);
        bright = new InkSheet(filters.Bright);
        this.vocabulary = vocabulary;
    }

    // Ordinary text stays as it was read: extra shapes beside it are icons more often than words.
    public List<TextRow> Complete(List<TextRow> rows)
    {
        List<List<Word>> lines = Lines(rows);
        if (lines.Count == 0)
        {
            return rows;
        }
        int usualHeight = TextLine.Median(lines.Select(TextLine.HeightOf));
        Dictionary<List<Word>, List<Rectangle>> shapes = lines.ToDictionary(x => x, x => ShapesOf(x, usualHeight));
        List<List<Word>> badLines = lines.Where(x => IsBadlyRead(x, shapes[x])).ToList();
        List<List<Word>> badSentences = badLines.Where(x => LooksLikeSentence(shapes[x], usualHeight)).ToList();
        int wordsOnPage = lines.Sum(x => Math.Max(x.Count, shapes[x].Count));
        bool isHandwriting = badSentences.Count >= FewestBadSentences
            && badSentences.Sum(x => shapes[x].Count) > HandwrittenShare * wordsOnPage;
        if (!isHandwriting)
        {
            return rows;
        }

        List<List<Word>> complete = WithoutRepeats(lines
            .OrderByDescending(x => x.Sum(word => word.Box.Width))
            .Select(x => badLines.Contains(x) ? Whole(shapes[x], x).Select(Unread).ToList() : WithMissed(x, shapes[x])));
        AddMissedLines(complete);
        return complete.Select(x => new TextRow(x, vocabulary)).ToList();
    }

    // Two pieces of one torn line both grow into the whole line: the words of the longer piece stay.
    static List<List<Word>> WithoutRepeats(IEnumerable<List<Word>> lines)
    {
        var kept = new List<List<Word>>();
        foreach (List<Word> line in lines)
        {
            List<Word> words = line.Where(word => !kept.Any(other => other.Any(x => IsRepeat(x.Box, word.Box)))).ToList();
            if (words.Count > 0)
            {
                kept.Add(words);
            }
        }
        return kept;
    }

    static bool IsRepeat(Rectangle a, Rectangle b)
    {
        return HasMostOf(a, b) || HasMostOf(b, a);
    }

    // A found line shows where the next one may be.
    void AddMissedLines(List<List<Word>> lines)
    {
        List<Word> found;
        do
        {
            found = LinePlace.WithoutLine(lines).Select(x => ReadPlace(x, lines)).FirstOrDefault(x => x != null);
            if (found != null)
            {
                lines.Add(found);
            }
        }
        while (found != null);
    }

    // Returns null if there is no text.
    List<Word> ReadPlace(LinePlace place, List<List<Word>> lines)
    {
        InkSheet sheet = SheetOf(place.Neighbour);
        var ends = new Range(Boxes.Around(place.Neighbour));
        int height = TextLine.HeightOf(place.Neighbour);
        List<Word> words = ShapesNear(sheet, ends, place.Middle, height)
            .Where(shape => !lines.Any(line => line.Any(x => HasMostOf(x.Box, shape))))
            .Select(Unread)
            .ToList();
        return words.Sum(x => x.Box.Width) > ShortestLine * height ? words : null;
    }

    static List<Word> WithMissed(List<Word> read, List<Rectangle> shapes)
    {
        var ends = new Range(Boxes.Around(read));
        return read.Concat(Missed(read, shapes).Where(ends.Contains).Select(Unread)).OrderBy(x => x.Box.X).ToList();
    }

    bool IsBadlyRead(List<Word> read, List<Rectangle> shapes)
    {
        // Counted by width: an icon is not worth a word.
        int valid = read.Where(x => vocabulary.IsValid(x.Text)).Sum(x => x.Box.Width);
        int all = read.Sum(x => x.Box.Width) + Missed(read, shapes).Sum(x => x.Width);
        return shapes.Count > 0 && valid < GoodReading * all;
    }

    static bool LooksLikeSentence(List<Rectangle> shapes, int height)
    {
        return shapes.Count >= SentenceLength && shapes.Average(x => x.Width) > UsualWord * height;
    }

    static IEnumerable<Rectangle> Missed(List<Word> read, List<Rectangle> shapes)
    {
        return shapes.Where(shape => !read.Any(x => TextRow.IsSamePlace(x.Box, shape)));
    }

    List<Rectangle> ShapesOf(List<Word> read, int usualHeight)
    {
        int height = TextLine.HeightOf(read);
        bool hasOnlyLowWords = height < usualHeight && height * 5 > usualHeight * 2;
        if (hasOnlyLowWords)
        {
            height = usualHeight;
        }
        if (height < SmallestLetters)
        {
            return new List<Rectangle>();
        }
        return ShapesNear(SheetOf(read), new Range(Boxes.Around(read)), TextLine.MiddleOf(read), height);
    }

    // Tails of letters reach into the next line, so a small common part means nothing.
    static bool HasMostOf(Rectangle box, Rectangle shape)
    {
        Rectangle common = Rectangle.Intersect(box, shape);
        return common.Width * common.Height * 2 > shape.Width * shape.Height;
    }

    // Even the sensible words of a badly read line are often wrong: "well" is read as "Dell".
    // They only show which wide letters belong to one word.
    List<Rectangle> Whole(List<Rectangle> shapes, List<Word> read)
    {
        List<Word> sensible = read.Where(x => Vocabulary.Core(x.Text).Length > 2 && vocabulary.IsValid(x.Text)).ToList();
        return shapes
            .GroupBy(shape => (object)sensible.FirstOrDefault(x => TextRow.IsSamePlace(x.Box, shape)) ?? shape)
            .Select(Boxes.Around)
            .ToList();
    }

    static Word Unread(Rectangle shape)
    {
        return new Word { Text = "", Box = shape };
    }

    // On the wrong sheet the holes inside letters look like ink.
    InkSheet SheetOf(List<Word> words)
    {
        return words.Count(x => filters.IsDarkText(x.Box)) * 2 > words.Count ? dark : bright;
    }

    // ----- lines -----

    // The recogniser often tears one line into several rows.
    static List<List<Word>> Lines(IEnumerable<TextRow> rows)
    {
        var lines = new List<List<Word>>();
        foreach (TextRow row in rows.OrderBy(x => x.Box.X))
        {
            List<Word> line = lines.FirstOrDefault(x => Continues(x, row.Words));
            if (line == null)
            {
                lines.Add(line = new List<Word>());
            }
            line.AddRange(row.Words);
        }
        return lines;
    }

    static bool Continues(List<Word> line, List<Word> next)
    {
        int lower = Math.Min(TextLine.HeightOf(line), TextLine.HeightOf(next)), higher = Math.Max(TextLine.HeightOf(line), TextLine.HeightOf(next));
        bool isLevel = Math.Abs(TextLine.MiddleOf(line) - TextLine.MiddleOf(next)) < 0.35 * lower;
        int gap = Boxes.Around(next).Left - Boxes.Around(line).Right;
        return isLevel && higher < 1.6 * lower && gap < RowGap * lower;
    }

    // ----- shapes of words -----

    // The words between the ends of the line, and beyond them while they follow closely.
    static List<Rectangle> ShapesNear(InkSheet sheet, Range ends, int expectedMiddle, int height)
    {
        int middle = sheet.InkiestMiddle(ends, expectedMiddle, height);
        // Tails of the neighbouring lines do not reach the middle of this one.
        List<Range> strokes = sheet.Strokes(middle - height / 5, middle + height / 5);
        double wordGap = WordGap(strokes.Where(ends.Touches).ToList(), height);
        List<Range> wide = Join(strokes, wordGap).Select(x => sheet.Widen(x, middle, height)).ToList();
        List<Rectangle> words = Join(wide, -PartsOfWord * height)
            .Select(x => sheet.Tight(x, middle, height))
            .Where(x => LooksLikeWord(sheet, x, height))
            .ToList();

        int first = words.FindIndex(x => ends.Touches(new Range(x)));
        int last = words.FindLastIndex(x => ends.Touches(new Range(x)));
        if (first < 0)
        {
            return new List<Rectangle>();
        }
        while (first > 0 && words[first].Left - words[first - 1].Right < NextWord * height) first--;
        while (last < words.Count - 1 && words[last + 1].Left - words[last].Right < NextWord * height) last++;
        return words.GetRange(first, last - first + 1);
    }

    static bool LooksLikeWord(InkSheet sheet, Rectangle shape, int height)
    {
        return shape.Height >= LowestWord * height
            && shape.Width <= WidestWord * height
            && sheet.InkIn(shape) < SolidShape;
    }

    static List<Range> Join(List<Range> strokes, double gap)
    {
        var joined = new List<Range>();
        foreach (Range stroke in strokes)
        {
            if (joined.Count > 0 && stroke.Left - joined.Last().Right < gap)
            {
                joined.Last().Right = Math.Max(joined.Last().Right, stroke.Right);
            }
            else
            {
                joined.Add(new Range(stroke.Left, stroke.Right));
            }
        }
        return joined;
    }

    // Gaps between words are clearly wider than gaps between letters: the border is the largest jump between them.
    static double WordGap(List<Range> strokes, int height)
    {
        List<double> gaps = strokes.Zip(strokes.Skip(1), (a, b) => (double)(b.Left - a.Right) / height).OrderBy(x => x).ToList();
        double border = UsualGap, largestJump = 0;
        for (int i = 0; i + 1 < gaps.Count; i++)
        {
            double middle = (gaps[i] + gaps[i + 1]) / 2;
            double jump = gaps[i + 1] - gaps[i];
            if (middle > SmallestGap && middle < WidestGap && jump > largestJump)
            {
                border = middle;
                largestJump = jump;
            }
        }
        return border * height;
    }
}
