using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

// Pauses a game by suspending its process, and always resumes it.
static class GameFreezer
{
    const uint SuspendResumeAccess = 0x0800;

    // Survives a crash of this program, so the next start can wake the game.
    static readonly string StatePath = Path.Combine(Settings.DataFolder, "frozen.txt");
    static readonly object Gate = new object();
    static int frozenId;

    static readonly HashSet<string> SystemPrograms = Words(
        "systemsettings taskmgr lockapp shellhost logonui consent explorer applicationframehost searchhost",
        "startmenuexperiencehost shellexperiencehost textinputhost dwm csrss winlogon",
        "powershell pwsh cmd windowsterminal conhost code claude codex chatgpt",
        "firefox chrome msedge brave opera browser",
        "steam steamwebhelper discord telegram whatsapp");

    static readonly HashSet<string> OnlineGames = Words(
        "valorant-win64-shipping cs2 dota2 r5apex fortniteclient-win64-shipping",
        "leagueoflegends overwatch rainbowsix pubg tslgame");

    static readonly string[] AntiCheats = { "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "BEService_x64" };

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    static extern int NtSuspendProcess(IntPtr process);

    [DllImport("ntdll.dll")]
    static extern int NtResumeProcess(IntPtr process);

    public static bool IsForbidden(string name)
    {
        return SystemPrograms.Contains(name) || OnlineGames.Contains(name);
    }

    // Explains why this process must not be frozen, or returns null if it may be.
    public static string WhyNot(int processId, HashSet<string> neverFreeze)
    {
        string name = ProcessTools.NameOf(processId);
        if (name == null)
        {
            return Language.Pick("процесс не найден", "process not found");
        }
        if (processId == Process.GetCurrentProcess().Id || IsForbidden(name))
        {
            return name + Language.Pick(" в списке исключений", " is on the exception list");
        }
        if (neverFreeze.Contains(name))
        {
            return name + Language.Pick(" в no_freeze", " is in no_freeze");
        }

        string antiCheat = AntiCheats.FirstOrDefault(x => Process.GetProcessesByName(x).Length > 0);
        return antiCheat == null ? null : Language.Pick("запущен античит ", "anti-cheat is running: ") + antiCheat;
    }

    public static bool Freeze(int processId)
    {
        lock (Gate)
        {
            if (frozenId != 0 || !RememberFrozen(processId))
            {
                return false;
            }

            int result = Call(processId, NtSuspendProcess);
            Log.Write("freeze pid=" + processId + " rc=" + result);
            if (result != 0)
            {
                File.Delete(StatePath);
                return false;
            }

            frozenId = processId;
            return true;
        }
    }

    public static void Resume()
    {
        lock (Gate)
        {
            if (frozenId == 0)
            {
                return;
            }

            Log.Write("resume pid=" + frozenId + " rc=" + Call(frozenId, NtResumeProcess));
            frozenId = 0;
            ForgetFrozen();
        }
    }

    // Wakes a game that stayed frozen because this program was killed.
    public static void ResumeAfterCrash()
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
                int processId = ProcessTools.IdIn(stamp);
                Call(processId, NtResumeProcess);
                Log.Write("recovered pid=" + processId);
            }
            ForgetFrozen();
        }
        catch (Exception e)
        {
            Log.Write("recover: " + e.Message);
        }
    }

    static int Call(int processId, Func<IntPtr, int> action)
    {
        IntPtr process = OpenProcess(SuspendResumeAccess, false, processId);
        if (process == IntPtr.Zero)
        {
            return -1;
        }
        try
        {
            return action(process);
        }
        finally
        {
            CloseHandle(process);
        }
    }

    static bool RememberFrozen(int processId)
    {
        try
        {
            File.WriteAllText(StatePath, ProcessTools.StampOf(processId));
            return true;
        }
        catch (Exception e)
        {
            Log.Write("freeze: " + e.Message);
            return false;
        }
    }

    static void ForgetFrozen()
    {
        try
        {
            File.Delete(StatePath);
        }
        catch (Exception e)
        {
            Log.Write("frozen file: " + e.Message);
        }
    }

    static HashSet<string> Words(params string[] lines)
    {
        return new HashSet<string>(string.Join(" ", lines).Split(' '));
    }
}
