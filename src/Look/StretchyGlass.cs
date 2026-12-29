using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

// Glass of a card that is changing its size. The largest size is drawn once,
// and every frame is put together from its corners and middle, which costs almost nothing.
class StretchyGlass : IDisposable
{
    const int GlassEdge = 40; // Preserve the entire 36 px arc during resizing.
    const int ShadowEdge = 100;

    readonly Bitmap glass, shadow;

    public StretchyGlass(Bitmap glass, Bitmap shadow, Rectangle area)
    {
        this.glass = glass;
        this.shadow = shadow;
        Area = area;
    }

    public Rectangle Area { get; private set; }

    public Bitmap CutGlass(Size size, bool isTopFixed)
    {
        return Cut(glass, size, GlassEdge, isTopFixed);
    }

    public Bitmap CutShadow(Size size, bool isTopFixed)
    {
        var withMargins = new Size(size.Width + 2 * Shadow.Margin, size.Height + 2 * Shadow.Margin);
        return Cut(shadow, withMargins, ShadowEdge, isTopFixed);
    }

    // The fixed side keeps its place on the screen, the other one brings its edge along.
    static Bitmap Cut(Bitmap whole, Size size, int edge, bool isTopFixed)
    {
        int left = size.Width - edge;
        int right = edge;
        int top = isTopFixed ? size.Height - edge : edge;
        int bottom = size.Height - top;
        int fromRight = whole.Width - right;
        int fromBottom = whole.Height - bottom;

        var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(picture))
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            Copy(g, whole, 0, 0, 0, 0, left, top);
            Copy(g, whole, fromRight, 0, left, 0, right, top);
            Copy(g, whole, 0, fromBottom, 0, top, left, bottom);
            Copy(g, whole, fromRight, fromBottom, left, top, right, bottom);
        }
        return picture;
    }

    static void Copy(Graphics g, Bitmap source, int fromX, int fromY, int toX, int toY, int width, int height)
    {
        g.DrawImage(source, new Rectangle(toX, toY, width, height), fromX, fromY, width, height, GraphicsUnit.Pixel);
    }

    public void Dispose()
    {
        glass.Dispose();
        shadow.Dispose();
    }
}
