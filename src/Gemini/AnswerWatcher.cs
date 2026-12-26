using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

// Follows the page after a question is ready: it leaves, the answer starts, the answer grows.
// Every look makes Firefox walk through the page, so it looks no more often than needed.
class AnswerWatcher
{
    const int NoTextAfterEndMs = 8000;
    const int LongestAnswerMs = 90000;
    const int IdsLiveMs = 1500;
    const int MostQuestionChecks = 12;
    const int GrowthStep = 100;

    public Action<int> QuestionNeedsHeight;
    public Action<int> AnswerNeedsHeight;
    public Action AnswerStarted;
    public Action NoAnswer;
    public Action<List<AnswerTitle>> TitlesMoved;

    readonly GeminiPage page;
    readonly bool hasImage;
    readonly int titleLineHeight;

    readonly HashSet<string> oldAnswers = new HashSet<string>();
    Stopwatch sinceSent, sinceEnd, sinceIdsRead;
    AnswerTitles titles;
    bool isStopSeen, isShown;
    int questionChecks, lastHeight, tallest, unchangedLooks;

    public AnswerWatcher(GeminiPage page, bool hasImage, int titleLineHeight)
    {
        this.page = page;
        this.hasImage = hasImage;
        this.titleLineHeight = titleLineHeight;
    }

    bool IsSent { get { return sinceSent != null; } }
    bool IsFinished { get { return sinceEnd != null; } }

    // Without a "stop" button there is no way to know the answer is still being written.
    bool IsWritten { get { return IsFinished || !isStopSeen; } }

    public void Run()
    {
        var buttons = page.ReadButtons();
        for (int look = 0; page.IsAlive; look++)
        {
            bool isWaitingForText = IsSent && !isShown;
            if (look > 0 && (!isWaitingForText || look % 3 == 0))
            {
                buttons = page.ReadButtons();
            }

            if (!IsSent)
            {
                WatchQuestion(buttons);
            }
            else
            {
                WatchAnswer(buttons);
                if (!isShown && HasTakenTooLong())
                {
                    NoAnswer();
                    return;
                }
            }
            Rest();
        }
    }

    void WatchQuestion(PageButtons buttons)
    {
        if (HasLeft(buttons))
        {
            sinceSent = Stopwatch.StartNew();
            Log.Write("sent");
            return;
        }

        // The field may still grow after pasting, and its button must not be cut off.
        if (hasImage && questionChecks++ < MostQuestionChecks)
        {
            int height = page.QuestionHeight();
            if (height > WindowHeight() + 30)
            {
                QuestionNeedsHeight(height);
                return;
            }
        }

        if (sinceIdsRead == null || sinceIdsRead.ElapsedMilliseconds > IdsLiveMs)
        {
            RememberOldAnswers();
        }
    }

    void RememberOldAnswers()
    {
        var ids = page.AnswerIds();
        // If the question left meanwhile, the list may already hold the new answer.
        if (!HasLeft(page.ReadButtons()))
        {
            oldAnswers.UnionWith(ids);
        }
        sinceIdsRead = Stopwatch.StartNew();
    }

    void WatchAnswer(PageButtons buttons)
    {
        isStopSeen |= buttons.IsAnswering;
        if (isStopSeen && !buttons.IsAnswering && !IsFinished)
        {
            sinceEnd = Stopwatch.StartNew();
            Log.Write("answer ms=" + sinceSent.ElapsedMilliseconds);
        }

        // "Stop" appears seconds before the text. Only text with a new number is the answer.
        if (!isShown && page.HasNewAnswerWithText(oldAnswers))
        {
            isShown = true;
            AnswerStarted();
            Log.Write("answer shown ms=" + sinceSent.ElapsedMilliseconds + " stop=" + isStopSeen);
            Thread.Sleep(250);
        }

        if (isShown)
        {
            FollowHeight();
            ReadTitles();
        }
    }

    // Grows in large steps while the answer is written, then fits it exactly.
    void FollowHeight()
    {
        int height = page.AnswerHeight();
        if (height > 0)
        {
            tallest = Math.Max(tallest, RoundUp(height + 40, GrowthStep));
            int current = WindowHeight();
            bool isTooTall = IsWritten && current - height > 90;
            if (height > current || isTooTall)
            {
                AnswerNeedsHeight(IsWritten ? height : tallest);
            }
        }

        unchangedLooks = height == lastHeight && IsWritten ? unchangedLooks + 1 : 0;
        lastHeight = height;
    }

    void ReadTitles()
    {
        titles = page.ReadTitles(oldAnswers, titleLineHeight);
        TitlesMoved(titles.Titles);
    }

    // A ready answer is hardly looked at, only its scrolling: the lines follow the text.
    void Rest()
    {
        int restMs = unchangedLooks > 2 ? 3000 : IsFinished ? 600 : 200;
        var rested = Stopwatch.StartNew();
        while (rested.ElapsedMilliseconds < restMs && page.IsAlive)
        {
            Thread.Sleep(90);
            if (titles != null && titles.HasScrolled() && page.IsAlive)
            {
                ReadTitles();
            }
        }
    }

    bool HasLeft(PageButtons buttons)
    {
        return buttons.Count > 0 && (hasImage ? !buttons.HasImage : !buttons.CanSend);
    }

    bool HasTakenTooLong()
    {
        return sinceSent.ElapsedMilliseconds > LongestAnswerMs
            || (IsFinished && sinceEnd.ElapsedMilliseconds > NoTextAfterEndMs);
    }

    int WindowHeight()
    {
        return WindowTools.AreaOf(page.Window).Height;
    }

    static int RoundUp(int value, int step)
    {
        return (value + step - 1) / step * step;
    }
}
