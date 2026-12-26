using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using OcrLanguage = Windows.Globalization.Language;

// One pass of the text recognition built into Windows.
static class WindowsOcr
{
    // Returns lines of words. Enlarging helps with small text.
    public static List<List<Word>> Read(Bitmap picture, float scale, string language, bool isGray, Action stopIfCancelled)
    {
        var engine = CreateEngine(language);
        int width = (int)(picture.Width * scale);
        int height = (int)(picture.Height * scale);
        byte[] pixels = Enlarge(picture, width, height, isGray);

        var writer = new DataWriter();
        writer.WriteBytes(pixels);
        var format = isGray ? BitmapPixelFormat.Gray8 : BitmapPixelFormat.Bgra8;
        using (var input = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), format, width, height))
        {
            var result = Wait(engine.RecognizeAsync(input), stopIfCancelled);
            var turn = new Turn(result.TextAngle ?? 0, width, height);
            return result.Lines
                .Select(line => line.Words.Select(x => ToWord(x, turn, scale)).ToList())
                .Where(words => words.Count > 0)
                .ToList();
        }
    }

    static OcrEngine CreateEngine(string language)
    {
        var engine = OcrEngine.TryCreateFromLanguage(new OcrLanguage(language));
        if (engine == null)
        {
            // Any English will do: en-GB is as good as en-US.
            var anyEnglish = OcrEngine.AvailableRecognizerLanguages
                .FirstOrDefault(x => x.LanguageTag.StartsWith("en", StringComparison.OrdinalIgnoreCase));
            engine = anyEnglish == null ? null : OcrEngine.TryCreateFromLanguage(anyEnglish);
        }
        if (engine == null)
        {
            throw new Exception(Language.Pick(
                "в Windows нет английского языка. Добавьте его: Параметры → Время и язык → Язык",
                "Windows has no English. Add it in Settings → Time & language → Language"));
        }
        return engine;
    }

    static byte[] Enlarge(Bitmap picture, int width, int height, bool isGray)
    {
        using (var large = new Bitmap(width, height, PixelFormat.Format32bppRgb))
        {
            using (var g = Graphics.FromImage(large))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(picture, new Rectangle(0, 0, width, height), new Rectangle(0, 0, picture.Width, picture.Height), GraphicsUnit.Pixel);
            }
            return isGray ? ReadGray(large) : ReadOpaque(large);
        }
    }

    static byte[] ReadOpaque(Bitmap picture)
    {
        byte[] pixels = Pixels.Read(picture);
        for (int alpha = 3; alpha < pixels.Length; alpha += 4)
        {
            pixels[alpha] = 255;
        }
        return pixels;
    }

    // One byte per pixel is enough for a black and white picture: four times less memory.
    static byte[] ReadGray(Bitmap picture)
    {
        int width = picture.Width;
        int height = picture.Height;
        var pixels = new byte[width * height];
        var row = new byte[width * 4];
        var data = picture.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, picture.PixelFormat);
        for (int y = 0; y < height; y++)
        {
            Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
            for (int x = 0; x < width; x++)
            {
                pixels[y * width + x] = row[x * 4];
            }
        }
        picture.UnlockBits(data);
        return pixels;
    }

    static OcrResult Wait(IAsyncOperation<OcrResult> operation, Action stopIfCancelled)
    {
        while (operation.Status == AsyncStatus.Started)
        {
            Thread.Sleep(3);
            try
            {
                stopIfCancelled();
            }
            catch (OperationCanceledException)
            {
                operation.Cancel();
                throw;
            }
        }
        return operation.GetResults();
    }

    static Word ToWord(OcrWord word, Turn turn, float scale)
    {
        var box = word.BoundingRect;
        double centerX = box.X + box.Width / 2;
        double centerY = box.Y + box.Height / 2;
        var place = new RectangleF(
            (float)((turn.StraightX(centerX, centerY) - box.Width / 2) / scale),
            (float)((turn.StraightY(centerX, centerY) - box.Height / 2) / scale),
            (float)box.Width / scale,
            (float)box.Height / scale);
        return new Word { Text = word.Text, Box = Rectangle.Round(place) };
    }

    // When Windows decides the text is slanted, its boxes come in turned coordinates.
    class Turn
    {
        readonly double cos, sin, middleX, middleY;

        public Turn(double degrees, int width, int height)
        {
            double radians = degrees * Math.PI / 180;
            cos = Math.Cos(radians);
            sin = Math.Sin(radians);
            middleX = width / 2.0;
            middleY = height / 2.0;
        }

        public double StraightX(double x, double y)
        {
            return (x - middleX) * cos - (y - middleY) * sin + middleX;
        }

        public double StraightY(double x, double y)
        {
            return (x - middleX) * sin + (y - middleY) * cos + middleY;
        }
    }
}
