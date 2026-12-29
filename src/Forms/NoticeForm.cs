using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Shown once, at the first start. Uses the same GPU Hybrid glass and readable typography as Settings and Overlay.
class NoticeForm : CardForm
{
    const int FormWidth = 560;
    const int FormHeight = 520;
    const int Side = 36;
    const int GlassRadius = 30;
    const int ContentWidth = FormWidth - 2 * Side;
    const int HiddenFromCapture = 0x11;

    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

    readonly int density;

    Rectangle screen;

    public bool IsAccepted { get; private set; }

    public NoticeForm() : base(FormWidth, FormHeight, GlassRadius)
    {
        Settings settings = Settings.Load();
        density = settings.GlassDensity;
        cursorImprint = settings.CursorImprint;

        Text = AppInfo.Name;
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(area.X + (area.Width - FormWidth) / 2, area.Y + Math.Max(0, (area.Height - FormHeight) / 2));

        AddLanguageButtons(FormWidth - Side, 30);
        Controls.Add(new SiteLink { Left = Side, Top = 404, Width = ContentWidth });
        AddButton("Выйти", "Exit", new Rectangle(Side, 448, 130, 40), Close);
        AddButton("Понятно, продолжить", "I understand, continue", new Rectangle(FormWidth - Side - 230, 448, 230, 40), Accept).IsPrimary = true;

        EnableGlassInput();
        CaptureScreen();
    }

    static string[] Terms
    {
        get
        {
            return new[]
            {
                Language.Pick(
                    "Программа бесплатная. Если вы за неё заплатили — вас обманули.",
                    "The program is free. If you paid for it, you were scammed."),
                Language.Pick(
                    "Она предоставляется «как есть» (AS IS), без каких-либо гарантий.",
                    "It is provided \"as is\", without any warranty."),
                Language.Pick(
                    "Она предназначена только для одиночных офлайн-игр. В сетевых играх заморозка может разорвать соединение или привести к бану.",
                    "It is intended for single-player offline games only. In online games, freezing can disconnect you or get you banned."),
                Language.Pick(
                    "Все риски вы берёте на себя, включая риски для игровых и сторонних аккаунтов (например, Google) и потерю данных.",
                    "You accept all risks, including risks to game and third-party accounts (such as Google) and loss of data."),
                Language.Pick(
                    "Снимок экрана и выбранные слова уходят только в ваш чат Gemini. Автор не получает никаких данных.",
                    "The screenshot and the selected words go only to your own Gemini chat. The author receives no data.")
            };
        }
    }

    void Accept()
    {
        try
        {
            Settings.Save(new Dictionary<string, string>
            {
                { "notice_accepted", "1" },
                { "ui_language", Language.IsEnglish ? "en" : "ru" }
            });
        }
        catch (Exception e)
        {
            Log.Write("notice: " + e.Message);
        }
        IsAccepted = true;
        Close();
    }

    // ----- glass -----

    void CaptureScreen()
    {
        try
        {
            screen = Screen.FromRectangle(Bounds).Bounds;
            Bitmap picture;
            if (!IsHandleCreated || !Visible)
            {
                picture = ScreenGrabber.CopyFromScreen(screen);
            }
            else
            {
                SetWindowDisplayAffinity(Handle, HiddenFromCapture);
                try
                {
                    Win32.DwmFlush();
                    Win32.DwmFlush();
                    picture = ScreenGrabber.CopyFromScreen(screen);
                }
                finally { SetWindowDisplayAffinity(Handle, 0); }
            }
            using (picture)
            {
                RefreshScene(picture);
            }
        }
        catch (Exception e)
        {
            Log.Write("notice glass: " + e.Message);
        }
        RenderGlass();
    }

    protected override void RenderGlass()
    {
        if (glass == null) return;
        DrawGlass(screen, GlassRadius, density);
        if (!glass.Dirty.IsEmpty) Invalidate(glass.Dirty, true);
    }

    protected override void OnDragged()
    {
        if (Screen.FromRectangle(Bounds).Bounds != screen) CaptureScreen();
        else RenderGlass();
        Update();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ActiveControl = null;
    }

    public override void PaintBackground(Graphics g, Point corner)
    {
        base.PaintBackground(g, corner);
        if (background != null)
        {
            g.DrawImage(background, new Rectangle(-corner.X, -corner.Y, FormWidth, FormHeight), 0, 0, FormWidth, FormHeight, GraphicsUnit.Pixel);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        PaintBackground(g, Point.Empty);
        Theme.Smooth(g);
        PaintHeader(g, new Rectangle(Side, 26, 38, 38));
        PaintRainbow(g, new Rectangle(Side, 80, ContentWidth, 2));

        string title = Language.Pick("Прежде чем начать", "Before you start");
        Theme.DrawText(g, title, Theme.StrongFont(17), Theme.Text, new RectangleF(Side, 94, ContentWidth, 28), StringAlignment.Near);
        PaintTerms(g, 130);
    }

    static void PaintTerms(Graphics g, float top)
    {
        const int indent = 16;
        int width = ContentWidth - 18;
        Font font = Theme.TextFont(15);
        using (var dotShadow = new SolidBrush(Theme.Black(170)))
        using (var dotBrush = new SolidBrush(Theme.Text))
        {
            foreach (string term in Terms)
            {
                float height = g.MeasureString(term, font, width).Height;
                g.FillEllipse(dotShadow, Side + 2, top + 9, 5, 5);
                g.FillEllipse(dotBrush, Side + 2, top + 8, 5, 5);
                Theme.DrawTextBlock(g, term, font, Theme.Text, new RectangleF(Side + indent, top, width, height + 4));
                top += height + 9;
            }
        }
    }
}
