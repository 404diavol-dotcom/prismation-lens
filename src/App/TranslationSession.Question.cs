using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

// Questions to Gemini and their answers.
partial class TranslationSession
{
    readonly AnswerLinks answerLinks = new AnswerLinks();

    // Questions asked since the key was pressed. The card shows only their answers.
    int questionCount;

    void Ask(List<Word> words, Rectangle area)
    {
        var phrases = Phrase.Split(words, overlay.Words);
        var texts = phrases.Select(x => x.Text).ToList();
        string title = texts.Count > 0 ? string.Join("  ·  ", texts) : Language.Pick("Слово в рамке", "Word in the frame");
        if (phrases.Count == 0)
        {
            phrases.Add(new Phrase(area));
        }
        overlay.OpenCard(title, area, phrases.Count);
        CardWindow.VisibleAnswers = 0;

        GeminiTab tab = gemini.IsAlive ? gemini.Tab : gemini.Open();
        if (tab == null)
        {
            ShowFailure(
                Language.Pick("Браузер не найден", "Browser not found"),
                Language.Pick(
                    "Установите Firefox или укажите путь в строке browser файла settings.txt.",
                    "Install Firefox or set its path in the browser line of settings.txt."));
            return;
        }

        tab.Questions++;
        Log.Write("ask words=" + words.Count + " preloaded=" + tab.IsReady);
        string text = Prompt.Build(gameName, IsGame, texts, tab.HasOwnChat);
        Bitmap image = FrameWithMarks(phrases);
        Prepare(tab, phrases, image, text);
    }

    Bitmap FrameWithMarks(List<Phrase> phrases)
    {
        var picture = new Bitmap(overlay.Frame);
        using (var g = Graphics.FromImage(picture))
        using (var pen = new Pen(Color.Red, 3))
        {
            foreach (Phrase phrase in phrases)
            {
                g.DrawRectangle(pen, Rectangle.Inflate(phrase.Area, 6, 6));
            }
        }
        return picture;
    }

    void Prepare(GeminiTab tab, List<Phrase> phrases, Bitmap image, string text)
    {
        var time = Stopwatch.StartNew();
        Rectangle place = overlay.PageArea;
        var preparer = new QuestionPreparer(tab, () => !isOver);
        Threads.Start(() =>
        {
            using (image)
            {
                QuestionResult result = preparer.Run(image, text, place);
                Log.Write("pasted=" + result + " total ms=" + time.ElapsedMilliseconds);
                OnWindowThread(() => FinishPreparing(tab, phrases, preparer, result));
            }
        }, e => OnWindowThread(() => ShowFailure(Language.Pick("Что-то пошло не так", "Something went wrong"), e.Message)));
    }

    void FinishPreparing(GeminiTab tab, List<Phrase> phrases, QuestionPreparer preparer, QuestionResult result)
    {
        // An unsent question has no answer, so a new one takes its place in the count.
        if (preparer.IsInserted && (questionCount == 0 || !preparer.ReplacedUnsent))
        {
            questionCount++;
        }

        switch (result)
        {
            case QuestionResult.Ready:
                ShowQuestion(tab, phrases, preparer);
                break;

            case QuestionResult.FirefoxNotOpened:
                gemini.Forget(tab);
                ShowFailure(
                    Language.Pick("Gemini не открылся", "Gemini did not open"),
                    Language.Pick("Закройте карточку и попробуйте ещё раз.", "Close the card and try again."));
                break;

            case QuestionResult.NoInput:
                ShowFailure(
                    Language.Pick("Не вижу поле вопроса Gemini", "Cannot find the Gemini question box"),
                    Language.Pick(
                        "Скорее всего, нужно войти в аккаунт Google или проверить интернет.",
                        "You probably need to sign in to Google or check the internet."),
                    OpenChatLabel);
                break;

            case QuestionResult.SignedOut:
                // Check again next time.
                tab.Questions = 0;
                ShowFailure(
                    Language.Pick("Нужно войти в Gemini", "Sign in to Gemini first"),
                    Language.Pick(
                        "Откройте чат и войдите в аккаунт Google. Это делается один раз.",
                        "Open the chat and sign in to your Google account. You only do this once."),
                    OpenChatLabel);
                break;

            case QuestionResult.TextNotPasted:
                ShowFailure(
                    Language.Pick("Не получилось вставить вопрос", "Could not insert the question"),
                    Language.Pick("Кликните по слову ещё раз.", "Click the word again."));
                break;
        }
    }

    static string OpenChatLabel { get { return Language.Pick("Открыть чат Gemini", "Open Gemini chat"); } }

    void ShowQuestion(GeminiTab tab, List<Phrase> phrases, QuestionPreparer preparer)
    {
        overlay.Warning = preparer.HasImage ? null : Language.Pick(
            "Скриншот не прикрепился, Gemini увидит только текст",
            "The screenshot was not attached, Gemini will only see the text");
        overlay.AttachPage(tab.Window);
        overlay.ShowPage(preparer.Height);

        int question = tab.Questions;
        Func<bool> isCurrent = () => !isOver && gemini.Tab == tab && tab.Questions == question;
        if (preparer.HasImage)
        {
            Threads.Start(() => new EarlyEnter(new GeminiPage(tab.Window, isCurrent)).Run());
        }
        Threads.Start(() => CreateWatcher(tab, phrases, preparer.HasImage, isCurrent).Run());
    }

    AnswerWatcher CreateWatcher(GeminiTab tab, List<Phrase> phrases, bool hasImage, Func<bool> isCurrent)
    {
        Action<Action> ifCurrent = action => OnWindowThread(() =>
        {
            if (isCurrent())
            {
                action();
            }
        });
        var page = new GeminiPage(tab.Window, isCurrent);
        return new AnswerWatcher(page, hasImage, CardStyles.TitleLineHeight(tab.TextSize))
        {
            QuestionNeedsHeight = height => ifCurrent(() => overlay.ShowQuestion(height)),
            AnswerStarted = () => ifCurrent(ShowNewAnswer),
            AnswerNeedsHeight = height => ifCurrent(() => overlay.ShowAnswer(height)),
            TitlesMoved = titles => ifCurrent(() => overlay.SetLinks(answerLinks.Match(titles, phrases))),
            NoAnswer = () => ifCurrent(ShowNoAnswer)
        };
    }

    void ShowNewAnswer()
    {
        CardWindow.VisibleAnswers = Math.Min(CardStyles.MostAnswers, questionCount);
        overlay.ShowNewAnswer();
    }

    void ShowNoAnswer()
    {
        questionCount = Math.Max(0, questionCount - 1);
        ShowFailure(
            Language.Pick("Gemini не ответил", "Gemini did not answer"),
            Language.Pick("Проверьте интернет и кликните по слову ещё раз.", "Check the internet and click the word again."));
    }

    void ShowFailure(string what, string details, string button = null)
    {
        Log.Write("fail: " + what);
        overlay.ShowFailure(what, details, button);
        WindowTools.Activate(overlay.Handle);
    }
}
