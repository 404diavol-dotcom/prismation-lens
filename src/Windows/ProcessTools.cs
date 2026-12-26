using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Priority, memory and family of processes.
static class ProcessTools
{
    const int PowerThrottling = 4;

    [StructLayout(LayoutKind.Sequential)]
    struct PowerState
    {
        public uint Version, Control, State;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct BasicInformation
    {
        public IntPtr ExitStatus, Environment, Affinity, Priority, Id, ParentId;
    }

    [DllImport("kernel32.dll")]
    static extern bool SetProcessInformation(IntPtr process, int kind, ref PowerState state, int size);

    [DllImport("ntdll.dll")]
    static extern int NtQueryInformationProcess(IntPtr process, int kind, ref BasicInformation info, int size, IntPtr returned);

    [DllImport("psapi.dll")]
    static extern bool EmptyWorkingSet(IntPtr process);

    // "id|start time": Windows reuses ids, so the id alone is not enough.
    public static string StampOf(int processId)
    {
        using (var process = Process.GetProcessById(processId))
        {
            return processId + "|" + process.StartTime.Ticks;
        }
    }

    public static int IdIn(string stamp)
    {
        return int.Parse(stamp.Split('|')[0]);
    }

    public static bool IsSameProcess(string stamp)
    {
        try
        {
            return StampOf(IdIn(stamp)) == stamp;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    // Lower-case name, or null if the process is gone.
    public static string NameOf(int processId)
    {
        try
        {
            using (var process = Process.GetProcessById(processId))
            {
                return process.ProcessName.ToLowerInvariant();
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static int ParentOf(Process process)
    {
        try
        {
            var info = new BasicInformation();
            int result = NtQueryInformationProcess(process.Handle, 0, ref info, Marshal.SizeOf(info), IntPtr.Zero);
            return result == 0 ? (int)info.ParentId : 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    // Gives memory back to Windows. Pages return by themselves when needed.
    public static void ReleaseMemory(Process process)
    {
        try
        {
            EmptyWorkingSet(process.Handle);
        }
        catch (Exception)
        {
            // The process may already be closed.
        }
    }

    // Lowest priority and efficient cores, so the game is not disturbed.
    public static void SetBackground(Process process, bool on)
    {
        try
        {
            process.PriorityClass = on ? ProcessPriorityClass.Idle : ProcessPriorityClass.Normal;
            uint flag = on ? 1u : 0u;
            var state = new PowerState { Version = 1, Control = flag, State = flag };
            SetProcessInformation(process.Handle, PowerThrottling, ref state, Marshal.SizeOf(state));
        }
        catch (Exception)
        {
            // The process may already be closed.
        }
    }

    public static void SetOwnPriority(ProcessPriorityClass priority)
    {
        try
        {
            using (var self = Process.GetCurrentProcess())
            {
                self.PriorityClass = priority;
            }
        }
        catch (Exception e)
        {
            Log.Write("priority: " + e.Message);
        }
    }
}
