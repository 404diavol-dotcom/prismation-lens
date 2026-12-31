using System;
using System.Runtime.InteropServices;
using System.Text;

// Asks Windows how bright ordinary white is on an HDR display.
static class HdrDisplay
{
    const uint OnlyActive = 2;
    const int SourceName = 1;
    const int WhiteLevel = 11;
    const int PathBytes = 72;
    const int ModeBytes = 64;

    [DllImport("user32.dll")]
    static extern int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);

    [DllImport("user32.dll")]
    static extern int QueryDisplayConfig(uint flags, ref int pathCount, byte[] paths, ref int modeCount, byte[] modes, IntPtr unused);

    [DllImport("user32.dll")]
    static extern int DisplayConfigGetDeviceInfo(byte[] request);

    // 1 means 80 nits. If Windows does not answer, this is its own default.
    public static float WhiteOf(string screenName)
    {
        int pathCount, modeCount;
        if (GetDisplayConfigBufferSizes(OnlyActive, out pathCount, out modeCount) != 0)
        {
            return 1;
        }
        var paths = new byte[pathCount * PathBytes];
        if (QueryDisplayConfig(OnlyActive, ref pathCount, paths, ref modeCount, new byte[modeCount * ModeBytes], IntPtr.Zero) != 0)
        {
            return 1;
        }
        for (int i = 0; i < pathCount; i++)
        {
            // A path starts with its source, and its target begins 20 bytes later: the adapter and the number of each.
            byte[] name = Ask(SourceName, 84, paths, i * PathBytes);
            if (name != null && Encoding.Unicode.GetString(name, 20, 64).TrimEnd('\0') == screenName)
            {
                byte[] white = Ask(WhiteLevel, 24, paths, i * PathBytes + 20);
                return white == null ? 1 : Math.Max(1, BitConverter.ToInt32(white, 20) / 1000f);
            }
        }
        return 1;
    }

    static byte[] Ask(int question, int bytes, byte[] paths, int device)
    {
        var request = new byte[bytes];
        BitConverter.GetBytes(question).CopyTo(request, 0);
        BitConverter.GetBytes(bytes).CopyTo(request, 4);
        Buffer.BlockCopy(paths, device, request, 8, 12);
        return DisplayConfigGetDeviceInfo(request) == 0 ? request : null;
    }
}
