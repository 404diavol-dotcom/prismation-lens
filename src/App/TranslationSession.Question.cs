using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;

// Questions to Gemini and their answers.
partial class TranslationSession
{
    // Phrases that have already gone to Gemini. The next ones continue their numbers.
    readonly List<Phrase> sentPhrases = new List<Phrase>();

    // The last question. Reports about the previous ones no longer matter.
    volatile int question;
    List<Phrase> phrases;
    List<Word> askedWords;
    List<Rectangle> askedFrames;
    AnswerHeight answerHeight;
    bool isAnswerShown, isAnswerWritten;
    Stopwatch sinceAsked, sinceReady;

    const string TitleSeparator = "  ·  ";

    static string OpenChatLabel { get { return Language.Pick("Открыть чат Gemini", "Open Gemini chat"); } }

    void Ask(List<Word> words, List<Rectangle> frames, Rectangle area)
    {
        askedWords = words;
        askedFrames = frames;
        phrases = Phrase.Split(words, overlay.Words).Concat(frames.Select(x => new Phrase(x))).ToList();
        overlay.OpenCard(TitleBeforeAnswer(), area, phrases.Count);
        overlay.MarkPhrases(sentPhrases.Concat(phrases).ToList());
        if (chat == null)
        {
            ShowFailure(
                Language.Pick("Нет WebView2", "WebView2 is missing"),
                Language.Pick(
                    "Установите WebView2 Runtime с сайта Microsoft: это часть Windows, на которой работает карточка.",
                    "Install WebView2 Runtime from the Microsoft site: the card needs this part of Windows."));
            return;
        }

        question = chat.NextQuestion();
        answerHeight = new AnswerHeight();
        isAnswerShown = isAnswerWritten = false;
        sinceAsked = Stopwatch.StartNew();
        Log.Write("ask words=" + words.Count + " loaded=" + chat.IsLoaded);

        // The page gets its future size now, so it can measure the question.
        overlay.PreparePage();
        int firstNumber = sentPhrases.Count + 1;
        string text = Prompt.Build(gameName, IsGame, phrases.Select(x => x.Text).ToList(), firstNumber, chat.HasOwnChat);
        SendWithPicture(question, text, firstNumber, phrases.Count, FrameWithMarks(firstNumber));
    }

    string TitleBeforeAnswer()
    {
        List<string> read = phrases.Select(x => x.Text).Where(x => x != "").ToList();
        return read.Count > 0
            ? string.Join(TitleSeparator, read)
            : Language.Pick("Слова с экрана", "Words from the screen");
    }

    // Packing the picture takes a while and must not stop the animation of the card.
    void SendWithPicture(int number, string text, int firstPhrase, int phraseCount, Bitmap picture)
    {
        Threads.Start(() =>
        {
            string message;
            using (picture)
            using (var stream = new MemoryStream())
            {
                if (isOver || number != question) return;
                // Several times lighter than PNG, so it uploads sooner. Small letters stay sharp.
                Jpeg.Save(picture, stream, 90);
                if (isOver || number != question) return;
                string image = Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
                message = ChatWindow.PrepareQuestion(number, text, image, firstPhrase, phraseCount);
            }
            OnWindowThread(() =>
            {
                if (number == question && !chat.IsDisposed)
                {
                    chat.Send(message);
                }
            });
        }, e => OnWindowThread(() =>
        {
            if (number == question)
                ShowFailure(Language.Pick("Что-то пошло не так", "Something went wrong"), e.Message);
        }));
    }

    // Every phrase gets a red frame. Several phrases also get the numbers they have in the question.
    Bitmap FrameWithMarks(int firstNumber)
    {
        var picture = (Bitmap)overlay.Frame.Clone();
        List<Rectangle> occupied = overlay.Words.Select(x => x.Box).ToList();
        using (var g = Graphics.FromImage(picture))
        using (var pen = new Pen(Color.Red, 3))
        {
            Theme.Smooth(g);
            for (int i = 0; i < phrases.Count; i++)
            {
                Rectangle[] frames = phrases[i].Rows.Select(x => Rectangle.Inflate(x, 6, 6)).ToArray();
                g.DrawRectangles(pen, frames);
                if (phrases.Count > 1)
                {
                    Rectangle badge = PairMarks.PlaceForBadge(frames[0], occupied);
                    PairMarks.PaintBadge(g, badge, firstNumber + i, Color.Red, Color.White);
                    occupied.Add(badge);
                }
            }
        }
        return picture;
    }

    // ----- what the page tells -----

    void OnReport(PageReport report)
    {
        if (isOver || question == 0 || report.Question != question)
        {
            return;
        }

        switch (report.Type)
        {
            case "pointer":
                overlay.PagePointer(report);
                break;

            case "ready":
                sinceReady = Stopwatch.StartNew();
                Log.Write("question ready image=" + report.HasImage + " ms=" + sinceAsked.ElapsedMilliseconds);
                ShowQuestion(report);
                break;

            case "question":
                overlay.ShowQuestion(report.Height);
                break;

            case "sent":
                sinceAsked.Restart();
                Log.Write("sent ms=" + sinceReady.ElapsedMilliseconds);
                overlay.MarkAsked(askedWords, askedFrames);
                sentPhrases.AddRange(phrases);
                break;

            case "answer":
                ShowAnswer(report);
                break;

            case "silent":
                ShowFailure(
                    Language.Pick("Gemini не ответил", "Gemini did not answer"),
                    Language.Pick("Проверьте интернет и кликните по слову ещё раз.", "Check the internet and click the word again."));
                break;

            case "failed":
                ShowWhyNotReady(report.Reason);
                break;
        }
    }

    void ShowQuestion(PageReport report)
    {
        overlay.Warning = report.HasImage ? null : Language.Pick(
            "Скриншот не прикрепился, Gemini увидит только текст",
            "The screenshot was not attached, Gemini will only see the text");
        overlay.ShowPage(report.Height);
    }

    void ShowAnswer(PageReport report)
    {
        if (!isAnswerShown)
        {
            isAnswerShown = true;
            Log.Write("answer shown ms=" + sinceAsked.ElapsedMilliseconds);
        }
        if (report.IsWritten && !isAnswerWritten)
        {
            isAnswerWritten = true;
            Log.Write("answer written ms=" + sinceAsked.ElapsedMilliseconds);
            KeepScreenshot();
        }
        overlay.ShowAnswer(answerHeight.Choose(report.Height, report.IsWritten, overlay.PageArea.Height));
        if (report.Words.Count > 0)
        {
            // Gemini reads better than the recogniser.
            overlay.ShowTitle(string.Join(TitleSeparator, report.Words));
        }
    }

    void ShowWhyNotReady(string reason)
    {
        switch (reason)
        {
            case "signed-out":
                ShowFailure(
                    Language.Pick("Нужно войти в Gemini", "Sign in to Gemini first"),
                    Language.Pick(
                        "Откройте чат и войдите в аккаунт Google. Это делается один раз.",
                        "Open the chat and sign in to your Google account. You only do this once."),
                    OpenChatLabel);
                break;

            case "no-text":
                ShowFailure(
                    Language.Pick("Не получилось вставить вопрос", "Could not insert the question"),
                    Language.Pick("Кликните по слову ещё раз.", "Click the word again."));
                break;

            default:
                ShowFailure(
                    Language.Pick("Не вижу поле вопроса Gemini", "Cannot find the Gemini question box"),
                    Language.Pick(
                        "Скорее всего, нужно войти в аккаунт Google или проверить интернет.",
                        "You probably need to sign in to Google or check the internet."),
                    OpenChatLabel);
                break;
        }
    }

    void ShowFailure(string what, string details, string button = null)
    {
        Log.Write("fail: " + what);
        KeepScreenshot();
        overlay.ShowFailure(what, details, button);
        WindowTools.Activate(overlay.Handle);
    }
}
