using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

// Text like "[Esc] back to game": the part in brackets is drawn as a key.
static class KeyHints
{
    const int KeyPadding = 7;
    const int KeyMargin = 4;

    static readonly StringFormat Format = new StringFormat(StringFormat.GenericTypographic)
    {
        FormatFlags = StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap,
        LineAlignment = StringAlignment.Center
    };

    struct Part
    {
        public string Text;
        public bool IsKey;
        public Font Font;
        public float Width;
    }

    public static float Measure(Graphics g, string text, float size)
    {
        return Split(g, text, size).Sum(x => x.Width);
    }

    public static void Draw(Graphics g, string text, Rectangle box, float size)
    {
        List<Part> parts = Split(g, text, size);
        float x = box.X + (box.Width - parts.Sum(p => p.Width)) / 2;
        float middle = box.Y + box.Height / 2f;
        using (var halo = new SolidBrush(Theme.Black(110)))
        using (var shadow = new SolidBrush(Theme.Black(195)))
        using (var brush = new SolidBrush(Theme.Text))
        {
            foreach (Part part in parts)
            {
                if (part.IsKey)
                {
                    float keyWidth = part.Width - KeyMargin;
                    Theme.FillRound(g, new RectangleF(x, middle - 12, keyWidth, 24), 12, Theme.Black(95));
                    Theme.OutlineRound(g, new RectangleF(x, middle - 12, keyWidth, 24), 12, Theme.White(75));
                    var r = new RectangleF(x + KeyPadding, middle - 13, keyWidth, 26);
                    g.DrawString(part.Text, part.Font, shadow, new RectangleF(r.X, r.Y + 1, r.Width, r.Height), Format);
                    g.DrawString(part.Text, part.Font, brush, r, Format);
                }
                else
                {
                    var r = new RectangleF(x, middle - 14, part.Width + 4, 28);
                    g.DrawString(part.Text, part.Font, halo, new RectangleF(r.X - 1, r.Y, r.Width, r.Height), Format);
                    g.DrawString(part.Text, part.Font, halo, new RectangleF(r.X + 1, r.Y, r.Width, r.Height), Format);
                    g.DrawString(part.Text, part.Font, shadow, new RectangleF(r.X, r.Y + 1, r.Width, r.Height), Format);
                    g.DrawString(part.Text, part.Font, brush, r, Format);
                }
                x += part.Width;
            }
        }
    }

    static List<Part> Split(Graphics g, string text, float size)
    {
        var parts = new List<Part>();
        foreach (string piece in Regex.Split(text, @"(\[[^\]]+\])").Where(x => x != ""))
        {
            bool isKey = piece[0] == '[';
            var part = new Part
            {
                Text = piece.Trim('[', ']'),
                IsKey = isKey,
                Font = isKey ? Theme.StrongFont(size - 2) : Theme.TextFont(size)
            };
            part.Width = g.MeasureString(part.Text, part.Font, 4000, Format).Width;
            if (isKey)
            {
                part.Width += 2 * KeyPadding + KeyMargin;
            }
            parts.Add(part);
        }
        return parts;
    }
}
