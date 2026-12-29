using System;
using System.Drawing;
using System.Windows.Forms;

// The icon near the clock. An invisible window receives the hotkeys and starts translations.
class TrayApp : Form
{
    readonly NotifyIcon tray;
    readonly GlassMenu menu = new GlassMenu();
    GlassMessage tip;
    readonly ActiveWindow active = new ActiveWindow();
    readonly HotkeyWatcher hotkeys;
    readonly GeminiKeeper gemini;
    readonly Timer hotkeyTimer = new Timer { Interval = 250 };
    readonly Timer memoryTimer = new Timer { Interval = 2500 };
    readonly Timer sessionTimer = new Timer { Interval = 100 };

    Settings settings;
    SettingsForm settingsForm;
    TranslationSession session;
    bool isLeaving;

    public TrayApp()
    {
        Text = "PrismationHost";
        ShowInTaskbar = false;
        CreateHandle();
        hotkeys = new HotkeyWatcher(Handle, active);
        gemini = new GeminiKeeper(active);
        tray = new NotifyIcon
        {
            Icon = AppInfo.LoadIcon(SystemInformation.SmallIconSize),
            Text = AppInfo.Name,
            Visible = true,
            ContextMenuStrip = menu
        };
        tray.MouseClick += (sender, e) => OnTrayClick(e.Button);

        ApplySettings(!Settings.IsFirstStart);
        hotkeyTimer.Tick += (sender, e) => UpdateHotkeys();
        hotkeyTimer.Start();
        memoryTimer.Tick += (sender, e) => ReleaseIdleMemory();
        sessionTimer.Tick += (sender, e) => FinishIfWindowIsLost();
        if (Settings.IsFirstStart)
        {
            BeginInvoke((Action)ShowSettings);
        }
    }

    protected override void SetVisibleCore(bool value)
    {
        base.SetVisibleCore(false);
    }

    // ----- menu -----

    // Called when the language changes and when a translation starts or ends.
    void FillMenu()
    {
        menu.Density = settings.GlassDensity;
        while (menu.Items.Count > 0)
        {
            var item = menu.Items[0];
            menu.Items.RemoveAt(0);
            item.Dispose();
        }
        if (session != null)
        {
            AddMenuItem(Language.Pick("Закрыть перевод и вернуться в игру", "Close and return to the game"), () => ReturnToGame());
        }
        AddMenuItem(Language.Pick("Настройки", "Settings"), ShowSettings);
        AddMenuItem(Language.Pick("Открыть чат Gemini", "Open Gemini chat"), OpenChat);
        menu.Items.Add(new ToolStripSeparator());
        AddMenuItem(Language.Pick("Выход", "Exit"), Exit);
    }

    void AddMenuItem(string text, Action onClick)
    {
        var item = new ToolStripMenuItem(text) { Padding = new Padding(4, 5, 4, 5) };
        // After the menu has closed: the action may fill it again.
        item.Click += (sender, e) => BeginInvoke(onClick);
        menu.Items.Add(item);
    }

    void OnTrayClick(MouseButtons button)
    {
        if (button == MouseButtons.Left && session == null)
        {
            ShowSettings();
        }
    }

    void Exit()
    {
        Finish();
        gemini.Close();
        Application.Exit();
    }

    void ShowTip(string text)
    {
        if (tip != null && !tip.IsDisposed) tip.Close();
        tip = new GlassMessage(text, settings.GlassDensity, true);
        tip.Show();
    }

    // ----- settings -----

    void ShowSettings()
    {
        if (settingsForm != null)
        {
            settingsForm.Activate();
            return;
        }

        Finish();
        hotkeyTimer.Stop();
        hotkeys.ReleaseAll();
        settings = Settings.Load();
        settingsForm = new SettingsForm(settings) { OpenChat = OpenChat };
        settingsForm.FormClosed += (sender, e) =>
        {
            bool isSaved = settingsForm.IsSaved;
            settingsForm.Dispose();
            settingsForm = null;
            ApplySettings(isSaved);
            hotkeyTimer.Start();
        };
        settingsForm.Show();
        WindowTools.Activate(settingsForm.Handle);
    }

    void ApplySettings(bool showTip)
    {
        settings = Settings.Load();
        active.WindowedGames = settings.WindowedGames;
        FillMenu();
        gemini.Apply(settings);
        string busy = hotkeys.Apply(settings);
        if (busy != null)
        {
            ShowTip(Language.Pick(
                "Клавиша " + busy + " занята другой программой. Выберите другую в настройках.",
                busy + " is used by another program. Choose another key in settings."));
        }
        else if (showTip)
        {
            ShowTip(HowToStart());
        }
    }

    string HowToStart()
    {
        string main = settings.Hotkey;
        string anywhere = settings.HotkeyAnywhere;
        bool hasAnywhere = hotkeys.AnywhereKey != Keys.None;
        return Language.Pick(
            "Нажмите " + main + " в игре, чтобы перевести слово" + (hasAnywhere ? ", или " + anywhere + " в любой программе" : ""),
            "Press " + main + " in a game to translate a word" + (hasAnywhere ? ", or " + anywhere + " in any program" : ""));
    }

    // The user signs in to Google once, outside games.
    void OpenChat()
    {
        if (session == null && !gemini.OpenForSignIn())
        {
            ShowTip(Language.Pick(
                "Нужен WebView2 Runtime: установите его с сайта Microsoft.",
                "WebView2 Runtime is required: install it from the Microsoft site."));
        }
    }

    // ----- translation -----

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == Win32.HotkeyMessage)
        {
            OnHotkey((int)message.WParam);
            return;
        }
        base.WndProc(ref message);
    }

    void OnHotkey(int id)
    {
        if (session != null)
        {
            ReturnToGame();
        }
        else if (id != HotkeyWatcher.EscapeId && settingsForm == null && hotkeys.CanStart(id))
        {
            Start(id != HotkeyWatcher.AnywhereId);
        }
    }

    void UpdateHotkeys()
    {
        if (settingsForm == null)
        {
            hotkeys.Update(session);
        }
    }

    void Start(bool withPause)
    {
        Log.Write("starting translation: " + (withPause ? "game" : "anywhere"));
        GameReturner.Cancel();
        memoryTimer.Stop();
        session = new TranslationSession(this, settings, gemini, active, withPause);
        session.CloseRequested = () => ReturnToGame();
        session.OpenChatRequested = () => ReturnToGame(OpenChat);
        hotkeys.SetEscape(true);
        hotkeys.Update(session);
        hotkeyTimer.Stop();
        FillMenu();
        session.Start();
        sessionTimer.Start();
    }

    // Waits until nothing is pressed, so the game does not see the click that closed the card.
    void ReturnToGame(Action then = null)
    {
        if (isLeaving)
        {
            return;
        }
        isLeaving = true;
        TranslationSession leaving = session;
        GameReturner.WhenKeysAreReleased(new[] { hotkeys.MainKey, hotkeys.AnywhereKey }, () =>
        {
            isLeaving = false;
            if (session != leaving)
            {
                return;
            }
            Finish();
            if (then != null)
            {
                then();
            }
        });
    }

    void FinishIfWindowIsLost()
    {
        if (session != null && session.HasLostWindow)
        {
            Finish();
        }
    }

    void Finish()
    {
        if (session == null)
        {
            GameFreezer.Resume();
            return;
        }
        TranslationSession finished = session;
        session = null;
        sessionTimer.Stop();
        hotkeys.SetEscape(false);
        FillMenu();
        finished.Finish();
        hotkeys.Update(null);
        hotkeyTimer.Start();
        memoryTimer.Start();
    }

    // Rapid translations share a single cleanup after the last one.
    void ReleaseIdleMemory()
    {
        memoryTimer.Stop();
        if (session != null || settingsForm != null) return;
        using (var self = System.Diagnostics.Process.GetCurrentProcess())
            ProcessTools.ReleaseMemory(self);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tray.Visible = false;
            tray.Dispose();
            menu.Dispose();
            if (tip != null) tip.Dispose();
            hotkeyTimer.Dispose();
            memoryTimer.Dispose();
            gemini.Dispose();
            sessionTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
