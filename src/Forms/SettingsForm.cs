using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// The settings are a glass card too. Its glass is a picture of the screen under the window.
class SettingsForm : CardForm
{
    const int FormWidth = 560;
    const int FormHeight = 858;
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
        new Rectangle(Side, 486, PanelWidth, 178),
        new Rectangle(Side, 742, PanelWidth, 86)
    };

    static readonly Rectangle ChatBox = new Rectangle(TextLeft, 324, 300, 36);

    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);

    readonly KeyField hotkey, hotkeyAnywhere;
    readonly TextBox chat;
    readonly PillButton[] loadingButtons = new PillButton[3];
    readonly PillButton[] imprintButtons = new PillButton[2];
    readonly Slider textSize, density;
    readonly Timer watch = new Timer { Interval = 350 };
    readonly Timer animTimer = new Timer { Interval = 16 };
    readonly System.Diagnostics.Stopwatch glassClock = System.Diagnostics.Stopwatch.StartNew();

    BrowserLoading loading;
    bool cursorImprint;
    float lightTx, lightTy, aimX, aimY;
    long lastLightTick, lastDrawMs = -100;
    string warning = "";

    Glass glass;
    Bitmap background;
    Rectangle screen;
    string windowsBehind;
    bool isCapturing, captureAgain;

    public Action OpenChat;

    public bool IsSaved { get; private set; }

    public SettingsForm(Settings settings) : base(FormWidth, FormHeight, GlassRadius)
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
        chat.ContextMenuStrip = GlassMenu.ForEdit(chat, () => density.Current);
        AddImprintButtons(settings.CursorImprint);

        AddButton("Промпт", "Prompt", new Rectangle(Side, 690, 110, 40), () => AppInfo.OpenInNotepad(Settings.RulesPath));
        AddButton("Отмена", "Cancel", new Rectangle(Side + PanelWidth - 274, 690, 114, 40), Close);
        AddButton("Сохранить", "Save", new Rectangle(Side + PanelWidth - 150, 690, 150, 40), SaveAndClose).IsPrimary = true;
        AddLanguageButtons(FormWidth - 72, Rim + 6);
        Controls.Add(new SiteLink { Left = TextLeft, Top = 772, Width = TextWidth });

        animTimer.Tick += (sender, e) => StepGlassEffects();
        HookHoverLight(this);
        MouseLeave += (sender, e) => { if (!IsDragged) AimLight(0f, 0f); };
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

            Width = ChatBox.Width - 24,
            BorderStyle = BorderStyle.None,
            BackColor = Theme.Panel,
            ForeColor = Theme.Text,
            Font = FormText.Body
        };
        field.Top = ChatBox.Y + (ChatBox.Height - field.Height) / 2;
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

    void AddImprintButtons(bool enabled)
    {
        const int width = 104, gap = 8;
        int right = TextLeft + TextWidth;
        imprintButtons[0] = AddButton("Вкл.", "On", new Rectangle(right - 2 * width - gap, 612, width, 34), () => ChooseImprint(true));
        imprintButtons[1] = AddButton("Выкл.", "Off", new Rectangle(right - width, 612, width, 34), () => ChooseImprint(false));
        ChooseImprint(enabled);
    }

    void ChooseImprint(bool enabled)
    {
        cursorImprint = enabled;
        imprintButtons[0].IsPrimary = enabled;
        imprintButtons[1].IsPrimary = !enabled;
        if (glass != null)
        {
            glass.ImprintsEnabled = enabled;
            glass.PrepareImprints();
            if (!enabled)
            {
                glass.ClearMarks();
                RenderGlass();
            }
        }
        Invalidate();
    }

    void HookHoverLight(Control root)
    {
        foreach (Control child in root.Controls)
        {
            child.MouseMove += (sender, e) =>
            {
                if (IsDragged) return;
                Point pt = PointToClient(child.PointToScreen(e.Location));
                OnGlassHover(pt);
            };
            child.MouseDown += (sender, e) =>
            {
                if (e.Button == MouseButtons.Left && glass != null && cursorImprint)
                {
                    Point pt = PointToClient(child.PointToScreen(e.Location));
                    StampAt(pt);
                }
            };
        }
    }

    void OnGlassHover(Point pt)
    {
        if (glass != null && cursorImprint)
        {
            glass.Slide(pt.X, pt.Y, glassClock.ElapsedMilliseconds);
        }
        AimLight((pt.X - FormWidth * 0.5f) / FormWidth * 0.29f, (pt.Y - FormHeight * 0.5f) / FormHeight * 0.29f);
    }

    void StampAt(Point pt)
    {
        if (glass == null || !cursorImprint) return;
        glass.Touch(pt.X, pt.Y, glassClock.ElapsedMilliseconds);
        WakeGlassAnim();
        RenderGlass();
    }

    void WakeGlassAnim()
    {
        if (animTimer.Interval != 16) animTimer.Interval = 16;
        if (animTimer.Enabled) return;
        lastLightTick = glassClock.ElapsedMilliseconds - 9;
        animTimer.Start();
    }

    void AimLight(float x, float y)
    {
        if (Math.Abs(aimX - x) + Math.Abs(aimY - y) < 0.0002f) return;
        aimX = x; aimY = y;
        WakeGlassAnim();
        StepGlassEffects();
    }

    void StepGlassEffects()
    {
        if (glass == null) { animTimer.Stop(); return; }
        long now = glassClock.ElapsedMilliseconds;
        float k = 1f - (float)Math.Exp(-(now - lastLightTick) / 38.0);
        lastLightTick = now;
        lightTx += (aimX - lightTx) * k;
        lightTy += (aimY - lightTy) * k;
        bool settled = Math.Abs(aimX - lightTx) + Math.Abs(aimY - lightTy) < 0.0008f;
        if (settled)
        {
            lightTx = aimX; lightTy = aimY;
            if (!glass.HasActiveMarks(now)) animTimer.Stop();
            else if (animTimer.Interval != 33) animTimer.Interval = 33;
        }
        glass.SetTilt(lightTx, lightTy);
        if (!animTimer.Enabled || now - lastDrawMs >= 15)
        {
            RenderGlass();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && glass != null && cursorImprint)
        {
            StampAt(e.Location);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!IsDragged)
        {
            OnGlassHover(e.Location);
        }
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
                { "glass", density.Current.ToString() },
                { "cursor_imprint", cursorImprint ? "1" : "0" }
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
                Glass.Refresh(ref glass, picture, cursorImprint, lightTx, lightTy);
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

        lastDrawMs = glassClock.ElapsedMilliseconds;
        var place = new Rectangle(Left - screen.X, Top - screen.Y, FormWidth, FormHeight);
        Bitmap old = background;
        background = glass.Render(place, GlassRadius, Rim, density.Current, old, lastDrawMs);
        if (old != null && old != background)
        {
            old.Dispose();
        }
        Rectangle dirty = glass.Dirty;
        if (dirty.IsEmpty) return;
        using (var g = Graphics.FromImage(background))
        {
            // Only the pixels just copied from the GPU lost their panel layers.
            g.SetClip(dirty);
            Theme.Smooth(g);
            foreach (var panel in Panels)
            {
                if (!dirty.IntersectsWith(Rectangle.Inflate(panel, 2, 2))) continue;
                Theme.FillRound(g, panel, 40, Theme.Black(62));
                Theme.OutlineRound(g, panel, 40, Theme.White(52));
            }
            Theme.FillRound(g, ChatBox, 20, Theme.Black(71));
        }
        if (dirty.IntersectsWith(chat.Bounds)) UpdateEditBrush();
        Invalidate(dirty, true);
    }

    // Keep the native edit control for keyboard selection, paste, IME and the caret.
    // Its background brush uses the exact pixels below the field.
    IntPtr editBrush;
    [DllImport("gdi32.dll")] static extern IntPtr CreatePatternBrush(IntPtr bitmap);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, int color);

    void UpdateEditBrush()
    {
        using (var patch = background.Clone(chat.Bounds, System.Drawing.Imaging.PixelFormat.Format32bppPArgb))
        {
            IntPtr bitmap = patch.GetHbitmap();
            try
            {
                IntPtr next = CreatePatternBrush(bitmap);
                if (next == IntPtr.Zero) return;
                if (editBrush != IntPtr.Zero) DeleteObject(editBrush);
                editBrush = next;
            }
            finally { DeleteObject(bitmap); }
        }
    }

    protected override void WndProc(ref Message m)
    {
        const int EditColor = 0x0133;
        if (m.Msg == EditColor && chat != null && chat.IsHandleCreated &&
            m.LParam == chat.Handle && editBrush != IntPtr.Zero)
        {
            SetTextColor(m.WParam, ColorTranslator.ToWin32(Theme.Text));
            SetBkMode(m.WParam, 1);
            m.Result = editBrush;
            return;
        }
        base.WndProc(ref m);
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
        PaintCentered(g, warning, FormText.Caption, Color.FromArgb(255, 180, 180), 666);
    }

    static void PaintKeys(Graphics g)
    {
        PaintTitle(g, Language.Pick("Горячие клавиши", "Shortcuts"), 102);
        PaintLine(g, Language.Pick("Перевод с паузой игры", "Translate and pause the game"), 130);
        PaintLine(g, Language.Pick("Перевод без паузы в любом окне", "Translate anywhere without pausing"), 170);
        PaintNote(g, Language.Pick(
            "Выберите поле и нажмите клавишу. Backspace сбросит вторую.",
            "Click a field and press a key. Backspace clears the second."), 212);
    }

    void PaintGemini(Graphics g)
    {
        PaintTitle(g, "Gemini", 272);
        PaintNote(g, Language.Pick("Ссылка на ваш чат", "Link to your chat"), 299);

        Theme.OutlineRound(g, ChatBox, 20, Theme.White(chat.Focused ? 210 : 50));
        PaintNote(g, Language.Pick("Когда загружать Gemini", "When to load Gemini"), 370);
        PaintNote(g, AboutLoading(), 441);
    }

    void PaintLook(Graphics g)
    {
        PaintTitle(g, Language.Pick("Вид карточки", "Card appearance"), 496);
        PaintSliderLabel(g, Language.Pick("Размер текста", "Text size"), textSize.Current.ToString(), 530);
        PaintSliderLabel(g, Language.Pick("Плотность стекла", "Glass density"), density.Current + "%", 570);
        PaintLine(g, Language.Pick("Отпечаток мыши", "Mouse imprint"), 612);
    }

    static void PaintSliderLabel(Graphics g, string label, string value, int top)
    {
        PaintLine(g, label, top);
        var column = new RectangleF(TextLeft + 138, top, 54, 34);
        FormText.Draw(g, value, FormText.Value, Theme.Text, column, StringAlignment.Far);
    }

    static void PaintAuthor(Graphics g)
    {
        string free = Language.Pick(
            "Prismation Lens распространяется только бесплатно",
            "Prismation Lens is distributed free of charge");
        string scam = Language.Pick(
            "Если вы заплатили, вас обманули. Автор: ",
            "If you paid for it, you were scammed. Author: ");
        PaintCentered(g, free, FormText.Value, Theme.Text, 748);
        PaintCentered(g, scam + AppInfo.Author, FormText.Caption, FormText.Secondary, 798);
    }

    string AboutLoading()
    {
        switch (loading)
        {
            case BrowserLoading.EveryTime:
                return Language.Pick(
                    "После каждого перевода окно Gemini закрывается.",
                    "Gemini opens for each translation and closes afterwards.");
            case BrowserLoading.OnFirstUse:
                return Language.Pick(
                    "При первом переводе Gemini загружается, затем засыпает.",
                    "Gemini loads on first use and sleeps between translations.");
            default:
                return Language.Pick(
                    "Gemini загружается заранее и ждёт в спящем режиме.",
                    "Gemini loads in advance and sleeps until needed.");
        }
    }

    static void PaintTitle(Graphics g, string text, int top)
    {
        FormText.Draw(g, text, FormText.Section, Theme.Text, new RectangleF(TextLeft, top, TextWidth, 24), StringAlignment.Near);
    }

    static void PaintLine(Graphics g, string text, int top)
    {
        FormText.Draw(g, text, FormText.Body, Theme.Text, new RectangleF(TextLeft, top, TextWidth, 34), StringAlignment.Near);
    }

    static void PaintNote(Graphics g, string text, int top)
    {
        FormText.Draw(g, text, FormText.Caption, FormText.Secondary, new RectangleF(TextLeft, top, TextWidth, 22), StringAlignment.Near);
    }

    static void PaintCentered(Graphics g, string text, Font font, Color color, int top)
    {
        FormText.Draw(g, text, font, color, new RectangleF(Side, top, PanelWidth, 23), StringAlignment.Center);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            watch.Dispose();
            if (editBrush != IntPtr.Zero) { DeleteObject(editBrush); editBrush = IntPtr.Zero; }
            animTimer.Dispose();
            if (glass != null)
            {
                glass.Dispose();
                glass = null;
            }
            if (background != null)
            {
                background.Dispose();
            }
        }
        base.Dispose(disposing);
    }
}
