using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

// The browser draws in its own process and always comes a frame late. So while the card moves,
// the page hides behind the frame, and the card shows its picture: glass and text move as one.
// The page rebuilds itself once, unseen, and then its fresh picture softly replaces the old one.
partial class Overlay
{
    const int GrowMs = 360;
    const int FadeMs = 150;
    const long Never = long.MaxValue;

    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Stopwatch fade = new Stopwatch();
    readonly Stopwatch growth = new Stopwatch();
    readonly Stopwatch sincePageMoved = Stopwatch.StartNew();
    readonly Timer frameTimer = new Timer { Interval = 15 };
    readonly Timer settling = new Timer { Interval = 130 };

    Bitmap pagePicture, freshPicture;
    long freshPictureAt = Never;
    long lastImprintFrameMs = -100, lastLightTickMs;
    float lightTx, lightTy, aimLightX, aimLightY;
    bool hadActiveImprint, lightMoving;


    void AimCardLight(float x, float y)
    {
        if (Math.Abs(aimLightX - x) + Math.Abs(aimLightY - y) < 0.0002f) return;
        aimLightX = x; aimLightY = y;
        if (!lightMoving)
        {
            lightMoving = true;
            lastLightTickMs = clock.ElapsedMilliseconds - 9;
        }
        StartFrames();
    }

    StretchyGlass stretchy;
    Rectangle growFrom, growTo;
    bool isGrowing;
    int growFrames;

    // The user has stretched the card: its size stays until the next question.
    bool isSizedByUser;

    bool IsPageHidden { get { return pagePicture != null; } }

    // ----- the page and its picture -----

    bool HidePage()
    {
        if (IsPageHidden)
        {
            return true;
        }
        pagePicture = IsCardOpen && page != null ? page.TakePicture() : null;
        if (pagePicture == null)
        {
            return false;
        }
        Invalidate(card);
        Update();
        WindowTools.ChangeOrder(page.Handle, Handle);
        return true;
    }

    void ReturnPage()
    {
        Update();
        WindowTools.ChangeOrder(page.Handle, Win32.AlwaysOnTop);
        IntPtr active = Win32.GetForegroundWindow();
        bool isKeyboardFree = active == IntPtr.Zero || active == Handle;
        if (isKeyboardFree && !IsUserChoosing)
        {
            // Enter goes to Gemini again.
            WindowTools.Activate(page.Handle);
        }
        ForgetPagePictures();
        Invalidate(card);
    }

    void RefreshPageAfter(int ms)
    {
        MovePage();
        freshPictureAt = clock.ElapsedMilliseconds + ms;
        StartFrames();
    }

    void ForgetPagePictures()
    {
        Replace(ref pagePicture, null);
        Replace(ref freshPicture, null);
        freshPictureAt = Never;
    }

    void PaintPagePictures(Graphics g)
    {
        if (!IsPageHidden)
        {
            return;
        }
        float progress = freshPicture == null ? 0 : Math.Min(1f, fade.ElapsedMilliseconds / (float)FadeMs);
        PaintPagePicture(g, pagePicture, 1 - progress);
        if (freshPicture != null)
        {
            PaintPagePicture(g, freshPicture, progress);
        }
    }

    // The answer holds on to the top of the card, the question field to the bottom.
    void PaintPagePicture(Graphics g, Bitmap picture, float opacity)
    {
        Rectangle area = PageAreaIn(card);
        area.Width = Math.Min(area.Width, picture.Width);
        if (area.Width < 1 || area.Height < 1)
        {
            return;
        }

        int field = Math.Min(fieldHeight, Math.Min(area.Height, picture.Height));
        int answer = Math.Min(area.Height, picture.Height) - field;
        var before = g.Save();
        g.SetClip(area, CombineMode.Intersect);
        using (var look = new ImageAttributes())
        {
            if (opacity < 1)
            {
                look.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
            }
            if (answer > 0)
            {
                var top = new Rectangle(area.X, area.Y, area.Width, answer);
                g.DrawImage(picture, top, 0, 0, area.Width, answer, GraphicsUnit.Pixel, look);
            }
            var bottom = new Rectangle(area.X, area.Bottom - field, area.Width, field);
            g.DrawImage(picture, bottom, 0, picture.Height - field, area.Width, field, GraphicsUnit.Pixel, look);
        }
        g.Restore(before);
    }

    // ----- frames -----

    // A posted callback can keep draining its own queue and starve input.
    void StartFrames()
    {
        if (frameTimer.Interval != 15) frameTimer.Interval = 15;
        if (!frameTimer.Enabled) frameTimer.Start();
    }

    void DrawFrame()
    {
        if (hold != Hold.None && dragTarget != drawnTarget)
        {
            DrawLatestDrag();
        }
        if (!NextFrame() && (hold == Hold.None || dragTarget == drawnTarget))
        {
            frameTimer.Stop();
        }
    }

    // Returns false when nothing moves any more.
    bool NextFrame()
    {
        if (isGrowing)
        {
            Grow();
        }
        links.NextFrame();
        if (IsPageHidden)
        {
            FadePicture();
            bool isWaiting = freshPicture != null || freshPictureAt != Never;
            if (!isGrowing && !isWaiting && hold == Hold.None)
            {
                ReturnPage();
            }
        }
        long now = clock.ElapsedMilliseconds;
        bool redrawCard = false;
        if (lightMoving)
        {
            float k = 1f - (float)Math.Exp(-(now - lastLightTickMs) / 38.0);
            lastLightTickMs = now;
            lightTx += (aimLightX - lightTx) * k;
            lightTy += (aimLightY - lightTy) * k;
            if (Math.Abs(aimLightX - lightTx) + Math.Abs(aimLightY - lightTy) < 0.0008f)
            {
                lightTx = aimLightX; lightTy = aimLightY;
                lightMoving = false;
            }
            glass.SetTilt(lightTx, lightTy);
            redrawCard = true;
        }
        bool hasImprint = HasCard && !isGrowing && hold == Hold.None && glass.HasActiveMarks(now);
        if (hasImprint || hadActiveImprint)
        {
            if (redrawCard || !hasImprint || now - lastImprintFrameMs >= 30)
            {
                lastImprintFrameMs = now;
                hadActiveImprint = hasImprint;
                redrawCard = true;
            }
        }
        if (redrawCard && HasCard && !isGrowing && hold == Hold.None)
        {
            Bitmap fresh = glass.Render(card, CornerRadius, Rim, density, cardGlass, now);
            Replace(ref cardGlass, fresh);
            Rectangle damage = glass.Dirty;
            if (!damage.IsEmpty)
            {
                damage.Offset(card.Location);
                Invalidate(damage);
            }
        }
        bool isPictureChanging = IsPageHidden && (freshPicture != null || freshPictureAt != Never);
        if (isGrowing || links.IsDrawing || isPictureChanging || lightMoving) return true;

        // Fading marks alone do not need a wake-up on every monitor refresh.
        if (hasImprint && frameTimer.Interval != 32) frameTimer.Interval = 32;
        return hasImprint;
    }

    void FadePicture()
    {
        if (freshPicture == null && clock.ElapsedMilliseconds >= freshPictureAt)
        {
            freshPictureAt = Never;
            freshPicture = page.TakePicture();
            fade.Restart();
        }
        if (freshPicture == null)
        {
            return;
        }

        Invalidate(card);
        if (fade.ElapsedMilliseconds >= FadeMs)
        {
            Replace(ref pagePicture, freshPicture);
            freshPicture = null;
        }
    }

    // ----- growing by itself -----

    // Returns true if the card has started to change its height.
    bool FitTo(int contentHeight)
    {
        if (isSizedByUser || !HasCard || hold != Hold.None)
        {
            return false;
        }
        Rectangle target = PlaceFor(contentHeight);
        if (Math.Abs(target.Height - growTo.Height) < 8)
        {
            return false;
        }

        StopGrowing();
        growFrom = card;
        growTo = target;
        stretchy = CreateStretchy(Rectangle.Union(growFrom, growTo));
        isGrowing = true;
        growFrames = 0;
        growth.Restart();
        sincePageMoved.Restart();
        if (HidePage())
        {
            RefreshPageAfter(100);
        }
        else
        {
            StartFrames();
        }
        return true;
    }

    Rectangle PlaceFor(int contentHeight)
    {
        const int least = 210;
        int height = Math.Max(least, Math.Min(Height - 2 * ScreenMargin, HeaderHeight + Inset + contentHeight));
        if (Math.Abs(height - growTo.Height) < 8)
        {
            return growTo;
        }

        int top = growsUp ? anchorBottom - height : Math.Min(anchorTop, Height - ScreenMargin - height);
        var place = new Rectangle(card.X, Math.Max(ScreenMargin, top), card.Width, height);
        if (hasManyPhrases || !place.IntersectsWith(Rectangle.Inflate(chosenArea, 8, 8)))
        {
            return place;
        }

        // The chosen word stays visible: grow only as far as it allows, the rest scrolls.
        Rectangle limited = growsUp
            ? Rectangle.FromLTRB(card.X, ScreenMargin, card.Right, anchorBottom)
            : Rectangle.FromLTRB(card.X, anchorTop, card.Right, Height - ScreenMargin);
        return limited.Height > height ? growTo : limited;
    }

    StretchyGlass CreateStretchy(Rectangle largest)
    {
        Bitmap largestGlass = glass.Render(largest, CornerRadius, Rim, density);
        return new StretchyGlass(largestGlass, Shadow.Create(largest.Size, CornerRadius - 2), largest);
    }

    void Grow()
    {
        double progress = Motion.SlowDown(Math.Min(1, growth.ElapsedMilliseconds / (double)GrowMs));
        growFrames++;
        if (progress >= 1)
        {
            StopGrowing();
            SetCard(growTo);
            Log.Write("grow to " + growTo.Height + " frames=" + growFrames + " ms=" + growth.ElapsedMilliseconds);
            return;
        }

        int top = growFrom.Y + (int)Math.Round((growTo.Y - growFrom.Y) * progress);
        int bottom = growFrom.Bottom + (int)Math.Round((growTo.Bottom - growFrom.Bottom) * progress);
        var place = Rectangle.FromLTRB(card.X, top, card.Right, bottom);
        if (place == card)
        {
            return;
        }

        Stretch(place, place.Y == stretchy.Area.Y);
        Update();
        if (!IsPageHidden && sincePageMoved.ElapsedMilliseconds > 60)
        {
            MovePage();
            sincePageMoved.Restart();
        }
    }

    void StopGrowing()
    {
        isGrowing = false;
        if (stretchy != null)
        {
            stretchy.Dispose();
            stretchy = null;
        }
    }

    void Stretch(Rectangle place, bool isTopFixed)
    {
        ShowCard(place, stretchy.CutGlass(place.Size, isTopFixed), stretchy.CutShadow(place.Size, isTopFixed));
    }

    // ----- stretching by the user -----

    void StartResize()
    {
        isSizedByUser = true;
        stretchy = CreateStretchy(new Rectangle(card.X, card.Y, Math.Min(MaxCardWidth, Width - card.X), Height - card.Y));
    }

    void ResizeTo(Rectangle place)
    {
        Stretch(place, true);
        if (!IsPageHidden && IsCardOpen && page != null)
        {
            page.Crop(PageArea.Size);
        }
        // The page rebuilds its text only when the mouse stops.
        settling.Stop();
        settling.Start();
    }

    void FinishResizeStep()
    {
        settling.Stop();
        if (IsPageHidden)
        {
            RefreshPageAfter(110);
        }
        else
        {
            MovePage();
        }
    }

    void EndResize()
    {
        settling.Stop();
        if (stretchy != null && !isGrowing)
        {
            StopGrowing();
            SetCard(card);
        }
    }
}
