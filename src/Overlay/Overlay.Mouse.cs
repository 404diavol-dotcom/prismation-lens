using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

// Mouse and keys: choosing words, the buttons, moving and stretching the card.
partial class Overlay
{
    enum Hold
    {
        None,
        Move,
        Size
    }

    static readonly Size TranslateButtonSize = new Size(204, 48);

    // Choosing words. A stroke is a click or a frame, from the press to the release.
    const int ClickSlack = 8;
    Word hovered;
    Point pressedAt, pointer, restingMouse;
    MouseButtons choosingButton;
    bool isChoosing, isMouseResting;
    readonly List<Tuple<Point, Point>> earlyStrokes = new List<Tuple<Point, Point>>();
    Rectangle translateButton;
    Bitmap buttonGlass;
    bool isTranslateHovered, isCloseHovered, isFailureButtonHovered;

    // Holding the card.
    Hold hold;
    Point grabbedAt, dragTarget, drawnTarget;
    Rectangle grabbedCard;
    bool isSystemPointerHidden;
    readonly DragTimer dragTimer = new DragTimer();

    bool IsUserChoosing { get { return isChoosing || !translateButton.IsEmpty; } }

    // ----- mouse events -----

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (HasCard && card.Contains(e.Location))
        {
            if (e.Button == MouseButtons.Left)
            {
                PressCard(e.Location);
            }
            return;
        }
        if (IsPreparing)
        {
            return;
        }

        if (translateButton.Contains(e.Location))
        {
            AskChosen();
        }
        else if (!isChoosing && (e.Button == MouseButtons.Left || e.Button == MouseButtons.Right))
        {
            choosingButton = e.Button;
            StartChoosing(e.Location);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (hold != Hold.None)
        {
            dragTarget = e.Location;
            StartFrames();
            return;
        }

        UpdateHoveredButtons(e.Location);
        if (HasCard && card.Contains(e.Location))
        {
            MoveLight(e.Location);
        }
        else if (HasCard)
        {
            AimCardLight(0f, 0f);
        }
        if (isChoosing)
        {
            InvalidateDrawnFrame();
            pointer = e.Location;
            InvalidateDrawnFrame();
            return;
        }
        UpdateHoveredWord(e.Location);
        PointFromFrame(e.Location);
        Cursor = CursorAt(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && hold != Hold.None)
        {
            ReleaseCard(e.Location);
        }
        if (isChoosing && e.Button == choosingButton)
        {
            FinishChoosing(e.Location);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape && Dismissed != null)
        {
            Dismissed();
        }
        else if (e.KeyCode == Keys.Enter)
        {
            AskChosen();
        }
    }

    public void PagePointer(PageReport report)
    {
        if (!IsCardOpen || IsPageHidden || isGrowing || hold != Hold.None) return;
        if (!(report.X >= 0 && report.X < 1 && report.Y >= 0 && report.Y < 1)) return;
        Rectangle area = PageAreaIn(card);
        Point point = new Point(area.X + (int)(report.X * area.Width), area.Y + (int)(report.Y * area.Height));
        UpdateHoveredButtons(point);
        UpdateHoveredWord(point);
        PointAt(report.Number);
        MoveLight(point);
        if (report.Pressed) Stamp(point);
    }

    void MoveLight(Point point)
    {
        int x = point.X - card.X, y = point.Y - card.Y;
        glass.Slide(x, y, clock.ElapsedMilliseconds);
        AimCardLight((x / (float)card.Width - 0.5f) * 0.29f, (y / (float)card.Height - 0.5f) * 0.29f);
    }

    void Stamp(Point point)
    {
        if (!glass.ImprintsEnabled) return;
        glass.Touch(point.X - card.X, point.Y - card.Y, clock.ElapsedMilliseconds);
        hadActiveImprint = true;
        StartFrames();
    }

    void PressCard(Point point)
    {
        if (IsOnCloseButton(point))
        {
            if (Dismissed != null)
            {
                Dismissed();
            }
        }
        else if (IsOnFailureButton(point))
        {
            if (CardButtonClicked != null)
            {
                CardButtonClicked();
            }
        }
        else if (HasCard)
        {
            Stamp(point);
            GrabCard(point);
        }
    }

    bool IsOnCloseButton(Point point)
    {
        return HasCard && Rectangle.Inflate(CloseButton, 6, 6).Contains(point);
    }

    bool IsOnFailureButton(Point point)
    {
        return state == CardState.Failed && failureButton != null && FailureButton.Contains(point);
    }

    bool IsOnCorner(Point point)
    {
        const int corner = 30;
        return card.Contains(point) && point.X > card.Right - corner && point.Y > card.Bottom - corner;
    }

    void UpdateHoveredButtons(Point point)
    {
        bool isClose = IsOnCloseButton(point);
        bool isTranslate = translateButton.Contains(point);
        bool isFailure = IsOnFailureButton(point);
        if (isClose != isCloseHovered || isTranslate != isTranslateHovered || isFailure != isFailureButtonHovered)
        {
            isCloseHovered = isClose;
            isTranslateHovered = isTranslate;
            isFailureButtonHovered = isFailure;
            Invalidate(card);
            Invalidate(translateButton);
        }
    }

    void UpdateHoveredWord(Point point)
    {
        bool isBusy = IsPreparing || card.Contains(point) || isTranslateHovered;
        Word word = isBusy ? null : selection.At(point);
        if (word == hovered)
        {
            return;
        }
        foreach (Word changed in new[] { hovered, word })
        {
            if (changed != null)
            {
                Invalidate(Rectangle.Inflate(changed.Box, 12, 12));
            }
        }
        hovered = word;
    }

    // The mouse still lies on the word that was clicked last: this is not pointing yet.
    void LetMouseRest()
    {
        restingMouse = PointToClient(Cursor.Position);
        isMouseResting = true;
    }

    // The translation of the phrase under the mouse stands out on the card.
    void PointFromFrame(Point point)
    {
        isMouseResting = isMouseResting && Boxes.Distance(new Rectangle(point, Size.Empty), restingMouse) < ClickSlack;
        bool isOnFrame = IsCardOpen && !card.Contains(point) && !isMouseResting;
        int number = isOnFrame ? marks.NumberAt(point) : 0;
        if (number != marks.Pointed)
        {
            PointAt(number);
            if (PhrasePointed != null)
            {
                PhrasePointed(number);
            }
        }
    }

    void PointAt(int number)
    {
        if (number != marks.Pointed)
        {
            marks.Pointed = number;
            marks.Areas.ToList().ForEach(Invalidate);
        }
    }

    Cursor CursorAt(Point point)
    {
        if (isCloseHovered || isTranslateHovered || isFailureButtonHovered || hovered != null)
        {
            return Cursors.Hand;
        }
        if (!HasCard || !card.Contains(point))
        {
            return Cursors.Default;
        }
        return IsCardOpen && IsOnCorner(point) ? Cursors.SizeNWSE : Cursors.SizeAll;
    }

    // ----- choosing words -----

    void StartChoosing(Point point)
    {
        isChoosing = true;
        pressedAt = pointer = point;
    }

    void FinishChoosing(Point point)
    {
        InvalidateDrawnFrame();
        isChoosing = false;
        if (!isRecognised)
        {
            earlyStrokes.Add(Tuple.Create(pressedAt, point));
            hint = Language.Pick("Выделение запомнено, дочитываю экран…", "Got it, still reading the screen…");
            Invalidate();
        }
        else if (!IsPreparing)
        {
            Choose(pressedAt, point);
            ShowChoice();
        }
    }

    // A hand may shake during a click, so a tiny frame or one inside a single word is a click too.
    void Choose(Point from, Point to)
    {
        Word word = selection.At(from);
        bool isShort = Math.Abs(to.X - from.X) <= ClickSlack && Math.Abs(to.Y - from.Y) <= ClickSlack;
        bool isInOneWord = word != null && word == selection.At(to);
        if (isShort || isInOneWord)
        {
            selection.Click(from);
        }
        else
        {
            selection.ChooseInside(Boxes.Between(from, to));
        }
    }

    void ShowChoice()
    {
        HideTranslateButton();
        if (!selection.IsEmpty)
        {
            ShowTranslateButton();
            TakeKeyboard();
        }
        Invalidate();
    }

    // The frame that is being drawn now.
    Rectangle DrawnFrame { get { return isChoosing ? Boxes.Between(pressedAt, pointer) : Rectangle.Empty; } }

    // Repaints the frame and the words it has reached, not the whole screen.
    void InvalidateDrawnFrame()
    {
        Rectangle frame = DrawnFrame;
        foreach (Word word in selection.Inside(frame))
        {
            frame = Rectangle.Union(frame, word.Box);
        }
        Invalidate(Rectangle.Inflate(frame, 14, 14));
    }

    // Enter for the chosen words must come here, although the open page has the keyboard.
    void TakeKeyboard()
    {
        if (IsCardOpen)
        {
            WindowTools.Activate(Handle);
            if (page != null)
            {
                WindowTools.ChangeOrder(page.Handle, Win32.AlwaysOnTop);
            }
        }
    }

    // ----- asking -----

    void AskChosen()
    {
        if (IsPreparing || isChoosing || translateButton.IsEmpty || selection.IsEmpty)
        {
            return;
        }
        hovered = null;
        HideTranslateButton();
        Invalidate();
        if (Asked != null)
        {
            Asked(new List<Word>(selection.Chosen), new List<Rectangle>(selection.Frames), selection.Area);
        }
    }

    // Called when the question has left. Until then the same words can still be changed.
    public void MarkAsked(List<Word> words, List<Rectangle> frames)
    {
        selection.MarkAsked(words, frames);
        Invalidate();
    }

    // ----- the "Translate" button beside the chosen words -----

    void ShowTranslateButton()
    {
        var placer = new CardPlacer(ClientSize, selection.Area);
        placer.Avoid(selection.All.Select(x => x.Box));
        if (HasCard)
        {
            placer.Avoid(new[] { card }, 20);
        }
        double cost;
        translateButton = placer.FindPlace(TranslateButtonSize, out cost);
        Replace(ref buttonGlass, glass.Render(translateButton, 24, 60));
    }

    void HideTranslateButton()
    {
        translateButton = Rectangle.Empty;
        isTranslateHovered = false;
        Replace(ref buttonGlass, null);
    }

    void PaintTranslateButton(Graphics g)
    {
        if (translateButton.IsEmpty)
        {
            return;
        }
        Shadow.Paint(g, translateButton, 24);
        g.DrawImageUnscaled(buttonGlass, translateButton.Location);

        int alpha = isTranslateHovered ? 235 : 190;
        Color light = Color.FromArgb(alpha, 92, 92, 92);
        Color dark = Color.FromArgb(alpha, 62, 62, 62);
        using (var brush = new LinearGradientBrush(translateButton, light, dark, 60f))
        {
            Theme.FillRound(g, Rectangle.Inflate(translateButton, -4, -4), 40, brush);
        }
        KeyHints.Draw(g, Language.Pick("Перевести  [Enter]", "Translate  [Enter]"), translateButton, 16);
    }

    // ----- moving and stretching the card -----

    void GrabCard(Point point)
    {
        if (isGrowing)
        {
            isGrowing = false;
            SetCard(growTo);
        }
        hold = IsCardOpen && IsOnCorner(point) ? Hold.Size : Hold.Move;
        if (hold == Hold.Size)
        {
            isSizedByUser = true;
        }
        grabbedAt = drawnTarget = dragTarget = point;
        grabbedCard = card;
        dragTimer.Reset();
        Capture = true;
        HideSystemPointer(true);
        HidePage();
        Invalidate(card);
    }

    // Coalesce mouse reports and always apply the final position on release.
    void DrawLatestDrag()
    {
        drawnTarget = dragTarget;
        Rectangle place = DraggedPlace(drawnTarget);
        if (place != card) DrawDragStep(place);
    }

    Rectangle DraggedPlace(Point point)
    {
        int dx = point.X - grabbedAt.X;
        int dy = point.Y - grabbedAt.Y;
        Rectangle place = grabbedCard;
        if (hold == Hold.Move)
        {
            place.X = Limit(place.X + dx, 0, Width - place.Width);
            place.Y = Limit(place.Y + dy, 0, Height - place.Height);
        }
        else
        {
            place.Width = Limit(place.Width + dx, MinCardWidth, Math.Min(MaxCardWidth, Width - place.X));
            place.Height = Limit(place.Height + dy, MinCardHeight, Height - place.Y);
        }
        return place;
    }

    void DrawDragStep(Rectangle place)
    {
        dragTimer.StartStep();
        if (hold == Hold.Size)
        {
            CardSize = place.Size;
            IsCardSizeChanged = true;
            ResizeTo(place);
        }
        else
        {
            SetCard(place);
        }
        Update();
        if (hold == Hold.Move && !IsPageHidden)
        {
            MovePage();
        }
        dragTimer.EndStep();
    }

    void ReleaseCard(Point point)
    {
        dragTarget = point;
        DrawLatestDrag();
        Point drawnPointer = PointerOnCard;
        bool resized = hold == Hold.Size;
        hold = Hold.None;
        settling.Stop();
        growTo = card;
        growsUp = false;
        anchorTop = card.Y;
        anchorBottom = card.Bottom;
        HideSystemPointer(false);
        Capture = false;
        if (drawnPointer != point)
        {
            Cursor.Position = PointToScreen(drawnPointer);
        }
        InvalidateWithShadow(card);

        if (IsPageHidden && resized)
        {
            RefreshPageAfter(100);
        }
        else
        {
            MovePage();
            StartFrames();
        }
        dragTimer.WriteToLog();
    }

    // Windows took the mouse away, for example for its own window.
    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && isSystemPointerHidden)
        {
            HideSystemPointer(false);
            hold = Hold.None;
            settling.Stop();
            Invalidate();
            if (IsPageHidden)
            {
                RefreshPageAfter(100);
            }
        }
    }

    static int Limit(int value, int least, int most)
    {
        return Math.Max(least, Math.Min(most, value));
    }

    // ----- pointer -----

    // The system pointer runs a frame or two ahead of windows.
    // While the card is held, it is hidden and drawn together with the card.
    void HideSystemPointer(bool hide)
    {
        if (isSystemPointerHidden == hide)
        {
            return;
        }
        isSystemPointerHidden = hide;
        if (hide)
        {
            Cursor.Hide();
        }
        else
        {
            Cursor.Show();
        }
    }

    Point PointerOnCard
    {
        get
        {
            return hold == Hold.Size
                ? new Point(card.Right - (grabbedCard.Right - grabbedAt.X), card.Bottom - (grabbedCard.Bottom - grabbedAt.Y))
                : new Point(card.X + grabbedAt.X - grabbedCard.X, card.Y + grabbedAt.Y - grabbedCard.Y);
        }
    }

    void PaintPointer(Graphics g)
    {
        if (!isSystemPointerHidden || hold == Hold.None)
        {
            return;
        }
        Cursor shape = hold == Hold.Size ? Cursors.SizeNWSE : Cursors.SizeAll;
        Point point = PointerOnCard;
        shape.Draw(g, new Rectangle(point.X - shape.HotSpot.X, point.Y - shape.HotSpot.Y, shape.Size.Width, shape.Size.Height));
    }

    // Writes to the log how smooth the movement was.
    class DragTimer
    {
        readonly Stopwatch total = new Stopwatch();
        readonly Stopwatch step = new Stopwatch();
        int steps;
        double sum, longest;

        public void Reset()
        {
            steps = 0;
            sum = longest = 0;
        }

        public void StartStep()
        {
            if (steps == 0)
            {
                total.Restart();
            }
            step.Restart();
        }

        public void EndStep()
        {
            double ms = step.Elapsed.TotalMilliseconds;
            steps++;
            sum += ms;
            longest = Math.Max(longest, ms);
        }

        public void WriteToLog()
        {
            if (steps > 0)
            {
                double perSecond = steps * 1000 / Math.Max(1, total.Elapsed.TotalMilliseconds);
                Log.Write("drag frames=" + steps + " avg ms=" + (sum / steps).ToString("0.0")
                    + " max ms=" + longest.ToString("0.0") + " fps=" + perSecond.ToString("0"));
            }
        }
    }
}
