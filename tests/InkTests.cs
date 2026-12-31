using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading.Tasks;

// A handwritten page: the recogniser has read it badly and has not noticed the third line at all.
static class InkTests
{
    const int LineDistance = 48;

    static readonly string[] Lines =
    {
        "Speak to the cook about bread",
        "before the lamb goes bad again",
        "took your dealer in their clutches",
        "and the patrons left last night",
        "tell nobody about this letter"
    };

    static void Main()
    {
        var words = new List<Rectangle[]>();
        using (var frame = new Bitmap(900, 420, PixelFormat.Format32bppRgb))
        using (var font = new Font("Comic Sans MS", 24, GraphicsUnit.Pixel))
        {
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.Wheat);
                for (int i = 0; i < Lines.Length; i++)
                {
                    words.Add(DrawLine(g, Lines[i], font, 60 + i * LineDistance));
                }
            }

            var vocabulary = new Vocabulary();
            var noticed = words.Where((x, i) => i != 2).Select(x => BadlyRead(x, vocabulary)).ToList();
            noticed.Add(TornScrap(words[1][3], vocabulary));
            using (var filters = new PixelFilters(frame, new ParallelOptions()))
            {
                List<TextRow> found = new InkWords(filters, vocabulary).Complete(noticed);
                Check("the missed line is found", found.Count == Lines.Length);
                List<Rectangle> boxes = found.SelectMany(x => x.Words).Select(x => x.Box).ToList();
                Check("every word has one box", boxes.Count == words.Sum(x => x.Length)
                    && words.SelectMany(x => x).All(x => boxes.Count(box => box.Contains(Boxes.Center(x))) == 1));
                Check("bad readings are thrown away", found.All(row => row.Words.All(x => x.Text == "")));
            }
        }
    }

    static Rectangle[] DrawLine(Graphics g, string line, Font font, int y)
    {
        int x = 60;
        var boxes = new List<Rectangle>();
        foreach (string word in line.Split(' '))
        {
            int width = (int)g.MeasureString(word, font, 900, StringFormat.GenericTypographic).Width;
            g.DrawString(word, font, Brushes.Black, x, y, StringFormat.GenericTypographic);
            boxes.Add(new Rectangle(x, y + 6, width, 24));
            x += width + 14;
        }
        return boxes.ToArray();
    }

    // Every second word is lost, the others are nonsense.
    static TextRow BadlyRead(Rectangle[] line, Vocabulary vocabulary)
    {
        var words = line.Where((x, i) => i % 2 == 0).Select(x => new Word { Text = "xqzv", Box = x });
        return new TextRow(words.ToList(), vocabulary);
    }

    // A low piece of a word, read as a line of its own.
    static TextRow TornScrap(Rectangle word, Vocabulary vocabulary)
    {
        var box = new Rectangle(word.X, word.Y + 7, word.Width / 2, 12);
        return new TextRow(new List<Word> { new Word { Text = "xq", Box = box } }, vocabulary);
    }

    static void Check(string what, bool isRight)
    {
        Console.WriteLine(what + " " + isRight);
        if (!isRight) Environment.Exit(1);
    }
}

// The real one belongs to the program.
static class Log
{
    public static void Write(string line) { Console.WriteLine(line); }
}
