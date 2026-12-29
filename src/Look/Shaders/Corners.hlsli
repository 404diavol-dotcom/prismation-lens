// Integrate the visible arc within this pixel. No neighbouring image samples.
// Sweep the shorter axis, so that the circle slope is at most one.
uint shadeCorner(uint2 pix, float2 q, float radius, float d, float3 body, float3 rimStrength)
{
    float x=max(q.x,q.y), y=min(q.x,q.y);
    float area=0., rim=0.;
    [loop] for(int i=0;i<8;++i){
        float sy=y+(i+.5)*.125-.5;
        float span=saturate(sqrt(max(0.,radius*radius-sy*sy))-(x-.5));
        // Two-point Gaussian quadrature along the part inside the glass.
        float mid=x-.5+.5*span;
        float2 sx=mid+float2(-.288675135,.288675135)*span;
        float2 depths=radius-sqrt(sx*sx+sy*sy);
        rim+=span*.5*(bell((depths.x-.78)*1.55)+bell((depths.y-.78)*1.55));
        area+=span;
    }
    float alpha=saturate(area*.125);
    // Join the original straight highlight continuously at the tangent.
    float strength=lerp(bell((d-.78)*1.55),rim/max(area,1e-6),smoothstep(0.,.16*radius,y));
    float3 rgb=encode(body+strength*rimStrength);
    // Opaque WinForms surfaces would otherwise blend the edge against Panel.
    // Layered overlays keep their native premultiplied alpha instead.
    if(nativeWindow!=0 && alpha<1.){
        int2 pixel=clamp(int2(origin)+int2(pix),int2(0,0),int2(extent)-1);
        rgb=lerp(encode(scene.Load(int3(pixel,0)).rgb),rgb,alpha);
        alpha=1.;
    }
    uint3 c=round(saturate(rgb)*alpha*255.);
    return ((uint)round(alpha*255.)<<24)|(c.x<<16)|(c.y<<8)|c.z;
}
