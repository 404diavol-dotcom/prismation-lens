using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

// The frozen frame over the game. Words are chosen on it, and the glass card opens on it.
//
//   Overlay.cs           the window itself, words and hints
//   Overlay.Mouse.cs     clicks, choosing words, dragging the card
//   Overlay.Card.cs      the card: its place, content and drawing
//   Overlay.Motion.cs    smooth size changes and the picture of the page during them
partial class Overlay : Form
{
    const int MouseActivateMessage = 0x21;
    const int DoNotActivate = 3;

    static readonly Color HighlightFill = Color.FromArgb(183, 183, 183);
    static readonly Color HighlightEdge = Color.FromArgb(212, 212, 212);

    public readonly Bitmap Frame;

    // The user wants to return to the game.
    public Action Dismissed;
    public Action CardButtonClicked;
    // Chosen words, frames around unread text, and the area of both.
    public Action<List<Word>, List<Rectangle>, Rectangle> Asked;
    // The mouse is over the phrase with this number, or over none of them if it is 0.
    public Action<int> PhrasePointed;

    // An HDR frame is shown by the graphics card, an ordinary one is painted from its own copy,
    // because the recogniser reads the original at the same time.
    readonly HdrPicture hdrFrame;
    HdrCanvas hdrCanvas;
    Bitmap paintedFrame;
    readonly Glass glass;
    readonly int density;
    readonly WordSelection selection = new WordSelection();
    readonly PairMarks marks = new PairMarks();

    bool isRecognised;
    string hint = Language.Pick("Ищу слова на экране…", "Looking for words…");
    string warning;
    Rectangle hintBox;
    Bitmap hintGlass;
    string drawnHint;

    public Overlay(CapturedFrame captured, Rectangle screen, int density, Size cardSize, bool cursorImprint = true)
    {
        this.density = density;
        CardSize = cardSize;
        Frame = captured.Picture;
        hdrFrame = captured.Hdr;
        glass = new Glass(Frame) { ImprintsEnabled = cursorImprint };
        glass.PrepareImprints();

        Text = "PrismationOverlay";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = screen;
        TopMost = true;
        ShowInTaskbar = false;
        SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
        KeyPreview = true;
        Cursor = Cursors.Default;

        preparing.Tick += (sender, e) => AnimatePreparing();
        frameTimer.Tick += (sender, e) => DrawFrame();
        settling.Tick += (sender, e) => FinishResizeStep();
    }

    // The window gets its picture before it is shown, so nothing flashes.
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (hdrFrame != null)
        {
            try
            {
                hdrCanvas = new HdrCanvas(Handle, hdrFrame);
                hdrCanvas.Paint(ClientRectangle, PaintInterface);
            }
            catch (Exception error)
            {
                Log.Write("hdr canvas: " + error.Message);
                if (hdrCanvas != null) hdrCanvas.Dispose();
                hdrCanvas = null;
            }
        }
        if (hdrCanvas == null)
        {
            paintedFrame = CopyForPainting(Frame);
            DoubleBuffered = true;
        }
    }

    public List<Word> Words { get { return selection.All; } }

    public string Warning
    {
        set
        {
            warning = value;
            Invalidate();
        }
    }

    public void SetWords(List<Word> words, string error)
    {
        selection.All = words;
        isRecognised = true;
        hint = error ?? (words.Count > 0
            ? Language.Pick(
                "Щёлкните по словам или обведите рамкой   [Enter] перевести   [Esc] в игру",
                "Click words or draw a frame   [Enter] translate   [Esc] back to game")
            : Language.Pick(
                "Слов не нашлось. Обведите нужное место: Gemini прочитает сам  [Esc] в игру",
                "No words found. Draw a frame and Gemini will read it  [Esc] back to game"));
        earlyStrokes.ForEach(x => Choose(x.Item1, x.Item2));
        earlyStrokes.Clear();
        ShowChoice();
    }

    // The phrases of the open card get the numbers and colours of their translations.
    // The numbers keep clear of the text and of the card, also when the card has grown.
    public void MarkPhrases(List<Phrase> phrases)
    {
        List<Rectangle> occupied = selection.All.Select(x => x.Box).ToList();
        occupied.Add(PlaceFor(ExpectedContent));
        marks.Show(phrases, occupied);
        LetMouseRest();
        Invalidate();
    }

    static Bitmap CopyForPainting(Bitmap frame)
    {
        var picture = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(picture))
        {
            g.DrawImage(frame, new Rectangle(Point.Empty, frame.Size), 0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel);
        }
        return picture;
    }

    // ----- painting -----

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // OnPaint covers everything.
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (hdrCanvas != null)
        {
            PaintHdr(e.ClipRectangle);
            return;
        }
        PaintFrame(e.Graphics, e.ClipRectangle);
        PaintInterface(e.Graphics);
    }

    void PaintInterface(Graphics g)
    {
        Rectangle clip = Rectangle.Round(g.VisibleClipBounds);
        Theme.Smooth(g);
        PaintWords(g, clip);
        marks.Paint(g, clip);
        PaintTranslateButton(g);
        if (HasCard)
        {
            PaintCard(g);
        }
        PaintPointer(g);
        PaintHint(g);
    }

    // If the graphics card fails, the user goes back to the game instead of looking at a dead window.
    void PaintHdr(Rectangle area)
    {
        try
        {
            hdrCanvas.Paint(area, PaintInterface);
        }
        catch (Exception error)
        {
            Log.Write("hdr canvas: " + error.Message);
            BeginInvoke(Dismissed);
        }
    }

    void PaintFrame(Graphics g, Rectangle clip)
    {
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        if (paintedFrame.Size == ClientSize)
        {
            g.DrawImage(paintedFrame, clip, clip.X, clip.Y, clip.Width, clip.Height, GraphicsUnit.Pixel);
        }
        else
        {
            g.DrawImage(paintedFrame, ClientRectangle, 0, 0, paintedFrame.Width, paintedFrame.Height, GraphicsUnit.Pixel);
        }
        g.CompositingMode = CompositingMode.SourceOver;
        g.InterpolationMode = InterpolationMode.Default;
    }

    void PaintWords(Graphics g, Rectangle clip)
    {
        using (var line = Theme.RoundPen(Color.FromArgb(150, 192, 192, 192), 2))
        {
            foreach (Word word in selection.All)
            {
                Rectangle box = word.Box;
                if (clip.IntersectsWith(Rectangle.Inflate(box, 4, 8)) && !selection.IsMarked(word))
                {
                    g.DrawLine(line, box.Left + 2, box.Bottom + 4, Math.Max(box.Left + 3, box.Right - 2), box.Bottom + 4);
                }
            }
        }

        foreach (Rectangle box in selection.Highlights().Where(x => !marks.Covers(x)))
        {
            PaintHighlight(g, box, 62, 210);
        }
        if (hovered != null && !selection.Chosen.Contains(hovered) && !marks.Covers(hovered.Box))
        {
            PaintHighlight(g, hovered.Box, 44, 130);
        }
        PaintHighlight(g, DrawnFrame, 26, 200);
        foreach (Word word in selection.Inside(DrawnFrame))
        {
            PaintHighlight(g, word.Box, 44, 130);
        }
    }

    static void PaintHighlight(Graphics g, Rectangle box, int fillAlpha, int edgeAlpha)
    {
        if (box.Width < 2 || box.Height < 2)
        {
            return;
        }
        box.Inflate(6, 5);
        Theme.FillRound(g, box, 14, Color.FromArgb(fillAlpha, HighlightFill));
        Theme.OutlineRound(g, box, 14, Color.FromArgb(edgeAlpha, HighlightEdge), 1.5f);
    }

    // The hint is needed until there is something to read. With an open card only a warning stays.
    void PaintHint(Graphics g)
    {
        string text = string.Join("   ", new[] { warning, HasCard ? null : hint }.Where(x => x != null));
        if (text == "")
        {
            return;
        }

        string version = text + selection.All.Count;
        if (version != drawnHint)
        {
            drawnHint = version;
            hintBox = PlaceForHint((int)KeyHints.Measure(g, text, 15) + 48);
            if (hintGlass != null)
            {
                hintGlass.Dispose();
            }
            hintGlass = glass.Render(hintBox, 23, 72);
        }
        Shadow.Paint(g, hintBox, 23);
        g.DrawImageUnscaled(hintGlass, hintBox.Location);
        KeyHints.Draw(g, text, hintBox, 15);
    }

    // At the top or at the bottom, wherever it covers fewer words.
    Rectangle PlaceForHint(int width)
    {
        const int height = 46;
        const int margin = 22;
        var top = new Rectangle((Width - width) / 2, margin, width, height);
        var bottom = new Rectangle(top.X, Height - margin - height, width, height);
        Func<Rectangle, int> covered = place => selection.All.Count(x => x.Box.IntersectsWith(place));
        return covered(top) > covered(bottom) ? bottom : top;
    }

    // ----- window -----

    // A click on the frame works but does not raise it above the Gemini window.
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == MouseActivateMessage && (state == CardState.Preparing || state == CardState.Open))
        {
            message.Result = (IntPtr)DoNotActivate;
            return;
        }
        base.WndProc(ref message);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        HideSystemPointer(false);
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            ForgetPagePictures();
            frameTimer.Dispose();
            settling.Dispose();
            preparing.Dispose();
            Frame.Dispose();
            if (paintedFrame != null) paintedFrame.Dispose();
            if (hdrCanvas != null) hdrCanvas.Dispose();
            glass.Dispose();
            foreach (Bitmap picture in new[] { cardGlass, cardShadow, buttonGlass, hintGlass })
            {
                if (picture != null)
                {
                    picture.Dispose();
                }
            }
        }
        base.Dispose(disposing);
    }
}
