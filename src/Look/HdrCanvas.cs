using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using P = System.IntPtr;

// Shows an HDR frame in a window with the interface over it, so a game keeps its own brightness and colours.
sealed class HdrCanvas : IDisposable
{
    const int HalfFloat = 10;
    const int Bgra = 87;
    const int ReadByShader = 8;
    const int WrittenByShader = 0x400;
    const int FlipDiscard = 4;
    const int IgnoreAlpha = 3;
    const int LeaveWindowAlone = 3;

    const string DxgiDeviceId = "54ec77fa-1377-44e6-8c32-88fd5f44c84c";
    const string DxgiFactory2Id = "50c83a1c-e072-4c48-87b0-3630fa36a6d0";
    const string Texture2DId = "6f15aaf2-d208-4e89-9ab4-489535d34f9c";

    delegate int GetAdapter(P self, out P adapter);
    delegate int GetParent(P self, ref Guid id, out P parent);
    delegate int CreateSwapChain(P self, P device, P window, int[] description, P fullscreen, P output, out P chain);
    delegate int AssociateWindow(P self, P window, int flags);
    delegate int GetBuffer(P self, int index, ref Guid id, out P buffer);
    delegate int PresentFrame(P self, int interval, int flags);

    readonly Glass.GpuCore gpu;
    readonly Bitmap layer;
    readonly Graphics graphics;
    readonly int width, height;
    P chain, screen, screenView, frame, frameView, layerTexture, layerView, shader, constants;
    bool isDisposed;

    public HdrCanvas(P window, HdrPicture picture)
    {
        width = picture.Width;
        height = picture.Height;
        layer = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        graphics = Graphics.FromImage(layer);
        lock (Glass.GpuCore.Sync)
        {
            gpu = Glass.GpuCore.Acquire();
            try
            {
                CreateChain(window);
                CreateTextures(picture);
            }
            catch
            {
                Dispose();
                throw;
            }
        }
    }

    void CreateChain(P window)
    {
        P device = P.Zero, adapter = P.Zero, factory = P.Zero;
        try
        {
            var deviceId = new Guid(DxgiDeviceId);
            Glass.GpuCore.Check(Marshal.QueryInterface(gpu.Device, ref deviceId, out device));
            Glass.GpuCore.Check(Glass.GpuCore.Fn<GetAdapter>(device, 7)(device, out adapter));
            var factoryId = new Guid(DxgiFactory2Id);
            Glass.GpuCore.Check(Glass.GpuCore.Fn<GetParent>(adapter, 6)(adapter, ref factoryId, out factory));

            // Width, height, format, stereo, samples, quality, usage, buffers, scaling, effect, alpha, flags.
            int[] description = { width, height, HalfFloat, 0, 1, 0, WrittenByShader, 2, 0, FlipDiscard, IgnoreAlpha, 0 };
            Glass.GpuCore.Check(Glass.GpuCore.Fn<CreateSwapChain>(factory, 15)(
                factory, gpu.Device, window, description, P.Zero, P.Zero, out chain));
            Glass.GpuCore.Fn<AssociateWindow>(factory, 8)(factory, window, LeaveWindowAlone);
        }
        finally
        {
            Glass.GpuCore.Free(ref factory);
            Glass.GpuCore.Free(ref adapter);
            Glass.GpuCore.Free(ref device);
        }
        var textureId = new Guid(Texture2DId);
        Glass.GpuCore.Check(Glass.GpuCore.Fn<GetBuffer>(chain, 9)(chain, 0, ref textureId, out screen));
        screenView = gpu.ViewOf(screen, true);
    }

    unsafe void CreateTextures(HdrPicture picture)
    {
        shader = gpu.LoadShader("HdrCanvas");
        frame = gpu.Texture(width, height, ReadByShader, HalfFloat);
        frameView = gpu.ViewOf(frame, false);
        layerTexture = gpu.Texture(width, height, ReadByShader, Bgra);
        layerView = gpu.ViewOf(layerTexture, false);
        constants = gpu.ConstantBuffer(16);
        fixed (ushort* pixels = picture.Pixels)
        {
            gpu.UploadFn(gpu.Ctx, frame, 0, P.Zero, (P)pixels, width * 8, 0);
        }
        float* display = stackalloc float[4];
        display[0] = picture.White;
        gpu.UploadFn(gpu.Ctx, constants, 0, P.Zero, (P)display, 0, 0);
    }

    // Repaints a part of the interface and shows the result at once.
    public void Paint(Rectangle area, Action<Graphics> paint)
    {
        area = Rectangle.Intersect(area, new Rectangle(0, 0, width, height));
        if (isDisposed || area.IsEmpty)
        {
            return;
        }
        var before = graphics.Save();
        graphics.SetClip(area);
        graphics.Clear(Color.Transparent);
        paint(graphics);
        graphics.Restore(before);
        lock (Glass.GpuCore.Sync)
        {
            Upload(area);
            Show();
        }
    }

    unsafe void Upload(Rectangle area)
    {
        int* box = stackalloc int[6];
        box[0] = area.Left; box[1] = area.Top; box[2] = 0;
        box[3] = area.Right; box[4] = area.Bottom; box[5] = 1;
        var data = layer.LockBits(area, ImageLockMode.ReadOnly, layer.PixelFormat);
        try
        {
            gpu.UploadFn(gpu.Ctx, layerTexture, 0, (P)box, data.Scan0, data.Stride, 0);
        }
        finally
        {
            layer.UnlockBits(data);
        }
    }

    // The glass keeps its own textures in the first slots, so these ones are higher.
    void Show()
    {
        P none = P.Zero;
        gpu.SetConstFn(gpu.Ctx, 1, 1, ref constants);
        gpu.SetTexturesFn(gpu.Ctx, 4, 1, ref frameView);
        gpu.SetTexturesFn(gpu.Ctx, 5, 1, ref layerView);
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref screenView, P.Zero);
        gpu.BindFn(gpu.Ctx, shader, P.Zero, 0);
        gpu.RunFn(gpu.Ctx, (width + 7) / 8, (height + 7) / 8, 1);
        gpu.SetTargetFn(gpu.Ctx, 0, 1, ref none, P.Zero);
        gpu.SetTexturesFn(gpu.Ctx, 5, 1, ref none);
        Glass.GpuCore.Check(Glass.GpuCore.Fn<PresentFrame>(chain, 8)(chain, 0, 0));
    }

    public void Dispose()
    {
        if (isDisposed)
        {
            return;
        }
        isDisposed = true;
        lock (Glass.GpuCore.Sync)
        {
            P none = P.Zero;
            gpu.SetTexturesFn(gpu.Ctx, 4, 1, ref none);
            Glass.GpuCore.Free(ref screenView);
            Glass.GpuCore.Free(ref screen);
            Glass.GpuCore.Free(ref chain);
            Glass.GpuCore.Free(ref frameView);
            Glass.GpuCore.Free(ref frame);
            Glass.GpuCore.Free(ref layerView);
            Glass.GpuCore.Free(ref layerTexture);
            Glass.GpuCore.Free(ref shader);
            Glass.GpuCore.Free(ref constants);
            Glass.GpuCore.Release();
        }
        graphics.Dispose();
        layer.Dispose();
    }
}
