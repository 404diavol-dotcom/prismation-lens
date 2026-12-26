using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

// Draws glass over a still picture: the scene bends at the rim and is soft and darker in the middle,
// so white text is always readable. The idea comes from ybouane/liquidglass, see THIRD-PARTY.txt.
class Glass
{
    const int BlurScale = 4;
    const int BlurRadius = 3;
    const int BlurPasses = 3;
    const int BytesPerPixel = 4;
    const int Channels = 3;
    const double RefractiveIndex = 1.5;
    const float MirrorDistance = 46;

    // The scene, sharp and blurred. The blurred copy is four times smaller.
    readonly int width, height, softWidth, softHeight;
    readonly byte[] sharp, soft;

    // The shape depends only on the size, so dragging reuses it.
    GlassShape shape;
    byte[] output;

    public Glass(Bitmap scene)
    {
        width = scene.Width;
        height = scene.Height;
        softWidth = (width + BlurScale - 1) / BlurScale;
        softHeight = (height + BlurScale - 1) / BlurScale;
        sharp = Pixels.Read(scene);
        soft = Shrink();
        for (int i = 0; i < BlurPasses; i++)
        {
            soft = Blur(soft);
        }
    }

    // Density is 40 to 97: the higher, the darker the glass. A picture of the same size is reused.
    public Bitmap Render(Rectangle area, double radius, double rim, int density, Bitmap reuse = null)
    {
        area.Width = Math.Max(1, area.Width);
        area.Height = Math.Max(1, area.Height);
        if (shape == null || !shape.Matches(area.Width, area.Height, radius, rim))
        {
            shape = new GlassShape(area.Width, area.Height, radius, rim, RefractiveIndex);
        }
        if (output == null || output.Length != area.Width * area.Height * BytesPerPixel)
        {
            output = new byte[area.Width * area.Height * BytesPerPixel];
        }

        float[] dimming = DimmingCurve(density);
        Parallel.For(0, area.Height, y =>
        {
            for (int x = 0; x < area.Width; x++)
            {
                RenderPoint(ref shape.Points[y * area.Width + x], area, x, y, dimming);
            }
        });

        bool canReuse = reuse != null && reuse.Width == area.Width && reuse.Height == area.Height;
        Bitmap picture = canReuse ? reuse : new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
        Pixels.Write(output, picture);
        return picture;
    }

    void RenderPoint(ref GlassPoint point, Rectangle area, int x, int y, float[] dimming)
    {
        int at = (y * area.Width + x) * BytesPerPixel;
        if (point.Cover <= 0)
        {
            output[at] = output[at + 1] = output[at + 2] = output[at + 3] = 0;
            return;
        }

        float sceneX = area.X + x;
        float sceneY = area.Y + y;
        Light light = point.Bend < 0.25f
            ? SceneAt(sceneX, sceneY, point.Clarity)
            : BentScene(sceneX, sceneY, ref point);

        // Glass does not tint the scene, it only limits the brightness.
        float matte = 1 - point.Clarity;
        float luminance = light.Blue * 0.114f + light.Green * 0.587f + light.Red * 0.299f;
        float keep = point.Clarity * 0.22f;
        float dim = dimming[Math.Min(255, (int)luminance)];
        dim = (dim * (1 - keep) + keep) * (1 - point.Shade) * (1 - 0.14f * matte);

        // The satin middle: an even haze, a soft sheen from the top left and barely visible dust.
        float away = (x / (float)area.Width + y / (float)area.Height) * 0.5f;
        float sheen = (1 - away) * (1 - away);
        float haze = 5 + matte * (10 + 16 * sheen + Dust(x, y) * 0.16f);
        light.Blue = light.Blue * dim + haze;
        light.Green = light.Green * dim + haze;
        light.Red = light.Red * dim + haze;

        if (point.Mirror > 0.01f)
        {
            Light around = SoftAt(sceneX + point.NormalX * MirrorDistance, sceneY + point.NormalY * MirrorDistance);
            float through = 1 - point.Mirror;
            light.Blue = light.Blue * through + around.Blue * 1.15f * point.Mirror;
            light.Green = light.Green * through + around.Green * 1.15f * point.Mirror;
            light.Red = light.Red * through + around.Red * 1.15f * point.Mirror;
        }

        output[at] = Finish(light.Blue, ref point);
        output[at + 1] = Finish(light.Green, ref point);
        output[at + 2] = Finish(light.Red, ref point);
        output[at + 3] = (byte)(255 * point.Cover);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static byte Finish(float value, ref GlassPoint point)
    {
        value += (255 - value) * point.Shine;
        return (byte)(Math.Max(0, Math.Min(255, value)) * point.Cover);
    }

    // The sum of two random numbers from 0 to 15, shifted to be around zero.
    static int Dust(int x, int y)
    {
        unchecked
        {
            uint n = (uint)x * 374761393u + (uint)y * 668265263u;
            n = (n ^ (n >> 13)) * 1274126177u;
            int random = (int)((n ^ (n >> 16)) >> 8);
            return (random & 15) + (random >> 4 & 15) - 15;
        }
    }

    // How much of the light is left for every brightness: dark places stay, bright ones reach a limit.
    static float[] DimmingCurve(int density)
    {
        float limit = 142 - Math.Max(40, Math.Min(97, density));
        var curve = new float[256];
        curve[0] = 0.92f;
        for (int i = 1; i < curve.Length; i++)
        {
            curve[i] = limit * (1 - (float)Math.Exp(-i * 0.92 / limit)) / i;
        }
        return curve;
    }

    // ----- reading the scene -----

    struct Light
    {
        public float Blue, Green, Red;
    }

    // Blue bends a little more than red, as in real glass.
    Light BentScene(float x, float y, ref GlassPoint point)
    {
        float blueBend = point.Bend * 1.035f;
        float redBend = point.Bend * 0.965f;
        return new Light
        {
            Blue = SceneAt(x - point.NormalX * blueBend, y - point.NormalY * blueBend, point.Clarity).Blue,
            Green = SceneAt(x - point.NormalX * point.Bend, y - point.NormalY * point.Bend, point.Clarity).Green,
            Red = SceneAt(x - point.NormalX * redBend, y - point.NormalY * redBend, point.Clarity).Red
        };
    }

    Light SceneAt(float x, float y, float clarity)
    {
        if (clarity <= 0.004f)
        {
            return SoftAt(x, y);
        }
        Light clear = Sample(sharp, width, height, BytesPerPixel, x, y);
        if (clarity >= 0.996f)
        {
            return clear;
        }

        Light blurred = SoftAt(x, y);
        float rest = 1 - clarity;
        return new Light
        {
            Blue = clear.Blue * clarity + blurred.Blue * rest,
            Green = clear.Green * clarity + blurred.Green * rest,
            Red = clear.Red * clarity + blurred.Red * rest
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    Light SoftAt(float x, float y)
    {
        return Sample(soft, softWidth, softHeight, Channels, x / BlurScale - 0.5f, y / BlurScale - 0.5f);
    }

    // Mixes the four nearest pixels.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Light Sample(byte[] pixels, int width, int height, int pixelBytes, float x, float y)
    {
        x = Math.Max(0, Math.Min(width - 1.001f, x));
        y = Math.Max(0, Math.Min(height - 1.001f, y));
        int left = (int)x;
        int top = (int)y;
        float dx = x - left;
        float dy = y - top;
        int a = (top * width + left) * pixelBytes;
        int b = left + 1 < width ? a + pixelBytes : a;
        int below = top + 1 < height ? width * pixelBytes : 0;
        int c = a + below;
        int d = b + below;
        return new Light
        {
            Blue = (pixels[a] * (1 - dx) + pixels[b] * dx) * (1 - dy) + (pixels[c] * (1 - dx) + pixels[d] * dx) * dy,
            Green = (pixels[a + 1] * (1 - dx) + pixels[b + 1] * dx) * (1 - dy) + (pixels[c + 1] * (1 - dx) + pixels[d + 1] * dx) * dy,
            Red = (pixels[a + 2] * (1 - dx) + pixels[b + 2] * dx) * (1 - dy) + (pixels[c + 2] * (1 - dx) + pixels[d + 2] * dx) * dy
        };
    }

    // ----- blurring -----

    byte[] Shrink()
    {
        var small = new byte[softWidth * softHeight * Channels];
        Parallel.For(0, softHeight, y =>
        {
            for (int x = 0; x < softWidth; x++)
            {
                for (int channel = 0; channel < Channels; channel++)
                {
                    small[(y * softWidth + x) * Channels + channel] = AverageOfBlock(x * BlurScale, y * BlurScale, channel);
                }
            }
        });
        return small;
    }

    byte AverageOfBlock(int left, int top, int channel)
    {
        int right = Math.Min(width, left + BlurScale);
        int bottom = Math.Min(height, top + BlurScale);
        int sum = 0;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                sum += sharp[(y * width + x) * BytesPerPixel + channel];
            }
        }
        return (byte)(sum / ((right - left) * (bottom - top)));
    }

    byte[] Blur(byte[] source)
    {
        int row = softWidth * Channels;
        byte[] rowsDone = BlurLines(source, softHeight, row, softWidth, Channels);
        return BlurLines(rowsDone, softWidth, Channels, softHeight, row);
    }

    // Averages along lines. The sum slides: one value enters, one leaves.
    static byte[] BlurLines(byte[] source, int lines, int lineStep, int length, int step)
    {
        const int window = 2 * BlurRadius + 1;
        var target = new byte[source.Length];
        Parallel.For(0, lines, line =>
        {
            for (int channel = 0; channel < Channels; channel++)
            {
                int start = line * lineStep + channel;
                int last = length - 1;
                int sum = 0;
                for (int i = -BlurRadius; i <= BlurRadius; i++)
                {
                    sum += source[start + Math.Max(0, Math.Min(last, i)) * step];
                }
                for (int i = 0; i < length; i++)
                {
                    target[start + i * step] = (byte)(sum / window);
                    sum += source[start + Math.Min(last, i + BlurRadius + 1) * step];
                    sum -= source[start + Math.Max(0, i - BlurRadius) * step];
                }
            }
        });
        return target;
    }
}
