using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

// A separate Firefox profile: the user's own tabs and settings are never touched.
static class FirefoxProfile
{
    static readonly string Folder = Path.Combine(Settings.DataFolder, "firefox-profile");

    static readonly Dictionary<string, object> Common = new Dictionary<string, object>
    {
        // No questions, no welcome pages, no restored tabs.
        { "browser.startup.page", 0 },
        { "browser.startup.homepage_override.mstone", "ignore" },
        { "startup.homepage_welcome_url", "" },
        { "browser.shell.checkDefaultBrowser", false },
        { "browser.aboutwelcome.enabled", false },
        { "browser.preonboarding.enabled", false },
        { "browser.tabs.warnOnClose", false },
        { "browser.sessionstore.resume_from_crash", false },
        { "toolkit.startup.max_resumed_crashes", -1 },
        { "browser.toolbars.bookmarks.visibility", "never" },
        { "browser.translations.automaticallyPopup", false },
        { "ui.key.menuAccessKeyFocuses", false },

        // Less work in the background.
        { "datareporting.policy.dataSubmissionEnabled", false },
        { "app.normandy.enabled", false },
        { "app.update.background.enabled", false },
        { "browser.ml.enable", false },
        { "browser.ml.chat.enabled", false },
        { "browser.newtab.preload", false },
        { "browser.newtabpage.activity-stream.feeds.topsites", false },
        { "browser.sessionhistory.max_total_viewers", 0 },
        { "browser.sessionstore.interval", 600000 },
        { "network.prefetch-next", false },
        { "dom.ipc.processPrelaunch.enabled", false },
        { "toolkit.cosmeticAnimations.enabled", false },

        // The page has to be ready even behind the frozen frame.
        { "widget.windows.window_occlusion_tracking.enabled", false }
    };

    static readonly Dictionary<string, object> ForCard = new Dictionary<string, object>
    {
        { "toolkit.legacyUserProfileCustomizations.stylesheets", true },
        { "browser.tabs.allow_transparent_browser", true },
        { "widget.windows.mica", true },
        { "widget.windows.mica.toplevel-backdrop", 0 },
        // The card is measured in screen pixels at any Windows scale.
        { "layout.css.devPixelsPerPx", "1.0" }
    };

    static readonly Dictionary<string, object> ForSignIn = new Dictionary<string, object>
    {
        { "toolkit.legacyUserProfileCustomizations.stylesheets", false },
        { "browser.tabs.allow_transparent_browser", false },
        { "widget.windows.mica", false },
        { "widget.windows.mica.toplevel-backdrop", 0 },
        { "layout.css.devPixelsPerPx", "-1.0" }
    };

    // Returns the folder of the profile. The sign-in window is ordinary Firefox with toolbars and extensions.
    public static string Prepare(bool forSignIn, int textSize)
    {
        string styles = Path.Combine(Folder, "chrome");
        Directory.CreateDirectory(styles);
        ForgetWindowSize();

        var preferences = Common.Concat(forSignIn ? ForSignIn : ForCard);
        File.WriteAllLines(Path.Combine(Folder, "user.js"), preferences.Select(ToLine));
        File.WriteAllText(Path.Combine(styles, "userChrome.css"), CardStyles.ForWindow());
        File.WriteAllText(Path.Combine(styles, "userContent.css"), CardStyles.ForPage(textSize));
        return Folder;
    }

    // Otherwise a new window opens as tiny as the last card.
    static void ForgetWindowSize()
    {
        try
        {
            File.Delete(Path.Combine(Folder, "xulstore.json"));
        }
        catch (Exception e)
        {
            Log.Write("xulstore: " + e.Message);
        }
    }

    static string ToLine(KeyValuePair<string, object> preference)
    {
        object value = preference.Value;
        string text = value is string ? "\"" + value + "\"" : value.ToString().ToLowerInvariant();
        return "user_pref(\"" + preference.Key + "\", " + text + ");";
    }
}
