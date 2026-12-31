using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// The text that goes to Gemini together with the screenshot.
static class Prompt
{
    // Phrases are what the user chose. An empty one was not read: Gemini reads it in its red frame.
    public static string Build(string place, bool isGame, List<string> phrases, int firstNumber, bool chatHasRules)
    {
        // The format goes with every question, so it works in any chat, and short answers come faster.
        string question = Where(place, isGame) + "\n" + What(phrases, firstNumber) + "\n\n" + Format(phrases.Count > 1);
        return chatHasRules ? question : Rules() + question;
    }

    static string Where(string place, bool isGame)
    {
        return isGame
            ? Language.Pick("Игра: ", "Game: ") + place
            : Language.Pick("Не игра, окно: ", "Not a game, window: ") + place;
    }

    static string What(List<string> phrases, int firstNumber)
    {
        string trust = Language.Pick(
            "Если в красной рамке на скриншоте написано иначе, верь скриншоту.",
            "If the red frame on the screenshot says something else, trust the screenshot.");
        if (phrases.Count == 1)
        {
            return Language.Pick("Переведи только выделенное: ", "Explain only the selection: ") + TextOrFrame(phrases[0]) + "\n" + trust;
        }

        var list = phrases.Select((x, i) => firstNumber + i + ") " + TextOrFrame(x));
        return Language.Pick("Переведи только выделенное:", "Explain only the selection:") + "\n" + string.Join("\n", list) + "\n"
            + Language.Pick(
                "Эти же номера стоят у красных рамок на скриншоте. ",
                "The red frames on the screenshot have the same numbers. ") + trust;
    }

    static string TextOrFrame(string phrase)
    {
        return phrase != "" ? phrase : Language.Pick("(прочитай в красной рамке)", "(read it in the red frame)");
    }

    static string Format(bool isSeveral)
    {
        string several = Language.Pick(
            "Для каждого номера по порядку свой такой блок, номер стоит перед переводом.\n",
            "Write such a block for each number, in order, with the number before the meaning.\n");
        string number = isSeveral ? Language.Pick("номер. ", "number. ") : "";
        return (isSeveral ? several : "") + Language.Pick(
            "Ответь сразу, без рассуждений, только в этом виде (важнее прежнего формата):\n"
                + "## " + number + "перевод в этом контексте, 1–6 слов\n\n"
                + "слово [IPA] (русская транскрипция)\n\n"
                + "> до 3 других значений через точку с запятой",
            "Answer in simple English at once, without reasoning, only in this form (this overrides the earlier format):\n"
                + "## " + number + "meaning in this context, 1–6 simple words\n\n"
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
