using System;
using System.IO;
using Microsoft.Win32;

// Gathers everything useful for a report in one folder and opens the form. Nothing is sent by itself.
static class BugReport
{
    public static void Open()
    {
        try
        {
            Directory.CreateDirectory(ScreenshotArchive.Folder);
            CopyLog();
        }
        catch (Exception e)
        {
            Log.Write("bug report: " + e.Message);
        }
        AppInfo.OpenFolder(ScreenshotArchive.Folder);
        AppInfo.OpenBugForm(AppInfo.Version + ", Windows build " + WindowsBuild());
    }

    // Error messages may hold a path with the name of the user.
    static void CopyLog()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string text = Log.Read().Replace(home, "%USERPROFILE%");
        File.WriteAllText(Path.Combine(ScreenshotArchive.Folder, "log.txt"), text);
    }

    static string WindowsBuild()
    {
        const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
        return Convert.ToString(Registry.GetValue(key, "CurrentBuild", "?"));
    }
}
