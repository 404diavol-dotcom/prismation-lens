using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

// Returns the user to the game without surprises.
static class GameReturner
{
    const int CalmMs = 60;
    const int LongestWaitMs = 4000;
    const int StableMs = 1200;
    const int PauseBetweenTriesMs = 500;
    const int LongestReturnMs = 6000;

    static readonly Keys[] WatchedKeys =
    {
        Keys.LButton, Keys.RButton, Keys.MButton, Keys.XButton1, Keys.XButton2, Keys.Enter, Keys.Escape, Keys.Space
    };

    static int lastReturn;

    // A game looks whether a button is down now. If it wakes up while the cross or Esc is still pressed,
    // it takes the click for its own and, for example, skips a dialogue. So first everything has to be released.
    public static void WhenKeysAreReleased(Keys[] hotkeys, Action then)
    {
        var keys = WatchedKeys.Concat(hotkeys.Where(x => x != Keys.None)).ToArray();
        var total = Stopwatch.StartNew();
        var calm = Stopwatch.StartNew();
        Repeat.Every(15, () =>
        {
            // Every key is asked: a question also clears an old press.
            if (keys.Count(Keyboard.IsDown) > 0)
            {
                calm.Restart();
            }
            if (calm.ElapsedMilliseconds < CalmMs && total.ElapsedMilliseconds < LongestWaitMs)
            {
                return true;
            }
            then();
            return false;
        });
    }

    // Many games minimise themselves when they lose the focus, but only after they wake up.
    // Watch for a few seconds and bring the game back until it stays on the screen.
    // A moving screen is one whose picture was changing before the translation, otherwise null.
    public static void BringBack(IntPtr game, Screen movingScreen)
    {
        int id = ++lastReturn;
        int restores = 0;
        var total = Stopwatch.StartNew();
        var stable = Stopwatch.StartNew();
        var sinceTry = Stopwatch.StartNew();
        Repeat.Every(120, () =>
        {
            bool isMinimized = Win32.IsMinimized(game);
            bool isBack = !isMinimized && WindowTools.IsActive(game);
            bool isDone = isBack && stable.ElapsedMilliseconds > StableMs;
            bool isCancelled = id != lastReturn || !Win32.IsWindow(game) || total.ElapsedMilliseconds > LongestReturnMs;
            if (isDone || isCancelled)
            {
                Log.Write("game back: restores=" + restores + " minimized=" + isMinimized + " ms=" + total.ElapsedMilliseconds);
                if (isDone && movingScreen != null)
                {
                    WakePictureIfStuck(game, movingScreen, id);
                }
                return false;
            }
            if (isBack)
            {
                return true;
            }

            stable.Restart();
            // The game changes the screen mode slowly, frequent tries would make it blink.
            if (sinceTry.ElapsedMilliseconds >= PauseBetweenTriesMs)
            {
                sinceTry.Restart();
                if (isMinimized)
                {
                    restores++;
                    Win32.ShowWindowAsync(game, Win32.Show.Restored);
                }
                WindowTools.Activate(game);
            }
            return true;
        });
    }

    // Sometimes sound and controls come back, but the picture does not. A game makes its picture anew
    // after it has been minimised, so do that once.
    static void WakePictureIfStuck(IntPtr game, Screen screen, int id)
    {
        Threads.Start(() =>
        {
            bool isStuck = !DesktopDuplication.IsPictureMoving(screen);
            bool isStillNeeded = id == lastReturn && WindowTools.IsActive(game);
            Log.Write("picture after return: " + (isStuck ? "stuck" : "moving"));
            if (isStuck && isStillNeeded)
            {
                Win32.ShowWindowAsync(game, Win32.Show.Minimized);
                Thread.Sleep(PauseBetweenTriesMs);
                Win32.ShowWindowAsync(game, Win32.Show.Restored);
                WindowTools.Activate(game);
            }
        }, e => Log.Write("picture after return: " + e.Message));
    }

    // A new translation has started: leave the windows alone.
    public static void Cancel()
    {
        lastReturn++;
    }
}
