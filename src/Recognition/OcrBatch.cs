using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading.Tasks;

// Queue rectangles, not cropped bitmaps. Only active workers own a copy.
sealed class OcrBatch
{
    sealed class Pass
    {
        public Bitmap Source;
        public Rectangle Area;
        public float Scale;
        public bool IsGray;
        public List<TextRow> Rows;
    }

    readonly List<Pass> passes = new List<Pass>();
    readonly string language;
    readonly Vocabulary vocabulary;
    readonly ParallelOptions work;

    public OcrBatch(string language, Vocabulary vocabulary, ParallelOptions work)
    {
        this.language = language;
        this.vocabulary = vocabulary;
        this.work = work;
    }

    public void Add(Bitmap source, Rectangle area, float scale, bool isGray = true)
    {
        passes.Add(new Pass { Source = source, Area = area, Scale = scale, IsGray = isGray });
    }

    public List<List<TextRow>> Read()
    {
        Parallel.ForEach(passes, work, () => new WindowsOcr(language),
            (pass, state, reader) =>
            {
                ReadPass(pass, reader);
                return reader;
            }, reader => { });
        // Ties in recognition scores must follow the original pass order.
        return passes.Select(pass => pass.Rows).ToList();
    }

    void ReadPass(Pass pass, WindowsOcr reader)
    {
        work.CancellationToken.ThrowIfCancellationRequested();
        Bitmap piece;
        lock (pass.Source)
        {
            piece = pass.Source.Clone(pass.Area, pass.IsGray ? PixelFormat.Format8bppIndexed : PixelFormat.Format32bppRgb);
        }
        using (piece)
        {
            var lines = reader.Read(piece, pass.Scale, pass.IsGray, work.CancellationToken);
            foreach (var line in lines)
            {
                foreach (var word in line) word.Box.Offset(pass.Area.Location);
            }
            pass.Rows = lines.Select(line => new TextRow(line, vocabulary)).ToList();
        }
    }
}
