using System;
using System.Threading;

static class Threads
{
    // The clipboard and UI Automation need a thread of this kind.
    public static void Start(Action work, Action<Exception> onError = null)
    {
        var thread = new Thread(() =>
        {
            try
            {
                work();
            }
            catch (Exception e)
            {
                Log.Write(e.ToString());
                if (onError != null)
                {
                    onError(e);
                }
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
    }
}
