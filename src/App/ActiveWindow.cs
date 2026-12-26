using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

// Tells what kind of window the user is in now.
class ActiveWindow
{
    static readonly int OwnId = Process.GetCurrentProcess().Id;

    IntPtr window;
    string program;
    bool isAllowed;

    // Games that do not fill the screen, from the settings.
    public HashSet<string> WindowedGames = new HashSet<string>();

    // Not a browser, a terminal, a part of Windows or this program.
    public bool CanBeFrozen
    {
        get
        {
            Refresh();
            return isAllowed;
        }
    }

    public bool IsGame
    {
        get
        {
            Refresh();
            return isAllowed && (WindowedGames.Contains(program) || FillsScreen());
        }
    }

    // Finding the process is expensive, so it happens only when another window becomes active.
    void Refresh()
    {
        IntPtr now = Win32.GetForegroundWindow();
        if (now == window)
        {
            return;
        }
        window = now;
        int id = WindowTools.ProcessIdOf(now);
        program = ProcessTools.NameOf(id);
        isAllowed = now != IntPtr.Zero && program != null && id != OwnId && !GameFreezer.IsForbidden(program);
    }

    bool FillsScreen()
    {
        Rectangle screen = Screen.FromHandle(window).Bounds;
        return WindowTools.AreaOf(window).Contains(screen);
    }
}
