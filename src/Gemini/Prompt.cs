using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// The text that goes to Gemini together with the screenshot.
static class Prompt
{
    // Phrases are what the user chose. An empty one means a frame drawn by hand around unread text.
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
        var texts = phrases.Select((x, i) => x != "" ? x : InFrame(phrases.Count > 1 ? " " + (i + 1) : ""));
        return Language.Pick("Переведи только выделенное: ", "Explain only the selection: ") + string.Join(" | ", texts) + "\n"
            + Language.Pick(
                "Если в красной рамке на скриншоте написано иначе, верь скриншоту.",
                "If the red frame on the screenshot says something else, trust the screenshot.");
    }

    static string InFrame(string number)
    {
        return Language.Pick("текст в красной рамке" + number + ", прочитай сам", "text in the red frame" + number + ", read it yourself");
    }

    static string Format(bool isSeveral)
    {
        string several = Language.Pick(
            "Между | отдельные слова и фразы: для каждой по порядку свой такой блок.\n",
            "Separate words and phrases are divided by |: write such a block for each one, in order.\n");
        return (isSeveral ? several : "") + Language.Pick(
            "Ответь сразу, без рассуждений, только в этом виде (важнее прежнего формата):\n"
                + "## перевод в этом контексте, 1–6 слов\n\n"
                + "слово [IPA] (русская транскрипция)\n\n"
                + "> до 3 других значений через точку с запятой",
            "Answer in simple English at once, without reasoning, only in this form (this overrides the earlier format):\n"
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
