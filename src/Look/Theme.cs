using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

// Colours, fonts and small drawing helpers shared by every window.
static class Theme
{
    public static readonly Color Panel = Gray(26);
    public static readonly Color Text = Gray(252);
    public static readonly Color SoftText = Gray(224);

    // Semibold text strokes stay crisp and legible over live refractive glass (matching Hybrid 6.7 game-mode typography).
    static readonly string TextFamily = FirstInstalled("Segoe UI Semibold", "Segoe UI Variable Text Semibold", "Segoe UI");
    static readonly string StrongFamily = FirstInstalled("Segoe UI Variable Display Semib", "Segoe UI Semibold", "Segoe UI");
    static readonly Dictionary<float, Font> TextFonts = new Dictionary<float, Font>();
    static readonly Dictionary<float, Font> StrongFonts = new Dictionary<float, Font>();

    static readonly Color[] RainbowColors =
    {
        Color.FromArgb(232, 58, 52),
        Color.FromArgb(242, 148, 46),
        Color.FromArgb(240, 226, 72),
        Color.FromArgb(80, 205, 98),
        Color.FromArgb(54, 146, 232),
        Color.FromArgb(118, 70, 228)
    };

    // ----- colours -----

    public static Color Gray(int level)
    {
        return Color.FromArgb(level, level, level);
    }

    public static Color White(int alpha)
    {
        return Color.FromArgb(alpha, 255, 255, 255);
    }

    public static Color Black(int alpha)
    {
        return Color.FromArgb(alpha, 0, 0, 0);
    }

    // ----- fonts -----

    public static Font TextFont(float pixels)
    {
        return Cached(TextFonts, TextFamily, pixels);
    }

    public static Font StrongFont(float pixels)
    {
        return Cached(StrongFonts, StrongFamily, pixels);
    }

    static Font Cached(Dictionary<float, Font> fonts, string family, float pixels)
    {
        Font font;
        if (!fonts.TryGetValue(pixels, out font))
        {
            font = new Font(family, pixels, GraphicsUnit.Pixel);
            fonts[pixels] = font;
        }
        return font;
    }

    internal static string FirstInstalled(params string[] families)
    {
        foreach (string name in families)
        {
            try
            {
                using (new FontFamily(name))
                {
                    return name;
                }
            }
            catch (ArgumentException)
            {
                // Not installed, try the next one.
            }
        }
        return FontFamily.GenericSansSerif.Name;
    }

    // ----- drawing -----

    public static void Smooth(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    // Keep every pixel touched by the arc. A Windows region is binary,
    // so only the shader decides how much of a boundary pixel is glass.
    public static Region GlassRegion(Size size, int radius)
    {
        int r = Math.Min(radius, Math.Min(size.Width, size.Height) / 2);
        using (var path = new GraphicsPath(FillMode.Winding))
        {
            for (int y = 0; y < r; ++y)
            {
                int dy = r - y - 1;
                int x = r - (int)Math.Ceiling(Math.Sqrt(r * r - dy * dy));
                int width = size.Width - 2 * x;
                path.AddRectangle(new Rectangle(x, y, width, 1));
                path.AddRectangle(new Rectangle(x, size.Height - 1 - y, width, 1));
            }
            if (size.Height > 2 * r)
                path.AddRectangle(new Rectangle(0, r, size.Width, size.Height - 2 * r));
            return new Region(path);
        }
    }

    public static GraphicsPath RoundPath(RectangleF box, float diameter)
    {
        float d = Math.Max(1, Math.Min(diameter, Math.Min(box.Width, box.Height)));
        var path = new GraphicsPath();
        path.AddArc(box.X, box.Y, d, d, 180, 90);
        path.AddArc(box.Right - d, box.Y, d, d, 270, 90);
        path.AddArc(box.Right - d, box.Bottom - d, d, d, 0, 90);
        path.AddArc(box.X, box.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRound(Graphics g, RectangleF box, float diameter, Color color)
    {
        using (var brush = new SolidBrush(color))
        {
            FillRound(g, box, diameter, brush);
        }
    }

    public static void FillRound(Graphics g, RectangleF box, float diameter, Brush brush)
    {
        using (var path = RoundPath(box, diameter))
        {
            g.FillPath(brush, path);
        }
    }

    public static void OutlineRound(Graphics g, RectangleF box, float diameter, Color color, float width = 1)
    {
        using (var path = RoundPath(box, diameter))
        using (var pen = new Pen(color, width))
        {
            g.DrawPath(pen, path);
        }
    }

    public static Pen RoundPen(Color color, float width)
    {
        return new Pen(color, width) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
    }

    public static void DrawCross(Graphics g, Rectangle box)
    {
        using (var pen = RoundPen(Text, 1.8f))
        {
            g.DrawLine(pen, box.Left, box.Top, box.Right, box.Bottom);
            g.DrawLine(pen, box.Right, box.Top, box.Left, box.Bottom);
        }
    }

    // One line of text with a soft multi-layer dark halo + drop shadow: stays crisp on bright or dark glass.
    public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF box, StringAlignment alignment)
    {
        if (string.IsNullOrEmpty(text) || !g.IsVisible(RectangleF.Inflate(box, 3, 4))) return;
        using (var format = new StringFormat())
        using (var halo = new SolidBrush(Black(105)))
        using (var shadow = new SolidBrush(Black(195)))
        using (var brush = new SolidBrush(color))
        {
            format.Alignment = alignment;
            format.LineAlignment = StringAlignment.Center;
            format.Trimming = StringTrimming.EllipsisCharacter;
            format.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(text, font, halo, new RectangleF(box.X - 1, box.Y, box.Width, box.Height), format);
            g.DrawString(text, font, halo, new RectangleF(box.X + 1, box.Y, box.Width, box.Height), format);
            g.DrawString(text, font, halo, new RectangleF(box.X, box.Y - 1, box.Width, box.Height), format);
            g.DrawString(text, font, halo, new RectangleF(box.X, box.Y + 2, box.Width, box.Height), format);
            g.DrawString(text, font, shadow, new RectangleF(box.X, box.Y + 1, box.Width, box.Height), format);
            g.DrawString(text, font, brush, box, format);
        }
    }

    // Wrapped multi-line text with the same readable dark halo + drop shadow.
    public static void DrawTextBlock(Graphics g, string text, Font font, Color color, RectangleF box)
    {
        if (string.IsNullOrEmpty(text) || !g.IsVisible(RectangleF.Inflate(box, 3, 4))) return;
        using (var halo = new SolidBrush(Black(105)))
        using (var shadow = new SolidBrush(Black(195)))
        using (var brush = new SolidBrush(color))
        {
            g.DrawString(text, font, halo, new RectangleF(box.X - 1, box.Y, box.Width, box.Height));
            g.DrawString(text, font, halo, new RectangleF(box.X + 1, box.Y, box.Width, box.Height));
            g.DrawString(text, font, halo, new RectangleF(box.X, box.Y - 1, box.Width, box.Height));
            g.DrawString(text, font, halo, new RectangleF(box.X, box.Y + 2, box.Width, box.Height));
            g.DrawString(text, font, shadow, new RectangleF(box.X, box.Y + 1, box.Width, box.Height));
            g.DrawString(text, font, brush, box);
        }
    }

    // White light behind a prism.
    public static LinearGradientBrush RainbowBrush(RectangleF box, int alpha)
    {
        var brush = new LinearGradientBrush(box, Color.White, Color.White, 0f);
        brush.InterpolationColors = new ColorBlend
        {
            Colors = Array.ConvertAll(RainbowColors, x => Color.FromArgb(alpha, x)),
            Positions = new[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f }
        };
        return brush;
    }
}
