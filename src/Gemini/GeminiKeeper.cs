using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

// Decides when the Gemini window is opened, hidden and closed.
class GeminiKeeper
{
    readonly Control owner;
    readonly ActiveWindow active;
    Settings settings;
    DateTime lastUsedAt = DateTime.Now;
    DateTime nextLoadAt = DateTime.Now.AddSeconds(4);
    IntPtr lastGame;

    public GeminiKeeper(Control owner, ActiveWindow active)
    {
        this.owner = owner;
        this.active = active;
    }

    public GeminiTab Tab { get; private set; }

    // The frozen frame on the screen, or null.
    public Overlay Overlay { get; private set; }

    public bool IsAlive { get { return Tab != null && Tab.IsAlive; } }

    bool IsWaiting { get { return Tab != null && Tab.IsOpened && Tab.IsHidden; } }

    public void Apply(Settings fresh)
    {
        settings = fresh;
        if (Tab != null && !Tab.IsForSignIn && Overlay == null && !Tab.Fits(settings))
        {
            Close();
        }
    }

    // ----- opening -----

    // Returns null if there is no Firefox.
    public GeminiTab Open()
    {
        string program = Firefox.Find(settings.Firefox);
        if (program == null)
        {
            return null;
        }

        GeminiTab tab = Tab = NewTab(false);
        IntPtr activeBefore = Win32.GetForegroundWindow();
        Rectangle screen = (Overlay != null ? Screen.FromHandle(Overlay.Handle) : Screen.PrimaryScreen).Bounds;
        Threads.Start(() =>
        {
            var time = Stopwatch.StartNew();
            tab.Window = Firefox.OpenForCard(program, InEnglish(tab.Url), WaitingPlace(screen), tab.TextSize);
            OnWindowThread(() => FinishOpening(tab, activeBefore));
            if (tab.Window != IntPtr.Zero)
            {
                WaitUntilReady(tab);
            }
            Log.Write("page ready=" + tab.IsReady + " total ms=" + time.ElapsedMilliseconds);
            OnWindowThread(() => HideIfNotNeeded(tab));
        }, e => tab.IsOpened = true);
        return tab;
    }

    GeminiTab NewTab(bool isForSignIn)
    {
        return new GeminiTab
        {
            IsForSignIn = isForSignIn,
            Url = settings.ChatUrl,
            TextSize = settings.TextSize,
            IsEnglish = Language.IsEnglish
        };
    }

    // A new Firefox window takes the keyboard, so give it back first.
    void FinishOpening(GeminiTab tab, IntPtr activeBefore)
    {
        bool isCurrent = tab == Tab;
        if (tab.Window != IntPtr.Zero && isCurrent && Overlay != null)
        {
            Overlay.AttachPage(tab.Window);
            WindowTools.Activate(Overlay.Handle);
        }
        tab.IsOpened = true;

        if (tab.Window == IntPtr.Zero)
        {
            if (isCurrent && Overlay == null)
            {
                Tab = null;
            }
        }
        else if (!isCurrent)
        {
            WindowTools.Close(tab.Window);
        }
        else if (Overlay == null && WindowTools.IsActive(tab.Window))
        {
            bool canReturn = Win32.IsWindow(activeBefore);
            WindowTools.Activate(canReturn ? activeBefore : lastGame);
        }
    }

    void WaitUntilReady(GeminiTab tab)
    {
        var page = new GeminiPage(tab.Window, () => tab == Tab && !tab.IsHidden);
        if (page.WaitForInput() != null)
        {
            page.WaitUntilReady();
            tab.IsReady |= page.IsAlive;
        }
    }

    void HideIfNotNeeded(GeminiTab tab)
    {
        if (tab == Tab && Overlay == null && !tab.IsHidden && Win32.IsWindow(tab.Window))
        {
            Hide();
        }
    }

    // Returns false if there is no Firefox.
    public bool OpenForSignIn()
    {
        string program = Firefox.Find(settings.Firefox);
        if (program == null)
        {
            return false;
        }

        Close();
        GeminiTab tab = Tab = NewTab(true);
        Rectangle screen = Screen.PrimaryScreen.WorkingArea;
        Rectangle place = Rectangle.Inflate(screen, -screen.Width / 8, -screen.Height / 20);
        Threads.Start(() =>
        {
            tab.Window = Firefox.OpenForSignIn(program, tab.Url, place);
            tab.IsOpened = true;
            OnWindowThread(() =>
            {
                if (tab != Tab && tab.Window != IntPtr.Zero)
                {
                    WindowTools.Close(tab.Window);
                }
            });
        }, e => tab.IsOpened = true);
        return true;
    }

    // Button names are recognised in English, so the page is asked for in English.
    static string InEnglish(string url)
    {
        return url.Contains("hl=") ? url : url + (url.Contains("?") ? "&" : "?") + "hl=en";
    }

    // Until a word is chosen, the window waits behind the frame in the corner.
    static Rectangle WaitingPlace(Rectangle screen)
    {
        return new Rectangle(screen.Right - 460, screen.Bottom - 400, 432, 366);
    }

    // ----- translation -----

    public void StartTranslation(Overlay overlay, IntPtr game, Rectangle screen)
    {
        Overlay = overlay;
        lastGame = game;
        if (Tab != null && Tab.IsForSignIn)
        {
            Close();
        }
        if (!IsAlive)
        {
            Open();
            return;
        }

        Tab.IsHidden = false;
        if (Tab.IsOpened)
        {
            overlay.AttachPage(Tab.Window);
            Firefox.WakeBehindFrame(Tab.Window, WaitingPlace(screen));
        }
    }

    // The window is not closed but hidden, so the next translation starts at once.
    public void FinishTranslation()
    {
        Overlay = null;
        lastUsedAt = DateTime.Now;
        if (Tab == null || !Tab.IsOpened)
        {
            return;
        }

        if (!Win32.IsWindow(Tab.Window))
        {
            Tab = null;
            nextLoadAt = DateTime.Now.AddSeconds(5);
        }
        else if (settings.Loading != BrowserLoading.EveryTime && !Tab.IsTired)
        {
            Hide();
        }
        else
        {
            Close();
        }
    }

    public void Forget(GeminiTab tab)
    {
        if (tab == Tab)
        {
            Tab = null;
        }
    }

    void Hide()
    {
        Tab.IsHidden = true;
        Firefox.Hide(Tab.Window);
        Log.Write("page parked");
    }

    public void Close()
    {
        if (Tab != null && Tab.Window != IntPtr.Zero)
        {
            WindowTools.Close(Tab.Window);
        }
        Tab = null;
    }

    // ----- between translations -----

    // Called every few seconds.
    public void CheckIdle()
    {
        if (Overlay != null)
        {
            return;
        }
        if (settings.Loading == BrowserLoading.InAdvance)
        {
            LoadInAdvance();
        }
        else if (IsWaiting && IsUnusedForLong())
        {
            Log.Write("browser closed: idle");
            Close();
        }
    }

    bool IsUnusedForLong()
    {
        int minutes = settings.CloseAfterMinutes;
        return minutes > 0 && (DateTime.Now - lastUsedAt).TotalMinutes >= minutes;
    }

    // A new window takes the keyboard for a moment: never during a game or while the user is typing.
    void LoadInAdvance()
    {
        if (IsWaiting && !Win32.IsWindow(Tab.Window))
        {
            Tab = null;
            nextLoadAt = DateTime.Now.AddSeconds(8);
            Log.Write("page was closed by something else");
        }
        if (!IsAlive && DateTime.Now >= nextLoadAt && !active.IsGame && Keyboard.IdleSeconds >= 2)
        {
            nextLoadAt = DateTime.Now.AddSeconds(60);
            Open();
        }
    }

    void OnWindowThread(Action action)
    {
        owner.BeginInvoke(action);
    }
}
