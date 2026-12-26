using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Decides whether a reading looks like real text: dictionary words, numbers and names from the game.
class Vocabulary
{
    static readonly char[] Punctuation = " .,!?:;\"'“”‘…-–—()[]*•".ToCharArray();

    HashSet<string> names = new HashSet<string>();

    // The word without the punctuation around it.
    public static string Core(string text)
    {
        return text.Replace('’', '\'').Trim(Punctuation);
    }

    public bool IsValid(string text)
    {
        string core = Core(text);
        if (core.Length == 0)
        {
            return false;
        }
        if (names.Contains(core) || core.All(x => char.IsDigit(x) || x == ',' || x == '.'))
        {
            return true;
        }
        if (core.Length == 1)
        {
            return core == "I" || core == "a" || core == "A";
        }
        return core.All(IsEnglishLetter) && SpellChecker.IsWord(core);
    }

    // Long valid words are worth more, nonsense costs points.
    public double Score(IEnumerable<Word> words)
    {
        double score = 0;
        foreach (var word in words)
        {
            int length = Core(word.Text).Length;
            score += IsValid(word.Text) ? length + 1.0 : -0.6 * Math.Max(1, length);
        }
        return score;
    }

    // Names such as Hintertomb or Yharnam are not in the dictionary.
    // If several passes read the same word in the same place, it is trusted.
    public void LearnNames(List<List<TextRow>> passes)
    {
        var candidates = passes.SelectMany(x => x).SelectMany(x => x.Words)
            .Select(x => new { Text = Core(x.Text), x.Box })
            .Where(x => LooksLikeName(x.Text))
            .GroupBy(x => x.Text, x => x.Box);

        var learned = new HashSet<string>();
        foreach (var candidate in candidates)
        {
            bool isCapitalised = char.IsUpper(candidate.Key[0]);
            int needed = isCapitalised ? 2 : 3;
            bool isConfirmed = candidate.Any(a => candidate.Count(b => TextRow.IsSamePlace(a, b)) >= needed);
            if (isConfirmed && (isCapitalised || Split(candidate.Key, 3) == null))
            {
                learned.Add(candidate.Key);
            }
        }

        names = learned;
        foreach (var row in passes.SelectMany(x => x))
        {
            row.Score = Score(row.Words);
        }
    }

    // "offcuttingjobs" becomes "off cutting jobs" if every part is a word.
    public IEnumerable<Word> Unglue(Word word)
    {
        var alone = new[] { word };
        string core = Core(word.Text);
        bool isPlainWord = core.All(char.IsLetter) && !core.Skip(1).Any(char.IsUpper);
        if (core.Length < 7 || IsValid(word.Text) || !isPlainWord)
        {
            return alone;
        }

        var parts = Split(word.Text, 3);
        if (parts == null || parts.Count < 2 || parts.Any(x => Core(x).Length < 3))
        {
            return alone;
        }

        var result = new List<Word>();
        int position = 0;
        foreach (string part in parts)
        {
            int left = word.Box.X + word.Box.Width * position / word.Text.Length;
            int width = word.Box.Width * part.Length / word.Text.Length;
            result.Add(new Word { Text = part, Box = new Rectangle(left, word.Box.Y, width, word.Box.Height) });
            position += part.Length;
        }
        return result;
    }

    // Splits a text into valid words, the longest first. Returns null if that is impossible.
    List<string> Split(string text, int maxParts)
    {
        if (IsValid(text))
        {
            return new List<string> { text };
        }
        if (maxParts <= 1)
        {
            return null;
        }

        for (int i = text.Length - 2; i >= 2; i--)
        {
            string first = text.Substring(0, i);
            var rest = IsValid(first) ? Split(text.Substring(i), maxParts - 1) : null;
            if (rest != null)
            {
                rest.Insert(0, first);
                return rest;
            }
        }
        return null;
    }

    bool LooksLikeName(string text)
    {
        return text.Length >= 4
            && text.All(IsEnglishLetter)
            && !text.Skip(1).Any(char.IsUpper)
            && text.ToLowerInvariant().IndexOfAny("aeiouy".ToCharArray()) >= 0
            && !IsValid(text);
    }

    static bool IsEnglishLetter(char x)
    {
        return x < 128 && (char.IsLetter(x) || x == '\'' || x == '-');
    }
}
