using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Threading;

// No screenshots, profile or network access.
static class RecognitionTests
{
    static readonly Type Recognizer = Assembly.LoadFrom("Prismation.exe").GetType("TextRecognizer", true);

    static string Read(Bitmap frame, int workers, CancellationToken token)
    {
        var reader = Activator.CreateInstance(Recognizer, "en-US", workers, token);
        var words = (IEnumerable)Recognizer.GetMethod("Read").Invoke(reader, new object[] { frame });
        var result = new List<string>();
        foreach (var word in words)
        {
            var type = word.GetType();
            result.Add(type.GetField("Line").GetValue(word) + " " + type.GetField("Text").GetValue(word)
                + " " + type.GetField("Box").GetValue(word));
        }
        return string.Join("\n", result);
    }

    static void CheckCancellation(Bitmap frame)
    {
        using (var stop = new CancellationTokenSource())
        {
            stop.CancelAfter(10);
            try { Read(frame, 2, stop.Token); }
            catch (TargetInvocationException e)
            {
                if (stop.IsCancellationRequested && e.GetBaseException() is OperationCanceledException) return;
                throw;
            }
            throw new InvalidOperationException("OCR ignored cancellation.");
        }
    }

    static void Main()
    {
        if (!File.Exists("test-only.marker")) throw new InvalidOperationException("Use test.ps1.");
        using (var frame = new Bitmap(1023, 577, PixelFormat.Format32bppRgb))
        using (var font = new Font("Segoe UI", 18, FontStyle.Bold))
        {
            using (var g = Graphics.FromImage(frame))
            {
                g.Clear(Color.MidnightBlue);
                g.DrawString("Open inventory", font, Brushes.White, 60, 41);
                g.FillRectangle(Brushes.White, 20, 410, 600, 70);
                g.DrawString("Return to the castle", font, Brushes.Black, 60, 423);
            }
            CheckCancellation(frame);
            var baseline = Read(frame, 2, CancellationToken.None);
            if (!baseline.Contains("inventory") || !baseline.Contains("castle"))
                throw new InvalidOperationException("Missing light or dark text.");
            if (Read(frame, 4, CancellationToken.None) != baseline)
                throw new InvalidOperationException("Worker count changed words or positions.");
            using (var process = Process.GetCurrentProcess())
                Console.WriteLine("OCR cancel, restart and odd stride passed. Peak {0:F1} MiB",
                    process.PeakWorkingSet64 / 1048576.0);
        }
    }
}
