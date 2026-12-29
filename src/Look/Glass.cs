using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using P = System.IntPtr;

// Shared optical material for every Prismation window and popup.
// Creates the D3D11 device on first use, releases it after 10 seconds without clients,
// uses compact ROI cascaded half-res Gaussian blur, and calls IDXGIDevice3::Trim() on Dispose().
sealed class Glass : IDisposable
{
    public const int ImprintLifetimeMs = 5200;

    sealed class GpuCore
    {
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(P gpu, int type, P software, int flags, P levels, int count, int sdk, out P device, out int level, out P context);
        public delegate int CreateSampler(P device, int[] desc, out P sampler);
        public delegate int Create(P d, int[] desc, P init, out P obj);
        public delegate int View(P d, P resource, P desc, out P obj);
        public delegate int Compile(P d, P code, P size, P link, out P obj);
        public delegate void Set(P c, int start, int n, ref P view);
        public delegate void SetU(P c, int start, int n, ref P view, P counts);
        public delegate void Shader(P c, P shader, P instances, int n);
        public delegate void Upload(P c, P tex, int sub, P box, P data, int pitch, int slice);
        public delegate void Run(P c, int x, int y, int z);
        public delegate void CopyArea(P ctx, P dst, int dstSub, int x, int y, int z, P src, int srcSub, P box);

        [StructLayout(LayoutKind.Sequential)] public struct Mapped { public P data; public int pitch, slice; }
        public delegate int Map(P c, P resource, int sub, int mode, int flags, out Mapped map);
        public delegate void Unmap(P c, P resource, int sub);
        delegate void TrimCache(P self);

        public static T Fn<T>(P obj, int i) where T : class
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(obj), i * P.Size), typeof(T));
        }
        public static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
        public static void Free(ref P v) { if (v != P.Zero) Marshal.Release(v); v = P.Zero; }

        public static readonly object Sync = new object();
        static GpuCore instance;
        // Short-lived views share the shaders. Do not keep a D3D device alive
        // indefinitely when only the tray icon remains.
        static int clients;
        static System.Threading.Timer idle;
        static long releaseAfter;
        static readonly System.Diagnostics.Stopwatch age = System.Diagnostics.Stopwatch.StartNew();
        public static GpuCore Acquire()
        {
            if (instance == null) instance = new GpuCore();
            clients++;
            return instance;
        }

        public static void Release()
        {
            if (--clients != 0) return;
            releaseAfter = age.ElapsedMilliseconds + 10000;
            if (idle == null) idle = new System.Threading.Timer(Retire, null, -1, -1);
            idle.Change(10000, -1);
        }

        static void Retire(object state)
        {
            lock (Sync)
            {
                if (clients != 0 || instance == null) return;
                long wait = releaseAfter - age.ElapsedMilliseconds;
                if (wait > 0) { idle.Change((int)wait, -1); return; }
                instance.Shutdown();
                instance = null;
            }
        }

        void Shutdown()
        {
            Free(ref OilView); Free(ref Oil);
            Free(ref GeneralShader); Free(ref PrismShader);
            Free(ref Gaussian); Free(ref Down2x);
            Free(ref Constants); Free(ref BlurConstants);
            Free(ref Sampler); Free(ref Ctx); Free(ref Device);
        }

        // Ownership is global because the oil texture is shared across windows.
        readonly PointerMask[] uploaded = new PointerMask[3];
        public unsafe void BindPrint(int slot, PointerMask shape)
        {
            if (shape == null || uploaded[slot] == shape) return;
            const int side = PointerMask.Side;
            P none = P.Zero;
            SetTexturesFn(Ctx, 3, 1, ref none);
            int* box = stackalloc int[6];
            box[0] = box[2] = 0; box[1] = slot * side; box[3] = side; box[4] = box[1] + side; box[5] = 1;
            fixed (byte* src = shape.Oil) UploadFn(Ctx, Oil, 0, (P)box, (P)src, 2 * side, 0);
            uploaded[slot] = shape;
        }

        public P Device, Ctx, Sampler, Constants, BlurConstants;
        public P PrismShader, Gaussian, Down2x;
        public P GeneralShader, Oil, OilView;
        public Upload UploadFn;
        public Run RunFn;

        public CopyArea CopyAreaFn;
        public Map MapFn;
        public Unmap UnmapFn;
        public Set SetTexturesFn, SetConstFn;
        public SetU SetTargetFn;
        public Shader BindFn;
        Create createTex;

        GpuCore()
        {
            try { Initialize(); }
            catch { Shutdown(); throw; }
        }

        void Initialize()
        {
            int level;
            Check(D3D11CreateDevice(P.Zero, 1, P.Zero, 0, P.Zero, 0, 7, out Device, out level, out Ctx));
            if (level < 0xb000) throw new NotSupportedException("Direct3D 11 required");
            PrismShader = LoadShader("HybridPrism");
            Gaussian = LoadShader("Gaussian");
            Down2x = LoadShader("Down2x");
            int[] sdesc = { 21, 3, 3, 3, 0, 1, 1, 0, 0, 0, 0, 0, 0x7f7fffff };
            Check(Fn<CreateSampler>(Device, 23)(Device, sdesc, out Sampler));
            P s = Sampler;
            Fn<Set>(Ctx, 70)(Ctx, 0, 1, ref s);
            createTex = Fn<Create>(Device, 5);

            Check(Fn<Create>(Device, 3)(Device, new[] { 272, 0, 4, 0, 0, 0 }, P.Zero, out Constants));
            Check(Fn<Create>(Device, 3)(Device, new[] { 448, 0, 4, 0, 0, 0 }, P.Zero, out BlurConstants));
            SetConstFn = Fn<Set>(Ctx, 71);
            SetTexturesFn = Fn<Set>(Ctx, 67);
            SetTargetFn = Fn<SetU>(Ctx, 68);
            BindFn = Fn<Shader>(Ctx, 69);
            UploadFn = Fn<Upload>(Ctx, 48);
            RunFn = Fn<Run>(Ctx, 41);

            CopyAreaFn = Fn<CopyArea>(Ctx, 46);
            MapFn = Fn<Map>(Ctx, 14);
            UnmapFn = Fn<Unmap>(Ctx, 15);
        }

        public unsafe P LoadShader(string name)
        {
            using (var stream = typeof(Glass).Assembly.GetManifestResourceStream(name))
            using (var reader = new BinaryReader(stream))
            {
                var data = reader.ReadBytes((int)stream.Length);
                P shader;
                fixed (byte* ptr = data)
                    Check(Fn<Compile>(Device, 18)(Device, (P)ptr, (P)data.Length, P.Zero, out shader));
                return shader;
            }
        }

        public P Texture(int w, int h, int flags, int format)
        {
            P tex;
            bool staging = flags == 0;
            int[] desc = { w, h, 1, 1, format, 1, 0, staging ? 3 : 0, flags, staging ? 131072 : 0, 0 };
            Check(createTex(Device, desc, P.Zero, out tex));
            return tex;
        }

        public P ViewOf(P tex, bool writable)
        {
            P v;
            Check(Fn<View>(Device, writable ? 8 : 7)(Device, tex, P.Zero, out v));
            return v;
        }

        public bool PreparingImprints { get; private set; }
        public void PrepareImprints()
        {
            lock (Sync)
            {
                if (PreparingImprints || GeneralShader != P.Zero) return;
                PreparingImprints = true;
                // Keep this device alive until the driver finishes creating the shader.
                Acquire();
                System.Threading.ThreadPool.QueueUserWorkItem(LoadImprintShader);
            }
        }

        void LoadImprintShader(object state)
        {
            P shader = P.Zero;
            try { shader = LoadShader("HybridGeneral"); }
            catch (Exception e) { System.Diagnostics.Trace.WriteLine(e.Message); }
            finally
            {
                lock (Sync)
                {
                    GeneralShader = shader;
                    PreparingImprints = false;
                    Release();
                }
            }
        }

        public void EnsureImprintResources()
        {
            if (GeneralShader == P.Zero) GeneralShader = LoadShader("HybridGeneral");
            if (Oil == P.Zero)
            {
                Oil = Texture(PointerMask.Side, PointerMask.Side * 3, 8, 49); // R8G8_UNORM
                OilView = ViewOf(Oil, false);
            }
        }

        public void Trim()
        {
            Guid guid = new Guid("6007896c-3244-4afd-bf18-a6d3beda5023");
            P dx;
            if (Marshal.QueryInterface(Device, ref guid, out dx) < 0) return;
            try { Fn<TrimCache>(dx, 17)(dx); }
            finally { Marshal.Release(dx); }
        }
    }

    struct Contact
    {
        public PointerMask Mask;
        public int X, Y;
        public long Born;
        public float Pressure, Dx, Dy;
    }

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

    Rectangle ContactBounds(long now)
    {
        Rectangle result = Rectangle.Empty;
        foreach (Contact c in prints)
        {
            if (c.Pressure <= 0 || now < c.Born || now - c.Born >= ImprintLifetimeMs) continue;
            // Match the early-out in HybridGeneral.residue, including the smear.
            Rectangle r;
            if (c.Mask == null) r = new Rectangle(c.X - 29, c.Y - 30, 73, 81);
            else
            {
                int margin = (int)Math.Ceiling(19 / c.Mask.Ratio) + 1;
                r = new Rectangle(c.X + c.Mask.OffsetX - margin, c.Y + c.Mask.OffsetY - margin,
                                  c.Mask.Width + 2 * margin, c.Mask.Height + 2 * margin);
            }
            result = result.IsEmpty ? r : Rectangle.Union(result, r);
        }
        return result;
    }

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

    void CopyStateFrom(Glass other)
    {
        if (other == null || disposed) return;
        tiltX = other.tiltX;
        tiltY = other.tiltY;
        ImprintsEnabled = other.ImprintsEnabled;
        nextPrint = other.nextPrint;
        lastPrint = other.lastPrint;
        Array.Copy(other.prints, prints, prints.Length);
    }

    public void ClearMarks()
    {
        Array.Clear(prints, 0, prints.Length);
        nextPrint = 0;
        lastPrint = -1;
    }

    public bool HasActiveMarks(long nowMs)
    {
        if (!ImprintsEnabled) return false;
        for (int i = 0; i < prints.Length; i++)
            if (prints[i].Pressure > 0 && nowMs >= prints[i].Born && nowMs - prints[i].Born < ImprintLifetimeMs)
                return true;
        return false;
    }

    public void Touch(int localX, int localY, long nowMs, PointerMask shape = null)
    {
        if (!ImprintsEnabled || disposed) return;
        if (shape == null) shape = PointerMask.Current();
        int slot = nextPrint;
        for (int i = 0; i < prints.Length; i++)
        {
            var c = prints[i];
            if (c.Pressure > 0 && nowMs - c.Born < ImprintLifetimeMs && Math.Abs(c.X - localX) < 18 && Math.Abs(c.Y - localY) < 22)
            {
                slot = i;
                break;
            }
        }
        prints[slot] = new Contact { X = localX, Y = localY, Born = nowMs, Pressure = 1.1f, Mask = shape };
        lastPrint = slot;
        if (slot == nextPrint) nextPrint = (nextPrint + 1) % prints.Length;
    }

    public void Slide(int localX, int localY, long nowMs)
    {
        if (!ImprintsEnabled || lastPrint < 0) return;
        var c = prints[lastPrint];
        if (nowMs - c.Born > 190 || nowMs < c.Born) return;
        float dx = localX - c.X, dy = localY - c.Y;
        float distance = (float)Math.Sqrt(dx * dx + dy * dy);
        if (distance < 2 || distance <= Math.Sqrt(c.Dx * c.Dx + c.Dy * c.Dy)) return;
        float scale = Math.Min(1f, 18f / distance);
        prints[lastPrint].Dx = dx * scale;
        prints[lastPrint].Dy = dy * scale;
    }

    void ComputeTaps(float sigma)
    {
        if (tapSigma == sigma) return;
        tapSigma = sigma;
        int r = Math.Min(48, (int)Math.Ceiling(3.5 * sigma));
        tapPairs = (r + 1) >> 1;
        double inv2s2 = -0.5 / (sigma * sigma), tot = 1.0;
        for (int i = 0; i < tapPairs; i++)
        {
            int a = 2 * i + 1, b = 2 * i + 2;
            double wa = Math.Exp(a * a * inv2s2);
            double wb = b <= r ? Math.Exp(b * b * inv2s2) : 0.0;
            double wt = wa + wb;
            tapOff[i] = (float)((a * wa + b * wb) / wt);
            tapW[i] = (float)wt;
            tot += 2.0 * wt;
        }
        tapInvTotal = (float)(1.0 / tot);
    }

    unsafe void BlurPass(P shader, P inputView, P outUav, float roiX, float roiY, int inW, int inH, int outW, int outH, float maxX, float maxY, float ax, float ay, float sigma)
    {
        float* cb = stackalloc float[112];
        cb[0] = roiX; cb[1] = roiY; cb[2] = 1f / inW; cb[3] = 1f / inH;
        int* cbi = (int*)cb;
        cbi[4] = outW; cbi[5] = outH;
        cb[6] = maxX; cb[7] = maxY;
        if (sigma > 0f)
        {
            ComputeTaps(sigma);
            cbi[8] = tapPairs; cb[9] = tapInvTotal; cb[10] = ax; cb[11] = ay;
            for (int i = 0; i < tapPairs; i++)
            {
                int b = 12 + i * 4;
                cb[b] = tapOff[i]; cb[b + 1] = tapW[i]; cb[b + 2] = 0f; cb[b + 3] = 0f;
            }
        }
        else { cbi[8] = 0; cb[9] = cb[10] = cb[11] = 0f; }
        gpu.UploadFn(gpu.Ctx, gpu.BlurConstants, 0, P.Zero, (P)cb, 0, 0);
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref inputView);
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref outUav, P.Zero);
        gpu.BindFn(gpu.Ctx, shader, P.Zero, 0);
        gpu.RunFn(gpu.Ctx, (outW + 15) / 16, (outH + 15) / 16, 1);
        P none = P.Zero;
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref none, P.Zero);
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref none);
    }

    void FreeBlur()
    {
        GpuCore.Free(ref scratchView); GpuCore.Free(ref scratchOut); GpuCore.Free(ref scratch);
        GpuCore.Free(ref shoulderView); GpuCore.Free(ref shoulderOut); GpuCore.Free(ref shoulder);
        GpuCore.Free(ref halfAView); GpuCore.Free(ref halfAOut); GpuCore.Free(ref halfA);
        GpuCore.Free(ref halfBView); GpuCore.Free(ref halfBOut); GpuCore.Free(ref halfB);
        GpuCore.Free(ref fullWideView); GpuCore.Free(ref fullWideOut); GpuCore.Free(ref fullWide);
        blurAllocW = blurAllocH = scratchAllocW = scratchAllocH = 0;
        cachedSigma = -1; cachedRoi = Rectangle.Empty;
    }

    void ReserveBlur(int bw, int bh, bool needHalf, bool needFullWide)
    {
        if (bw > blurAllocW || bh > blurAllocH)
        {
            FreeBlur();
            blurAllocW = bw; blurAllocH = bh;
            shoulder = gpu.Texture(bw, bh, 136, 10);
            shoulderView = gpu.ViewOf(shoulder, false);
            shoulderOut = gpu.ViewOf(shoulder, true);
        }
        if (needHalf && halfA == P.Zero)
        {
            int hw = Math.Max(1, blurAllocW / 2), hh = Math.Max(1, blurAllocH / 2);
            halfA = gpu.Texture(hw, hh, 136, 10); halfAView = gpu.ViewOf(halfA, false); halfAOut = gpu.ViewOf(halfA, true);
            halfB = gpu.Texture(hw, hh, 136, 10); halfBView = gpu.ViewOf(halfB, false); halfBOut = gpu.ViewOf(halfB, true);
        }
        if (needFullWide && fullWide == P.Zero)
        {
            fullWide = gpu.Texture(blurAllocW, blurAllocH, 136, 10);
            fullWideView = gpu.ViewOf(fullWide, false); fullWideOut = gpu.ViewOf(fullWide, true);
        }
    }

    void ReserveScratch(int sw, int sh)
    {
        if (sw <= scratchAllocW && sh <= scratchAllocH) return;
        GpuCore.Free(ref scratchView); GpuCore.Free(ref scratchOut); GpuCore.Free(ref scratch);
        scratchAllocW = sw; scratchAllocH = sh;
        scratch = gpu.Texture(sw, sh, 136, 10);
        scratchView = gpu.ViewOf(scratch, false);
        scratchOut = gpu.ViewOf(scratch, true);
    }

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

    void EnsureBlur(float sigma, int ox, int oy, int w, int h)
    {
        const int pad = 104, slack = 104;
        int nl = Math.Max(0, ox - pad), nt = Math.Max(0, oy - pad);
        int nr = Math.Min(sceneW, ox + w + pad), nb = Math.Min(sceneH, oy + h + pad);
        if (nr <= nl) { nl = 0; nr = sceneW; }
        if (nb <= nt) { nt = 0; nb = sceneH; }
        Rectangle need = Rectangle.FromLTRB(nl, nt, nr, nb);

        if (cachedSigma == sigma && cachedRoi.Contains(need))
        {
            P wideV = cachedHalfRes ? halfAView : fullWideView;
            gpu.SetTexturesFn(gpu.Ctx, 1, 1, ref wideV);
            gpu.SetTexturesFn(gpu.Ctx, 2, 1, ref shoulderView);
            return;
        }

        int l = Math.Max(0, need.Left - slack), t = Math.Max(0, need.Top - slack);
        int r = Math.Min(sceneW, need.Right + slack), b = Math.Min(sceneH, need.Bottom + slack);
        int rw = (r - l + 1) & ~1, rh = (b - t + 1) & ~1;
        // Pad the last texel on odd-sized scenes instead of dropping the border.
        l = Math.Max(0, Math.Min(l, sceneW - rw));
        t = Math.Max(0, Math.Min(t, sceneH - rh));
        Rectangle roi = new Rectangle(l, t, rw, rh);

        int allocW = Math.Min((sceneW + 1) & ~1, Math.Max(roi.Width, (w + 2 * (pad + slack) + 1) & ~1));
        int allocH = Math.Min((sceneH + 1) & ~1, Math.Max(roi.Height, (h + 2 * (pad + slack) + 1) & ~1));
        float narrow = sigma * 0.33f;
        bool useHalf = sigma >= 2.2f && (roi.Width & 1) == 0 && (roi.Height & 1) == 0;
        int rN = Math.Min(48, (int)Math.Ceiling(3.5 * narrow));
        int rPad = useHalf ? rN : Math.Min(48, (int)Math.Ceiling(3.5 * sigma));
        int xTop = Math.Max(0, roi.Top - rPad);
        int xBot = Math.Min(sceneH, roi.Bottom + rPad);
        int xH = xBot - xTop;
        int offY = roi.Top - xTop;

        ReserveBlur(allocW, allocH, useHalf, !useHalf);
        ReserveScratch(allocW, Math.Min(sceneH, Math.Max(allocH + 32, xH)));

        P none = P.Zero;
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref none);
        gpu.SetTexturesFn(gpu.Ctx, 1, 1, ref none);
        gpu.SetTexturesFn(gpu.Ctx, 2, 1, ref none);
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref none, P.Zero);
        P bcb = gpu.BlurConstants;
        gpu.SetConstFn(gpu.Ctx, 0, 1, ref bcb);

        BlurPass(gpu.Gaussian, sourceView, scratchOut, roi.Left, xTop, sceneW, sceneH, roi.Width, xH, sceneW - 0.5f, sceneH - 0.5f, 1f, 0f, narrow);
        BlurPass(gpu.Gaussian, scratchView, shoulderOut, 0, offY, scratchAllocW, scratchAllocH, roi.Width, roi.Height, roi.Width - 0.5f, xH - 0.5f, 0f, 1f, narrow);

        if (useHalf)
        {
            int hw = roi.Width / 2, hh = roi.Height / 2;
            int allocHW = blurAllocW / 2, allocHH = blurAllocH / 2;
            float sH = (float)Math.Sqrt(Math.Max(0.01, sigma * sigma - narrow * narrow - 0.8)) * 0.5f;
            BlurPass(gpu.Down2x, shoulderView, halfAOut, 0, 0, blurAllocW, blurAllocH, hw, hh, roi.Width - 0.5f, roi.Height - 0.5f, 0f, 0f, 0f);
            BlurPass(gpu.Gaussian, halfAView, halfBOut, 0, 0, allocHW, allocHH, hw, hh, hw - 0.5f, hh - 0.5f, 1f, 0f, sH);
            BlurPass(gpu.Gaussian, halfBView, halfAOut, 0, 0, allocHW, allocHH, hw, hh, hw - 0.5f, hh - 0.5f, 0f, 1f, sH);
        }
        else
        {
            BlurPass(gpu.Gaussian, sourceView, scratchOut, roi.Left, xTop, sceneW, sceneH, roi.Width, xH, sceneW - 0.5f, sceneH - 0.5f, 1f, 0f, sigma);
            BlurPass(gpu.Gaussian, scratchView, fullWideOut, 0, offY, scratchAllocW, scratchAllocH, roi.Width, roi.Height, roi.Width - 0.5f, xH - 0.5f, 0f, 1f, sigma);
        }

        cachedSigma = sigma; cachedRoi = roi; cachedHalfRes = useHalf;
        P cb = gpu.Constants;
        gpu.SetConstFn(gpu.Ctx, 0, 1, ref cb);
        gpu.SetTexturesFn(gpu.Ctx, 0, 1, ref sourceView);
        P wideOut = useHalf ? halfAView : fullWideView;
        gpu.SetTexturesFn(gpu.Ctx, 1, 1, ref wideOut);
        gpu.SetTexturesFn(gpu.Ctx, 2, 1, ref shoulderView);
    }

    public unsafe Bitmap Render(Rectangle area, double radius, double rim, int density, Bitmap reuse = null, long nowMs = 0)
    {
        int w = Math.Max(1, area.Width), h = Math.Max(1, area.Height);
        bool canReuse = reuse != null && reuse.Width == w && reuse.Height == h;
        Bitmap picture = canReuse ? reuse : new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        if (disposed) return picture;

        // Map Prismation's density slider (50..95, default 72) to balanced tint + highlight compression (protect):
        // Keeps the 360-degree prismatic bevel & studio reflections vivid while compressing bright white backgrounds under text!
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
            p[12] = isSmallPill ? 0.55f : protect; // highlight compression for crisp text over bright glass!
            p[13] = 1.0f; // reflection
            p[14] = 2.0f; // dispersion
            p[15] = tint;
            p[16] = 1.0f; // bounce (fixed smooth ambientHue!)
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
            p[59] = (float)radius; // dynamic cornerRadius!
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
