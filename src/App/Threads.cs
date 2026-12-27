using System;
using System.Threading;

static class Threads
{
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
        thread.IsBackground = true;
        thread.Start();
    }
}
