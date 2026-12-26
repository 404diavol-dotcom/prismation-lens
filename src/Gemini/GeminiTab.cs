using System;

// One Firefox window with Gemini, from its start to its end.
class GeminiTab
{
    // An ordinary window for signing in, it cannot be used on the card.
    public bool IsForSignIn;

    public string Url;
    public int TextSize;
    public bool IsEnglish;
    public readonly DateTime StartedAt = DateTime.Now;

    public IntPtr Window;
    public int Questions;

    // Firefox has started, successfully or not.
    public volatile bool IsOpened;

    // The page accepts pictures and text.
    public volatile bool IsReady;

    // The window is hidden until the next translation.
    public volatile bool IsHidden;

    public bool IsAlive { get { return !IsOpened || Win32.IsWindow(Window); } }

    // Without a chat of the user's own the rules go with every question.
    public bool HasOwnChat { get { return !Url.TrimEnd('/').EndsWith("/app"); } }

    // A page of a long chat gets heavier with time.
    public bool IsTired { get { return Questions >= 40 || (DateTime.Now - StartedAt).TotalHours >= 6; } }

    public bool Fits(Settings settings)
    {
        return Url == settings.ChatUrl && TextSize == settings.TextSize && IsEnglish == Language.IsEnglish;
    }
}
