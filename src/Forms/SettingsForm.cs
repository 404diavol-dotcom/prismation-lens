using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The settings are a glass card too. Its glass is a picture of the screen under the window.
class SettingsForm : CardForm
{
    const int FormWidth = 560;
    const int FormHeight = 814;
    const int Rim = 28;
    const int GlassRadius = 36;
    const int Side = 38;
    const int PanelWidth = FormWidth - 2 * Side;
    const int TextLeft = Side + 20;
    const int TextWidth = PanelWidth - 40;
    const int HiddenFromCapture = 0x11;

    static readonly Rectangle[] Panels =
    {
        new Rectangle(Side, 92, PanelWidth, 158),
        new Rectangle(Side, 262, PanelWidth, 212),
        new Rectangle(Side, 486, PanelWidth, 134),
        new Rectangle(Side, 698, PanelWidth, 86)
    };

    static readonly Rectangle ChatBox = new Rectangle(TextLeft, 324, 300, 36);

    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

    readonly KeyField hotkey, hotkeyAnywhere;
    readonly TextBox chat;
    readonly PillButton[] loadingButtons = new PillButton[3];
    readonly Slider textSize, density;
    readonly Timer watch = new Timer { Interval = 350 };

    BrowserLoading loading;
    string warning = "";

    Glass glass;
    Bitmap background;
    Rectangle screen;
    string windowsBehind;
    bool isCapturing, captureAgain;

    public Action OpenChat;

    public bool IsSaved { get; private set; }

    public SettingsForm(Settings settings) : base(FormWidth, FormHeight, 74)
    {
        SetLabel(this, () => AppInfo.Name + Language.Pick(": настройки", ": settings"));
        PutInTheMiddle();

        var close = new CloseButton { Bounds = new Rectangle(FormWidth - Rim - 38, Rim + 6, 32, 32), TabStop = false };
        close.Click += (sender, e) => Close();
        Controls.Add(close);

        hotkey = AddKeyField(130, settings.Hotkey);
        hotkeyAnywhere = AddKeyField(170, settings.HotkeyAnywhere);
        hotkeyAnywhere.CanBeEmpty = true;

        chat = AddChatField(settings.ChatUrl);
        AddButton("Открыть чат", "Open chat", new Rectangle(TextLeft + TextWidth - 134, 322, 134, 40), SaveAndOpenChat);
        AddLoadingButtons(settings.Loading);

        textSize = AddSlider(532, 14, 24, settings.TextSize);
        textSize.Changed += Invalidate;
        density = AddSlider(572, 50, 95, settings.GlassDensity);
        density.Changed += RenderGlass;

        AddButton("Промпт", "Prompt", new Rectangle(Side, 646, 110, 40), () => AppInfo.OpenInNotepad(Settings.RulesPath));
        AddButton("Отмена", "Cancel", new Rectangle(Side + PanelWidth - 274, 646, 114, 40), Close);
        AddButton("Сохранить", "Save", new Rectangle(Side + PanelWidth - 150, 646, 150, 40), SaveAndClose).IsPrimary = true;
        AddLanguageButtons(FormWidth - 72, Rim + 6);
        Controls.Add(new SiteLink { Left = TextLeft, Top = 728, Width = TextWidth });

        CaptureScreen();
    }

    // ----- building -----

    void PutInTheMiddle()
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        StartPosition = FormStartPosition.Manual;
        Location = new Point(area.X + (area.Width - FormWidth) / 2, area.Y + Math.Max(0, (area.Height - FormHeight) / 2));
    }

    KeyField AddKeyField(int top, string combination)
    {
        var field = new KeyField { Combination = combination, Left = TextLeft + TextWidth - 134, Top = top, Width = 134 };
        Controls.Add(field);
        return field;
    }

    Slider AddSlider(int top, int least, int most, int value)
    {
        var slider = new Slider(least, most, value) { Left = TextLeft + 206, Top = top, Width = TextWidth - 206 };
        Controls.Add(slider);
        return slider;
    }

    TextBox AddChatField(string url)
    {
        var field = new TextBox
        {
            Text = url,
            Left = ChatBox.X + 12,
            Top = ChatBox.Y + 8,
            Width = ChatBox.Width - 24,
            BorderStyle = BorderStyle.None,
            ForeColor = Theme.Text,
            Font = Theme.TextFont(15)
        };
        field.GotFocus += (sender, e) => Invalidate();
        field.LostFocus += (sender, e) => Invalidate();
        Controls.Add(field);
        return field;
    }

    void AddLoadingButtons(BrowserLoading chosen)
    {
        const int gap = 10;
        int width = (TextWidth - 2 * gap) / 3;
        Func<int, Rectangle> place = i => new Rectangle(TextLeft + i * (width + gap), 396, width, 40);
        loadingButtons[0] = AddButton("Каждый раз", "Every time", place(0), () => ChooseLoading(BrowserLoading.EveryTime));
        loadingButtons[1] = AddButton("При первом", "On first use", place(1), () => ChooseLoading(BrowserLoading.OnFirstUse));
        loadingButtons[2] = AddButton("Заранее", "In advance", place(2), () => ChooseLoading(BrowserLoading.InAdvance));
        ChooseLoading(chosen);
    }

    void ChooseLoading(BrowserLoading chosen)
    {
        loading = chosen;
        for (int i = 0; i < loadingButtons.Length; i++)
        {
            loadingButtons[i].IsPrimary = i == (int)chosen;
        }
        Invalidate();
    }

    // ----- saving -----

    void SaveAndClose()
    {
        if (TrySave())
        {
            Close();
        }
    }

    void SaveAndOpenChat()
    {
        if (TrySave())
        {
            Close();
            if (OpenChat != null)
            {
                OpenChat();
            }
        }
    }

    bool TrySave()
    {
        string url = chat.Text.Trim();
        if (!IsGeminiAddress(url))
        {
            return Warn(Language.Pick(
                "Ссылка должна начинаться с https://gemini.google.com/",
                "The link must start with https://gemini.google.com/"));
        }
        if (hotkey.Combination == hotkeyAnywhere.Combination)
        {
            return Warn(Language.Pick("Выберите две разные клавиши", "Choose two different keys"));
        }

        try
        {
            Settings.Save(new Dictionary<string, string>
            {
                { "hotkey", hotkey.Combination },
                { "hotkey_anywhere", hotkeyAnywhere.Combination },
                { "chat_url", url },
                { "ui_language", Language.IsEnglish ? "en" : "ru" },
                { "keep_browser", ((int)loading).ToString() },
                { "text_size", textSize.Current.ToString() },
                { "glass", density.Current.ToString() }
            });
        }
        catch (Exception e)
        {
            return Warn(Language.Pick("Не удалось сохранить: ", "Could not save: ") + e.Message);
        }
        IsSaved = true;
        return true;
    }

    static bool IsGeminiAddress(string text)
    {
        Uri address;
        return Uri.TryCreate(text, UriKind.Absolute, out address) && address.Scheme == "https" && address.Host == "gemini.google.com";
    }

    // Always returns false: nothing has been saved.
    bool Warn(string text)
    {
        warning = text;
        Invalidate();
        return false;
    }

    protected override void OnLanguageChanged()
    {
        warning = "";
    }

    // ----- glass -----

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        bool isUserTyping = hotkey.IsClicked || hotkeyAnywhere.IsClicked || ActiveControl == chat;
        if (!isUserTyping)
        {
            ActiveControl = null;
        }
        watch.Tick += (sender, args) => CheckBehind();
        watch.Start();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (Visible)
        {
            CaptureScreen();
        }
    }

    protected override void OnDragged()
    {
        if (Screen.FromRectangle(Bounds).Bounds != screen)
        {
            CaptureScreen();
        }
        else
        {
            RenderGlass();
        }
        Update();
    }

    // Takes a new picture when something under the window has changed.
    void CheckBehind()
    {
        if (IsDragged || isCapturing || !Visible || WindowState == FormWindowState.Minimized)
        {
            return;
        }

        string now = WindowsBehind.Describe(this);
        bool hasChanged = windowsBehind != null && now != windowsBehind;
        windowsBehind = now;
        if (hasChanged || captureAgain)
        {
            // Windows open and close with an animation, so look once more a little later.
            captureAgain = hasChanged;
            CaptureScreen();
        }
    }

    void CaptureScreen()
    {
        if (isCapturing)
        {
            return;
        }
        isCapturing = true;
        try
        {
            screen = Screen.FromRectangle(Bounds).Bounds;
            using (var picture = CaptureWithoutThisWindow())
            {
                glass = new Glass(picture);
            }
        }
        catch (Exception e)
        {
            Log.Write("settings glass: " + e.Message);
        }
        finally
        {
            isCapturing = false;
        }
        RenderGlass();
    }

    // The window leaves the picture for a moment, on the screen it stays visible.
    Bitmap CaptureWithoutThisWindow()
    {
        if (!IsHandleCreated || !Visible)
        {
            return ScreenGrabber.CopyFromScreen(screen);
        }

        SetWindowDisplayAffinity(Handle, HiddenFromCapture);
        try
        {
            Win32.DwmFlush();
            Win32.DwmFlush();
            return ScreenGrabber.CopyFromScreen(screen);
        }
        finally
        {
            SetWindowDisplayAffinity(Handle, 0);
        }
    }

    void RenderGlass()
    {
        if (glass == null)
        {
            return;
        }

        var place = new Rectangle(Left - screen.X, Top - screen.Y, FormWidth, FormHeight);
        Bitmap old = background;
        background = glass.Render(place, GlassRadius, Rim, density.Current, old);
        if (old != null && old != background)
        {
            old.Dispose();
        }
        using (var g = Graphics.FromImage(background))
        {
            Theme.Smooth(g);
            foreach (var panel in Panels)
            {
                Theme.FillRound(g, panel, 40, Theme.White(17));
                Theme.OutlineRound(g, panel, 40, Theme.White(40));
            }
        }

        // A Windows text field cannot be transparent, so it takes the colour of the glass under it.
        chat.BackColor = Darker(AverageColor(background, Rectangle.Inflate(ChatBox, -8, -4)));
        Invalidate(true);
    }

    static Color AverageColor(Bitmap picture, Rectangle area)
    {
        int red = 0, green = 0, blue = 0, count = 0;
        for (int y = area.Y; y < area.Bottom; y += 6)
        {
            for (int x = area.X; x < area.Right; x += 9)
            {
                Color color = picture.GetPixel(x, y);
                red += color.R;
                green += color.G;
                blue += color.B;
                count++;
            }
        }
        return Color.FromArgb(red / count, green / count, blue / count);
    }

    static Color Darker(Color color)
    {
        const double part = 0.72;
        return Color.FromArgb((int)(color.R * part), (int)(color.G * part), (int)(color.B * part));
    }

    // ----- painting -----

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
        PaintHeader(g, new Rectangle(Side + 2, Rim + 4, 38, 38));
        PaintRainbow(g, new Rectangle(Side + 14, 80, PanelWidth - 28, 2));
        PaintKeys(g);
        PaintGemini(g);
        PaintLook(g);
        PaintAuthor(g);
        PaintCentered(g, warning, Theme.TextFont(13), Color.FromArgb(255, 180, 180), 622);
    }

    static void PaintKeys(Graphics g)
    {
        PaintTitle(g, Language.Pick("Клавиши", "Keys"), 102);
        PaintLine(g, Language.Pick("Перевод с паузой игры", "Translate and pause the game"), 130);
        PaintLine(g, Language.Pick("Перевод без паузы, везде", "Translate without pause, anywhere"), 170);
        PaintNote(g, Language.Pick(
            "Кликните по полю и нажмите клавишу. Backspace отключает вторую.",
            "Click a field and press a key. Backspace turns the second one off."), 212);
    }

    void PaintGemini(Graphics g)
    {
        PaintTitle(g, "Gemini", 272);
        PaintNote(g, Language.Pick("Ссылка на ваш чат", "Link to your chat"), 299);
        Theme.FillRound(g, ChatBox, 20, chat.BackColor);
        Theme.OutlineRound(g, ChatBox, 20, Theme.White(chat.Focused ? 210 : 50));
        PaintNote(g, Language.Pick("Когда загружать Gemini", "When to load Gemini"), 370);
        PaintNote(g, AboutLoading(), 441);
    }

    void PaintLook(Graphics g)
    {
        PaintTitle(g, Language.Pick("Вид карточки", "Card look"), 496);
        PaintLine(g, Language.Pick("Размер текста: ", "Text size: ") + textSize.Current, 530);
        PaintLine(g, Language.Pick("Плотность стекла: ", "Glass density: ") + density.Current + "%", 570);
    }

    static void PaintAuthor(Graphics g)
    {
        string free = Language.Pick(
            "Prismation Lens распространяется ТОЛЬКО бесплатно",
            "Prismation Lens is distributed ONLY for free");
        string scam = Language.Pick(
            "Если вы за неё заплатили — вас обманули. Автор: ",
            "If you paid for it, you were scammed. Author: ");
        PaintCentered(g, free, Theme.StrongFont(15), Theme.Text, 704);
        PaintCentered(g, scam + AppInfo.Author, Theme.TextFont(13), Theme.Gray(225), 754);
    }

    string AboutLoading()
    {
        switch (loading)
        {
            case BrowserLoading.EveryTime:
                return Language.Pick(
                    "Меньше всего памяти, но каждый раз ждать около 4 секунд.",
                    "Least memory, but about 4 seconds of waiting every time.");
            case BrowserLoading.OnFirstUse:
                return Language.Pick(
                    "До первого перевода память свободна, потом всё быстро.",
                    "No memory used until the first translation, then fast.");
            default:
                return Language.Pick(
                    "Быстро с первого раза, но чат загружается ещё до перевода.",
                    "Fast from the start, but the chat loads before you need it.");
        }
    }

    static void PaintTitle(Graphics g, string text, int top)
    {
        Theme.DrawText(g, text, Theme.StrongFont(16), Theme.Text, new RectangleF(TextLeft, top, TextWidth, 24), StringAlignment.Near);
    }

    static void PaintLine(Graphics g, string text, int top)
    {
        Theme.DrawText(g, text, Theme.TextFont(15), Theme.Gray(232), new RectangleF(TextLeft, top, TextWidth, 34), StringAlignment.Near);
    }

    static void PaintNote(Graphics g, string text, int top)
    {
        Theme.DrawText(g, text, Theme.TextFont(13), Theme.Gray(205), new RectangleF(TextLeft, top, TextWidth, 22), StringAlignment.Near);
    }

    static void PaintCentered(Graphics g, string text, Font font, Color color, int top)
    {
        Theme.DrawText(g, text, font, color, new RectangleF(Side, top, PanelWidth, 23), StringAlignment.Center);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            watch.Dispose();
            if (background != null)
            {
                background.Dispose();
            }
        }
        base.Dispose(disposing);
    }
}
