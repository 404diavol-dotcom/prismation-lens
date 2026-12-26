using System.Drawing;
using System.Windows.Forms;

// The dark menu of the tray icon.
class DarkMenu : ToolStripProfessionalRenderer
{
    const int CornerAttribute = 33;
    const int BorderColorAttribute = 34;

    public DarkMenu() : base(new DarkColors())
    {
        RoundedEdges = true;
    }

    // Windows 11 rounds the corners itself, older versions ignore this.
    public static void RoundCorners(ToolStripDropDown menu)
    {
        menu.HandleCreated += (sender, e) =>
        {
            int round = 2;
            int border = 0x505050;
            Win32.DwmSetWindowAttribute(menu.Handle, CornerAttribute, ref round, sizeof(int));
            Win32.DwmSetWindowAttribute(menu.Handle, BorderColorAttribute, ref border, sizeof(int));
        };
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = Theme.Text;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        // Windows draws the border.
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
