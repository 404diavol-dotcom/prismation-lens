using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

// The glass card: where it opens, what it shows, how it is drawn.
partial class Overlay
{
    enum CardState
    {
        None,
        Preparing,  // the question is being prepared, words cannot be chosen
        Open,       // the Gemini page is on the card, new words can be chosen
        Failed      // the card shows what went wrong
    }

    public const int MinCardWidth = 360;
    public const int MaxCardWidth = 860;
    public const int MinCardHeight = 290;

    // Nothing but glass lies on the shiny rim: no text and no buttons.
    const int Rim = 28;
    const int CornerRadius = 36;
    const int HeaderHeight = 66;
    const int Inset = Rim + 2;
    const int ScreenMargin = 16;
    const int FailedCardHeight = 330;
    const int UsualFieldHeight = 100;

    // The size chosen by the user.
    public Size CardSize { get; private set; }
    public bool IsCardSizeChanged { get; private set; }

    readonly Timer preparing = new Timer { Interval = 33 };

    CardState state = CardState.None;
    CardWindow page;
    Rectangle card;
    Bitmap cardGlass, cardShadow;
    string title = "";
    string failure, failureDetails, failureButton;
    int preparingFrames;
    int fieldHeight = UsualFieldHeight;

    Rectangle chosenArea;
    bool hasManyPhrases;
    int askedPhrases;
    bool growsUp;
    int anchorTop, anchorBottom;

    bool HasCard { get { return !card.IsEmpty; } }

    public bool IsPreparing { get { return state == CardState.Preparing; } }
    public bool IsCardOpen { get { return state == CardState.Open; } }

    Rectangle CloseButton { get { return new Rectangle(card.Right - Rim - 32, card.Y + Rim, 30, 30); } }

    Rectangle FailureButton { get { return new Rectangle(TextLeft, TextTop + 146, Math.Min(TextWidth, 230), 42); } }

    int TextLeft { get { return card.X + Inset + 8; } }
    int TextTop { get { return card.Y + HeaderHeight + 14; } }
    int TextWidth { get { return card.Width - 2 * Inset - 16; } }

    // ----- the Gemini page -----

    public IntPtr PageWindow { get { return page == null ? IntPtr.Zero : page.Handle; } }

    public void AttachPage(IntPtr window)
    {
        if (PageWindow != window)
        {
            page = new CardWindow(window);
        }
    }

    // The place of the page on the screen.
    public Rectangle PageArea { get { return RectangleToScreen(PageAreaIn(isGrowing ? growTo : card)); } }

    static Rectangle PageAreaIn(Rectangle card)
    {
        int height = card.Height - HeaderHeight - Inset;
        return new Rectangle(card.X + Inset, card.Y + HeaderHeight, card.Width - 2 * Inset, height);
    }

    // The page takes its future place while the frame still hides it.
    public void PreparePage()
    {
        page.Move(PageArea);
    }

    void MovePage()
    {
        if (IsCardOpen && page != null)
        {
            page.Move(PageArea);
        }
    }

    // ----- opening -----

    // Opens small, but at once where the whole answer will fit, and grows later.
    public void OpenCard(string word, Rectangle area, int phrases)
    {
        title = word;
        failure = null;
        state = CardState.Preparing;
        preparingFrames = 0;
        isGrowing = false;
        ForgetPagePictures();
        links.Clear();

        chosenArea = area;
        hasManyPhrases = phrases > 1 || selection.HasAsked;
        askedPhrases += phrases;
        int expected = Math.Min(Height - 2 * ScreenMargin, HeaderHeight + Inset + 110 + 118 * askedPhrases);
        if (CanStay(expected))
        {
            preparing.Start();
            Invalidate();
            return;
        }

        Rectangle place = PlaceForCard(Math.Max(MinCardHeight, expected));
        growsUp = place.Bottom <= area.Top;
        anchorTop = place.Y;
        anchorBottom = place.Bottom;

        int top = growsUp ? place.Bottom - MinCardHeight : place.Y;
        SetCard(new Rectangle(place.X, top, place.Width, MinCardHeight));
        growTo = card;
        preparing.Start();
        Invalidate();
    }

    // The next question opens on the same place: the eyes do not have to look for the card again.
    // But only if all the answers will fit there without covering what was chosen.
    bool CanStay(int expected)
    {
        if (!HasCard)
        {
            return false;
        }
        int top = growsUp ? anchorBottom - expected : Math.Min(anchorTop, Height - ScreenMargin - expected);
        var grown = new Rectangle(card.X, top, card.Width, Math.Max(expected, card.Height));
        Rectangle covered = Rectangle.Inflate(Rectangle.Union(grown, card), 4, 4);
        return top >= ScreenMargin && !selection.Important.Any(covered.IntersectsWith);
    }

    // The question is ready: the page takes its place on the card.
    public void ShowPage(int questionHeight)
    {
        state = CardState.Open;
        fieldHeight = questionHeight;
        preparing.Stop();
        Invalidate();
        // While the card grows, the page waits behind the frame and appears by itself.
        if (FitTo(questionHeight))
        {
            WindowTools.Activate(page.Handle);
        }
        else
        {
            page.PlaceInFront(PageArea);
        }
    }

    public void ShowQuestion(int height)
    {
        fieldHeight = height;
        FitTo(height);
    }

    public void ShowAnswer(int height)
    {
        fieldHeight = UsualFieldHeight;
        FitTo(height);
    }

    public void ShowFailure(string what, string details, string button)
    {
        if (page != null && IsCardOpen)
        {
            WindowTools.ChangeOrder(page.Handle, Handle);
            ForgetPagePictures();
        }
        state = CardState.Failed;
        failure = what;
        failureDetails = details;
        failureButton = button;
        preparing.Stop();
        if (!HasCard)
        {
            chosenArea = new Rectangle(Width / 2, Height / 2, 1, 1);
            SetCard(PlaceForCard(FailedCardHeight));
        }
        else if (card.Height < FailedCardHeight)
        {
            FitTo(FailedCardHeight - HeaderHeight - Inset);
        }
        Invalidate();
    }

    public void SetLinks(List<WordLink> fresh)
    {
        if (!links.Set(fresh))
        {
            return;
        }
        // The answer has changed while the card is being held: its picture has to change too.
        if (hold != Hold.None && IsPageHidden && freshPicture == null)
        {
            freshPictureAt = clock.ElapsedMilliseconds + 60;
        }
        RouteLinks();
        StartFrames();
    }

    void RouteLinks()
    {
        if (hold != Hold.None || isGrowing)
        {
            links.HidePaths();
            return;
        }
        Rectangle visible = PageAreaIn(card);
        visible.Height -= fieldHeight;
        links.Route(ClientSize, selection.All.Select(x => x.Box), card, visible);
    }

    // ----- place and size -----

    void SetCard(Rectangle place)
    {
        DrawCardAt(place);
        if (hold == Hold.None)
        {
            MovePage();
        }
    }

    // Reflections depend on the current bounds, including the moving edges.
    void DrawCardAt(Rectangle place)
    {
        Bitmap fresh = glass.Render(place, CornerRadius, density, cardGlass, clock.ElapsedMilliseconds);
        Rectangle before = card;
        card = place;
        Replace(ref cardGlass, fresh);
        RouteLinks();
        InvalidateWithShadow(before);
        InvalidateWithShadow(card);
    }

    static void Replace(ref Bitmap current, Bitmap fresh)
    {
        Bitmap old = current;
        current = fresh;
        if (old != null && old != fresh)
        {
            old.Dispose();
        }
    }

    void InvalidateWithShadow(Rectangle box)
    {
        Invalidate(Rectangle.Inflate(box, Shadow.Margin + 2, Shadow.Margin + 2));
    }

    // Next to the chosen word and without covering any other. If there is no room, the card gets smaller.
    Rectangle PlaceForCard(int height)
    {
        var wanted = new Size(Math.Min(CardSize.Width, Width - 2 * ScreenMargin), Math.Min(height, Height - 2 * ScreenMargin));
        var placer = new CardPlacer(ClientSize, chosenArea) { CanCoverChosen = hasManyPhrases };
        placer.Avoid(selection.All.Select(x => x.Box));
        if (hasManyPhrases)
        {
            placer.Avoid(selection.Important, 25);
            placer.KeepLinesClear(selection.Important);
        }

        Rectangle best = Rectangle.Empty;
        double lowest = double.MaxValue;
        foreach (Size size in SizesToTry(wanted))
        {
            double cost;
            Rectangle place = placer.FindPlace(size, out cost);
            if (cost < lowest)
            {
                lowest = cost;
                best = place;
            }
            if (cost < CardPlacer.CoveredWord)
            {
                break;
            }
        }
        return best;
    }

    // Many phrases cannot all stay visible. Showing all translations matters more, so the height is kept.
    IEnumerable<Size> SizesToTry(Size wanted)
    {
        Size[] smaller = hasManyPhrases
            ? new[]
            {
                new Size(Math.Min(wanted.Width, 460), wanted.Height),
                new Size(Math.Min(wanted.Width, 390), wanted.Height)
            }
            : new[] { new Size(420, 380), new Size(380, 330), new Size(560, 290), new Size(360, 290) };
        return new[] { wanted }.Concat(smaller.Where(x => x.Width <= wanted.Width || x.Height <= wanted.Height));
    }

    // ----- drawing -----

    void AnimatePreparing()
    {
        preparingFrames++;
        Invalidate(new Rectangle(card.X, card.Y + HeaderHeight, card.Width, card.Height - HeaderHeight));
    }

    void PaintCard(Graphics g)
    {
        if (cardShadow == null) cardShadow = Shadow.CardTemplate(CornerRadius - 2);
        Shadow.DrawCard(g, cardShadow, card);
        g.DrawImageUnscaled(cardGlass, card.Location);

        PaintHeader(g);
        switch (state)
        {
            case CardState.Preparing:
                PaintPreparing(g);
                break;
            case CardState.Open:
                PaintCorner(g);
                PaintPagePictures(g);
                break;
            case CardState.Failed:
                PaintFailure(g);
                break;
        }
    }

    void PaintHeader(Graphics g)
    {
        var place = new RectangleF(card.X + Inset + 5, card.Y + Rim - 3, card.Width - 2 * Inset - 50, 36);
        Theme.DrawText(g, title, Theme.StrongFont(15), Theme.Text, place, StringAlignment.Near);
        using (var brush = new SolidBrush(Theme.White(isCloseHovered ? 95 : 38)))
        {
            g.FillEllipse(brush, CloseButton);
        }
        Theme.DrawCross(g, Rectangle.Inflate(CloseButton, -10, -10));
    }

    // A small mark where the card can be stretched.
    void PaintCorner(Graphics g)
    {
        using (var pen = Theme.RoundPen(Theme.White(110), 1.6f))
        {
            g.DrawLine(pen, card.Right - 17, card.Bottom - 10, card.Right - 10, card.Bottom - 17);
        }
    }

    // Breathing lines show where the answer will come.
    void PaintPreparing(Graphics g)
    {
        int[] widths = { 62, 94, 80, 46 };
        for (int i = 0; i < widths.Length; i++)
        {
            var line = new Rectangle(TextLeft, TextTop + i * 30, TextWidth * widths[i] / 100, 14);
            int alpha = 26 + (int)(26 * (1 + Math.Sin(preparingFrames * 0.22 - i * 0.7)));
            Theme.FillRound(g, line, 14, Color.FromArgb(alpha, 202, 202, 202));
        }

        bool isLong = preparingFrames >= 60;
        string text = isLong
            ? Language.Pick("Открываю Gemini, первый раз это дольше…", "Opening Gemini, the first time takes longer…")
            : Language.Pick("Готовлю вопрос для Gemini…", "Preparing the question for Gemini…");
        Theme.DrawTextBlock(g, text, Theme.TextFont(14), Theme.SoftText, new RectangleF(TextLeft, TextTop + 132, TextWidth, 44));
    }

    void PaintFailure(Graphics g)
    {
        Theme.DrawTextBlock(g, failure, Theme.StrongFont(17), Theme.Text, new RectangleF(TextLeft, TextTop, TextWidth, 50));
        Theme.DrawTextBlock(g, failureDetails, Theme.TextFont(15), Theme.SoftText, new RectangleF(TextLeft, TextTop + 52, TextWidth, 90));
        if (failureButton != null)
        {
            Theme.FillRound(g, FailureButton, 42, Color.FromArgb(190, Theme.Gray(isFailureButtonHovered ? 146 : 96)));
            KeyHints.Draw(g, failureButton, FailureButton, 15);
        }
    }
}
