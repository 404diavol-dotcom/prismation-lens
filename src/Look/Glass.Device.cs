using System;
using System.IO;
using System.Runtime.InteropServices;
using P = System.IntPtr;

sealed partial class Glass
{
    internal sealed class GpuCore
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
        // Keep shaders for quick reopenings.
        const int DeviceIdleMs = 10000;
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
            releaseAfter = age.ElapsedMilliseconds + DeviceIdleMs;
            if (idle == null) idle = new System.Threading.Timer(Retire, null, -1, -1);
            idle.Change(DeviceIdleMs, -1);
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

            Constants = ConstantBuffer(272);
            BlurConstants = ConstantBuffer(448);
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

        public P ConstantBuffer(int bytes)
        {
            P buffer;
            Check(Fn<Create>(Device, 3)(Device, new[] { bytes, 0, 4, 0, 0, 0 }, P.Zero, out buffer));
            return buffer;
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
}
