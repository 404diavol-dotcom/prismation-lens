using System.Drawing;
using System.Windows.Forms;

// Render the actual desktop under the menu before its first paint.
sealed class GlassMenu : ContextMenuStrip
{
    const int GlassRadius = 9;

    protected override void OnSizeChanged(System.EventArgs e)
    {
        base.OnSizeChanged(e);
        if (ClientSize.Width > 0 && ClientSize.Height > 0)
            Region = Theme.GlassRegion(ClientSize, GlassRadius);
    }

    public int Density = 72;
    public Bitmap Pane { get; private set; }
    Rectangle sampled;

    public GlassMenu()
    {
        Renderer = new GlassMenuRenderer();
        Font = Theme.TextFont(14);
        Padding = new Padding(5, 6, 5, 6);
        ShowImageMargin = false;
        GlassMenuRenderer.RoundCorners(this);
    }

    // Keep the native editor, caret, IME, shortcuts and selection behavior.
    public static GlassMenu ForEdit(TextBox field, System.Func<int> density)
    {
        var menu = new GlassMenu();
        var undo = menu.Items.Add("", null, (s,e) => field.Undo());
        menu.Items.Add(new ToolStripSeparator());
        var cut = menu.Items.Add("", null, (s,e) => field.Cut());
        var copy = menu.Items.Add("", null, (s,e) => field.Copy());
        var paste = menu.Items.Add("", null, (s,e) => field.Paste());
        var remove = menu.Items.Add("", null, (s,e) => field.SelectedText = "");
        menu.Items.Add(new ToolStripSeparator());
        var all = menu.Items.Add("", null, (s,e) => field.SelectAll());
        menu.Opening += (s,e) =>
        {
            menu.Density = density();
            undo.Text = Language.Pick("Отменить", "Undo");
            cut.Text = Language.Pick("Вырезать", "Cut");
            copy.Text = Language.Pick("Копировать", "Copy");
            paste.Text = Language.Pick("Вставить", "Paste");
            remove.Text = Language.Pick("Удалить", "Delete");
            all.Text = Language.Pick("Выделить всё", "Select all");
            undo.Enabled = field.CanUndo;
            cut.Enabled = copy.Enabled = remove.Enabled = field.SelectionLength > 0;
            all.Enabled = field.TextLength > 0;
        };
        field.Disposed += (s,e) => menu.Dispose();
        return menu;
    }

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        base.OnOpening(e);
        if (e.Cancel) return;
        ReleasePane();
        // The drop-down can flip near a screen edge. Capture just the nearby
        // desktop before it becomes visible, then crop at its final location.
        var size = GetPreferredSize(System.Drawing.Size.Empty);
        Point anchor = SourceControl == null ? Cursor.Position : SourceControl.PointToScreen(SourceControl.ClientRectangle.Location);
        Rectangle target = new Rectangle(anchor, SourceControl == null ? Size.Empty : SourceControl.Size);

        target.Inflate(System.Math.Max(Width, size.Width) + 120, System.Math.Max(Height, size.Height) + 120);
        sampled = Rectangle.Intersect(target, SystemInformation.VirtualScreen);
        try { if (sampled.Width > 1 && sampled.Height > 1) screen = ScreenGrabber.CopyFromScreen(sampled); }
        catch (System.Exception ex) { Log.Write("menu capture: " + ex.Message); }
    }

    Bitmap screen;
    public void PreparePane()
    {
        if (screen == null) return;
        try
        {
            using (var glass = new Glass(screen, nativeWindow: true))
            {
                var area = new Rectangle(PointToScreen(Point.Empty), ClientSize);
                area.Offset(-sampled.X, -sampled.Y);
                Pane = glass.Render(area, GlassRadius, 16, Density);
            }
        }
        catch (System.Exception ex) { Log.Write("menu glass: " + ex.Message); }
        finally { screen.Dispose(); screen = null; }
    }

    void ReleasePane()
    {
        if (screen != null) { screen.Dispose(); screen = null; }
        if (Pane != null) { Pane.Dispose(); Pane = null; }
    }
    protected override void OnClosed(ToolStripDropDownClosedEventArgs e)
    {
        ReleasePane();
        base.OnClosed(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) ReleasePane();
        base.Dispose(disposing);
    }
}

class GlassMenuRenderer : ToolStripProfessionalRenderer
{
    const int CornerAttribute = 33;
    const int BorderColorAttribute = 34;

    public GlassMenuRenderer() : base(new DarkColors())
    {
        RoundedEdges = true;
    }

    // Prevent Windows from clipping the shader edge a second time.
    public static void RoundCorners(ToolStripDropDown menu)
    {
        menu.HandleCreated += (sender, e) =>
        {
            int round = 1;
            int border = unchecked((int)0xfffffffe);
            Win32.DwmSetWindowAttribute(menu.Handle, CornerAttribute, ref round, sizeof(int));
            Win32.DwmSetWindowAttribute(menu.Handle, BorderColorAttribute, ref border, sizeof(int));
        };
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        var menu = e.ToolStrip as GlassMenu;
        if (menu == null) { base.OnRenderToolStripBackground(e); return; }
        menu.PreparePane();
        e.Graphics.Clear(Theme.Panel);
        if (menu.Pane != null) e.Graphics.DrawImageUnscaled(menu.Pane, 0, 0);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Gray(160);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        // The glass shader draws the border.
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item.Selected)
        {
            Theme.Smooth(e.Graphics);
            var box = new RectangleF(5, 1, e.Item.Width - 11, e.Item.Height - 3);
            Theme.FillRound(e.Graphics, box, 14, Theme.White(40));
        }
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Panel; } }
        public override Color MenuBorder { get { return Theme.Panel; } }
        public override Color SeparatorDark { get { return Theme.Gray(62); } }
        public override Color SeparatorLight { get { return Theme.Panel; } }
    }
}
