using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static void Main(string[] arguments)
    {
        Win32.SetProcessDPIAware();
        Win32.SetCurrentProcessExplicitAppUserModelID("Prismation");
        Application.EnableVisualStyles();
        if (!RunCommand(arguments))
        {
            RunOnce();
        }
    }

    // ----- the program -----

    static void RunOnce()
    {
        Settings.Prepare();
        bool isFirst;
        using (new Mutex(true, "PrismationSingle", out isFirst))
        {
            Settings settings = Settings.Load();
            if (!isFirst)
            {
                using (var duplicate = new GlassMessage(Language.Pick(
                    "Prismation Lens уже запущена: значок возле часов.",
                    "Prismation Lens is already running: see the icon near the clock."), settings.GlassDensity, false)) duplicate.ShowDialog();
                return;
            }

            Log.Clear();
            GameFreezer.ResumeAfterCrash();
            NeverLeaveGameFrozen();
            if (settings.NoticeAccepted || IsNoticeAccepted())
            {
                using (new TrayApp())
                {
                    Application.Run();
                }
                GameFreezer.Resume();
            }
        }
    }

    static void NeverLeaveGameFrozen()
    {
        AppDomain.CurrentDomain.ProcessExit += (sender, e) => GameFreezer.Resume();
        AppDomain.CurrentDomain.UnhandledException += (sender, e) => ResumeAfter(e.ExceptionObject);
        Application.ThreadException += (sender, e) => ResumeAfter(e.Exception);
    }

    static void ResumeAfter(object error)
    {
        Log.Write(error.ToString());
        GameFreezer.Resume();
    }

    static bool IsNoticeAccepted()
    {
        using (var form = new NoticeForm())
        {
            form.ShowDialog();
            return form.IsAccepted;
        }
    }

    // ----- commands for checking the program without a game -----

    static bool RunCommand(string[] arguments)
    {
        string command = arguments.FirstOrDefault();
        switch (command + " " + arguments.Length)
        {
            case "--ocr 3":
                Recognize(arguments[1], arguments[2]);
                return true;

            case "--settings 1":
                ShowSettings();
                return true;

            case "--settings 2":
                SavePicture(new SettingsForm(Settings.Load()), arguments[1]);
                return true;

            case "--notice 2":
                Settings.Load();
                SavePicture(new NoticeForm(), arguments[1]);
                return true;

            case "--dxgi 2":
                SaveScreen(arguments[1]);
                return true;

            default:
                return false;
        }
    }

    static void ShowSettings()
    {
        bool openChat = false;
        using (var form = new SettingsForm(Settings.Load()))
        {
            form.OpenChat = () => openChat = true;
            Application.Run(form);
        }
        if (!openChat) return;
        if (!BrowserWindow.IsInstalled)
        {
            MessageBox.Show(Language.Pick("Установите Microsoft WebView2 Runtime.",
                "Install Microsoft WebView2 Runtime."), AppInfo.Name);
            return;
        }
        using (var signIn = new SignInWindow(Settings.Load().ChatUrl))
        {
            Application.Run(signIn);
        }
    }

    static void Recognize(string picturePath, string resultPath)
    {
        using (var picture = new Bitmap(picturePath))
        {
            var words = new TextRecognizer("en-US", 4, CancellationToken.None).Read(picture);
            File.WriteAllLines(resultPath, words.Select(x => x.Line + "\t" + x.Text + "\t" + x.Box));
        }
    }

    static void SavePicture(Form form, string path)
    {
        using (form)
        using (var picture = new Bitmap(form.Width, form.Height))
        {
            form.Show();
            Application.DoEvents();
            Thread.Sleep(300);
            Application.DoEvents();
            form.DrawToBitmap(picture, new Rectangle(Point.Empty, form.Size));
            picture.Save(path);
        }
    }

    static void SaveScreen(string path)
    {
        using (CapturedFrame frame = DesktopDuplication.Grab(Screen.PrimaryScreen))
        {
            if (frame != null)
            {
                frame.Picture.Save(path);
            }
        }
    }
}
