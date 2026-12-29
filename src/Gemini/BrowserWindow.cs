using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

// A window filled with WebView2, the browser engine that is a part of Windows.
abstract class BrowserWindow : Form
{
    // The card is measured in screen pixels at any Windows scale.
    // The page has to be ready even behind the frozen frame.
    const string Arguments = "--force-device-scale-factor=1 --disable-features=CalculateNativeWinOcclusion";

    static readonly string ProfileFolder = Path.Combine(Settings.DataFolder, "webview2-profile");

    CoreWebView2Environment environment;

    protected CoreWebView2Controller Controller { get; private set; }

    protected CoreWebView2 Browser { get { return Controller.CoreWebView2; } }

    public static bool IsInstalled
    {
        get
        {
            try
            {
                return CoreWebView2Environment.GetAvailableBrowserVersionString() != null;
            }
            catch (WebView2RuntimeNotFoundException)
            {
                return false;
            }
        }
    }

    // Returns false if the window was closed while the browser was starting.
    protected async Task<bool> StartBrowser()
    {
        var options = new CoreWebView2EnvironmentOptions(Arguments);
        environment = await CoreWebView2Environment.CreateAsync(null, ProfileFolder, options);
        if (IsDisposed)
        {
            return false;
        }
        var controller = await environment.CreateCoreWebView2ControllerAsync(Handle);
        if (IsDisposed)
        {
            controller.Close();
            return false;
        }

        Controller = controller;
        Controller.Bounds = ClientRectangle;
        Browser.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;
        Browser.Settings.IsStatusBarEnabled = false;
        Browser.ProcessFailed += (sender, e) => OnProcessFailed(e.ProcessFailedKind);
        return true;
    }

    void OnProcessFailed(CoreWebView2ProcessFailedKind kind)
    {
        Log.Write("browser failed: " + kind);
        bool isPageLost = kind == CoreWebView2ProcessFailedKind.BrowserProcessExited
            || kind == CoreWebView2ProcessFailedKind.RenderProcessExited;
        if (isPageLost)
        {
            // Not inside the event of the browser that is being closed.
            BeginInvoke((Action)Close);
        }
    }

    // WebView2 works in several processes of its own.
    protected void ForBrowserProcesses(Action<Process> action)
    {
        var ids = environment.GetProcessInfos().Select(x => x.ProcessId).ToList();
        Threads.Start(() =>
        {
            foreach (int id in ids)
            {
                try
                {
                    using (var process = Process.GetProcessById(id))
                    {
                        if (process.ProcessName == "msedgewebview2") action(process);
                    }
                }
                catch (ArgumentException) { } // Already exited.
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { }
            }
        });
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (Controller != null && !ClientSize.IsEmpty)
        {
            Controller.Bounds = ClientRectangle;
        }
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (Controller != null && Controller.IsVisible)
        {
            Controller.MoveFocus(CoreWebView2MoveFocusReason.Programmatic);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Controller != null)
        {
            Controller.Close();
            Controller = null;
        }
        base.Dispose(disposing);
    }
}
