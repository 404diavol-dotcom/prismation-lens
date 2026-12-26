using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

// Builds the style sheet of the card from the .css and .svg files next to this one.
//
// The page cannot know how many answers belong to the open card, so the program tells it
// through the window width: the remainder of dividing it by 8 is the number of answers.
static class CardStyles
{
    public const int WidthStep = 8;
    public const int MostAnswers = WidthStep - 1;

    const int NarrowestCard = 300;
    const int WidestCard = 2000;

    const string RemoveImage = "[aria-label*='emove attachment' i], [aria-label*='emove file' i], [aria-label*='далить' i]";
    const string Send = "button:is([aria-label*='end message' i], [aria-label*='тправить' i], .send-button, .submit)";
    const string QuestionHasLeft = "chat-window:has(.ql-editor.ql-blank):not(:has(input-container :is(" + RemoveImage + ")))";
    const string AnswerHasNoText = ":not(:has(.conversation-container:last-of-type .markdown :is(h1, h2, h3, h4, p, li)))";

    // Height of a translation that fits in one line, see h2 in card.css.
    public static int TitleLineHeight(int textSize)
    {
        return (int)Math.Round((textSize + 4) * 1.35);
    }

    public static string ForWindow()
    {
        return ReadResource("window.css");
    }

    public static string ForPage(int textSize)
    {
        return Fill(ReadResource("card.css"), new Dictionary<string, string>
        {
            { "text-size", textSize.ToString() },
            { "small-size", Math.Max(12, textSize - 3).ToString() },
            { "title-size", (textSize + 4).ToString() },
            { "remove-image", RemoveImage },
            { "send", Send },
            { "spectrum", PictureFrom("spectrum.svg") },
            { "prism", PictureFrom("prism.svg") },
            { "translate", Language.Pick("Перевести", "Translate") },
            { "waiting", Language.Pick("Ожидаем Gemini", "Waiting for Gemini") },
            { "rules-by-width", RulesByWidth() }
        });
    }

    static string RulesByWidth()
    {
        var css = new StringBuilder();
        for (int answers = 0; answers < WidthStep; answers++)
        {
            css.AppendLine("@media " + WidthsMeaning(answers) + " {");
            css.AppendLine(answers == 0 ? NoAnswerYet() + Waiting(QuestionHasLeft) : Waiting(QuestionHasLeft + AnswerHasNoText));
            if (answers > 1)
            {
                css.AppendLine(".conversation-container:nth-last-of-type(-n+" + answers + ") { display: block !important; }");
            }
            css.AppendLine("}");
        }
        return css.ToString();
    }

    static string WidthsMeaning(int answers)
    {
        var widths = Enumerable.Range(NarrowestCard, WidestCard - NarrowestCard + 1).Where(x => x % WidthStep == answers);
        return string.Join(", ", widths.Select(x => "(width: " + x + "px)"));
    }

    static string NoAnswerYet()
    {
        return Fill(ReadResource("no-answer.css"), new Dictionary<string, string>
        {
            { "press-enter", Language.Pick("Нажмите Enter", "Press Enter") }
        });
    }

    static string Waiting(string card)
    {
        return Fill(ReadResource("waiting.css"), new Dictionary<string, string> { { "card", card } });
    }

    static string PictureFrom(string svgName)
    {
        string svg = Regex.Replace(ReadResource(svgName), @">\s+<", "><").Trim();
        return "url(\"data:image/svg+xml," + Uri.EscapeDataString(svg) + "\")";
    }

    static string Fill(string template, Dictionary<string, string> values)
    {
        return Regex.Replace(template, @"\{\{([a-z-]+)\}\}", x => values[x.Groups[1].Value]);
    }

    // build.ps1 packs these files into the program.
    static string ReadResource(string name)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var reader = new StreamReader(stream, Encoding.UTF8))
        {
            return reader.ReadToEnd();
        }
    }
}
