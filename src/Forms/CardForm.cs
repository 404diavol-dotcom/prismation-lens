using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// A rounded window without a frame: a logo, language buttons, and dragging by any empty place.
abstract partial class CardForm : Form
{
    static readonly string VersionLabel = typeof(CardForm).Assembly.GetName().Version.ToString(3);
    const int Composited = 0x02000000;
    const int LanguageButtonWidth = 92;

    readonly Bitmap logo = AppInfo.LoadLogo();
    readonly Dictionary<Control, Func<string>> labels = new Dictionary<Control, Func<string>>();
    PillButton russian, english;
    Point grabbedAt;

    protected bool IsDragged { get; private set; }

    protected CardForm(int width, int height, int cornerRadius)
    {
        BackColor = Theme.Panel;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(width, height);
        KeyPreview = true;
        Icon = AppInfo.LoadIcon(SystemInformation.IconSize);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Region = Theme.GlassRegion(ClientSize, cornerRadius);
    }

    // Draws the window and its buttons at once, without flicker.
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= Composited;
            return parameters;
        }
    }

    // Controls ask for the piece of the window under them.
    public virtual void PaintBackground(Graphics g, Point corner)
    {
        g.Clear(Theme.Panel);
    }

    // ----- building -----

    protected PillButton AddButton(string russianText, string englishText, Rectangle place, Action onClick)
    {
        var button = new PillButton { Bounds = place };
        button.Click += (sender, e) => onClick();
        SetLabel(button, () => Language.Pick(russianText, englishText));
        Controls.Add(button);
        return button;
    }

    protected void AddLanguageButtons(int right, int top)
    {
        var place = new Rectangle(right - LanguageButtonWidth, top, LanguageButtonWidth, 32);
        english = AddButton("English", "English", place, () => ChooseLanguage(true));
        place.X -= LanguageButtonWidth + 6;
        russian = AddButton("Русский", "Русский", place, () => ChooseLanguage(false));
        MarkLanguage();
    }

    // The label is asked for again when the language changes.
    protected void SetLabel(Control control, Func<string> label)
    {
        labels[control] = label;
        control.Text = label();
    }

    protected virtual void OnLanguageChanged()
    {
    }

    void ChooseLanguage(bool isEnglish)
    {
        Language.IsEnglish = isEnglish;
        MarkLanguage();
        foreach (var label in labels)
        {
            label.Key.Text = label.Value();
        }
        OnLanguageChanged();
        Invalidate(true);
    }

    void MarkLanguage()
    {
        english.IsPrimary = Language.IsEnglish;
        russian.IsPrimary = !Language.IsEnglish;
    }

    // ----- painting -----

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // OnPaint covers everything.
    }

    protected void PaintHeader(Graphics g, Rectangle logoPlace)
    {
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(logo, logoPlace);
        var name = new RectangleF(logoPlace.Right + 12, logoPlace.Y, 260, 36);
        FormText.Draw(g, AppInfo.Name, FormText.Brand, Theme.Text, name, StringAlignment.Near);
        float versionLeft = name.Left + (float)Math.Ceiling(g.MeasureString(AppInfo.Name, FormText.Brand).Width) + 3;
        FormText.Draw(g, VersionLabel, FormText.Link, FormText.Secondary,
            new RectangleF(versionLeft, name.Top + 3, 54, name.Height), StringAlignment.Near);
    }

    protected static void PaintRainbow(Graphics g, Rectangle line)
    {
        using (var brush = Theme.RainbowBrush(line, 190))
        {
            g.FillRectangle(brush, line);
        }
    }

    // ----- mouse and keys -----

    protected virtual void OnDragged()
    {
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        ActiveControl = null;
        if (e.Button == MouseButtons.Left)
        {
            IsDragged = true;
            grabbedAt = e.Location;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsDragged)
        {
            Point cursor = Cursor.Position;
            Location = new Point(cursor.X - grabbedAt.X, cursor.Y - grabbedAt.Y);
            OnDragged();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        IsDragged = false;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape)
        {
            Close();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeGlass();
            logo.Dispose();
        }
        base.Dispose(disposing);
    }
}
