using System;
using System.Drawing;

sealed partial class Glass
{
    struct Contact
    {
        public PointerMask Mask;
        public int X, Y;
        public long Born;
        public float Pressure, Dx, Dy;
    }

    Rectangle ContactBounds(long now)
    {
        Rectangle result = Rectangle.Empty;
        foreach (Contact c in prints)
        {
            if (c.Pressure <= 0 || now < c.Born || now - c.Born >= ImprintLifetimeMs) continue;
            // Match the early-out in HybridGeneral.residue, including the smear.
            Rectangle r;
            if (c.Mask == null) r = new Rectangle(c.X - 29, c.Y - 30, 73, 81);
            else
            {
                int margin = (int)Math.Ceiling(19 / c.Mask.Ratio) + 1;
                r = new Rectangle(c.X + c.Mask.OffsetX - margin, c.Y + c.Mask.OffsetY - margin,
                                  c.Mask.Width + 2 * margin, c.Mask.Height + 2 * margin);
            }
            result = result.IsEmpty ? r : Rectangle.Union(result, r);
        }
        return result;
    }

    void CopyStateFrom(Glass other)
    {
        if (other == null || disposed) return;
        tiltX = other.tiltX;
        tiltY = other.tiltY;
        ImprintsEnabled = other.ImprintsEnabled;
        nextPrint = other.nextPrint;
        lastPrint = other.lastPrint;
        Array.Copy(other.prints, prints, prints.Length);
    }

    public void ClearMarks()
    {
        Array.Clear(prints, 0, prints.Length);
        nextPrint = 0;
        lastPrint = -1;
    }

    public bool HasActiveMarks(long nowMs)
    {
        if (!ImprintsEnabled) return false;
        for (int i = 0; i < prints.Length; i++)
            if (prints[i].Pressure > 0 && nowMs >= prints[i].Born && nowMs - prints[i].Born < ImprintLifetimeMs)
                return true;
        return false;
    }

    public void Touch(int localX, int localY, long nowMs, PointerMask shape = null)
    {
        if (!ImprintsEnabled || disposed) return;
        if (shape == null) shape = PointerMask.Current();
        int slot = nextPrint;
        for (int i = 0; i < prints.Length; i++)
        {
            var c = prints[i];
            if (c.Pressure > 0 && nowMs - c.Born < ImprintLifetimeMs && Math.Abs(c.X - localX) < 18 && Math.Abs(c.Y - localY) < 22)
            {
                slot = i;
                break;
            }
        }
        prints[slot] = new Contact { X = localX, Y = localY, Born = nowMs, Pressure = 1.1f, Mask = shape };
        lastPrint = slot;
        if (slot == nextPrint) nextPrint = (nextPrint + 1) % prints.Length;
    }

    public void Slide(int localX, int localY, long nowMs)
    {
        if (!ImprintsEnabled || lastPrint < 0) return;
        var c = prints[lastPrint];
        if (nowMs - c.Born > 190 || nowMs < c.Born) return;
        float dx = localX - c.X, dy = localY - c.Y;
        float distance = (float)Math.Sqrt(dx * dx + dy * dy);
        if (distance < 2 || distance <= Math.Sqrt(c.Dx * c.Dx + c.Dy * c.Dy)) return;
        float scale = Math.Min(1f, 18f / distance);
        prints[lastPrint].Dx = dx * scale;
        prints[lastPrint].Dy = dy * scale;
    }
}
