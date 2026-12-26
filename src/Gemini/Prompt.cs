using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// The text that goes to Gemini together with the screenshot.
static class Prompt
{
    // Phrases are what the user chose. An empty list means a frame drawn by hand around unread text.
    public static string Build(string place, bool isGame, List<string> phrases, bool chatHasRules)
    {
        // The format goes with every question, so it works in any chat, and short answers come faster.
        string question = Where(place, isGame) + "\n" + What(phrases) + "\n\n" + Format(phrases.Count > 1);
        return chatHasRules ? question : Rules() + question;
    }

    static string Where(string place, bool isGame)
    {
        return isGame
            ? Language.Pick("Игра: ", "Game: ") + place
            : Language.Pick("Не игра, окно: ", "Not a game, window: ") + place;
    }

    static string What(List<string> phrases)
    {
        string selected = Language.Pick("Выделено: ", "Selected: ");
        if (phrases.Count == 0)
        {
            return selected + Language.Pick(
                "слово в центре красной рамки на скриншоте, прочитай его сам",
                "the word in the middle of the red frame on the screenshot, read it yourself");
        }
        return selected + string.Join(" | ", phrases) + "\n" + Language.Pick(
            "(Распознано автоматически. Если в красной рамке на скриншоте написано иначе, верь скриншоту.)",
            "(Recognised automatically. If the red frame on the screenshot says something else, trust the screenshot.)");
    }

    static string Format(bool isSeveral)
    {
        return isSeveral ? FormatForSeveral() : FormatForOne();
    }

    static string FormatForOne()
    {
        return Language.Pick(
            "Отвечай сразу, без рассуждений, не длиннее 40 слов, только в этом виде (важнее прежнего формата):\n"
                + "## перевод выделенного в этом контексте, 1–6 слов\n\n"
                + "слово [IPA] (русская транскрипция)\n\n"
                + "пояснение до 12 слов, только если без него непонятно\n\n"
                + "> до 3 других значений через точку с запятой",
            "Answer in simple English at once, without reasoning, in up to 40 words, only in this form (this overrides the earlier format):\n"
                + "## meaning of the selection in this context, 1–6 simple words\n\n"
                + "word [IPA] (simple respelling)\n\n"
                + "explanation of up to 12 words, only if it is unclear without one\n\n"
                + "> up to 3 other meanings separated by semicolons");
    }

    static string FormatForSeveral()
    {
        return Language.Pick(
            "Здесь несколько отдельных слов или фраз, они разделены знаком | и обведены по отдельности. "
                + "Переведи каждую сама по себе, не объясняй, что они не связаны. "
                + "Отвечай сразу, без рассуждений, и для каждой по порядку пиши свой отдельный блок (важнее прежнего формата), "
                + "никогда не объединяй их в одну строку:\n"
                + "## перевод в этом контексте, 1–6 слов\n\n"
                + "слово [IPA] (русская транскрипция)\n\n"
                + "> до 3 других значений через точку с запятой",
            "These are several separate words or phrases, divided by | and outlined separately. "
                + "Explain each one on its own, do not explain that they are unrelated. "
                + "Answer in simple English at once, without reasoning, and write a separate block for each one in order "
                + "(this overrides the earlier format), never join them into one line:\n"
                + "## meaning in this context, 1–6 simple words\n\n"
                + "word [IPA] (simple respelling)\n\n"
                + "> up to 3 other meanings separated by semicolons");
    }

    // The rules file without its last line, which asks Gemini to confirm that it has understood.
    static string Rules()
    {
        if (!File.Exists(Settings.RulesPath))
        {
            return "";
        }
        var lines = File.ReadAllLines(Settings.RulesPath)
            .Where(x => !x.StartsWith("Если понял") && !x.StartsWith("If you understand"));
        return string.Join("\n", lines).Trim() + "\n\n";
    }
}
