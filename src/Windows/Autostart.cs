using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// Starts the program with Windows: a shortcut in the user's Startup folder.
static class Autostart
{
    static readonly string ShortcutPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Startup), "Prismation.lnk");

    // A shortcut to another copy of the program does not count.
    public static bool IsOn
    {
        get
        {
            return File.Exists(ShortcutPath)
                && Application.ExecutablePath.Equals(ReadTarget(), StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Set(bool isOn)
    {
        if (isOn)
        {
            CreateShortcut();
        }
        else
        {
            File.Delete(ShortcutPath);
        }
    }

    static void CreateShortcut()
    {
        object shortcut = OpenShortcut();
        SetProperty(shortcut, "TargetPath", Application.ExecutablePath);
        SetProperty(shortcut, "WorkingDirectory", Application.StartupPath);
        shortcut.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
    }

    static string ReadTarget()
    {
        try
        {
            object shortcut = OpenShortcut();
            return (string)shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
        }
        catch (Exception e)
        {
            Log.Write("autostart: " + e.Message);
            return "";
        }
    }

    // Windows Script Host is a part of Windows and reads and writes shortcuts.
    static object OpenShortcut()
    {
        Type shell = Type.GetTypeFromProgID("WScript.Shell", true);
        return shell.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null,
            Activator.CreateInstance(shell), new object[] { ShortcutPath });
    }

    static void SetProperty(object shortcut, string name, string value)
    {
        shortcut.GetType().InvokeMember(name, BindingFlags.SetProperty, null, shortcut, new object[] { value });
    }
}
