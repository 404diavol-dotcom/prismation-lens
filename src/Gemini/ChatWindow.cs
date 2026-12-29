using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

// The Gemini chat that lies on the glass card: a window without a frame and a background.
class ChatWindow : BrowserWindow
{
    const int NoOwnSurface = 0x00200000;
    const int OutOfTaskbar = 0x80;

    // The page needs a moment to fall asleep completely.
    const int MemoryDelayMs = 2500;

    static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

    readonly string url;
    readonly int textSize;
    readonly bool isEnglish = Language.IsEnglish;
    readonly DateTime startedAt = DateTime.Now;
    readonly Stopwatch loading = Stopwatch.StartNew();

    // Messages for the page that is still loading.
    readonly Queue<string> waiting = new Queue<string>();
    int questions;
    int sleepRequest;

    public Action<PageReport> Reported;

    public ChatWindow(Settings settings, Rectangle place)
    {
        url = settings.ChatUrl;
        textSize = settings.TextSize;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        Text = "PrismationChat";
        Bounds = place;
        CreateHandle();
        Open();
    }

    public bool IsLoaded { get; private set; }
    public bool IsAsleep { get; private set; }

    // Without a chat of the user's own the rules go with every question.
    public bool HasOwnChat { get { return !url.TrimEnd('/').EndsWith("/app"); } }

    // A page of a long chat gets heavier with time.
    public bool IsTired { get { return questions >= 40 || (DateTime.Now - startedAt).TotalHours >= 6; } }

    public bool Fits(Settings settings)
    {
        return url == settings.ChatUrl && textSize == settings.TextSize && isEnglish == Language.IsEnglish;
    }

    // Transparent parts of the page show what lies under the window, not the window itself.
    protected override CreateParams CreateParams
    {
        get
        {
            var parameters = base.CreateParams;
            parameters.ExStyle |= NoOwnSurface | OutOfTaskbar;
            return parameters;
        }
    }

    // ----- loading -----

    async void Open()
    {
        try
        {
            if (!await StartBrowser())
            {
                return;
            }
            Controller.DefaultBackgroundColor = Color.Transparent;
            Browser.Settings.AreBrowserAcceleratorKeysEnabled = false;
            Browser.Settings.AreDefaultContextMenusEnabled = false;
            Browser.Settings.IsZoomControlEnabled = false;
            // A new window would open under the frozen frame.
            Browser.NewWindowRequested += (sender, e) => e.Handled = true;
            Browser.WebMessageReceived += (sender, e) => Receive(Json.Deserialize<PageReport>(e.WebMessageAsJson));
            Browser.NavigationCompleted += (sender, e) => CheckAddress(e.IsSuccess);
            await Browser.AddScriptToExecuteOnDocumentCreatedAsync(PageScript.ForCard(textSize));
            Browser.Navigate(InEnglish(url));
        }
        catch (Exception e)
        {
            Log.Write(e.ToString());
            Close();
        }
    }

    // Button names are recognised in English, so the page is asked for in English.
    static string InEnglish(string url)
    {
        return url.Contains("hl=") ? url : url + (url.Contains("?") ? "&" : "?") + "hl=en";
    }

    // Google sends a signed out user to another site, where page.js does nothing.
    void CheckAddress(bool isSuccess)
    {
        bool isGemini = new Uri(Browser.Source).Host == new Uri(Settings.DefaultChat).Host;
        if (!isSuccess || !isGemini)
        {
            Report(new PageReport { Type = "failed", Question = questions, Reason = isSuccess ? "signed-out" : "no-input" });
        }
    }

    // ----- messages -----

    // A card has opened: it must not show the answers that are already on the page.
    public void StartCard()
    {
        Send(new { type = "open" });
    }

    // Returns the number of the question, it comes back in every report about it.
    public int NextQuestion()
    {
        return ++questions;
    }

    public void Ask(int question, string text, string pngAsBase64)
    {
        Send(new { type = "ask", question, text, image = pngAsBase64 });
    }

    void Send(object message)
    {
        string json = Json.Serialize(message);
        if (IsLoaded)
        {
            Browser.PostWebMessageAsJson(json);
        }
        else
        {
            waiting.Enqueue(json);
        }
    }

    void Receive(PageReport report)
    {
        if (report.Type != "loaded")
        {
            Report(report);
            return;
        }

        IsLoaded = true;
        Log.Write("page loaded ms=" + loading.ElapsedMilliseconds);
        while (waiting.Count > 0)
        {
            Browser.PostWebMessageAsJson(waiting.Dequeue());
        }
    }

    void Report(PageReport report)
    {
        if (Reported != null)
        {
            Reported(report);
        }
    }

    // ----- sleeping between translations -----

    // A sleeping page runs no scripts, and its memory goes back to the game.
    public async void Sleep()
    {
        Win32.ShowWindowAsync(Handle, Win32.Show.Hide);
        if (Controller == null)
        {
            // Still starting: GeminiKeeper tries again in a few seconds.
            return;
        }

        int request = ++sleepRequest;
        IsAsleep = true;
        try
        {
            Controller.IsVisible = false;
            Browser.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low;
            bool isSuspended = await Browser.TrySuspendAsync();
            if (IsDisposed) return;
            if (request != sleepRequest)
            {
                if (!IsAsleep && isSuspended) Browser.Resume();
                return;
            }
            Log.Write("page asleep=" + isSuspended);
            IsAsleep = isSuspended;
            if (IsAsleep)
            {
                ForBrowserProcesses(x => ProcessTools.SetBackground(x, true));
                Repeat.Once(MemoryDelayMs, () => { if (request == sleepRequest) ReleaseMemory(); });
            }
        }
        catch (Exception e)
        {
            // The next translation may wake the page before it falls asleep.
            if (request == sleepRequest) IsAsleep = false;
            Log.Write("sleep: " + e.Message);
        }
    }

    void ReleaseMemory()
    {
        if (IsAsleep && !IsDisposed)
        {
            ForBrowserProcesses(ProcessTools.ReleaseMemory);
        }
    }

    // Shows the window behind the frozen frame, so the page wakes up while a word is being chosen.
    public void WakeBehindFrame(Rectangle place)
    {
        ++sleepRequest;
        IsAsleep = false;
        if (Controller != null)
        {
            ForBrowserProcesses(x => ProcessTools.SetBackground(x, false));
            Browser.Resume();
            Browser.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal;
            Controller.IsVisible = true;
        }
        var flags = Win32.Place.Show | Win32.Place.DoNotActivate;
        Win32.SetWindowPos(Handle, Win32.AtBottom, place.X, place.Y, place.Width, place.Height, flags);
    }
}
