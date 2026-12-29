using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Controls drawn straight on the glass of their window.
abstract class GlassControl : Control
{
    protected bool IsHovered;

    protected GlassControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        TabStop = true;
    }

    protected abstract void Draw(Graphics g);

    protected override void OnPaint(PaintEventArgs e)
    {
        var window = Parent as CardForm;
        if (window != null)
        {
            window.PaintBackground(e.Graphics, Location);
        }
        Theme.Smooth(e.Graphics);
        Draw(e.Graphics);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        IsHovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        IsHovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }
}

// Anything that is clicked with the mouse, Enter or Space.
abstract class ClickableControl : GlassControl
{
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
        {
            OnClick(EventArgs.Empty);
        }
        base.OnKeyDown(e);
    }
}

class PillButton : ClickableControl
{
    bool isPrimary;

    public PillButton()
    {
        Height = 40;
    }

    // The main button of the window or the chosen one of several.
    public bool IsPrimary
    {
        get
        {
            return isPrimary;
        }
        set
        {
            isPrimary = value;
            Invalidate();
        }
    }

    protected override void Draw(Graphics g)
    {
        var box = new RectangleF(1, 1, Width - 3, Height - 3);
        using (Brush fill = CreateFill())
        {
            Theme.FillRound(g, box, Height, fill);
        }
        Theme.OutlineRound(g, box, Height, Theme.White(Focused ? 210 : isPrimary ? 80 : 44));
        DrawLabel(g);
    }

    protected virtual void DrawLabel(Graphics g)
    {
        Font font = isPrimary ? FormText.Emphasis : FormText.Body;
        FormText.Draw(g, Text, font, Theme.Text, new RectangleF(0, 0, Width, Height - 1), StringAlignment.Center);
    }

    Brush CreateFill()
    {
        if (!isPrimary)
        {
            return new SolidBrush(IsHovered ? Theme.Black(55) : Theme.Black(82));
        }
        Color light = Color.FromArgb(190, Theme.Gray(IsHovered ? 128 : 104));
        Color dark = Color.FromArgb(190, Theme.Gray(IsHovered ? 96 : 72));
        return new LinearGradientBrush(ClientRectangle, light, dark, 20f);
    }
}

class CloseButton : PillButton
{
    protected override void DrawLabel(Graphics g)
    {
        Theme.DrawCross(g, Rectangle.FromLTRB(10, 10, Width - 11, Height - 11));
    }
}

// The address of the project.
class SiteLink : ClickableControl
{
    static readonly Color Blue = Color.FromArgb(150, 205, 255);

    public SiteLink()
    {
        Text = AppInfo.Site;
        Height = 24;
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        AppInfo.OpenSite();
    }

    protected override void Draw(Graphics g)
    {
        Font font = FormText.Link;
        Color color = IsHovered || Focused ? Color.White : Blue;
        FormText.Draw(g, Text, font, color, ClientRectangle, StringAlignment.Center);

        float length = Math.Min(Width, g.MeasureString(Text, font).Width - 6);
        using (var pen = new Pen(Color.FromArgb(IsHovered ? 255 : 150, color)))
        {
            g.DrawLine(pen, (Width - length) / 2, Height - 3, (Width + length) / 2, Height - 3);
        }
    }
}

// Remembers a pressed key combination.
class KeyField : GlassControl
{
    public const string NoKey = "none";

    string combination = NoKey;

    public KeyField()
    {
        Height = 34;
    }

    public bool CanBeEmpty;

    // True when the user has clicked the field, not when the window gave it focus.
    public bool IsClicked { get; private set; }

    // For example "Alt+`", or "none".
    public string Combination
    {
        get
        {
            return combination;
        }
        set
        {
            combination = value;
            Invalidate();
        }
    }

    protected override bool IsInputKey(Keys key)
    {
        return true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        IsClicked = true;
        Focus();
    }

    protected override bool ProcessCmdKey(ref Message message, Keys pressed)
    {
        Keys key = pressed & Keys.KeyCode;
        switch (key)
        {
            case Keys.Escape:
            case Keys.Tab:
                return base.ProcessCmdKey(ref message, pressed);

            case Keys.Enter:
            case Keys.ControlKey:
            case Keys.ShiftKey:
            case Keys.Menu:
            case Keys.LWin:
            case Keys.RWin:
                return true;

            case Keys.Back:
                if (CanBeEmpty)
                {
                    Combination = NoKey;
                }
                return true;

            default:
                Combination = Hotkey.ToText(pressed);
                return true;
        }
    }

    protected override void Draw(Graphics g)
    {
        var box = new RectangleF(1, 1, Width - 3, Height - 3);
        Theme.FillRound(g, box, 18, Focused ? Theme.Black(48) : IsHovered ? Theme.Black(64) : Theme.Black(86));
        Theme.OutlineRound(g, box, 18, Theme.White(Focused ? 220 : 72));

        string label = combination == NoKey ? Language.Pick("нет", "none") : combination;
        FormText.Draw(g, label, FormText.Emphasis, Theme.Text, new RectangleF(0, 0, Width, Height - 1), StringAlignment.Center);
    }
}

class Slider : GlassControl
{
    const int Edge = 11;

    readonly int least, most;
    int current;

    public event Action Changed;

    public Slider(int least, int most, int value)
    {
        this.least = least;
        this.most = most;
        current = Math.Max(least, Math.Min(most, value));
        Height = 30;
    }

    public int Current
    {
        get
        {
            return current;
        }
        private set
        {
            int allowed = Math.Max(least, Math.Min(most, value));
            if (allowed == current)
            {
                return;
            }
            current = allowed;
            Invalidate();
            if (Changed != null)
            {
                Changed();
            }
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        MoveTo(e.X);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            MoveTo(e.X);
        }
    }

    protected override bool IsInputKey(Keys key)
    {
        return key == Keys.Left || key == Keys.Right || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Left)
        {
            Current--;
        }
        if (e.KeyCode == Keys.Right)
        {
            Current++;
        }
    }

    void MoveTo(int x)
    {
        double part = (x - (double)Edge) / Math.Max(1, Width - 2 * Edge);
        Current = least + (int)Math.Round(part * (most - least));
    }

    protected override void Draw(Graphics g)
    {
        float x = Edge + (Width - 2f * Edge) * (current - least) / Math.Max(1, most - least);
        float middle = Height / 2f;

        Theme.FillRound(g, new RectangleF(4, middle - 3, Width - 8, 6), 6, Theme.White(46));
        using (var rainbow = Theme.RainbowBrush(ClientRectangle, 235))
        {
            Theme.FillRound(g, new RectangleF(4, middle - 3, Math.Max(6, x - 4), 6), 6, rainbow);
        }

        using (var shadow = new SolidBrush(Theme.Black(70)))
        using (var knob = new SolidBrush(Theme.Text))
        {
            g.FillEllipse(shadow, x - 9, middle - 8, 19, 19);
            g.FillEllipse(knob, x - 9, middle - 9, 18, 18);
        }
        if (Focused)
        {
            using (var pen = new Pen(Theme.White(150), 2))
            {
                g.DrawEllipse(pen, x - 12, middle - 12, 24, 24);
            }
        }
    }
}
