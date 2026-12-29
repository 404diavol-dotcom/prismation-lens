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

    static void TestOverlay(Form chat)
    {
        using (var bg = new Bitmap(1400, 850, System.Drawing.Imaging.PixelFormat.Format32bppRgb)) using (
            var overlay = (Form)Activator.CreateInstance(
                AppType("Overlay"), bg, new Rectangle(-3000, -2200, 1400, 850), 72, new Size(544, 370), true))
        {
            overlay.Show();
            Invoke(overlay, "AttachPage", chat.Handle);
            Invoke(overlay, "OpenCard", "Test", new Rectangle(560, 450, 48, 20), 1);
            Invoke(overlay, "PreparePage");
            Invoke(overlay, "ShowPage", 194);
            Wait(510);
            Invoke(overlay, "ShowAnswer", 332);
            Wait(560);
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

    static int Run()
    {
        try
        {

            Console.WriteLine(app.GetName().Version);
            foreach (var name in new[] { "codex", "chatgpt", "claude", "cyberpunk2077" })
                Check((bool)Invoke(AppType("GameFreezer"), "IsForbidden", name) == (name != "cyberpunk2077"),
                      name);
            Console.WriteLine(CoreWebView2Environment.GetAvailableBrowserVersionString());
            var keeper =
                Activator.CreateInstance(AppType("GeminiKeeper"), Activator.CreateInstance(AppType("ActiveWindow")));
            Invoke(keeper, "Apply", Settings(1));
            Invoke(keeper, "CheckIdle");
            Check(Get(keeper, "Chat") == null, "lazy");
            var chat = (Form)Invoke(keeper, "StartTranslation", new Rectangle(-3000, -3000, 600, 600));
            Until(() => chat.IsDisposed || (bool)Get(chat, "IsLoaded"));
            Check(!chat.IsDisposed, "loaded");
            var ctl = (CoreWebView2Controller)Get(chat, "Controller");
            var browser = ctl.CoreWebView2;
            TestOverlay(chat);
            Invoke(keeper, "FinishTranslation");
            Wait(3500);
            Check((bool)Get(chat, "IsAsleep") && browser.IsSuspended && !ctl.IsVisible, "suspended");

            Invoke(keeper, "StartTranslation", new Rectangle(-3000, -3000, 600, 600));
            Wait(200);
            Check(!browser.IsSuspended && ctl.IsVisible, "resumed");
            Invoke(keeper, "FinishTranslation");
            Wait(100);
            Invoke(keeper, "Apply", Settings(0));
            Check(chat.IsDisposed && Get(keeper, "Chat") == null, "unloaded on mode change");
            Invoke(keeper, "Apply", Settings(2));
            AppType("GeminiKeeper").GetField("nextLoadAt", flags).SetValue(keeper, DateTime.Now.AddSeconds(-10));
            using (var signIn = (Form)InvokeNewSignIn())
            {
                AppType("GeminiKeeper").GetField("signIn", flags).SetValue(keeper, signIn);
                Invoke(keeper, "CheckIdle");
                Check(Get(keeper, "Chat") == null, "no duplicate while signing in");
                Wait(750);
            }
            Invoke(keeper, "Close");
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
