using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Automation;

// Reads the Gemini page through UI Automation, the way screen readers do.
// Every thread creates its own reader.
class GeminiPage
{
    const int DocumentsLiveMs = 5000;
    const int InputWaitMs = 25000;
    const int ReadyWaitMs = 12000;
    const int CalmMs = 700;
    const int NarrowestPage = 200;
    const string AnswerId = "model-response-message-content";

    static readonly Condition IsDocument = OfType(ControlType.Document);
    static readonly Condition IsButton = OfType(ControlType.Button);
    static readonly Condition IsGroup = OfType(ControlType.Group);
    static readonly Condition IsText = OfType(ControlType.Text);
    static readonly Condition IsProgressBar = OfType(ControlType.ProgressBar);
    static readonly Condition IsButtonOrLink = new OrCondition(IsButton, OfType(ControlType.Hyperlink));
    static readonly Condition IsTextOrField = new OrCondition(IsText, OfType(ControlType.Edit));
    static readonly Condition IsReadyField = new AndCondition(
        OfType(ControlType.Edit),
        new PropertyCondition(AutomationElement.IsEnabledProperty, true),
        new PropertyCondition(AutomationElement.IsKeyboardFocusableProperty, true));

    readonly IntPtr window;
    readonly Func<bool> isNeeded;
    List<AutomationElement> documents = new List<AutomationElement>();
    Stopwatch documentsAge;

    public GeminiPage(IntPtr window, Func<bool> isNeeded)
    {
        this.window = window;
        this.isNeeded = isNeeded;
    }

    public IntPtr Window { get { return window; } }
    public bool IsAlive { get { return isNeeded() && Win32.IsWindow(window); } }

    // ----- waiting for the page -----

    // The lowest field of the page. Looking inside the page keeps text out of the address bar.
    public AutomationElement WaitForInput()
    {
        var waited = Stopwatch.StartNew();
        while (waited.ElapsedMilliseconds < InputWaitMs && IsAlive)
        {
            var field = Try("input", null, FindInput);
            if (field != null)
            {
                return field;
            }
            Thread.Sleep(250);
        }
        return null;
    }

    AutomationElement FindInput()
    {
        return FindDocuments()
            .SelectMany(x => Find(x, IsReadyField))
            .Where(x => !x.Current.BoundingRectangle.IsEmpty && x.Current.BoundingRectangle.Width > 100)
            .OrderBy(x => x.Current.BoundingRectangle.Bottom)
            .LastOrDefault();
    }

    public void FocusInput()
    {
        Try("focus", false, () =>
        {
            var field = FindInput();
            if (field != null && !field.Current.HasKeyboardFocus)
            {
                field.SetFocus();
                Thread.Sleep(60);
            }
            return true;
        });
    }

    // The field appears before the page can accept pictures, so wait until the buttons stop changing.
    public void WaitUntilReady()
    {
        int count = -1;
        var waited = Stopwatch.StartNew();
        var calm = Stopwatch.StartNew();
        while (waited.ElapsedMilliseconds < ReadyWaitMs && IsAlive)
        {
            int now = ReadButtons().Count;
            if (now != count)
            {
                count = now;
                calm.Restart();
            }
            if (now >= 2 && calm.ElapsedMilliseconds >= CalmMs)
            {
                break;
            }
            Thread.Sleep(150);
        }
        Log.Write("ready ms=" + waited.ElapsedMilliseconds + " buttons=" + count);
    }

    // ----- buttons -----

    public PageButtons ReadButtons()
    {
        return Try("buttons", PageButtons.None, () =>
        {
            using (Remember(AutomationElement.NameProperty, AutomationElement.BoundingRectangleProperty))
            {
                var buttons = Documents().SelectMany(x => Find(x, IsButton)).ToList();
                var send = buttons.FirstOrDefault(x => PageButtons.Sends(NameOf(x)));
                return new PageButtons(buttons.Select(NameOf), send == null ? Rectangle.Empty : AreaOf(send));
            }
        });
    }

    public bool IsSignedOut()
    {
        return Try("sign in", false, () =>
        {
            using (Remember(AutomationElement.NameProperty))
            {
                return Documents().SelectMany(x => Find(x, IsButtonOrLink)).Any(x => PageButtons.SignsIn(NameOf(x)));
            }
        });
    }

    public bool IsUploading()
    {
        return Try("upload", false, () =>
        {
            return Documents().Any(x => x.FindFirst(TreeScope.Descendants, IsProgressBar) != null);
        });
    }

    public void RemoveOneImage()
    {
        Try("remove image", false, () =>
        {
            var button = Documents().Select(FindImageButton).FirstOrDefault(x => x != null);
            if (button != null)
            {
                ((InvokePattern)button.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
                Log.Write("old image removed");
            }
            return true;
        });
    }

    static AutomationElement FindImageButton(AutomationElement document)
    {
        using (Remember(AutomationElement.NameProperty, AutomationElement.BoundingRectangleProperty))
        {
            return Find(document, IsButton).FirstOrDefault(x => PageButtons.RemovesImage(NameOf(x)));
        }
    }

    // ----- heights -----

    // Height of a ready question: the picture and the button.
    public int QuestionHeight()
    {
        const int usualHeight = 220;
        return Try("question height", usualHeight, () =>
        {
            foreach (var document in Documents())
            {
                var button = FindImageButton(document);
                if (button != null && !button.Cached.BoundingRectangle.IsEmpty)
                {
                    return (int)(document.Current.BoundingRectangle.Bottom - button.Cached.BoundingRectangle.Top) + 50;
                }
            }
            return usualHeight;
        });
    }

    // Height of the answers with the question field, or 0 if they cannot be measured now.
    public int AnswerHeight()
    {
        return Try("answer height", 0, () =>
        {
            foreach (var document in Documents())
            {
                var page = document.Current.BoundingRectangle;
                if (page.IsEmpty || page.Width < NarrowestPage)
                {
                    continue;
                }

                double top = double.MaxValue;
                double bottom = double.MinValue;
                using (Remember(AutomationElement.BoundingRectangleProperty, AutomationElement.ControlTypeProperty))
                {
                    foreach (var element in Find(document, IsTextOrField))
                    {
                        var area = element.Cached.BoundingRectangle;
                        if (element.Cached.ControlType == ControlType.Edit)
                        {
                            bool hasText = bottom >= top;
                            double fieldHeight = 2 * (page.Bottom - area.Top - area.Height / 2);
                            return area.IsEmpty || !hasText ? 0 : (int)(bottom - top + 34 + fieldHeight);
                        }
                        if (!area.IsEmpty && area.Height >= 2)
                        {
                            top = Math.Min(top, area.Top);
                            bottom = Math.Max(bottom, area.Bottom);
                        }
                    }
                }
            }
            return 0;
        });
    }

    // ----- answers -----

    // Gemini gives every answer its own number.
    public List<string> AnswerIds()
    {
        return Try("answers", new List<string>(), () =>
        {
            using (Remember(AutomationElement.AutomationIdProperty, AutomationElement.NameProperty))
            {
                return FindAnswers().Select(x => x.Cached.AutomationId).ToList();
            }
        });
    }

    public bool HasNewAnswerWithText(HashSet<string> oldIds)
    {
        return Try("new answer", false, () =>
        {
            using (Remember(AutomationElement.AutomationIdProperty, AutomationElement.NameProperty))
            {
                return FindAnswers()
                    .Where(x => !oldIds.Contains(x.Cached.AutomationId))
                    .Any(x => Find(x, IsText).Any(text => NameOf(text).Trim().Length > 1));
            }
        });
    }

    // Where every translation stands on the page, from top to bottom.
    public AnswerTitles ReadTitles(HashSet<string> oldIds, int lineHeight)
    {
        var result = new AnswerTitles();
        return Try("titles", result, () =>
        {
            foreach (var document in Documents())
            {
                var page = document.Current.BoundingRectangle;
                if (page.IsEmpty || page.Width < NarrowestPage)
                {
                    continue;
                }

                using (Remember(AutomationElement.AutomationIdProperty, AutomationElement.NameProperty,
                    AutomationElement.ControlTypeProperty, AutomationElement.BoundingRectangleProperty))
                {
                    foreach (var answer in FindAnswers(document))
                    {
                        string id = answer.Cached.AutomationId;
                        result.Add(id, oldIds.Contains(id), Find(answer, IsText), page.Top, lineHeight);
                    }
                }
                result.IsScrollable = result.Bottom > page.Bottom - 90;
                if (result.Titles.Count > 0)
                {
                    break;
                }
            }
            return result;
        });
    }

    IEnumerable<AutomationElement> FindAnswers()
    {
        return Documents().SelectMany(FindAnswers);
    }

    static IEnumerable<AutomationElement> FindAnswers(AutomationElement document)
    {
        return Find(document, IsGroup).Where(x => (x.Cached.AutomationId ?? "").StartsWith(AnswerId));
    }

    // ----- helpers -----

    // Finding the page walks through the whole Firefox window, so the result lives a few seconds.
    List<AutomationElement> Documents()
    {
        bool isFresh = documents.Count > 0 && documentsAge.ElapsedMilliseconds < DocumentsLiveMs;
        if (!isFresh || !documents.All(IsAvailable))
        {
            documents = FindDocuments();
            documentsAge = Stopwatch.StartNew();
        }
        return documents;
    }

    List<AutomationElement> FindDocuments()
    {
        return Find(AutomationElement.FromHandle(window), IsDocument).ToList();
    }

    static bool IsAvailable(AutomationElement element)
    {
        try
        {
            return element.Current.ProcessId != 0;
        }
        catch (ElementNotAvailableException)
        {
            return false;
        }
    }

    static IEnumerable<AutomationElement> Find(AutomationElement root, Condition condition)
    {
        return root.FindAll(TreeScope.Descendants, condition).Cast<AutomationElement>();
    }

    static Condition OfType(ControlType type)
    {
        return new PropertyCondition(AutomationElement.ControlTypeProperty, type);
    }

    static string NameOf(AutomationElement element)
    {
        return (element.Cached.Name ?? "").ToLowerInvariant();
    }

    static Rectangle AreaOf(AutomationElement element)
    {
        var area = element.Cached.BoundingRectangle;
        return area.IsEmpty ? Rectangle.Empty : new Rectangle((int)area.X, (int)area.Y, (int)area.Width, (int)area.Height);
    }

    // Asks for the listed properties together with the elements: one call instead of many.
    static IDisposable Remember(params AutomationProperty[] properties)
    {
        var request = new CacheRequest();
        foreach (var property in properties)
        {
            request.Add(property);
        }
        return request.Activate();
    }

    // The page changes while it is being read, so any question may fail.
    static T Try<T>(string name, T fallback, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception e)
        {
            Log.Write(name + ": " + e.Message);
            return fallback;
        }
    }
}
