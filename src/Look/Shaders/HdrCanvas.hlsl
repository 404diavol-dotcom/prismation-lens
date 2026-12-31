// Puts the interface over the HDR frame of the game. Where there is no interface, the frame stays exactly as it was.
Texture2D<float4> Frame : register(t4);
Texture2D<float4> Interface : register(t5);
RWTexture2D<float4> Screen : register(u0);

cbuffer Display : register(b1)
{
    float White;    // how bright ordinary white is on this display, 1 means 80 nits
    float3 Unused;
};

float3 ToSrgb(float3 c)
{
    return c <= 0.0031308 ? 12.92 * c : 1.055 * pow(max(c, 0.0031308), 1 / 2.4) - 0.055;
}

float3 ToLinear(float3 c)
{
    return c <= 0.04045 ? c / 12.92 : pow(max((c + 0.055) / 1.055, 0), 2.4);
}

[numthreads(8, 8, 1)]
void main(uint3 id : SV_DispatchThreadID)
{
    float3 color = Frame[id.xy].rgb;
    float4 layer = Interface[id.xy];
    if (layer.a > 0)
    {
        // The interface is blended the way Windows blends ordinary windows.
        color = ToLinear(layer.rgb + (1 - layer.a) * ToSrgb(color / White)) * White;
    }
    Screen[id.xy] = float4(color, 1);
}
