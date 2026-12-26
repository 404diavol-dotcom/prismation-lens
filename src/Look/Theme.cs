using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;

// Colours, fonts and small drawing helpers shared by every window.
static class Theme
{
    public static readonly Color Panel = Gray(26);
    public static readonly Color Text = Gray(245);
    public static readonly Color SoftText = Gray(188);

    static readonly string TextFamily = FirstInstalled("Segoe UI Variable Text", "Segoe UI");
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

    static string FirstInstalled(params string[] families)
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

    // One line of text with a soft shadow: it stays readable on any glass.
    public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF box, StringAlignment alignment)
    {
        using (var format = new StringFormat())
        using (var shadow = new SolidBrush(Black(130)))
        using (var brush = new SolidBrush(color))
        {
            format.Alignment = alignment;
            format.LineAlignment = StringAlignment.Center;
            format.Trimming = StringTrimming.EllipsisCharacter;
            format.FormatFlags = StringFormatFlags.NoWrap;
            g.DrawString(text, font, shadow, new RectangleF(box.X, box.Y + 1, box.Width, box.Height), format);
            g.DrawString(text, font, brush, box, format);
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
