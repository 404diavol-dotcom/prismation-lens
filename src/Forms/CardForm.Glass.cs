using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

// Settings and the first-run notice share one animation loop.
abstract partial class CardForm
{
    readonly Timer animation = new Timer { Interval = 16 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    float tiltX, tiltY, targetX, targetY;
    long lastTick;

    protected Glass glass;
    protected Bitmap background;
    protected bool cursorImprint;
    protected abstract void RenderGlass();

    protected void RefreshScene(Bitmap picture)
    {
        Glass.Refresh(ref glass, picture, cursorImprint, tiltX, tiltY);
    }

    protected void DrawGlass(Rectangle screen, int radius, int density)
    {
        var place = new Rectangle(Left - screen.X, Top - screen.Y, ClientSize.Width, ClientSize.Height);
        Bitmap old = background;
        background = glass.Render(place, radius, density, old, clock.ElapsedMilliseconds);
        if (old != null && old != background) old.Dispose();
    }

    protected void EnableGlassInput()
    {
        animation.Tick += (sender, e) => AnimateGlass();
        MouseMove += (sender, e) => Hover(e.Location);
        MouseDown += (sender, e) => Stamp(e.Location, e.Button);
        MouseLeave += (sender, e) =>
        {
            if (!IsDragged && !ClientRectangle.Contains(PointToClient(Cursor.Position))) Aim(0, 0);
        };
        foreach (Control child in Controls)
        {
            child.MouseMove += (sender, e) => Hover(PointToClient(child.PointToScreen(e.Location)));
            child.MouseDown += (sender, e) => Stamp(PointToClient(child.PointToScreen(e.Location)), e.Button);
        }
    }

    void Hover(Point point)
    {
        if (IsDragged || glass == null) return;
        glass.Slide(point.X, point.Y, clock.ElapsedMilliseconds);
        Aim((point.X / (float)ClientSize.Width - 0.5f) * 0.29f,
            (point.Y / (float)ClientSize.Height - 0.5f) * 0.29f);
    }

    void Stamp(Point point, MouseButtons button)
    {
        if (button != MouseButtons.Left || glass == null || !cursorImprint) return;
        glass.Touch(point.X, point.Y, clock.ElapsedMilliseconds);
        StartAnimation();
        RenderGlass();
    }

    void Aim(float x, float y)
    {
        if (Math.Abs(targetX - x) + Math.Abs(targetY - y) < 0.0002f) return;
        targetX = x;
        targetY = y;
        StartAnimation();
    }

    void StartAnimation()
    {
        animation.Interval = 16;
        if (animation.Enabled) return;
        lastTick = clock.ElapsedMilliseconds;
        animation.Start();
    }

    void AnimateGlass()
    {
        if (glass == null)
        {
            animation.Stop();
            return;
        }
        long now = clock.ElapsedMilliseconds;
        float blend = 1f - (float)Math.Exp(-(now - lastTick) / 38.0);
        lastTick = now;
        tiltX += (targetX - tiltX) * blend;
        tiltY += (targetY - tiltY) * blend;
        if (Math.Abs(targetX - tiltX) + Math.Abs(targetY - tiltY) < 0.0008f)
        {
            tiltX = targetX;
            tiltY = targetY;
            if (glass.HasActiveMarks(now)) animation.Interval = 33;
            else animation.Stop();
        }
        glass.SetTilt(tiltX, tiltY);
        RenderGlass();
    }

    void DisposeGlass()
    {
        animation.Dispose();
        if (glass != null) glass.Dispose();
        if (background != null) background.Dispose();
        glass = null;
        background = null;
    }
}
