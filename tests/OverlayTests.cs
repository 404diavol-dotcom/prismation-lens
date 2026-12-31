using System;
using System.Drawing;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
// Run against an isolated build with a local page and synthetic frame.
class OverlayTests
{
    static Assembly app = Assembly.LoadFrom("Prismation.exe");
    static BindingFlags flags =
        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type AppType(string n)
    {
        return app.GetType(n, true);
    }

    static object Invoke(object o, string name, params object[] args)
    {
        return (o as Type ?? o.GetType()).GetMethod(name, flags).Invoke(o is Type ? null : o, args);
    }

    static object Get(object o, string n)
    {
        return o.GetType().GetProperty(n, flags).GetValue(o, null);
    }

    static void Wait(int ms)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < ms)
        {
            Application.DoEvents();
            System.Threading.Thread.Sleep(10);
        }
    }

    static void Until(Func<bool> f)
    {
        for (int i = 0; i < 300; i++)
        {
            if (f())
                return;
            Wait(50);
        }
        throw new Exception("Timeout");
    }

    static void Check(bool ok, string label)
    {
        Console.WriteLine(label + " " + ok);
        if (!ok)
            throw new Exception(label);
    }

    static object Settings(int mode)
    {
        File.WriteAllText("settings.txt", "ui_language=en\nkeep_browser=" + mode +
                                              ("\nchat_url=data:text/html,<html><body>Local " +
                                               "test<script>window.chrome.webview.postMessage({Type:'" +
                                               "loaded'})</script></body></html>#hl=en\n"));
        return Invoke(AppType("Settings"), "Load");
    }
    [STAThread]
    static int Main()
    {
        if (!File.Exists("test-only.marker"))
            throw new InvalidOperationException("Use test.ps1 in the tests folder.");
        Application.EnableVisualStyles();
        int code = 1;
        var timer = new Timer { Interval = 10 };
        timer.Tick += (sender, e) =>
        {
            timer.Stop();
            code = Run();
            Application.ExitThread();
        };
        timer.Start();
        Application.Run();
        return code;
    }

    static object Field(object obj, string name)
    {
        return obj.GetType().GetField(name, flags).GetValue(obj);
    }

    static void Mouse(Form f, string action, int x, int y)
    {
        Invoke(f, "OnMouse" + action, new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
    }

    static void Drag(Form f, string kind)
    {
        Rectangle before = (Rectangle)Field(f, "card");
        int x = before.Left + 120, y = before.Top + 40;
        int dx = before.Right + 100 < f.Width ? 72 : -72;
        var sw = Stopwatch.StartNew();
        Mouse(f, "Down", x, y);
        var start = sw.ElapsedMilliseconds;
        for (int i = 1; i <= 24; i++)
        {
            Mouse(f, "Move", x + i * dx / 24, y + 1);
            Wait(12);
        }
        Mouse(f, "Up", x + dx, y + 1);
        Rectangle after = (Rectangle)Field(f, "card");
        Console.WriteLine(kind + " " + before + " -> " + after + " down=" + start +
                          "ms total=" + sw.ElapsedMilliseconds + "ms");
        Check(after.X == before.X + dx && !f.Capture && Field(f, "hold").ToString() == "None",
              kind + " moved and released");
    }

    static void CheckShadow()
    {
        var shadow = AppType("Shadow");
        var size = new Size(835, 677);
        using (var template = (Bitmap)Invoke(shadow, "CardTemplate", 34))
        using (var expected = (Bitmap)Invoke(shadow, "Create", size, 34))
        using (var actual = new Bitmap(expected.Width, expected.Height, expected.PixelFormat))
        {
            using (var g = Graphics.FromImage(actual))
                Invoke(shadow, "DrawCard", g, template, new Rectangle(new Point(30, 30), size));
            int maxError = 0;
            for (int y = 0; y < actual.Height; y++)
            for (int x = 0; x < actual.Width; x++)
            {
                if (x >= 30 && x < 30 + size.Width && y >= 30 && y < 30 + size.Height) continue;
                maxError = Math.Max(maxError, Math.Abs(actual.GetPixel(x, y).A - expected.GetPixel(x, y).A));
            }
            Console.WriteLine("shadow max alpha error=" + maxError);
            Check(maxError <= 1, "shadow edges");
        }
    }

    static int EdgeDifferences(Form overlay)
    {
        var card = (Rectangle)Field(overlay, "card");
        var picture = (Bitmap)Field(overlay, "cardGlass");
        var glass = Field(overlay, "glass");
        var time = ((Stopwatch)Field(overlay, "clock")).ElapsedMilliseconds;
        using (var expected = (Bitmap)Invoke(glass, "Render", card, 36d, 72, null, time))
        {
            int changed = 0;
            for (int x = 0; x < card.Width; x += 3)
                for (int y = 0; y < card.Height; y += 3)
                {
                    if (x < card.Width - 44 && y < card.Height - 44) continue;
                    if (picture.GetPixel(x, y) != expected.GetPixel(x, y)) changed++;
                }
            return changed;
        }
    }

    static void Resize(Form overlay)
    {
        Invoke(overlay, "SetCard", new Rectangle(80, 90, 544, 428));
        var card = (Rectangle)Field(overlay, "card");
        int x = card.Right - 12, y = card.Bottom - 12;
        int dx = Math.Min(291, overlay.Width - card.Right);
        int dy = Math.Min(249, overlay.Height - card.Bottom);
        Console.WriteLine("resize from " + card + " by " + dx + "," + dy);
        var glass = Field(overlay, "glass");
        glass.GetType().GetField("ImprintsEnabled", flags).SetValue(glass, false);
        var watch = Stopwatch.StartNew();
        Mouse(overlay, "Down", x, y);
        Console.WriteLine("resize down ms=" + watch.ElapsedMilliseconds);
        int differences = 0;
        for (int i = 1; i <= 60; i++)
        {
            Mouse(overlay, "Move", x + dx * i / 60, y + dy * i / 60);
            Invoke(overlay, "DrawFrame");
            if (i == 1 || i == 31 || i == 60) differences += EdgeDifferences(overlay);
            Application.DoEvents();
        }
        Mouse(overlay, "Up", x + dx, y + dy);
        Console.WriteLine("resize total ms=" + watch.ElapsedMilliseconds + " different edge samples=" + differences);
        Wait(560);
        Check((Size)Get(overlay, "CardSize") == new Size(card.Width + dx, card.Height + dy), "size saved");
        Check(!(bool)Get(overlay, "IsPageHidden") && !overlay.Capture, "resize released");
        glass.GetType().GetField("ImprintsEnabled", flags).SetValue(glass, true);
        Check(differences == 0, "live edges match full render");
    }

    static string Script(CoreWebView2 browser, string source)
    {
        var task = browser.ExecuteScriptAsync(source);
        Until(() => task.IsCompleted);
        return task.Result;
    }

    static void TestPagePointer(Form chat, Form overlay)
    {
        var browser = ((CoreWebView2Controller)Get(chat, "Controller")).CoreWebView2;
        string protocol = Script(browser, "location.protocol");
        Console.WriteLine("protocol=" + protocol);
        Check(protocol == "\"data:\"", "isolated page");
        var field = chat.GetType().GetField("Reported", flags);
        field.SetValue(chat, Delegate.CreateDelegate(field.FieldType, overlay, "PagePointer"));
        string script = (string)Invoke(AppType("PageScript"), "ReadResource", "page.js");
        Script(browser, script.Replace("location.hostname !== 'gemini.google.com'", "location.protocol !== " + protocol));
        Invoke(chat, "Send", Invoke(AppType("ChatWindow"), "PrepareQuestion", 7, "Local", "", 1, 1));
        Until(() => Script(browser, "document.documentElement.dataset.stage") == "\"preparing\"");
        Script(browser, @"document.body.innerHTML = '<span>Test answer</span>';
            const text = document.querySelector('span');
            window.moves = 0;
            text.onpointermove = () => window.moves++;
            text.onpointerdown = () => window.pressed = true;
            text.dispatchEvent(new PointerEvent('pointermove', {clientX: 30, clientY: 20}));");
        Until(() => (float)Field(overlay, "lightTx") < -0.05f);
        var glass = Field(overlay, "glass");
        Check((int)Field(glass, "lastPrint") == -1, "hover without imprint");
        Script(browser, @"document.querySelector('span').dispatchEvent(new PointerEvent('pointerdown',
            {clientX: innerWidth - 30, clientY: innerHeight - 20, button: 0}));");
        Until(() => (float)Field(overlay, "lightTx") > 0.05f);
        Check(Script(browser, "window.moves === 1 && window.pressed") == "true", "page receives input");
        Check(!overlay.Capture && Field(overlay, "hold").ToString() == "None", "text click does not drag");
        Check((int)Field(glass, "lastPrint") >= 0, "text click leaves imprint");
        Invoke(chat, "StartCard");
        field.SetValue(chat, null);
    }

    static Bitmap Frame()
    {
        var bg = new Bitmap(1400, 850, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var g = Graphics.FromImage(bg))
        using (var pattern = new System.Drawing.Drawing2D.HatchBrush(
            System.Drawing.Drawing2D.HatchStyle.DiagonalCross, Color.OrangeRed, Color.RoyalBlue))
            g.FillRectangle(pattern, 0, 0, bg.Width, bg.Height);
        return bg;
    }

    static void TestOverlay(Form chat)
    {
        using (var bg = Frame())
        using (var overlay = (Form)Activator.CreateInstance(
            AppType("Overlay"), Activator.CreateInstance(AppType("CapturedFrame"), bg, null), new Rectangle(-3000, -2200, 1400, 850), 72, new Size(544, 370), true))
        {
            overlay.Show();
            Invoke(overlay, "AttachPage", chat.Handle);
            Invoke(overlay, "OpenCard", "Test", new Rectangle(560, 450, 48, 20), 1);
            Invoke(overlay, "PreparePage");
            Invoke(overlay, "ShowPage", 194);
            Wait(510);
            Invoke(overlay, "ShowAnswer", 332);
            Wait(560);
            Resize(overlay);
            TestPagePointer(chat, overlay);
            Drag(overlay, "answer");
            Wait(240);
            Check(!(bool)Get(overlay, "IsPageHidden"), "page returned");
            Invoke(overlay, "ShowFailure", "Sign in", "Test", "Open");
            Wait(440);
            Drag(overlay, "failed");
            Wait(5400);
            Check(!((Timer)Field(overlay, "frameTimer")).Enabled, "animations stopped");
            overlay.Close();
        }
    }

    // Old pictures make room for the new ones and never take more than allowed.
    static void TestScreenshotArchive()
    {
        var archive = AppType("ScreenshotArchive");
        using (var noise = new Bitmap(900, 700))
        {
            var random = new Random(1);
            for (int y = 0; y < noise.Height; y++)
                for (int x = 0; x < noise.Width; x++)
                    noise.SetPixel(x, y, Color.FromArgb(random.Next(256), random.Next(256), random.Next(256)));
            for (int i = 0; i < 5; i++)
            {
                Invoke(archive, "Save", noise, i + ".jpg", 1);
                Wait(20);
            }
        }
        long total = 0;
        foreach (string file in Directory.GetFiles("bug-report"))
            total += new FileInfo(file).Length;
        Check(total > 0 && total <= 1024 * 1024, "pictures fit the limit");
        Check(File.Exists(@"bug-report\4.jpg") && !File.Exists(@"bug-report\0.jpg"), "the oldest picture goes first");
        string name = (string)Invoke(archive, "NewName", "Who: <me>?");
        Check(name.EndsWith(" Who me.jpg"), "file name is safe");
    }

    static int Run()
    {
        try
        {

            Console.WriteLine(app.GetName().Version);
            CheckShadow();
            TestScreenshotArchive();
            foreach (var name in new[] { "codex", "chatgpt", "claude", "cyberpunk2077" })
                Check((bool)Invoke(AppType("GameFreezer"), "IsForbidden", name) == (name != "cyberpunk2077"),
                      name);
            Console.WriteLine(CoreWebView2Environment.GetAvailableBrowserVersionString());
            var keeper =
                Activator.CreateInstance(AppType("GeminiKeeper"), Activator.CreateInstance(AppType("ActiveWindow")));
            Invoke(keeper, "Apply", Settings(1));
            Invoke(keeper, "CheckIdle");
            Check(Get(keeper, "Chat") == null, "lazy");
            var idle = (Timer)Field(keeper, "idle");
            Check(!idle.Enabled, "no browser timer before first request");
            var chat = (Form)Invoke(keeper, "StartTranslation", new Rectangle(-3000, -3000, 600, 600));
            Until(() => chat.IsDisposed || (bool)Get(chat, "IsLoaded"));
            Check(!chat.IsDisposed, "loaded");
            var ctl = (CoreWebView2Controller)Get(chat, "Controller");
            var browser = ctl.CoreWebView2;
            TestOverlay(chat);
            Invoke(keeper, "FinishTranslation");
            Wait(3500);
            Check((bool)Get(chat, "IsAsleep") && browser.IsSuspended && !ctl.IsVisible, "suspended");
            Check(idle.Enabled && idle.Interval > 500000, "next wake is the idle deadline");

            Invoke(keeper, "StartTranslation", new Rectangle(-3000, -3000, 600, 600));
            Wait(200);
            Check(!browser.IsSuspended && ctl.IsVisible, "resumed");
            Check(!idle.Enabled, "no idle checks during translation");
            for (int i = 0; i < 3; i++)
            {
                Invoke(keeper, "FinishTranslation");
                Invoke(keeper, "StartTranslation", new Rectangle(-3000, -3000, 600, 600));
            }
            Wait(350);
            Check(!browser.IsSuspended && ctl.IsVisible && !idle.Enabled, "rapid reopen");
            Invoke(keeper, "FinishTranslation");
            Wait(100);
            Invoke(keeper, "Apply", Settings(0));
            Check(chat.IsDisposed && Get(keeper, "Chat") == null, "unloaded on mode change");
            Check(!idle.Enabled, "no browser timer after unloading");
            Invoke(keeper, "Apply", Settings(2));
            AppType("GeminiKeeper").GetField("nextLoadAt", flags).SetValue(keeper, DateTime.Now.AddSeconds(-10));
            using (var signIn = (Form)InvokeNewSignIn())
            {
                AppType("GeminiKeeper").GetField("signIn", flags).SetValue(keeper, signIn);
                Invoke(keeper, "CheckIdle");
                Check(Get(keeper, "Chat") == null, "no duplicate while signing in");
                Wait(750);
            }
            Invoke(keeper, "Dispose");
            Wait(750);
            return 0;
        }
        catch (Exception e)
        {
            Console.WriteLine(e);
            return 1;
        }
    }

    static object InvokeNewSignIn()
    {
        return Activator.CreateInstance(AppType("SignInWindow"), "about:blank");
    }
}
