using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using Microsoft.Win32;

// Starts, hides and closes the Firefox that shows Gemini.
static class Firefox
{
    public const string WindowClass = "MozillaWindowClass";

    const int WindowWaitMs = 15000;
    const int WindowCheckMs = 50;

    static readonly string StatePath = Path.Combine(Settings.DataFolder, "browser.pid");
    static readonly object Gate = new object();
    static int processId;

    // While the frozen frame covers the screen, a new window may stay where it is.
    // Hiding it lower would make Windows give the keyboard to another program.
    public static volatile bool IsScreenCovered;

    // The setting is "auto" or a path to firefox.exe.
    public static string Find(string setting)
    {
        return File.Exists(setting) ? setting : InstalledFirefox();
    }

    static string InstalledFirefox()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\firefox.exe";
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using (var entry = root.OpenSubKey(key))
            {
                string path = entry == null ? null : entry.GetValue(null) as string;
                if (path != null && File.Exists(path.Trim('"')))
                {
                    return path.Trim('"');
                }
            }
        }
        return null;
    }

    // ----- opening -----

    // An ordinary large window for signing in.
    public static IntPtr OpenForSignIn(string program, string url, Rectangle area)
    {
        IntPtr window = Open(program, url, true, 0);
        if (window != IntPtr.Zero)
        {
            BringToFront(window, area);
            Thread.Sleep(400);
            BringToFront(window, area);
            Win32.SetWindowPos(window, Win32.NotOnTop, 0, 0, 0, 0, Win32.Place.KeepSize | Win32.Place.KeepPosition);
        }
        return window;
    }

    // A transparent window for the card, hidden behind everything else.
    public static IntPtr OpenForCard(string program, string url, Rectangle area, int textSize)
    {
        IntPtr window = Open(program, url, false, textSize);
        if (window != IntPtr.Zero)
        {
            CardWindow.RemoveFrame(window);
            IntPtr order = IsScreenCovered ? Win32.NotOnTop : Win32.AtBottom;
            Win32.SetWindowPos(window, order, area.X, area.Y, area.Width, area.Height, Win32.Place.Show | Win32.Place.DoNotActivate);
        }
        return window;
    }

    // Always waits for the window, even if it is no longer needed: otherwise it would appear over the game later.
    static IntPtr Open(string program, string url, bool forSignIn, int textSize)
    {
        lock (Gate)
        {
            var windowsBefore = VisibleWindows();
            WaitForPreviousExit();
            string profile = FirefoxProfile.Prepare(forSignIn, textSize);
            DateTime startedAt = DateTime.Now.AddSeconds(-1);
            var start = new ProcessStartInfo(program, "-profile \"" + profile + "\" \"" + url + "\"") { UseShellExecute = false };
            int startedId;
            using (var process = Process.Start(start))
            {
                startedId = process.Id;
            }

            string name = Path.GetFileNameWithoutExtension(program).ToLowerInvariant();
            IntPtr window = WaitForWindow(name, windowsBefore);
            if (window == IntPtr.Zero)
            {
                CloseStuck(startedId, startedAt);
                return IntPtr.Zero;
            }

            Remember(WindowTools.ProcessIdOf(window));
            Win32.ShowWindowAsync(window, Win32.Show.Restored);
            return window;
        }
    }

    static IntPtr WaitForWindow(string programName, HashSet<IntPtr> windowsBefore)
    {
        for (int waited = 0; waited < WindowWaitMs; waited += WindowCheckMs)
        {
            Thread.Sleep(WindowCheckMs);
            foreach (IntPtr window in VisibleWindows())
            {
                if (!windowsBefore.Contains(window) && ProcessTools.NameOf(WindowTools.ProcessIdOf(window)) == programName)
                {
                    return window;
                }
            }
        }
        return IntPtr.Zero;
    }

    static HashSet<IntPtr> VisibleWindows()
    {
        var windows = new HashSet<IntPtr>();
        Win32.EnumWindows((window, unused) =>
        {
            if (Win32.IsWindowVisible(window) && WindowTools.ClassOf(window) == WindowClass)
            {
                Rectangle area = WindowTools.AreaOf(window);
                if (area.Width > 150 && area.Height > 60)
                {
                    windows.Add(window);
                }
            }
            return true;
        }, IntPtr.Zero);
        return windows;
    }

    static void BringToFront(IntPtr window, Rectangle area)
    {
        WindowTools.RestoreIfMinimized(window, Win32.Show.WithoutFocus);
        Win32.SetWindowPos(window, Win32.AlwaysOnTop, area.X, area.Y, area.Width, area.Height, Win32.Place.Show);
        WindowTools.Activate(window);
    }

    // ----- hiding -----

    // A minimised Firefox stops drawing and slows the page down, a hidden one leaves the taskbar too.
    public static void Hide(IntPtr window)
    {
        WindowTools.ChangeOrder(window, Win32.NotOnTop);
        Win32.ShowWindowAsync(window, Win32.Show.Minimized);
        Win32.ShowWindowAsync(window, Win32.Show.Hide);
        SetBackground(true);
    }

    // Shows the window behind the frozen frame, so the page wakes up while a word is being chosen.
    public static void WakeBehindFrame(IntPtr window, Rectangle area)
    {
        SetBackground(false);
        Win32.ShowWindowAsync(window, Win32.Show.WithoutFocus);
        var flags = Win32.Place.Show | Win32.Place.DoNotActivate | Win32.Place.DoNotWait;
        Win32.SetWindowPos(window, Win32.AtBottom, area.X, area.Y, area.Width, area.Height, flags);
    }

    public static void ReleaseMemory()
    {
        ForOwnProcesses(processId, ProcessTools.ReleaseMemory);
    }

    static void SetBackground(bool on)
    {
        int owner = processId;
        ThreadPool.QueueUserWorkItem(unused => ForOwnProcesses(owner, x => ProcessTools.SetBackground(x, on)));
    }

    // ----- processes -----

    // Closes the hidden Firefox left by a killed program: it holds the profile.
    public static void CloseLeftover()
    {
        try
        {
            if (!File.Exists(StatePath))
            {
                return;
            }

            string stamp = File.ReadAllText(StatePath);
            if (ProcessTools.IsSameProcess(stamp))
            {
                using (var process = Process.GetProcessById(ProcessTools.IdIn(stamp)))
                {
                    process.Kill();
                    process.WaitForExit(4000);
                }
                Log.Write("old browser closed");
            }
            File.Delete(StatePath);
        }
        catch (Exception e)
        {
            Log.Write("leftover browser: " + e.Message);
        }
    }

    static void Remember(int id)
    {
        processId = id;
        try
        {
            File.WriteAllText(StatePath, ProcessTools.StampOf(id));
        }
        catch (Exception e)
        {
            Log.Write("browser file: " + e.Message);
        }
    }

    // The profile is busy until the previous Firefox has exited.
    static void WaitForPreviousExit()
    {
        if (processId == 0)
        {
            return;
        }
        try
        {
            using (var process = Process.GetProcessById(processId))
            {
                process.WaitForExit(6000);
            }
        }
        catch (ArgumentException)
        {
            // It has exited already.
        }
        processId = 0;
    }

    // Firefox is waiting for an answer to its own question and holds the profile.
    static void CloseStuck(int startedId, DateTime startedAt)
    {
        ForOwnProcesses(startedId, process =>
        {
            if (process.StartTime >= startedAt)
            {
                process.Kill();
                Log.Write("stuck browser closed");
            }
        });
    }

    // Only the Firefox started by this program and its children, never the user's own.
    static void ForOwnProcesses(int owner, Action<Process> action)
    {
        if (owner == 0)
        {
            return;
        }
        foreach (var process in Process.GetProcessesByName("firefox"))
        {
            using (process)
            {
                try
                {
                    if (process.Id == owner || ProcessTools.ParentOf(process) == owner)
                    {
                        action(process);
                    }
                }
                catch (Exception e)
                {
                    Log.Write("browser process: " + e.Message);
                }
            }
        }
    }
}
