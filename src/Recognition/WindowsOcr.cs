using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using OcrLanguage = Windows.Globalization.Language;

// One pass of the text recognition built into Windows.
sealed class WindowsOcr
{
    readonly OcrEngine engine;

    public WindowsOcr(string language)
    {
        engine = CreateEngine(language);
    }

    public List<List<Word>> Read(Bitmap picture, float scale, bool isGray, CancellationToken cancellation)
    {
        scale = Math.Min(scale, OcrEngine.MaxImageDimension / (float)Math.Max(picture.Width, picture.Height));
        int width = Math.Max(1, (int)(picture.Width * scale));
        int height = Math.Max(1, (int)(picture.Height * scale));
        var format = isGray ? BitmapPixelFormat.Gray8 : BitmapPixelFormat.Bgra8;
        using (var input = new SoftwareBitmap(format, width, height, BitmapAlphaMode.Ignore))
        {
            OcrImage.Fill(input, picture, cancellation);
            cancellation.ThrowIfCancellationRequested();
            var result = WaitForResult(engine.RecognizeAsync(input), cancellation);
            var turn = new Turn(result.TextAngle ?? 0, width, height);
            return result.Lines
                .Select(line => line.Words.Select(x => ToWord(x, turn, scale)).ToList())
                .Where(words => words.Count > 0)
                .ToList();
        }
    }

    // Keep the bitmap alive until Windows acknowledges completion or cancellation.
    static OcrResult WaitForResult(IAsyncOperation<OcrResult> operation, CancellationToken cancellation)
    {
        using (var done = new ManualResetEvent(false))
        {
            operation.Completed = (sender, status) => done.Set();
            using (cancellation.Register(operation.Cancel)) done.WaitOne();
            cancellation.ThrowIfCancellationRequested();
            return operation.GetResults();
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
