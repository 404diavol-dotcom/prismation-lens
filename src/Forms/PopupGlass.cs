using System;
using System.Drawing;
using System.Windows.Forms;

// Still popups keep their finished pixels, never a separate device or a render timer.
static class PopupGlass
{
    public static Bitmap Snapshot(Rectangle bounds, int radius, int density)
    {
        Rectangle capture = Rectangle.Intersect(Rectangle.Inflate(bounds, 112, 112), SystemInformation.VirtualScreen);
        if (capture.Width < 2 || capture.Height < 2) return null;
        try
        {
            using (var screen = ScreenGrabber.CopyFromScreen(capture))
            using (var glass = new Glass(screen, nativeWindow: true))
            {
                bounds.Offset(-capture.X, -capture.Y);
                return glass.Render(bounds, radius, 16, density);
            }
        }
        catch (Exception e)
        {
            Log.Write("popup glass: " + e.Message);
            return null;
        }
    }
}

// Application notices share the same material as the card. Transient tips
// never take keyboard focus, while the duplicate-launch notice waits for OK.
sealed class GlassMessage : Form
{
    readonly bool transient;
    readonly string message;
    readonly Bitmap backdrop;
    readonly Timer timeout = new Timer { Interval = 4000 };

    public GlassMessage(string message, int density, bool transient)
    {
        this.message = message;
        this.transient = transient;
        Text = AppInfo.Name;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        BackColor = Theme.Panel;
        StartPosition = FormStartPosition.Manual;
        Rectangle desktop = Screen.FromPoint(Cursor.Position).WorkingArea;
        int w = Math.Min(412, desktop.Width - 28);
        int h = TextRenderer.MeasureText(message, Theme.TextFont(15), new Size(w - 56, 480),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
        ClientSize = new Size(w, Math.Max(126, h + 88) + (transient ? 0 : 44));
        Location = transient ? new Point(desktop.Right - Width - 14, desktop.Bottom - Height - 14)
            : new Point(desktop.X + (desktop.Width - Width) / 2, desktop.Y + (desktop.Height - Height) / 2);
        Region = Theme.GlassRegion(ClientSize, 22);
        backdrop = PopupGlass.Snapshot(Bounds, 22, density);
        if (transient)
        {
            timeout.Tick += (s, e) => Close();
            Shown += (s, e) => timeout.Start();
            Click += (s, e) => Close();
        }
        else
        {
            var ok = new Button { Text = "OK", ForeColor = Theme.Text, BackColor = Color.Transparent,
                FlatStyle = FlatStyle.Flat, Bounds = new Rectangle(Width - 112, Height - 54, 86, 32) };
            ok.Click += (s, e) => Close();
            Controls.Add(ok);
            AcceptButton = CancelButton = ok;
        }
        KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) Close(); };
    }

    protected override bool ShowWithoutActivation { get { return transient; } }
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            if (transient) cp.ExStyle |= 0x08000000;
            return cp;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Theme.Panel);
        if (backdrop != null) e.Graphics.DrawImageUnscaled(backdrop, 0, 0);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        Theme.Smooth(e.Graphics);
        Theme.DrawText(e.Graphics, AppInfo.Name, Theme.StrongFont(17), Theme.Text,
            new RectangleF(24, 16, Width - 48, 26), StringAlignment.Near);
        Theme.DrawTextBlock(e.Graphics, message, Theme.TextFont(15), Theme.Text,
            new RectangleF(24, 51, Width - 48, Height - (transient ? 62 : 106)));
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { timeout.Dispose(); if (backdrop != null) backdrop.Dispose(); }
        base.Dispose(disposing);
    }
}
