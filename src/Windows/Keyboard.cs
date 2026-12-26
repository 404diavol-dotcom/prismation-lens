using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Reads and presses keys and mouse buttons.
static class Keyboard
{
    const uint KeyUp = 2;
    const byte UnusedKey = 0xFC;
    const uint TildeScanCode = 0x29;

    [StructLayout(LayoutKind.Sequential)]
    struct LastInput
    {
        public uint Size, Time;
    }

    [DllImport("user32.dll")]
    static extern void keybd_event(byte key, byte scanCode, uint flags, UIntPtr extra);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint code, uint type);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    static extern bool GetLastInputInfo(ref LastInput input);

    // The key left of 1. German, French and other layouts give it another code.
    public static Keys TildeKey
    {
        get
        {
            uint key = MapVirtualKey(TildeScanCode, 1);
            return key == 0 ? Keys.Oemtilde : (Keys)key;
        }
    }

    public static double IdleSeconds
    {
        get
        {
            var input = new LastInput { Size = 8 };
            GetLastInputInfo(ref input);
            return unchecked((uint)Environment.TickCount - input.Time) / 1000.0;
        }
    }

    public static bool IsDown(Keys key)
    {
        return GetAsyncKeyState((int)key) < 0;
    }

    // Down now, or pressed since the previous question about this key.
    public static bool WasPressed(Keys key)
    {
        return GetAsyncKeyState((int)key) != 0;
    }

    public static void Press(Keys key)
    {
        keybd_event((byte)key, (byte)MapVirtualKey((uint)key, 0), 0, UIntPtr.Zero);
    }

    public static void Release(Keys key)
    {
        keybd_event((byte)key, (byte)MapVirtualKey((uint)key, 0), KeyUp, UIntPtr.Zero);
    }

    public static void Tap(Keys key)
    {
        Press(key);
        Thread.Sleep(40);
        Release(key);
    }

    public static void TapWithCtrl(Keys key)
    {
        Press(Keys.ControlKey);
        Tap(key);
        Release(Keys.ControlKey);
    }

    public static void PressNothing()
    {
        keybd_event(UnusedKey, 0, 0, UIntPtr.Zero);
        keybd_event(UnusedKey, 0, KeyUp, UIntPtr.Zero);
    }
}
