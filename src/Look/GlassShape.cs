using System;
using System.Threading.Tasks;

// What the glass does to the light in one pixel.
struct GlassPoint
{
    public float NormalX, NormalY; // the direction to the nearest edge
    public float Bend;             // how far the scene is shifted, in pixels
    public float Clarity;          // 1 is a glossy rim, 0 is the matte middle
    public float Shine;            // the white highlight
    public float Mirror;           // the reflected part of the light
    public float Shade;            // the dark line inside the rim
    public float Cover;            // 0 outside, 1 inside, between them on the edge
}

// A rounded plate with a convex rim, calculated once for every size.
class GlassShape
{
    // Light comes from the top left.
    const double LightX = -0.6;
    const double LightY = -0.8;

    public readonly GlassPoint[] Points;

    readonly int width, height;
    readonly double askedRadius, askedRim, radius, rim, refractiveIndex;

    public GlassShape(int width, int height, double radius, double rim, double refractiveIndex)
    {
        this.width = width;
        this.height = height;
        this.refractiveIndex = refractiveIndex;
        askedRadius = radius;
        askedRim = rim;
        double most = Math.Min(width, height) / 2.0;
        this.radius = Math.Min(radius, most);
        this.rim = Math.Min(rim, most);

        Points = new GlassPoint[width * height];
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                Points[y * width + x] = Calculate(x, y);
            }
        });
    }

    public bool Matches(int otherWidth, int otherHeight, double otherRadius, double otherRim)
    {
        return width == otherWidth && height == otherHeight && askedRadius == otherRadius && askedRim == otherRim;
    }

    GlassPoint Calculate(int x, int y)
    {
        double normalX, normalY;
        double distance = DistanceToEdge(x + 0.5 - width / 2.0, y + 0.5 - height / 2.0, out normalX, out normalY);
        double cover = Limit(distance + 0.5);
        if (cover <= 0)
        {
            return new GlassPoint();
        }

        // The rim is a convex squircle. Light falls straight down and bends by Snell's law.
        double fromEdge = Math.Max(0.012, Math.Min(1, distance / rim));
        double a = 1 - fromEdge;
        double cube = a * a * a;
        double rest = 1 - cube * a;
        double surfaceHeight = Math.Pow(rest, 0.25);
        double angle = Math.Atan(cube / Math.Pow(rest, 0.75));
        double bentAngle = angle - Math.Asin(Math.Sin(angle) / refractiveIndex);
        double bend = Math.Tan(bentAngle) * rim * (surfaceHeight + 0.9);

        // The steeper the surface, the more it reflects (Fresnel).
        double mirror = 0.42 * Math.Pow(1 - Math.Cos(angle), 2.2);

        // A highlight on the lit rim and a weaker one opposite, from light that went through.
        double facing = normalX * LightX + normalY * LightY;
        double lit = facing > 0 ? Math.Pow(facing, 1.5) : 0.7 * Math.Pow(-facing, 2.2);
        double thinLine = Math.Max(0, 1 - Math.Abs(distance - 0.9) / 1.1);
        double glow = Math.Exp(-distance / (rim * 0.16));
        double shine = thinLine * (0.20 + 0.78 * lit) + glow * 0.20 * lit;

        double shadeLine = Math.Exp(-Math.Pow((distance - rim * 0.22) / (rim * 0.20), 2));
        double shade = 0.22 * shadeLine * (0.4 + 0.6 * Math.Max(0, -facing));

        double clarity = Limit((1.0 - distance / rim) / 0.65);
        clarity = clarity * clarity * (3 - 2 * clarity);

        return new GlassPoint
        {
            NormalX = (float)normalX,
            NormalY = (float)normalY,
            Bend = (float)bend,
            Clarity = (float)clarity,
            Shine = (float)Math.Min(1, shine),
            Mirror = (float)mirror,
            Shade = (float)shade,
            Cover = (float)cover
        };
    }

    // Distance from a point to the edge of a rounded rectangle, measured from its centre.
    double DistanceToEdge(double x, double y, out double normalX, out double normalY)
    {
        double beyondX = Math.Abs(x) - (width / 2.0 - radius);
        double beyondY = Math.Abs(y) - (height / 2.0 - radius);
        normalX = 0;
        normalY = 0;
        if (beyondX > 0 && beyondY > 0)
        {
            double length = Math.Sqrt(beyondX * beyondX + beyondY * beyondY);
            normalX = beyondX / length * Math.Sign(x);
            normalY = beyondY / length * Math.Sign(y);
            return radius - length;
        }
        if (beyondX > beyondY)
        {
            normalX = Math.Sign(x);
            return radius - beyondX;
        }
        normalY = Math.Sign(y);
        return radius - beyondY;
    }

    static double Limit(double value)
    {
        return Math.Max(0, Math.Min(1, value));
    }
}
