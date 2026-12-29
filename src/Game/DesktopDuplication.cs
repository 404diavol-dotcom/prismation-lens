using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Copies the screen straight from the graphics card (DXGI Desktop Duplication).
// COM objects are called through their method tables, so no extra libraries are needed.
static class DesktopDuplication
{
    const int HardwareDriver = 1;
    const uint BgraSupport = 0x20;
    const uint SdkVersion = 7;
    const uint StagingUsage = 3;
    const uint CpuCanRead = 0x20000;
    const int MapForReading = 1;
    const int WaitTimeout = unchecked((int)0x887A0027);
    const int FrameWaitMs = 100;
    const int Attempts = 10;

    const string DxgiDeviceId = "54ec77fa-1377-44e6-8c32-88fd5f44c84c";
    const string DxgiOutput1Id = "00cddea8-939b-4b83-a340-a685226666cc";
    const string Texture2DId = "6f15aaf2-d208-4e89-9ab4-489535d34f9c";

    // Positions of the methods in the tables of their interfaces.
    static class Slot
    {
        public const int DeviceGetAdapter = 7;
        public const int AdapterEnumOutputs = 7;
        public const int OutputGetDescription = 7;
        public const int OutputDuplicate = 22;
        public const int DuplicationAcquireFrame = 8;
        public const int DuplicationReleaseFrame = 14;
        public const int DeviceCreateTexture = 5;
        public const int TextureGetDescription = 10;
        public const int ContextMap = 14;
        public const int ContextUnmap = 15;
        public const int ContextCopy = 47;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct TextureDescription
    {
        public uint Width, Height, MipLevels, ArraySize, Format, SampleCount, SampleQuality, Usage, Bind, CpuAccess, Misc;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MappedTexture
    {
        public IntPtr Data;
        public uint RowBytes, DepthBytes;
    }

    delegate int GetAdapter(IntPtr self, out IntPtr adapter);
    delegate int EnumOutputs(IntPtr self, uint index, out IntPtr output);
    delegate int GetOutputDescription(IntPtr self, IntPtr description);
    delegate int DuplicateOutput(IntPtr self, IntPtr device, out IntPtr duplication);
    delegate int AcquireFrame(IntPtr self, uint waitMs, IntPtr info, out IntPtr resource);
    delegate int ReleaseFrame(IntPtr self);
    delegate void GetTextureDescription(IntPtr self, out TextureDescription description);
    delegate int CreateTexture(IntPtr self, ref TextureDescription description, IntPtr data, out IntPtr texture);
    delegate void CopyResource(IntPtr self, IntPtr target, IntPtr source);
    delegate int Map(IntPtr self, IntPtr resource, uint part, int mode, uint flags, out MappedTexture mapped);
    delegate void Unmap(IntPtr self, IntPtr resource, uint part);

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, uint flags, IntPtr levels, uint levelCount,
        uint sdkVersion, out IntPtr device, out int level, out IntPtr context);

    [DllImport("kernel32.dll", EntryPoint = "RtlMoveMemory")]
    static extern void CopyMemory(IntPtr target, IntPtr source, UIntPtr bytes);

    public static Bitmap Grab(Screen screen)
    {
        var owned = new List<IntPtr>();
        IntPtr info = Marshal.AllocHGlobal(256);
        try
        {
            IntPtr device, context;
            int level;
            Check(D3D11CreateDevice(IntPtr.Zero, HardwareDriver, IntPtr.Zero, BgraSupport, IntPtr.Zero, 0, SdkVersion,
                out device, out level, out context), "device");
            owned.Add(device);
            owned.Add(context);

            IntPtr output = FindOutput(device, screen.DeviceName, info, owned);
            if (output == IntPtr.Zero)
            {
                return null;
            }

            IntPtr output1 = Query(output, DxgiOutput1Id);
            owned.Add(output1);
            IntPtr duplication;
            Check(Method<DuplicateOutput>(output1, Slot.OutputDuplicate)(output1, device, out duplication), "duplicate");
            owned.Add(duplication);
            return WaitForFrame(device, context, duplication, info);
        }
        finally
        {
            Marshal.FreeHGlobal(info);
            owned.Reverse();
            owned.ForEach(x => Marshal.Release(x));
        }
    }

    static IntPtr FindOutput(IntPtr device, string screenName, IntPtr info, List<IntPtr> owned)
    {
        IntPtr dxgiDevice = Query(device, DxgiDeviceId);
        owned.Add(dxgiDevice);
        IntPtr adapter;
        Check(Method<GetAdapter>(dxgiDevice, Slot.DeviceGetAdapter)(dxgiDevice, out adapter), "adapter");
        owned.Add(adapter);

        IntPtr output;
        for (uint i = 0; Method<EnumOutputs>(adapter, Slot.AdapterEnumOutputs)(adapter, i, out output) >= 0; i++)
        {
            owned.Add(output);
            Check(Method<GetOutputDescription>(output, Slot.OutputGetDescription)(output, info), "description");
            // The description starts with the name of the screen.
            if (Marshal.PtrToStringUni(info) == screenName)
            {
                return output;
            }
        }
        return IntPtr.Zero;
    }

    static Bitmap WaitForFrame(IntPtr device, IntPtr context, IntPtr duplication, IntPtr info)
    {
        for (int i = 0; i < Attempts; i++)
        {
            IntPtr resource;
            int result = Method<AcquireFrame>(duplication, Slot.DuplicationAcquireFrame)(duplication, FrameWaitMs, info, out resource);
            if (result == WaitTimeout)
            {
                continue;
            }

            Check(result, "acquire");
            try
            {
                // The info starts with the time of the last picture, zero means only the mouse moved.
                bool hasPicture = Marshal.ReadInt64(info) != 0;
                if (hasPicture)
                {
                    return ReadTexture(device, context, resource);
                }
            }
            finally
            {
                Marshal.Release(resource);
                Method<ReleaseFrame>(duplication, Slot.DuplicationReleaseFrame)(duplication);
            }
        }
        return null;
    }

    // The processor cannot read the screen texture itself, only a copy of it.
    static Bitmap ReadTexture(IntPtr device, IntPtr context, IntPtr resource)
    {
        IntPtr texture = Query(resource, Texture2DId);
        IntPtr copy = IntPtr.Zero;
        try
        {
            TextureDescription description;
            Method<GetTextureDescription>(texture, Slot.TextureGetDescription)(texture, out description);
            description.Usage = StagingUsage;
            description.CpuAccess = CpuCanRead;
            description.Bind = 0;
            description.Misc = 0;
            description.MipLevels = 1;
            description.ArraySize = 1;
            Check(Method<CreateTexture>(device, Slot.DeviceCreateTexture)(device, ref description, IntPtr.Zero, out copy), "copy");
            Method<CopyResource>(context, Slot.ContextCopy)(context, copy, texture);

            MappedTexture mapped;
            Check(Method<Map>(context, Slot.ContextMap)(context, copy, 0, MapForReading, 0, out mapped), "map");
            try { return ToBitmap(mapped, (int)description.Width, (int)description.Height); }
            finally { Method<Unmap>(context, Slot.ContextUnmap)(context, copy, 0); }
        }
        finally
        {
            if (copy != IntPtr.Zero)
            {
                Marshal.Release(copy);
            }
            Marshal.Release(texture);
        }
    }

    static Bitmap ToBitmap(MappedTexture mapped, int width, int height)
    {
        var picture = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        try
        {
            var data = picture.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, picture.PixelFormat);
            try
            {
                for (int y = 0; y < height; y++)
                    CopyMemory(data.Scan0 + y * data.Stride, mapped.Data + (int)(y * mapped.RowBytes), (UIntPtr)(uint)(width * 4));
            }
            finally { picture.UnlockBits(data); }
            return picture;
        }
        catch
        {
            picture.Dispose();
            throw;
        }
    }

    static T Method<T>(IntPtr comObject, int slot) where T : class
    {
        IntPtr table = Marshal.ReadIntPtr(comObject);
        IntPtr method = Marshal.ReadIntPtr(table, slot * IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(method, typeof(T));
    }

    static IntPtr Query(IntPtr comObject, string interfaceId)
    {
        var id = new Guid(interfaceId);
        IntPtr result;
        Check(Marshal.QueryInterface(comObject, ref id, out result), "query " + interfaceId);
        return result;
    }

    static void Check(int result, string step)
    {
        if (result < 0)
        {
            throw new Exception(step + " 0x" + result.ToString("X8"));
        }
    }
}
