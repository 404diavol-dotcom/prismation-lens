using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

// Owns the captured frame and the lifetime of one translation.
partial class TranslationSession
{
    // Recognition can begin before a requested pause takes effect.
    const int OcrWorkers = 2;

    static readonly Size UsualCardSize = new Size(460, 440);

    readonly Control owner;
    readonly Settings settings;
    readonly GeminiKeeper gemini;
    ChatWindow chat;
    readonly Overlay overlay;

    readonly IntPtr game;
    readonly int gameId;
    readonly string gameName;
    readonly string pauseMode;
    readonly Stopwatch sinceStart = Stopwatch.StartNew();
    readonly object freezing = new object();
    CancellationTokenSource recognition;
    volatile bool isOver;

    // The user wants to leave: by the cross, or by the button of the card that opens the chat.
    public Action CloseRequested, OpenChatRequested;

    public TranslationSession(Control owner, Settings settings, GeminiKeeper gemini, ActiveWindow active, bool withPause)
    {
        this.owner = owner;
        this.settings = settings;
        this.gemini = gemini;

        game = Win32.GetForegroundWindow();
        gameId = WindowTools.ProcessIdOf(game);
        gameName = NameOf(game, gameId);
        Screen screen = Screen.FromHandle(game);
        Bitmap frame = ScreenGrabber.Grab(screen);
        IsGame = active.IsGame;
        pauseMode = withPause ? settings.PauseMode : "none";
        if (pauseMode == "esc")
        {
            Keyboard.Tap(Keys.Escape);
            Thread.Sleep(60);
        }

        overlay = new Overlay(frame, screen.Bounds, settings.GlassDensity, SavedCardSize(), settings.CursorImprint);
        overlay.Dismissed = () => CloseRequested();
        overlay.CardButtonClicked = () => OpenChatRequested();
        overlay.Asked = Ask;
    }

    public bool IsGame { get; private set; }

    // The browser or the game itself was closed.
    public bool HasLostWindow
    {
        get
        {
            bool isPageLost = overlay.PageWindow != IntPtr.Zero && !Win32.IsWindow(overlay.PageWindow);
            return isPageLost || !Win32.IsWindow(game);
        }
    }

    static string NameOf(IntPtr window, int processId)
    {
        string title = WindowTools.TitleOf(window);
        return title != "" ? title : ProcessTools.NameOf(processId) ?? "";
    }

    static Size SavedCardSize()
    {
        Size size = Settings.LoadCardSize(UsualCardSize);
        return new Size(
            Math.Max(Overlay.MinCardWidth, Math.Min(Overlay.MaxCardWidth, size.Width)),
            Math.Max(Overlay.MinCardHeight, Math.Min(1400, size.Height)));
    }

    // ----- start -----

    public void Start()
    {
        ProcessTools.SetOwnPriority(ProcessPriorityClass.BelowNormal);
        overlay.Show();
        WindowTools.Activate(overlay.Handle);
        overlay.Update();
        OpenChat();

        bool willPause = pauseMode == "freeze" && TryToFreeze();
        if (!willPause)
        {
            HoldKeyboard();
        }
        Recognize();
    }

    // The page wakes up or loads while the user is choosing a word.
    void OpenChat()
    {
        chat = gemini.StartTranslation(overlay.Bounds);
        if (chat != null)
        {
            chat.Reported = OnReport;
            overlay.AttachPage(chat.Handle);
        }
    }

    bool TryToFreeze()
    {
        string reason = GameFreezer.WhyNot(gameId, settings.NeverFreeze);
        if (reason != null)
        {
            Log.Write("no freeze: " + reason);
            overlay.Warning = Language.Pick("Игра не на паузе: ", "The game is not paused: ") + reason;
            return false;
        }

        ThreadPool.QueueUserWorkItem(unused => FreezeSoon());
        return true;
    }

    // The game needs a moment to give the screen away, otherwise exclusive fullscreen may hang.
    void FreezeSoon()
    {
        Thread.Sleep(settings.FreezeDelayMs);
        bool isFrozen;
        lock (freezing)
        {
            if (isOver)
            {
                return;
            }
            isFrozen = GameFreezer.Freeze(gameId);
            if (isFrozen) ProcessTools.SetOwnPriority(ProcessPriorityClass.Normal);
        }
        Log.Write("freeze after ms=" + sinceStart.ElapsedMilliseconds);
        if (!isFrozen)
        {
            OnWindowThread(() => overlay.Warning = Language.Pick(
                "Игра не на паузе: возможно, она запущена от имени администратора",
                "The game is not paused: it may be running as administrator"));
        }
    }

    // A running game may minimise itself and give the keyboard to another window. Take it back at first.
    void HoldKeyboard()
    {
        var time = Stopwatch.StartNew();
        Repeat.Every(100, () =>
        {
            if (isOver || overlay.IsPreparing || overlay.IsCardOpen || time.ElapsedMilliseconds > 2000)
            {
                return false;
            }
            IntPtr active = Win32.GetForegroundWindow();
            if (active != overlay.Handle && active != overlay.PageWindow)
            {
                WindowTools.Activate(overlay.Handle);
            }
            return true;
        });
    }

    async void Recognize()
    {
        var time = Stopwatch.StartNew();
        var words = new List<Word>();
        string error = null;
        recognition = new CancellationTokenSource();
        var token = recognition.Token;
        try
        {
            // The window may close while Windows is reading the frame.
            using (var frame = (Bitmap)overlay.Frame.Clone())
            {
                var reader = new TextRecognizer(settings.OcrLanguage, OcrWorkers, token);
                words = await Task.Run(() => reader.Read(frame), token);
            }
        }
        catch (OperationCanceledException)
        {
            Log.Write("ocr cancelled ms=" + time.ElapsedMilliseconds);
            return;
        }
        catch (Exception e)
        {
            if (isOver) return;
            error = Language.Pick("Ошибка распознавания: ", "Recognition error: ") + e.Message;
            Log.Write(e.ToString());
        }
        finally
        {
            recognition.Dispose();
            recognition = null;
        }
        if (isOver) return;
        Log.Write("ocr words=" + words.Count + " ms=" + time.ElapsedMilliseconds);
        overlay.SetWords(words, error);
    }

    // ----- finish -----

    public void Finish()
    {
        isOver = true;
        if (recognition != null)
        {
            try { recognition.Cancel(); }
            catch (AggregateException error) { Log.Write(error.Message); }
        }
        gemini.FinishTranslation();
        if (overlay.IsCardSizeChanged)
        {
            Settings.SaveCardSize(overlay.CardSize);
        }

        lock (freezing)
        {
            GameFreezer.Resume();
        }
        ProcessTools.SetOwnPriority(ProcessPriorityClass.Normal);
        WindowTools.RestoreIfMinimized(game, Win32.Show.Restored);
        WindowTools.Activate(game);
        overlay.Close();
        overlay.Dispose();

        if (IsGame)
        {
            GameReturner.BringBack(game);
        }
        if (pauseMode == "esc")
        {
            Repeat.Once(300, CloseGameMenu);
        }
        Log.Write("finished");
    }

    void CloseGameMenu()
    {
        if (WindowTools.IsActive(game))
        {
            Keyboard.Tap(Keys.Escape);
        }
    }

    // Nothing may touch the overlay after the session is over.
    void OnWindowThread(Action action)
    {
        if (isOver || !owner.IsHandleCreated) return;
        owner.BeginInvoke((Action)(() =>
        {
            if (!isOver)
            {
                action();
            }
        }));
    }
}
