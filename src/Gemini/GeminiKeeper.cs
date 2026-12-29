using System;
using System.Drawing;
using System.Windows.Forms;

// Decides when the Gemini chat is loaded, put to sleep and closed.
class GeminiKeeper
{
    readonly ActiveWindow active;
    Settings settings;
    SignInWindow signIn;
    DateTime lastUsedAt = DateTime.Now;
    DateTime nextLoadAt = DateTime.Now.AddSeconds(4);
    bool isTranslating;

    public GeminiKeeper(ActiveWindow active)
    {
        this.active = active;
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
    }

    // ----- translation -----

    // Returns null if there is no WebView2 in this Windows.
    public ChatWindow StartTranslation(Rectangle screen)
    {
        isTranslating = true;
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
    }

    bool Load(Rectangle place)
    {
        if (!BrowserWindow.IsInstalled)
        {
            return false;
        }
        Chat = new ChatWindow(settings, place);
        return true;
    }

    // Until a word is chosen, the window waits behind the frame in the corner.
    static Rectangle WaitingPlace(Rectangle screen)
    {
        return new Rectangle(screen.Right - 460, screen.Bottom - 400, 432, 366);
    }

    public void Close()
    {
        if (IsAlive)
        {
            Chat.Close();
        }
        Chat = null;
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
            signIn.Show();
        }
        WindowTools.Activate(signIn.Handle);
        return true;
    }

    // ----- between translations -----

    // Called every few seconds.
    public void CheckIdle()
    {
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

        if (IsAlive && Chat.IsLoaded && !Chat.IsAsleep)
        {
            Chat.Sleep();
        }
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
