using System.Drawing;

// The forms have their own type scale. Overlay text needs a heavier halo
// because it can appear directly above a bright game scene.
static class FormText
{
    static readonly string Regular = Theme.FirstInstalled("Segoe UI Variable Text", "Segoe UI");
    static readonly string Semibold = Theme.FirstInstalled("Segoe UI Variable Text Semibold", "Segoe UI Semibold", "Segoe UI");
    static readonly string Small = Theme.FirstInstalled("Segoe UI Variable Small", Regular);
    static readonly string Display = Theme.FirstInstalled("Segoe UI Variable Display Semib", Semibold);

    public static readonly Font Brand = new Font(Display, 22, GraphicsUnit.Pixel);
    public static readonly Font Section = new Font(Semibold, 18, GraphicsUnit.Pixel);
    public static readonly Font Body = new Font(Regular, 16, GraphicsUnit.Pixel);
    public static readonly Font Emphasis = new Font(Semibold, 16, GraphicsUnit.Pixel);
    public static readonly Font Value = new Font(Semibold, 15, GraphicsUnit.Pixel);
    public static readonly Font Caption = new Font(Small, 14, GraphicsUnit.Pixel);
    public static readonly Font Link = new Font(Regular, 14, GraphicsUnit.Pixel);
    public static readonly Color Secondary = Color.FromArgb(217, 225, 237);

    static readonly StringFormat Left = Format(StringAlignment.Near);
    static readonly StringFormat Center = Format(StringAlignment.Center);
    static readonly StringFormat Right = Format(StringAlignment.Far);
    static readonly Brush Shadow = new SolidBrush(Theme.Black(120));

    static StringFormat Format(StringAlignment alignment)
    {
        return new StringFormat(StringFormatFlags.NoWrap) {
            Alignment = alignment, LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter
        };
    }

    // Paint one short shadow, leaving the counters and letter spacing open.
    public static void Draw(Graphics g, string text, Font font, Color color, RectangleF box, StringAlignment alignment)
    {
        if (string.IsNullOrEmpty(text) || !g.IsVisible(RectangleF.Inflate(box, 2, 2))) return;
        g.TextContrast = 0;
        var format = alignment == StringAlignment.Far ? Right : alignment == StringAlignment.Center ? Center : Left;
        var shade = box;
        shade.Offset(0, 1);
        g.DrawString(text, font, Shadow, shade, format);
        using (var ink = new SolidBrush(color))
            g.DrawString(text, font, ink, box, format);
    }
}
