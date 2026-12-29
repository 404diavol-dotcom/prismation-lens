using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Drawing2D;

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

    // Only the four straight strips stretch. The glass covers the center.
    const int Corner = 80;
    const int Strip = 8;

    public static Bitmap CardTemplate(int radius)
    {
        int side = 2 * (Corner - Margin) + Strip;
        return Create(new Size(side, side), radius);
    }

    public static void DrawCard(Graphics g, Bitmap shadow, Rectangle card)
    {
        Rectangle box = Rectangle.Inflate(card, Margin, Margin);
        int x = box.X, y = box.Y, right = box.Right - Corner, bottom = box.Bottom - Corner;
        int w = box.Width - 2 * Corner, h = box.Height - 2 * Corner;
        const int far = Corner + Strip;
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(shadow, new Rectangle(x, y, Corner, Corner), 0, 0, Corner, Corner, GraphicsUnit.Pixel);
        g.DrawImage(shadow, new Rectangle(right, y, Corner, Corner), far, 0, Corner, Corner, GraphicsUnit.Pixel);
        g.DrawImage(shadow, new Rectangle(x, bottom, Corner, Corner), 0, far, Corner, Corner, GraphicsUnit.Pixel);
        g.DrawImage(shadow, new Rectangle(right, bottom, Corner, Corner), far, far, Corner, Corner, GraphicsUnit.Pixel);
        g.DrawImage(shadow, new Rectangle(x + Corner, y, w, Margin), Corner, 0, Strip, Margin, GraphicsUnit.Pixel);
        g.DrawImage(shadow, new Rectangle(x + Corner, card.Bottom, w, Margin), Corner, shadow.Height - Margin, Strip, Margin, GraphicsUnit.Pixel);
        g.DrawImage(shadow, new Rectangle(x, y + Corner, Margin, h), 0, Corner, Margin, Strip, GraphicsUnit.Pixel);
        g.DrawImage(shadow, new Rectangle(card.Right, y + Corner, Margin, h), shadow.Width - Margin, Corner, Margin, Strip, GraphicsUnit.Pixel);
        g.Restore(state);
    }
}
