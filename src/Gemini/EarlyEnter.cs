using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

// Gemini ignores Enter while the picture is uploading, and sometimes a little longer.
// This remembers the user's Enter and repeats it until the question leaves.
// Nothing is ever sent unless the user pressed Enter or clicked the button.
class EarlyEnter
{
    const int LongestUploadMs = 60000;
    const int ShortestUploadMs = 1200;
    const int TimeToLeaveMs = 700;
    const int MostRepeats = 20;

    readonly GeminiPage page;
    volatile bool isOver, isPressed;
    Rectangle sendButton;

    public EarlyEnter(GeminiPage page)
    {
        this.page = page;
    }

    public void Run()
    {
        new Thread(WatchKeys) { IsBackground = true }.Start();
        try
        {
            WaitForUpload();
            while (page.IsAlive && !isPressed)
            {
                Thread.Sleep(30);
            }
            RepeatUntilSent();
        }
        catch (Exception e)
        {
            Log.Write("early enter: " + e.Message);
        }
        finally
        {
            isOver = true;
        }
    }

    void WaitForUpload()
    {
        bool wasBusy = false;
        int calmLooks = 0;
        var waited = Stopwatch.StartNew();
        while (page.IsAlive && waited.ElapsedMilliseconds < LongestUploadMs)
        {
            var buttons = page.ReadButtons();
            sendButton = buttons.SendArea;
            bool hasLeft = waited.ElapsedMilliseconds > 600 && !buttons.HasImage;
            bool isBusy = buttons.IsAnswering || page.IsUploading();
            wasBusy |= isBusy;
            calmLooks = isBusy ? 0 : calmLooks + 1;
            if (hasLeft || (calmLooks >= 2 && (wasBusy || waited.ElapsedMilliseconds > ShortestUploadMs)))
            {
                return;
            }
            Thread.Sleep(80);
        }
    }

    void RepeatUntilSent()
    {
        for (int repeat = 1; repeat <= MostRepeats; repeat++)
        {
            // Give the last Enter time to work: Gemini may still remember it.
            Thread.Sleep(repeat == 1 ? 250 : TimeToLeaveMs);
            if (!page.IsAlive || !page.ReadButtons().HasImage)
            {
                return;
            }
            if (WindowTools.IsActive(page.Window))
            {
                Log.Write("early Enter repeated " + repeat);
                page.FocusInput();
                Keyboard.Tap(Keys.Enter);
            }
        }
    }

    void WatchKeys()
    {
        // The Enter that chose the words may still be down.
        while (Keyboard.IsDown(Keys.Enter) && !isOver)
        {
            Thread.Sleep(10);
        }
        Keyboard.WasPressed(Keys.Enter);
        Keyboard.WasPressed(Keys.LButton);

        while (!isOver && !isPressed)
        {
            isPressed = WindowTools.IsActive(page.Window) && (Keyboard.WasPressed(Keys.Enter) || IsSendClicked());
            Thread.Sleep(10);
        }
    }

    bool IsSendClicked()
    {
        return Keyboard.WasPressed(Keys.LButton) && sendButton.Contains(Cursor.Position);
    }
}
