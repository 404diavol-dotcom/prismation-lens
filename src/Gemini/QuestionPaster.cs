using System;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

// Puts the screenshot and the text into the question field through the clipboard.
class QuestionPaster
{
    const int ImageAttempts = 3;
    const int ImageWaitMs = 3500;

    readonly GeminiPage page;

    public QuestionPaster(GeminiPage page)
    {
        this.page = page;
    }

    // The previous question was prepared but never sent.
    public bool FoundUnsentQuestion { get; private set; }

    // Returns false if the picture did not attach.
    public bool PasteImage(Image image)
    {
        RemoveOldImages();
        for (int attempt = 1; attempt <= ImageAttempts && page.IsAlive; attempt++)
        {
            var before = page.ReadButtons();
            if (!FocusInput())
            {
                return false;
            }
            if (!Paste(image))
            {
                Log.Write("image paste blocked");
                continue;
            }
            if (WaitForImage(before, attempt))
            {
                return true;
            }
            Log.Write("image not attached try=" + attempt);
        }
        return false;
    }

    // Gemini keeps an unsent draft, so select it all and paste over it.
    public bool PasteText(string text)
    {
        if (!FocusInput())
        {
            return false;
        }
        if (WindowTools.IsActive(page.Window))
        {
            Keyboard.TapWithCtrl(Keys.A);
            Thread.Sleep(50);
        }
        return page.IsAlive && Paste(text);
    }

    // Otherwise the question would carry two pictures.
    void RemoveOldImages()
    {
        FoundUnsentQuestion = page.ReadButtons().HasImage;
        bool hasImage = FoundUnsentQuestion;
        for (int i = 0; i < 4 && hasImage; i++)
        {
            page.RemoveOneImage();
            Thread.Sleep(200);
            hasImage = page.ReadButtons().HasImage;
        }
    }

    bool WaitForImage(PageButtons before, int attempt)
    {
        var waited = Stopwatch.StartNew();
        while (waited.ElapsedMilliseconds < ImageWaitMs && page.IsAlive)
        {
            var now = page.ReadButtons();
            bool hasNewButtons = waited.ElapsedMilliseconds > 1500 && now.Count >= before.Count + 2;
            if (now.Images > before.Images || hasNewButtons)
            {
                Log.Write("image attached try=" + attempt + " ms=" + waited.ElapsedMilliseconds);
                return true;
            }
            Thread.Sleep(50);
        }
        return false;
    }

    bool FocusInput()
    {
        var input = page.WaitForInput();
        if (input == null)
        {
            return false;
        }
        WindowTools.Activate(page.Window);
        input.SetFocus();
        Thread.Sleep(60);
        return true;
    }

    bool Paste(object content)
    {
        if (!ClipboardKeeper.Put(content))
        {
            return false;
        }
        if (!WindowTools.IsActive(page.Window))
        {
            WindowTools.Activate(page.Window);
            Thread.Sleep(150);
        }
        if (!WindowTools.IsActive(page.Window))
        {
            return false;
        }
        Keyboard.TapWithCtrl(Keys.V);
        return true;
    }
}

// Borrows the clipboard and gives the user's content back.
class ClipboardKeeper
{
    const int Attempts = 7;

    // Keep screenshots out of the clipboard history (Win+V) and the cloud.
    static readonly string[] PrivacyMarks =
    {
        "CanIncludeInClipboardHistory",
        "CanUploadToCloudClipboard",
        "ExcludeClipboardContentFromMonitorProcessing"
    };

    readonly object saved;

    public ClipboardKeeper()
    {
        try
        {
            if (Clipboard.ContainsText())
            {
                saved = Clipboard.GetText();
            }
            else if (Clipboard.ContainsFileDropList())
            {
                saved = Clipboard.GetFileDropList();
            }
            else if (Clipboard.ContainsImage())
            {
                saved = Clipboard.GetImage();
            }
        }
        catch (ExternalException e)
        {
            Log.Write("clipboard: " + e.Message);
        }
    }

    public void Restore()
    {
        try
        {
            if (saved is string)
            {
                Clipboard.SetText((string)saved);
            }
            else if (saved is Image)
            {
                Clipboard.SetImage((Image)saved);
            }
            else if (saved is StringCollection)
            {
                Clipboard.SetFileDropList((StringCollection)saved);
            }
            else
            {
                Clipboard.Clear();
            }
        }
        catch (ExternalException e)
        {
            Log.Write("clipboard: " + e.Message);
        }
    }

    public static bool Put(object content)
    {
        var data = new DataObject();
        if (content is string)
        {
            data.SetText((string)content);
        }
        else
        {
            data.SetImage((Image)content);
        }
        foreach (string mark in PrivacyMarks)
        {
            data.SetData(mark, false, new MemoryStream(new byte[4]));
        }

        for (int i = 0; i < Attempts; i++)
        {
            try
            {
                Clipboard.SetDataObject(data, true, 5, 50);
                return true;
            }
            catch (ExternalException)
            {
                // Another program is using the clipboard.
                Thread.Sleep(80);
            }
        }
        return false;
    }
}
