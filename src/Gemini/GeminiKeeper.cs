using System;
using System.Drawing;
using System.Windows.Forms;

// Decides when the Gemini chat is loaded, put to sleep and closed.
sealed class GeminiKeeper : IDisposable
{
    const int RetryMs = 3000;
    readonly Timer idle = new Timer();
    readonly ActiveWindow active;
    Settings settings;
    SignInWindow signIn;
    DateTime lastUsedAt = DateTime.Now;
    DateTime nextLoadAt = DateTime.Now.AddSeconds(4);
    bool isTranslating;

    public GeminiKeeper(ActiveWindow active)
    {
        this.active = active;
        idle.Tick += (sender, e) => CheckIdle();
    }

    ChatWindow Chat { get; set; }

    bool IsAlive { get { return Chat != null && !Chat.IsDisposed; } }

    public void Apply(Settings fresh)
    {
        settings = fresh;
        if (IsAlive && !isTranslating && (settings.Loading == BrowserLoading.EveryTime || !Chat.Fits(settings)))
        {
            Close();
        }
        ScheduleIdleCheck();
    }

    // ----- translation -----

    // Returns null if there is no WebView2 in this Windows.
    public ChatWindow StartTranslation(Rectangle screen)
    {
        isTranslating = true;
        idle.Stop();
        Rectangle place = WaitingPlace(screen);
        if (!IsAlive && !Load(place))
        {
            return null;
        }
        Chat.WakeBehindFrame(place);
        Chat.StartCard();
        return Chat;
    }

    // The page is not closed but put to sleep, so the next translation starts at once.
    public void FinishTranslation()
    {
        isTranslating = false;
        lastUsedAt = DateTime.Now;
        if (!IsAlive)
        {
            ScheduleIdleCheck();
            return;
        }

        Chat.Reported = null;
        if (settings.Loading == BrowserLoading.EveryTime || Chat.IsTired)
        {
            Close();
        }
        else
        {
            Chat.Sleep();
        }
        ScheduleIdleCheck();
    }

    bool Load(Rectangle place)
    {
        if (!BrowserWindow.IsInstalled)
        {
            return false;
        }
        Chat = new ChatWindow(settings, place);
        Chat.FormClosed += OnChatClosed;
        return true;
    }

    void OnChatClosed(object sender, FormClosedEventArgs e)
    {
        Chat = null;
        ScheduleIdleCheck();
    }

    // Until a word is chosen, the window waits behind the frame in the corner.
    static Rectangle WaitingPlace(Rectangle screen)
    {
        return new Rectangle(screen.Right - 460, screen.Bottom - 400, 432, 366);
    }

    public void Close()
    {
        idle.Stop();
        if (IsAlive)
        {
            Chat.FormClosed -= OnChatClosed;
            Chat.Close();
        }
        Chat = null;
    }

    public void Dispose()
    {
        Close();
        if (signIn != null && !signIn.IsDisposed) signIn.Close();
        idle.Dispose();
    }

    // ----- signing in -----

    // Returns false if there is no WebView2 in this Windows.
    public bool OpenForSignIn()
    {
        if (!BrowserWindow.IsInstalled)
        {
            return false;
        }

        // The chat has to be loaded again after signing in.
        Close();
        if (signIn == null || signIn.IsDisposed)
        {
            signIn = new SignInWindow(settings.ChatUrl);
            signIn.FormClosed += (sender, e) => { signIn = null; ScheduleIdleCheck(); };
            signIn.Show();
        }
        WindowTools.Activate(signIn.Handle);
        return true;
    }

    // ----- between translations -----

    // No periodic wakeups for a closed browser or a suspended preload.
    void ScheduleIdleCheck()
    {
        idle.Stop();
        if (isTranslating || (signIn != null && !signIn.IsDisposed)) return;
        int delay = RetryMs;
        if (!IsAlive)
        {
            if (settings.Loading != BrowserLoading.InAdvance) return;
            delay = (int)Math.Max(RetryMs, (nextLoadAt - DateTime.Now).TotalMilliseconds);
        }
        else if (Chat.IsAsleep && !Chat.IsSuspending)
        {
            if (settings.Loading == BrowserLoading.InAdvance || settings.CloseAfterMinutes <= 0) return;
            double remaining = settings.CloseAfterMinutes * 60000.0 - (DateTime.Now - lastUsedAt).TotalMilliseconds;
            delay = (int)Math.Max(1, Math.Min(int.MaxValue, Math.Ceiling(remaining)));
        }
        idle.Interval = delay;
        idle.Start();
    }

    public void CheckIdle()
    {
        idle.Stop();
        if (isTranslating)
        {
            return;
        }

        if (settings.Loading == BrowserLoading.InAdvance)
        {
            LoadInAdvance();
        }
        else if (IsAlive && IsUnusedForLong())
        {
            Log.Write("browser closed: idle");
            Close();
        }

        if (IsAlive && Chat.IsLoaded && !Chat.IsAsleep && !Chat.IsSuspending)
        {
            Chat.Sleep();
        }
        ScheduleIdleCheck();
    }

    bool IsUnusedForLong()
    {
        int minutes = settings.CloseAfterMinutes;
        return minutes > 0 && (DateTime.Now - lastUsedAt).TotalMinutes >= minutes;
    }

    // Loading takes the processor for a moment: never during a game.
    void LoadInAdvance()
    {
        if (signIn != null && !signIn.IsDisposed) return;
        if (!IsAlive && DateTime.Now >= nextLoadAt && !active.IsGame)
        {
            nextLoadAt = DateTime.Now.AddSeconds(60);
            Load(WaitingPlace(Screen.PrimaryScreen.Bounds));
        }
    }
}
