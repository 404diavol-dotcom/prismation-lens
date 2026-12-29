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
    public Action<List<Word>, Rectangle> Asked;

    readonly Bitmap darkFrame;
    readonly Glass glass;
    readonly int density;
    readonly WordSelection selection = new WordSelection();
    readonly WordLinks links;

    bool isRecognised;
    string hint = Language.Pick("Ищу слова на экране…", "Looking for words…");
    string warning;
    Rectangle hintBox;
    Bitmap hintGlass;
    string drawnHint;

    public Overlay(Bitmap frame, Rectangle screen, int density, Size cardSize, bool cursorImprint = true)
    {
        this.density = density;
        CardSize = cardSize;
        Frame = frame;
        glass = new Glass(frame) { ImprintsEnabled = cursorImprint };
        glass.PrepareImprints();
        darkFrame = Darken(frame);
        links = new WordLinks(Invalidate);

        Text = "PrismationOverlay";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = screen;
        TopMost = true;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        KeyPreview = true;
        Cursor = Cursors.Default;

        preparing.Tick += (sender, e) => AnimatePreparing();
        frameTimer.Tick += (sender, e) => DrawFrame();
        settling.Tick += (sender, e) => FinishResizeStep();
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
                "[ЛКМ] перевести слово   [ПКМ] выбрать несколько   [Esc] в игру",
                "[LMB] translate a word   [RMB] select several   [Esc] back to game")
            : Language.Pick(
                "Слов не нашлось. Кликните по нужному месту: Gemini прочитает сам  [Esc] в игру",
                "No words found. Click the spot and Gemini will read it  [Esc] back to game"));
        Invalidate();

        if (earlyClick != null)
        {
            Point point = earlyClick.Value;
            earlyClick = null;
            AskAt(point);
        }
    }

    static Bitmap Darken(Bitmap frame)
    {
        var picture = new Bitmap(frame.Width, frame.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(picture))
        using (var brush = new SolidBrush(Color.FromArgb(56, 7, 7, 7)))
        {
            g.DrawImage(frame, new Rectangle(Point.Empty, frame.Size), 0, 0, frame.Width, frame.Height, GraphicsUnit.Pixel);
            g.FillRectangle(brush, 0, 0, picture.Width, picture.Height);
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
        var g = e.Graphics;
        PaintFrame(g, e.ClipRectangle);
        Theme.Smooth(g);
        PaintWords(g, e.ClipRectangle);
        PaintTranslateButton(g);
        if (HasCard)
        {
            PaintCard(g);
            links.Paint(g, e.ClipRectangle, card, 2 * CornerRadius);
        }
        PaintPointer(g);
        PaintHint(g);
    }

    void PaintFrame(Graphics g, Rectangle clip)
    {
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        if (darkFrame.Size == ClientSize)
        {
            g.DrawImage(darkFrame, clip, clip.X, clip.Y, clip.Width, clip.Height, GraphicsUnit.Pixel);
        }
        else
        {
            g.DrawImage(darkFrame, ClientRectangle, 0, 0, darkFrame.Width, darkFrame.Height, GraphicsUnit.Pixel);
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
                if (clip.IntersectsWith(Rectangle.Inflate(box, 4, 8)) && !selection.Chosen.Contains(word))
                {
                    g.DrawLine(line, box.Left + 2, box.Bottom + 4, Math.Max(box.Left + 3, box.Right - 2), box.Bottom + 4);
                }
            }
        }

        foreach (Rectangle box in selection.Highlights())
        {
            PaintHighlight(g, box, 62, 210);
        }
        // Words asked about earlier keep their frame too.
        foreach (Rectangle box in links.Words.Where(x => !IsChosen(x)))
        {
            PaintHighlight(g, box, 62, 210);
        }
        PaintHighlight(g, selection.Region, 30, 230);
        if (hovered != null && !selection.Chosen.Contains(hovered))
        {
            PaintHighlight(g, hovered.Box, 44, 130);
        }
        if (isChoosing && hasMoved && firstWord == null)
        {
            PaintHighlight(g, Boxes.Between(pressedAt, pointer), 26, 200);
        }
    }

    bool IsChosen(Rectangle box)
    {
        return box == selection.Region || selection.Chosen.Any(x => box.IntersectsWith(x.Box));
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
            hintGlass = glass.Render(hintBox, 23, 16, 72);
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
            StopGrowing();
            ForgetPagePictures();
            frameTimer.Dispose();
            settling.Dispose();
            preparing.Dispose();
            Frame.Dispose();
            darkFrame.Dispose();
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
