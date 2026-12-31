using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;

// Keeps pictures of the latest translations for bug reports. The oldest ones make room for the new.
static class ScreenshotArchive
{
    public static readonly string Folder = Path.Combine(Settings.DataFolder, "bug-report");

    const long Quality = 85;
    static readonly object Gate = new object();

    public static string NewName(string game)
    {
        string safe = new string(game.Where(x => !Path.GetInvalidFileNameChars().Contains(x)).Take(60).ToArray()).Trim(' ', '.');
        return (DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss ") + safe).Trim() + ".jpg";
    }

    // The same name replaces the earlier picture of the same translation.
    public static void Save(Bitmap picture, string name, int limitMb)
    {
        lock (Gate)
        {
            Directory.CreateDirectory(Folder);
            using (var file = File.Create(Path.Combine(Folder, name)))
            {
                Jpeg.Save(picture, file, Quality);
            }
            RemoveOldest(limitMb * 1024L * 1024L);
        }
    }

    static void RemoveOldest(long limit)
    {
        long total = 0;
        IEnumerable<FileInfo> newestFirst = new DirectoryInfo(Folder).GetFiles("*.jpg").OrderByDescending(x => x.LastWriteTimeUtc);
        foreach (FileInfo file in newestFirst.ToList())
        {
            total += file.Length;
            if (total > limit)
            {
                file.Delete();
            }
        }
    }
}
