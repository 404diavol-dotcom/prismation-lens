using System;
using System.Drawing;
using System.Windows.Forms;

// An ordinary large window where the user signs in to Google. The program does not touch its pages.
class SignInWindow : BrowserWindow
{
    public SignInWindow(string url)
    {
        Rectangle screen = Screen.PrimaryScreen.WorkingArea;
        Bounds = Rectangle.Inflate(screen, -screen.Width / 8, -screen.Height / 20);
        StartPosition = FormStartPosition.Manual;
        Icon = AppInfo.LoadIcon(SystemInformation.SmallIconSize);
        Text = AppInfo.Name;
        Open(url);
    }

    async void Open(string url)
    {
        try
        {
            if (await StartBrowser())
            {
                Controller.ZoomFactor = WindowsScale();
                // The user has to see on which site the password is typed.
                Browser.SourceChanged += (sender, e) => Text = new Uri(Browser.Source).Host + " - " + AppInfo.Name;
                Browser.Navigate(url);
            }
        }
        catch (Exception e)
        {
            Log.Write(e.ToString());
        }
    }

    double WindowsScale()
    {
        using (var g = CreateGraphics())
        {
            return g.DpiX / 96;
        }
    }
}
