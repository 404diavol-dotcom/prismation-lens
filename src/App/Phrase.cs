using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

// Chosen words that belong together and get one translation.
class Phrase
{
    public readonly string Text;
    public readonly Rectangle Area;

    // One box for every line of the phrase.
    public readonly Rectangle[] Rows;

    readonly string letters;

    Phrase(List<Word> words)
    {
        Text = string.Join(" ", words.Select(x => x.Text));
        Area = Boxes.Around(words);
        Rows = words.GroupBy(x => x.Line).Select(x => Boxes.Around(x)).ToArray();
        letters = LettersOf(Text);
    }

    // A frame drawn by hand around something that was not recognised.
    public Phrase(Rectangle frame)
    {
        Text = letters = "";
        Area = frame;
        Rows = new[] { frame };
    }

    // Neighbours make one phrase, scattered words are translated one by one.
    public static List<Phrase> Split(List<Word> chosen, List<Word> all)
    {
        var groups = new List<List<Word>>();
        int previous = -1;
        foreach (int index in chosen.Select(x => all.IndexOf(x)).OrderBy(x => x))
        {
            bool isNext = groups.Count > 0 && index == previous + 1;
            if (isNext && AreTogether(all[previous], all[index]))
            {
                groups[groups.Count - 1].Add(all[index]);
            }
            else
            {
                groups.Add(new List<Word> { all[index] });
            }
            previous = index;
        }
        return groups.Select(x => new Phrase(x)).ToList();
    }

    static bool AreTogether(Word a, Word b)
    {
        int height = Math.Max(a.Box.Height, b.Box.Height);
        if (a.Line == b.Line)
        {
            return b.Box.X - a.Box.Right < 2.5 * height;
        }
        // A line break inside a sentence, but not the next item of a menu.
        return b.Box.X < a.Box.X && b.Box.Y > a.Box.Y && b.Box.Y - a.Box.Y < 1.5 * height;
    }

    // Gemini may write "Vile [vaɪl]" or add an ending, so only the beginning is compared.
    public bool IsTranslatedAs(string answerWord)
    {
        string answer = LettersOf(answerWord.Split('[')[0]);
        return letters != "" && answer != ""
            && (answer.StartsWith(letters, StringComparison.Ordinal) || letters.StartsWith(answer, StringComparison.Ordinal));
    }

    static string LettersOf(string text)
    {
        return new string(text.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
    }
}
