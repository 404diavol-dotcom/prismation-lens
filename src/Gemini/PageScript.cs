using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// Builds what is added to the Gemini page: the styles of the card and the script that talks to the program.
static class PageScript
{
    public static string ForCard(int textSize)
    {
        string styles = new JavaScriptSerializer().Serialize(StylesFor(textSize));
        return "if (location.hostname === 'gemini.google.com') {"
            + " const card = new CSSStyleSheet();"
            + " card.replaceSync(" + styles + ");"
            + " document.adoptedStyleSheets = [...document.adoptedStyleSheets, card]; }\n"
            + ReadResource("page.js");
    }

    static string StylesFor(int textSize)
    {
        return Fill(ReadResource("card.css"), new Dictionary<string, string>
        {
            { "text-size", textSize.ToString() },
            { "small-size", Math.Max(12, textSize - 3).ToString() },
            { "title-size", (textSize + 4).ToString() },
            { "pair-colors", PairColors.ForPage() },
            { "spectrum", PictureFrom("spectrum.svg") },
            { "prism", PictureFrom("prism.svg") },
            { "translate", Language.Pick("Перевести", "Translate") },
            { "waiting", Language.Pick("Ожидаем Gemini", "Waiting for Gemini") }
        });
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
