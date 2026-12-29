using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

// Questions to Gemini and their answers.
partial class TranslationSession
{
    readonly AnswerLinks answerLinks = new AnswerLinks();

    // The last question. Reports about the previous ones no longer matter.
    volatile int question;
    List<Phrase> phrases;
    AnswerHeight answerHeight;
    bool isAnswerShown, isAnswerWritten;
    Stopwatch sinceAsked;

    static string OpenChatLabel { get { return Language.Pick("Открыть чат Gemini", "Open Gemini chat"); } }

    void Ask(List<Word> words, Rectangle area)
    {
        phrases = Phrase.Split(words, overlay.Words);
        var texts = phrases.Select(x => x.Text).ToList();
        string title = texts.Count > 0 ? string.Join("  ·  ", texts) : Language.Pick("Слово в рамке", "Word in the frame");
        if (phrases.Count == 0)
        {
            phrases.Add(new Phrase(area));
        }
        overlay.OpenCard(title, area, phrases.Count);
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
        SendWithPicture(question, Prompt.Build(gameName, IsGame, texts, chat.HasOwnChat), FrameWithMarks());
    }

    // Packing the picture takes a while and must not stop the animation of the card.
    void SendWithPicture(int number, string text, Bitmap picture)
    {
        Threads.Start(() =>
        {
            string message;
            using (picture)
            using (var stream = new MemoryStream())
            {
                if (isOver || number != question) return;
                picture.Save(stream, ImageFormat.Png);
                if (isOver || number != question) return;
                string png = Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
                message = ChatWindow.PrepareQuestion(number, text, png);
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

    Bitmap FrameWithMarks()
    {
        var picture = (Bitmap)overlay.Frame.Clone();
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
                Log.Write("question ready image=" + report.HasImage + " ms=" + sinceAsked.ElapsedMilliseconds);
                ShowQuestion(report);
                break;

            case "question":
                overlay.ShowQuestion(report.Height);
                break;

            case "sent":
                sinceAsked.Restart();
                Log.Write("sent");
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
        }
        overlay.ShowAnswer(answerHeight.Choose(report.Height, report.IsWritten, overlay.PageArea.Height));
        overlay.SetLinks(answerLinks.Match(report.Titles, phrases));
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
        overlay.ShowFailure(what, details, button);
        WindowTools.Activate(overlay.Handle);
    }
}
