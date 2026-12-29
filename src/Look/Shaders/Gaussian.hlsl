// Hardware-bilinear separable Gaussian in linear sRGB with CPU-precomputed taps (zero GPU exp/barrier)
// and 2x2 bilinear downsample for cascaded half-resolution wide blur.
cbuffer BlurKernel:register(b0){
    float2 roiOff, invIn;
    int2 outDim; float2 maxIn;
    int pairs; float invTotal; float2 axis;
    float4 taps[25]; // x = bilinear offset, y = combined tap weight
};
Texture2D<float4> inputMap:register(t0);
SamplerState smoothSampler:register(s0);
RWTexture2D<float4> outputMap:register(u0);

#ifdef DOWN2X
[numthreads(16,16,1)]
void main(uint3 id:SV_DispatchThreadID){
    if((int)id.x>=outDim.x || (int)id.y>=outDim.y)return;
    float2 c=roiOff+float2(id.xy)*2.+1.;
    outputMap[id.xy]=inputMap.SampleLevel(smoothSampler,clamp(c,.5,maxIn)*invIn,0);
}
#else
[numthreads(16,16,1)]
void main(uint3 id:SV_DispatchThreadID){
    if((int)id.x>=outDim.x || (int)id.y>=outDim.y)return;
    float2 c=roiOff+float2(id.xy)+.5;
    float3 sum=inputMap.SampleLevel(smoothSampler,clamp(c,.5,maxIn)*invIn,0).rgb;
    [loop]for(int j=0;j<pairs;j++){
        float2 o=axis*taps[j].x;
        sum+=(inputMap.SampleLevel(smoothSampler,clamp(c+o,.5,maxIn)*invIn,0).rgb+
              inputMap.SampleLevel(smoothSampler,clamp(c-o,.5,maxIn)*invIn,0).rgb)*taps[j].y;
    }
    outputMap[id.xy]=float4(sum*invTotal,1);
}
#endif
