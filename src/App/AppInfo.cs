using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// The name, the author and the only address the program is given away from.
static class AppInfo
{
    public const string Name = "Prismation Lens";
    public const string Author = "404diavol-dotcom";
    public const string Site = "github.com/404diavol-dotcom/prismation-lens";

    public static readonly string Version = typeof(AppInfo).Assembly.GetName().Version.ToString(3);

    static readonly string IconPath = Path.Combine(Settings.ProgramFolder, "Prismation.ico");

    public static void OpenSite()
    {
        Start("https://" + Site, null);
    }

    public static void OpenBugForm(string version)
    {
        Start("https://" + Site + "/issues/new?template=bug.yml&version=" + Uri.EscapeDataString(version), null);
    }

    public static void OpenFolder(string path)
    {
        Start("explorer.exe", "\"" + path + "\"");
    }

    public static void OpenInNotepad(string path)
    {
        Start("notepad.exe", "\"" + path + "\"");
    }

    // The .ico holds a drawing for every size, which is sharper than scaling one.
    public static Icon LoadIcon(Size size)
    {
        try
        {
            return new Icon(IconPath, size);
        }
        catch (Exception)
        {
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
    }

    public static Bitmap LoadLogo()
    {
        using (var icon = LoadIcon(new Size(64, 64)))
        {
            return icon.ToBitmap();
        }
    }

    static void Start(string file, string arguments)
    {
        try
        {
            Process.Start(file, arguments);
        }
        catch (Exception e)
        {
            Log.Write("start " + file + ": " + e.Message);
        }
    }
}
