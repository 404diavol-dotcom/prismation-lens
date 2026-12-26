using System;
using System.Windows.Forms;

// Small timers on the window thread.
static class Repeat
{
    // Repeats the action until it returns false.
    public static void Every(int ms, Func<bool> action)
    {
        var timer = new Timer { Interval = ms };
        timer.Tick += (sender, e) =>
        {
            if (!action())
            {
                timer.Dispose();
            }
        };
        timer.Start();
    }

    public static void Once(int ms, Action action)
    {
        Every(ms, () =>
        {
            action();
            return false;
        });
    }
}
