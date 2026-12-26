using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

// Finds English words on a game frame.
// The frame is read in several ways at once, and the most sensible reading of every line wins.
class TextRecognizer
{
    const int RowsToReread = 4;
    const float WidestReread = 9000f;

    readonly string language;
    readonly Func<bool> isNeeded;
    readonly SemaphoreSlim lanes;
    readonly Vocabulary vocabulary = new Vocabulary();

    // Recognition stops as soon as it is no longer needed: the game needs the processor.
    public TextRecognizer(string language, int threads, Func<bool> isNeeded)
    {
        this.language = language;
        this.isNeeded = isNeeded;
        lanes = new SemaphoreSlim(threads);
    }

    public List<Word> Read(Bitmap frame)
    {
        var whole = new Rectangle(Point.Empty, frame.Size);
        var filters = new PixelFilters(frame);
        StopIfCancelled();

        using (var plain = frame.Clone(whole, PixelFormat.Format32bppRgb))
        using (var bright = filters.BrightLetters())
        using (var dark = filters.DarkLetters())
        using (var white = filters.WhiteLetters())
        {
            var passes = ReadWholeAndInBands(plain, bright, dark, white);
            vocabulary.LearnNames(passes);

            var rows = passes.SelectMany(x => x).ToList();
            rows.AddRange(ReadDoubtfulLarger(Best(rows), plain, bright, white));

            var best = Best(Best(rows).Select(x => x.Score > 0 ? Repair(x, rows) : x));
            best.ForEach(x => JoinTornCapitals(x.Words));
            return NumberLines(best);
        }
    }

    // ----- passes -----

    List<List<TextRow>> ReadWholeAndInBands(Bitmap plain, Bitmap bright, Bitmap dark, Bitmap white)
    {
        var whole = new Rectangle(Point.Empty, plain.Size);
        float scale = whole.Width <= 2560 ? 2f : 1f;
        var tasks = new List<Task<List<TextRow>>>
        {
            Start(plain, whole, scale, false),
            Start(bright, whole, scale, true),
            Start(dark, whole, scale, true),
            Start(white, whole, scale, true)
        };

        int bandHeight = whole.Height * 2 / 5;
        for (int i = 0; i < 3; i++)
        {
            var band = new Rectangle(0, (whole.Height - bandHeight) * i / 2, whole.Width, bandHeight);
            tasks.Add(Start(bright, band, scale * 1.25f, true));
            tasks.Add(Start(white, band, scale * 1.25f, true));
        }
        return WaitFor(tasks);
    }

    // The largest rows go first, those with strange words count three times.
    IEnumerable<TextRow> ReadDoubtfulLarger(List<TextRow> rows, Bitmap plain, Bitmap bright, Bitmap white)
    {
        var chosen = rows
            .Where(x => x.Box.Height >= 8 && x.Box.Width >= 30 && x.Words.Any(IsLongAndValid))
            .OrderByDescending(x => x.Box.Width * x.Box.Height * (HasStrangeWord(x) ? 3 : 1))
            .Take(RowsToReread)
            .ToList();

        var whole = new Rectangle(Point.Empty, plain.Size);
        var tasks = new List<Task<List<TextRow>>>();
        foreach (var row in chosen)
        {
            var around = Rectangle.Inflate(row.Box, row.Box.Height * 12, row.Box.Height * 2 / 3);
            var area = Rectangle.Intersect(around, whole);
            float scale = Math.Min(3f, WidestReread / area.Width);
            tasks.Add(Start(plain, area, scale, false));
            tasks.Add(Start(bright, area, scale, true));
            tasks.Add(Start(white, area, scale, true));
        }
        return WaitFor(tasks).SelectMany(x => x);
    }

    Task<List<TextRow>> Start(Bitmap picture, Rectangle area, float scale, bool isGray)
    {
        // A bitmap cannot be shared between threads, so every pass gets its own piece.
        Bitmap piece = picture.Clone(area, picture.PixelFormat);
        return Task.Run(() =>
        {
            using (piece)
            {
                lanes.Wait();
                try
                {
                    StopIfCancelled();
                    var lines = WindowsOcr.Read(piece, scale, language, isGray, StopIfCancelled);
                    lines.SelectMany(x => x).ToList().ForEach(x => x.Box.Offset(area.Location));
                    return lines.Select(x => new TextRow(x, vocabulary)).ToList();
                }
                finally
                {
                    lanes.Release();
                }
            }
        });
    }

    static List<List<TextRow>> WaitFor(List<Task<List<TextRow>>> tasks)
    {
        Task.WaitAll(tasks.ToArray());
        return tasks.Select(x => x.Result).ToList();
    }

    void StopIfCancelled()
    {
        if (!isNeeded())
        {
            throw new OperationCanceledException();
        }
    }

    // ----- choosing the best reading -----

    static List<TextRow> Best(IEnumerable<TextRow> rows)
    {
        var best = new List<TextRow>();
        foreach (var row in rows.OrderByDescending(x => x.Score))
        {
            if (!best.Any(x => x.Overlaps(row)))
            {
                best.Add(row);
            }
        }
        return best;
    }

    // Replaces strange words with what another pass has read in the same place.
    TextRow Repair(TextRow row, List<TextRow> allRows)
    {
        var words = new List<Word>();
        foreach (var word in row.Words)
        {
            if (!vocabulary.IsValid(word.Text))
            {
                words.AddRange(BetterReading(word, row, allRows, words) ?? new List<Word> { word });
            }
            else if (!IsTaken(word, words))
            {
                words.Add(word);
            }
        }

        AddMissedEnds(row, allRows, words);
        return new TextRow(words.OrderBy(x => x.Box.X).ToList(), vocabulary);
    }

    List<Word> BetterReading(Word word, TextRow row, List<TextRow> allRows, List<Word> taken)
    {
        List<Word> best = null;
        double bestScore = vocabulary.Score(new[] { word });
        foreach (var other in allRows.Where(x => x != row && x.Overlaps(row)))
        {
            var candidate = other.Words.Where(x => TextRow.IsSamePlace(x.Box, word.Box)).ToList();
            if (candidate.Count == 0 || candidate.Any(x => IsTaken(x, taken)))
            {
                continue;
            }

            // A sensible row makes its words a little more trustworthy.
            double score = vocabulary.Score(candidate) + 0.05 * Math.Min(20, other.Score / 5);
            if (score > bestScore)
            {
                bestScore = score;
                best = candidate;
            }
        }
        return best;
    }

    // Words at the ends of the line that this pass has not seen.
    void AddMissedEnds(TextRow row, List<TextRow> allRows, List<Word> words)
    {
        int height = row.Box.Height;
        int middle = row.Box.Y + height / 2;
        int reach = height * 12;
        foreach (var other in allRows.OrderByDescending(x => x.Score).TakeWhile(x => x.Score > 6))
        {
            foreach (var word in other.Words)
            {
                bool isOnThisLine = Math.Abs(word.Box.Y + word.Box.Height / 2 - middle) < height / 2;
                bool isSimilarSize = word.Box.Height < height * 1.6;
                bool isNear = word.Box.Right > row.Box.Left - reach && word.Box.Left < row.Box.Right + reach;
                if (isOnThisLine && isSimilarSize && isNear && vocabulary.IsValid(word.Text) && !IsTaken(word, words))
                {
                    words.Add(word);
                }
            }
        }
    }

    static bool IsTaken(Word word, List<Word> taken)
    {
        return taken.Any(x => TextRow.IsSamePlace(x.Box, word.Box));
    }

    bool IsLongAndValid(Word word)
    {
        return Vocabulary.Core(word.Text).Length > 2 && vocabulary.IsValid(word.Text);
    }

    bool HasStrangeWord(TextRow row)
    {
        return row.Words.Any(x => !vocabulary.IsValid(x.Text));
    }

    // ----- finishing touches -----

    // "Y harnam" becomes "Yharnam".
    static void JoinTornCapitals(List<Word> words)
    {
        for (int i = 0; i + 1 < words.Count; i++)
        {
            Word capital = words[i];
            Word rest = words[i + 1];
            if (IsTornCapital(capital, rest))
            {
                words[i] = new Word { Text = capital.Text + rest.Text, Box = Rectangle.Union(capital.Box, rest.Box) };
                words.RemoveAt(i + 1);
            }
        }
    }

    static bool IsTornCapital(Word capital, Word rest)
    {
        bool isLoneLetter = capital.Text.Length == 1 && char.IsUpper(capital.Text[0]);
        bool isWordItself = capital.Text == "I" || capital.Text == "A";
        if (!isLoneLetter || isWordItself)
        {
            return false;
        }

        string core = Vocabulary.Core(rest.Text);
        bool isClose = rest.Box.X - capital.Box.Right <= rest.Box.Height * 0.35;
        return isClose && core.Length >= 3 && char.IsLower(rest.Text[0]) && !SpellChecker.IsWord(core);
    }

    List<Word> NumberLines(List<TextRow> rows)
    {
        var words = new List<Word>();
        int line = 0;
        foreach (var row in rows.Where(LooksLikeText).OrderBy(x => x.Box.Y))
        {
            foreach (var word in row.Words.SelectMany(vocabulary.Unglue))
            {
                word.Line = line;
                words.Add(word);
            }
            line++;
        }
        return words;
    }

    static bool LooksLikeText(TextRow row)
    {
        return row.Score > 0 || row.Words.Any(x => Vocabulary.Core(x.Text).Count(char.IsLetter) >= 3);
    }
}
