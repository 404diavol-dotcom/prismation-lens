using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;

// Reads and writes settings.txt: "name=value" lines with # comments.
class Settings
{
    public const int MinTextSize = 12;
    public const int MaxTextSize = 28;
    public const string DefaultChat = "https://gemini.google.com/app";

    public static readonly string ProgramFolder = AppDomain.CurrentDomain.BaseDirectory;

    // With settings.txt next to the program everything stays there.
    // Otherwise data lives in the user's folder, so a copied program never carries the Google sign-in.
    static readonly bool IsPortable = File.Exists(Path.Combine(ProgramFolder, "settings.txt"));

    public static readonly string DataFolder = IsPortable
        ? ProgramFolder
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Prismation");

    public static bool IsFirstStart { get; private set; }

    static readonly string FilePath = Path.Combine(DataFolder, "settings.txt");
    static readonly string CardSizePath = Path.Combine(DataFolder, "window.txt");

    readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    // ----- named settings -----

    public string Hotkey { get { return Get("hotkey", "`"); } }
    public string HotkeyAnywhere { get { return Get("hotkey_anywhere", "Alt+`"); } }
    public string ChatUrl { get { return Get("chat_url", DefaultChat); } }
    public string PauseMode { get { return Get("pause", "freeze").ToLowerInvariant(); } }
    public string OcrLanguage { get { return Get("ocr_language", "en-US"); } }
    public int GlassDensity { get { return Get("glass", 72); } }
    public bool CursorImprint { get { return Get("cursor_imprint", "1") != "0"; } }
    public int FreezeDelayMs { get { return Math.Max(1, Get("freeze_delay_ms", 250)); } }
    public int CloseAfterMinutes { get { return Get("close_after_min", 10); } }
    public int ScreenshotsMb { get { return Math.Max(0, Get("screenshots_mb", 50)); } }
    public bool NoticeAccepted { get { return Get("notice_accepted", "") == "1"; } }

    public int TextSize
    {
        get { return Math.Max(MinTextSize, Math.Min(MaxTextSize, Get("text_size", 16))); }
    }

    public BrowserLoading Loading
    {
        get { return (BrowserLoading)Math.Max(0, Math.Min(2, Get("keep_browser", 1))); }
    }

    public HashSet<string> NeverFreeze { get { return ProgramNames("no_freeze", ',', ' '); } }
    public HashSet<string> WindowedGames { get { return ProgramNames("windowed_games", ','); } }

    // ----- files -----

    public static string RulesPath
    {
        get
        {
            string english = Path.Combine(ProgramFolder, "rules.en.txt");
            bool useEnglish = Language.IsEnglish && File.Exists(english);
            return useEnglish ? english : Path.Combine(ProgramFolder, "rules.txt");
        }
    }

    // On the first start creates settings.txt from the commented example.
    public static void Prepare()
    {
        Directory.CreateDirectory(DataFolder);
        if (File.Exists(FilePath))
        {
            return;
        }

        IsFirstStart = true;
        string example = Path.Combine(ProgramFolder, "settings.example.txt");
        if (File.Exists(example))
        {
            File.Copy(example, FilePath);
        }

        Save(new Dictionary<string, string>
        {
            { "ui_language", WindowsSpeaksRussian() ? "ru" : "en" },
            { "text_size", TextSizeForThisScreen().ToString() }
        });
    }

    public static Settings Load()
    {
        var settings = new Settings();
        if (File.Exists(FilePath))
        {
            foreach (string line in File.ReadAllLines(FilePath))
            {
                string name = NameIn(line);
                if (name != null)
                {
                    settings.values[name] = line.Substring(line.IndexOf('=') + 1).Trim();
                }
            }
        }

        Language.IsEnglish = settings.Get("ui_language", "ru").ToLowerInvariant() == "en";
        return settings;
    }

    // Changes only the given lines: comments and everything else stay.
    public static void Save(Dictionary<string, string> changes)
    {
        var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath).ToList() : new List<string>();
        foreach (var change in changes)
        {
            string line = change.Key + "=" + change.Value;
            int index = lines.FindIndex(x => change.Key.Equals(NameIn(x), StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                lines[index] = line;
            }
            else
            {
                lines.Add(line);
            }
        }

        ReplaceFile(FilePath, lines);
    }

    public static Size LoadCardSize(Size fallback)
    {
        try
        {
            int[] size = File.ReadAllText(CardSizePath).Split(',').Select(int.Parse).ToArray();
            return size.Length == 2 ? new Size(size[0], size[1]) : fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    public static void SaveCardSize(Size size)
    {
        try
        {
            File.WriteAllText(CardSizePath, size.Width + "," + size.Height);
        }
        catch (Exception e)
        {
            Log.Write("card size: " + e.Message);
        }
    }

    // ----- helpers -----

    string Get(string name, string fallback)
    {
        string value;
        return values.TryGetValue(name, out value) && value != "" ? value : fallback;
    }

    int Get(string name, int fallback)
    {
        int value;
        return int.TryParse(Get(name, ""), out value) ? value : fallback;
    }

    // "Game.exe, other" -> { "game", "other" }
    HashSet<string> ProgramNames(string setting, params char[] separators)
    {
        var names = Get(setting, "").ToLowerInvariant().Split(separators, StringSplitOptions.RemoveEmptyEntries);
        return new HashSet<string>(names.Select(x => x.Trim()).Select(x => x.EndsWith(".exe") ? x.Substring(0, x.Length - 4) : x));
    }

    static string NameIn(string line)
    {
        int equals = line.IndexOf('=');
        bool isComment = line.TrimStart().StartsWith("#");
        string name = isComment || equals < 1 ? "" : line.Substring(0, equals).Trim();
        return name == "" ? null : name;
    }

    // Writes a new file first, so a crash never leaves half of the settings.
    static void ReplaceFile(string path, IEnumerable<string> lines)
    {
        string fresh = path + ".new";
        File.WriteAllLines(fresh, lines);
        if (File.Exists(path))
        {
            File.Replace(fresh, path, null);
        }
        else
        {
            File.Move(fresh, path);
        }
    }

    static bool WindowsSpeaksRussian()
    {
        return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru"
            || CultureInfo.CurrentCulture.TwoLetterISOLanguageName == "ru";
    }

    static int TextSizeForThisScreen()
    {
        using (var screen = Graphics.FromHwnd(IntPtr.Zero))
        {
            return Math.Min(24, (int)Math.Round(16 * screen.DpiX / 96));
        }
    }
}

// When Gemini is loaded and kept. The numbers are the values of keep_browser.
enum BrowserLoading
{
    EveryTime = 0,
    OnFirstUse = 1,
    InAdvance = 2
}
