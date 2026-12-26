using System;
using System.Drawing;
using System.Threading;

enum QuestionResult
{
    Ready,
    Cancelled,
    FirefoxNotOpened,
    NoInput,
    SignedOut,
    TextNotPasted
}

// Puts a question into the open chat. The user sends it with Enter.
class QuestionPreparer
{
    const int HeightWithoutImage = 200;

    readonly GeminiTab tab;
    readonly Func<bool> isNeeded;

    public QuestionPreparer(GeminiTab tab, Func<bool> isNeeded)
    {
        this.tab = tab;
        this.isNeeded = isNeeded;
    }

    public GeminiPage Page { get; private set; }
    public bool HasImage { get; private set; }
    public int Height { get; private set; }

    // The page holds a question now, and this is a new one, not a replaced draft.
    public bool IsInserted { get; private set; }
    public bool ReplacedUnsent { get; private set; }

    public QuestionResult Run(Bitmap image, string text, Rectangle place)
    {
        while (!tab.IsOpened && isNeeded())
        {
            Thread.Sleep(20);
        }
        if (!isNeeded())
        {
            return QuestionResult.Cancelled;
        }
        if (tab.Window == IntPtr.Zero)
        {
            return QuestionResult.FirefoxNotOpened;
        }

        Page = new GeminiPage(tab.Window, isNeeded);
        new CardWindow(tab.Window).PlaceBehindFrame(place);
        bool hasInput = Page.WaitForInput() != null;
        if (hasInput && !tab.IsReady)
        {
            Page.WaitUntilReady();
            tab.IsReady = true;
        }
        if (!Page.IsAlive)
        {
            return QuestionResult.Cancelled;
        }
        if (!hasInput)
        {
            return QuestionResult.NoInput;
        }
        // Without signing in Gemini does not accept pictures: say so now, not after three attempts.
        if (tab.Questions <= 1 && Page.IsSignedOut())
        {
            return QuestionResult.SignedOut;
        }

        var clipboard = new ClipboardKeeper();
        try
        {
            return Paste(image, text);
        }
        finally
        {
            clipboard.Restore();
        }
    }

    QuestionResult Paste(Bitmap image, string text)
    {
        var paster = new QuestionPaster(Page);
        HasImage = paster.PasteImage(image);
        if (!Page.IsAlive)
        {
            return QuestionResult.Cancelled;
        }
        IsInserted = true;
        ReplacedUnsent = paster.FoundUnsentQuestion;

        bool isPasted = paster.PasteText(text);
        // The page needs a moment to read the clipboard before it is restored.
        Thread.Sleep(200);
        Height = HasImage ? Page.QuestionHeight() : HeightWithoutImage;
        return isPasted ? QuestionResult.Ready : QuestionResult.TextNotPasted;
    }
}
