using System;
using System.Drawing;
using System.Drawing.Imaging;
using P = System.IntPtr;

// Renders a pane and retains unchanged pixels between frames.
sealed partial class Glass : IDisposable
{
    public const int ImprintLifetimeMs = 5200;

    readonly GpuCore gpu;
    readonly int sceneW, sceneH;
    readonly Contact[] prints = new Contact[3];
    int nextPrint, lastPrint = -1;
    bool disposed;

    P source, sourceView;
    P scratch, scratchView, scratchOut;
    P shoulder, shoulderView, shoulderOut;
    P halfA, halfAView, halfAOut;
    P halfB, halfBView, halfBOut;
    P fullWide, fullWideView, fullWideOut;
    P output, outputView, readback;
    int blurAllocW, blurAllocH, scratchAllocW, scratchAllocH, outAllocW, outAllocH;
    Rectangle cachedRoi;
    float cachedSigma = -1;
    bool cachedHalfRes;

    float tapSigma = -1;
    int tapPairs;
    float tapInvTotal;
    readonly float[] tapOff = new float[25], tapW = new float[25];
    float tiltX, tiltY;

    public bool ImprintsEnabled = true;

    readonly bool nativeWindow;

    public Glass(Bitmap scene, bool nativeWindow = false)
    {
        this.nativeWindow = nativeWindow;
        sceneW = scene.Width;
        sceneH = scene.Height;
        lock (GpuCore.Sync)
        {
            gpu = GpuCore.Acquire();
            try
            {
                source = gpu.Texture(sceneW, sceneH, 8, 91);
                sourceView = gpu.ViewOf(source, false);
                UpdateScene(scene);
            }
            catch { Dispose(); throw; }
        }
    }

    // Keep the source texture, scratch buffers, tilt and stamps on a desktop refresh.
    bool UpdateScene(Bitmap scene)
    {
        if (disposed || scene.Width != sceneW || scene.Height != sceneH) return false;
        lock (GpuCore.Sync)
        {
            P none = P.Zero;
            gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref none);
            var format = scene.PixelFormat == PixelFormat.Format32bppRgb
                ? PixelFormat.Format32bppRgb : PixelFormat.Format32bppPArgb;
            var data = scene.LockBits(new Rectangle(0, 0, sceneW, sceneH), ImageLockMode.ReadOnly, format);
            try { gpu.UploadFn(gpu.Ctx, source, 0, P.Zero, data.Scan0, data.Stride, 0); }
            finally { scene.UnlockBits(data); }
            cachedSigma = -1;
            lastPicture = null;
            return true;
        }
    }

    public static void Refresh(ref Glass current, Bitmap picture, bool enabled, float tx, float ty)
    {
        if (current == null || !current.UpdateScene(picture))
        {
            Glass fresh = new Glass(picture, nativeWindow: true);
            if (current != null) { fresh.CopyStateFrom(current); current.Dispose(); }
            current = fresh;
        }
        current.ImprintsEnabled = enabled;
        current.PrepareImprints();
        current.SetTilt(tx, ty);
    }

    // The bitmap is retained by the caller, including any panel layers painted
    // over it. Replacing or resizing the bitmap always requires a complete draw.
    Bitmap lastPicture;
    Rectangle lastArea, previousMarks;
    float lastTx, lastTy;
    double lastRadius;
    int lastDensity;
    bool previousGeneral;
    public Rectangle Dirty { get; private set; }

    static Rectangle Align(Rectangle box, Rectangle full)
    {
        // Dispatch groups cover 4x8 pixels. Each dispatched pixel must also
        // be read back so previously painted layers can be restored exactly.
        return Rectangle.Intersect(full, Rectangle.FromLTRB(box.Left & ~3, box.Top & ~7,
            (box.Right + 3) & ~3, (box.Bottom + 7) & ~7));
    }

    public void PrepareImprints()
    {
        lock (GpuCore.Sync)
        {
            if (!disposed && ImprintsEnabled) gpu.PrepareImprints();
        }
    }

    public void SetTilt(float tx, float ty) { tiltX = tx; tiltY = ty; }

    void ReserveOutput(int w, int h)
    {
        if (w <= outAllocW && h <= outAllocH) return;
        GpuCore.Free(ref outputView); GpuCore.Free(ref output); GpuCore.Free(ref readback);
        // Grow in blocks so dragging a corner does not allocate textures every frame.
        outAllocW = Math.Max((w + 63) & ~63, outAllocW);
        outAllocH = Math.Max((h + 63) & ~63, outAllocH);
        output = gpu.Texture(outAllocW, outAllocH, 128, 42);
        outputView = gpu.ViewOf(output, true);
        readback = gpu.Texture(outAllocW, outAllocH, 0, 42);
    }

    public unsafe Bitmap Render(Rectangle area, double radius, int density, Bitmap reuse = null, long nowMs = 0)
    {
        int w = Math.Max(1, area.Width), h = Math.Max(1, area.Height);
        bool canReuse = reuse != null && reuse.Width == w && reuse.Height == h;
        Bitmap picture = canReuse ? reuse : new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        if (disposed) return picture;

        float clampedDensity = Math.Max(40, Math.Min(97, density));
        float tNorm = Math.Max(0f, Math.Min(1f, (clampedDensity - 50f) / 45f));
        float tint = 0.22f + tNorm * 0.56f;      // 0.22 at 50%, 0.49 at 72%, 0.78 at 95%
        float protect = 0.55f + tNorm * 0.75f;   // 0.55 at 50%, 0.92 at 72%, 1.30 at 95%
        bool isSmallPill = h < 120;
        float depth = isSmallPill ? Math.Max(14f, Math.Min(24f, h * 0.45f)) : 34f;
        float blur = isSmallPill ? 3.2f : 5.5f;
        float sigma = blur * (21f + 0.42f * depth) / (21f + 0.42f * 52f);
        float posX = (area.X + w * 0.5f) / sceneW - 0.5f;
        float posY = (area.Y + h * 0.5f) / sceneH - 0.5f;
        bool hasMarks = !isSmallPill && HasActiveMarks(nowMs);

        lock (GpuCore.Sync)
        {
            if (disposed) return picture;
            if (gpu.PreparingImprints) hasMarks = false;
            Rectangle full = new Rectangle(0, 0, w, h);
            Rectangle marks = hasMarks ? ContactBounds(nowMs) : Rectangle.Empty;
            bool sameBase = picture == lastPicture && area == lastArea && density == lastDensity &&
                            radius == lastRadius && tiltX == lastTx && tiltY == lastTy &&
                            previousGeneral == hasMarks;
            Dirty = full;
            if (sameBase)
            {
                Dirty = hasMarks ? Align(Rectangle.Union(previousMarks, marks), full) : Rectangle.Empty;
                if (Dirty.Width <= 0 || Dirty.Height <= 0) { Dirty = Rectangle.Empty; return picture; }
            }
            ReserveOutput(w, h);
            EnsureBlur(sigma, area.X, area.Y, w, h);

            P cb = gpu.Constants;
            gpu.SetConstFn(gpu.Ctx, 0, 1, ref cb);
            gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref sourceView);
            gpu.SetTargetFn(gpu.Ctx, 0, 1, ref outputView, P.Zero);

            float* p = stackalloc float[68];
            p[0] = w; p[1] = h; p[2] = posX; p[3] = posY; p[4] = isSmallPill ? 0f : tiltX; p[5] = isSmallPill ? 0f : tiltY;
            p[6] = 1.24f; // Prism mode with spread 0.24
            p[7] = depth;
            p[8] = area.X; p[9] = area.Y; p[10] = sceneW; p[11] = sceneH;
            p[12] = isSmallPill ? 0.55f : protect;
            p[13] = 1.0f; // reflection
            p[14] = 2.0f; // dispersion
            p[15] = tint;
            p[16] = 1.0f;
            p[17] = hasMarks ? prints.Length : 0f;
            p[18] = 1f; // cursorPressure
            p[19] = 1f; // blurActive
            for (int i = 0; i < prints.Length; i++)
            {
                Contact c = prints[i];
                int j = 20 + i * 4;
                long age = nowMs - c.Born;
                bool active = hasMarks && c.Pressure > 0 && age >= 0 && age < ImprintLifetimeMs;
                p[j] = c.X; p[j + 1] = c.Y; p[j + 2] = active ? age / (float)ImprintLifetimeMs : 0f;
                p[j + 3] = active ? c.Pressure : 0f;
                int k = 32 + i * 4;
                p[k] = c.Dx; p[k + 1] = c.Dy; p[k + 2] = c.Mask != null ? c.Mask.Ratio : 0f; p[k + 3] = i * PointerMask.Side;
                int rect = 44 + i * 4;
                p[rect] = c.Mask != null ? c.Mask.OffsetX : 0; p[rect + 1] = c.Mask != null ? c.Mask.OffsetY : 0;
                p[rect + 2] = c.Mask != null ? c.Mask.Width : 0; p[rect + 3] = c.Mask != null ? c.Mask.Height : 0;
            }
            int* extra = (int*)(p + 56);
            extra[0] = Dirty.X; extra[1] = Dirty.Y; extra[2] = nativeWindow ? 1 : 0;
            p[59] = (float)radius;
            p[60] = (float)sceneW / blurAllocW;
            p[61] = (float)sceneH / blurAllocH;
            p[62] = -(float)cachedRoi.X / blurAllocW;
            p[63] = -(float)cachedRoi.Y / blurAllocH;
            p[64] = 0.5f / blurAllocW;
            p[65] = 0.5f / blurAllocH;
            p[66] = (cachedRoi.Width - 0.5f) / blurAllocW;
            p[67] = (cachedRoi.Height - 0.5f) / blurAllocH;
            gpu.UploadFn(gpu.Ctx, gpu.Constants, 0, P.Zero, (P)p, 0, 0);

            if (hasMarks)
            {
                gpu.EnsureImprintResources();
                for (int i = 0; i < prints.Length; i++)
                    if (p[23 + i * 4] > 0) gpu.BindPrint(i, prints[i].Mask);
                P oilV = gpu.OilView;
                gpu.SetTexturesFn(gpu.Ctx, 3, 1, ref oilV);
                gpu.BindFn(gpu.Ctx, gpu.GeneralShader, P.Zero, 0);
            }
            else
            {
                gpu.BindFn(gpu.Ctx, gpu.PrismShader, P.Zero, 0);
            }
            gpu.RunFn(gpu.Ctx, (Dirty.Width + 3) / 4, (Dirty.Height + 7) / 8, 1);

            int* box = stackalloc int[6];
            box[0] = Dirty.X; box[1] = Dirty.Y; box[2] = 0; box[3] = Dirty.Right; box[4] = Dirty.Bottom; box[5] = 1;
            gpu.CopyAreaFn(gpu.Ctx, readback, 0, 0, 0, 0, output, 0, (P)box);

            GpuCore.Mapped map;
            GpuCore.Check(gpu.MapFn(gpu.Ctx, readback, 0, 1, 0, out map));
            try
            {
                var bd = picture.LockBits(Dirty, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    int rowBytes = Dirty.Width * 4;
                    if (map.pitch == rowBytes && bd.Stride == rowBytes)
                        Buffer.MemoryCopy((void*)map.data, (void*)bd.Scan0, (long)rowBytes * Dirty.Height, (long)rowBytes * Dirty.Height);
                    else
                        for (int y = 0; y < Dirty.Height; y++)
                            Buffer.MemoryCopy((void*)(map.data + y * map.pitch), (void*)(bd.Scan0 + y * bd.Stride), rowBytes, rowBytes);
                }
                finally { picture.UnlockBits(bd); }
            }
            finally { gpu.UnmapFn(gpu.Ctx, readback, 0); }
            lastPicture = picture; lastArea = area; lastDensity = density; lastRadius = radius;
            lastTx = tiltX; lastTy = tiltY; previousMarks = marks; previousGeneral = hasMarks;
        }
        return picture;
    }

    public void Dispose()
    {
        lock (GpuCore.Sync)
        {
            if (disposed) return;
            disposed = true;
            P none = P.Zero;
            gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref none);
            gpu.SetTexturesFn(gpu.Ctx, 1, 1, ref none);
            gpu.SetTexturesFn(gpu.Ctx, 2, 1, ref none);
            gpu.SetTargetFn(gpu.Ctx, 0, 1, ref none, P.Zero);
            FreeBlur();
            GpuCore.Free(ref sourceView); GpuCore.Free(ref source);
            GpuCore.Free(ref outputView); GpuCore.Free(ref output); GpuCore.Free(ref readback);
            lastPicture = null;
            gpu.Trim();
            GpuCore.Release();
        }
    }
}
