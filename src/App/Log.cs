using System;
using System.IO;

static class Log
{
    static readonly string FilePath = Path.Combine(Settings.DataFolder, "log.txt");
    static readonly object Gate = new object();

    public static void Clear()
    {
        try
        {
            File.Delete(FilePath);
        }
        catch (Exception)
        {
            // A log must never stop the program.
        }
    }

    public static string Read()
    {
        lock (Gate)
        {
            return File.Exists(FilePath) ? File.ReadAllText(FilePath) : "";
        }
    }

    public static void Write(string message)
    {
        string line = DateTime.Now.ToString("HH:mm:ss.fff ") + message + "\r\n";
        try
        {
            lock (Gate)
            {
                File.AppendAllText(FilePath, line);
            }
        }
        catch (Exception)
        {
            // A log must never stop the program.
        }
    }
}
