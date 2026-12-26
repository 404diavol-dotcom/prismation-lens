using System.Drawing;
using System.Drawing.Imaging;

// A soft shadow under everything made of glass.
static class Shadow
{
    public const int Margin = 30;

    const int Layers = 7;

    public static void Paint(Graphics g, Rectangle box, int radius)
    {
        box.Offset(0, 5);
        using (var brush = new SolidBrush(Theme.Black(11)))
        {
            for (int i = 1; i <= Layers; i++)
            {
                Theme.FillRound(g, Rectangle.Inflate(box, i * 3, i * 3), radius * 2 + i * 6, brush);
            }
        }
    }

    // A picture of the shadow, larger than the box by Margin on every side.
    public static Bitmap Create(Size box, int radius)
    {
        var picture = new Bitmap(box.Width + 2 * Margin, box.Height + 2 * Margin, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(picture))
        {
            Theme.Smooth(g);
            Paint(g, new Rectangle(new Point(Margin, Margin), box), radius);
        }
        return picture;
    }
}
