// HybridGeneral.hlsl — Lazy-loaded general shader for touch imprints, smooth glass, and broad spread (>0.44).
// Uses the same hoisted edgeLight/ghost optimizations, ROI blur UV, and non-unrolled residue loop.

Texture2D<float4> scene:register(t0);
Texture2D<float4> scattered:register(t1);
Texture2D<float4> shoulder:register(t2);
Texture2D<float2> oilMap:register(t3);
SamplerState smoothSampler:register(s0);
RWTexture2D<uint> target:register(u0);

cbuffer Settings:register(b0){
    float2 size, position, tilt;
    float mode, thickness;
    float2 origin, extent;
    float protect, reflectionGain, dispersion, tint;
    float bounce, hasPrints, cursorPressure, blurActive;
    float4 prints[3];
    float4 slip[3];
    float4 rects[3];
    uint2 offsetPx; uint nativeWindow; float cornerRadius;
    float2 blurScale, blurBias;
    float2 blurMin, blurMax;
};

float3 encode(float3 v){
    v=saturate(v);
    return v<=.0031308 ? 12.92*v : 1.055*pow(v,1./2.4)-.055;
}
float bell(float x){return exp2(-1.442695*x*x);}
float fresnel(float n,float a,float b){
    float2 u=float2(a,n*a),v=float2(n*b,b);
    float2 f=(u-v)/max(.0001,u+v);
    return .5*dot(f,f);
}
float2 toBlurUV(float2 uv){
    return clamp(uv*blurScale+blurBias,blurMin,blurMax);
}
float3 screenAt(float2 coord,float2 texel){
    float2 p=clamp(origin+coord+.5,.5,extent-.5);
    return scene.SampleLevel(smoothSampler,p*texel,0).rgb;
}
float3 diffuseAt(float2 coord,float2 texel){
    float2 uv=clamp(origin+coord+.5,.5,extent-.5)*texel;
    return blurActive>.5 ? scattered.SampleLevel(smoothSampler,toBlurUV(uv),0).rgb
                         : scene.SampleLevel(smoothSampler,uv,0).rgb;
}
float3 samplePath(float2 uv,float d,float w1,float w2){
    if(blurActive<.5 || d<=4.)return scene.SampleLevel(smoothSampler,uv,0).rgb;
    float2 buv=toBlurUV(uv);
    if(d>=62.)return scattered.SampleLevel(smoothSampler,buv,0).rgb;
    float3 mid=shoulder.SampleLevel(smoothSampler,buv,0).rgb;
    if(d<29.)mid=lerp(scene.SampleLevel(smoothSampler,uv,0).rgb,mid,w1);
    if(d>12.)mid=lerp(mid,scattered.SampleLevel(smoothSampler,buv,0).rgb,w2);
    return mid;
}
float3 studio(float3 ray,float2 uv,float2 eye,float width){
    float2 p=ray.xy+.68*uv+eye*.86;
    float2 q=float2(.91*p.x+.415*p.y,-.415*p.x+.91*p.y);
    float invW=1./width;
    float panel=bell((q.x+.64)*6*invW)*bell((q.y+.28)*1.5);
    float bar=bell((p.y+.77+.18*p.x)*17*invW)*bell((p.x+.4)*2.8);
    float strip=bell((q.x-.82)*31*invW)*bell((q.y-.09)*2.8);
    float base=bell((p.y-.78-.17*p.x)*22*invW)*bell((p.x-.32)*3.5);
    return .012+((1.1*panel+6*bar)*float3(.94,.976,1)+(6*strip+3*base)*float3(1,.978,.944))*invW;
}

static const float3 weights[7]={
 float3(.44,0,0),float3(.37,.075,0),float3(.17,.23,0),
 float3(.02,.38,.035),float3(0,.25,.17),float3(0,.065,.36),float3(0,0,.435)};
static const float band[7]={-.090,-.061,-.030,0,.038,.085,.146};

struct Surface{
    float3 incident,normal,backNormal;
    float2 slope,p,texel,base;
    float z,gap,rearHeight,edge,zDiff,zPlusGap,w1,w2;
    float3 transmission,edgeLight,intGhost;
};

Surface surfaceAt(float2 p,float2 n,float d,float2 texel,float2 eye,float wedge,bool isBorder){
    Surface r;
    float2 delta=p+.5-size*.5;
    float2 halfSize=max(size*.5,1.);
    float2 a=delta/halfSize;
    float2 lean=tilt*.29;
    float2 a2=a*a;
    float2 gradient=thickness*(.29*a+.065*a*a2+lean)/halfSize;
    float h=thickness*(1.18-dot(.145*a2+.01625*a2*a2+lean*a,float2(1,1)));
    if(d>=42.){
        r.z=h; r.normal=normalize(float3(gradient,1));
        r.transmission=1.-tint*float3(1.,.965,.91);
    }else{
        float lip=min(10.,thickness*.36);
        float t=saturate(1-max(d,.035)/24.);
        float sag=t*t*t, slope=3.*t*t/24.;
        if(d>6.){
            float x=d-6.,v=saturate(1.-x/36.),q=1./(1.+x/18.);
            float base=.421875*v*v*v*q;
            sag=base*v; slope=base*(1./9.+v*q/18.);
        }
        float arc=sqrt(max(.0001,1.-sag));
        float bend=lip*.5*slope/arc;
        r.z=h-lip*(1-arc);
        r.normal=normalize(float3(gradient+n*bend,1));
        r.transmission=1.-tint*smoothstep(9.,42.,d)*float3(1.,.965,.91);
    }
    r.slope=delta/790.+eye*.53;
    r.incident=normalize(float3(r.slope,-1));
    float2 cut=thickness*wedge*float2(.26,-.12)/halfSize;
    r.backNormal=normalize(float3(-cut,1));
    r.rearHeight=dot(cut,delta);
    r.p=p;r.texel=texel;r.gap=21.+.42*thickness;r.edge=d;
    r.zPlusGap=r.gap+r.z;
    r.base=r.p-r.slope*r.zPlusGap;
    r.zDiff=(r.z-r.rearHeight)*r.backNormal.z;
    r.w1=d<29.?smoothstep(4.,29.,d):1.;
    r.w2=d>12.?smoothstep(12.,62.,d):0.;
    r.edgeLight=isBorder?screenAt(p+r.normal.xy*20.,texel):0;
    r.intGhost=0;
    if(!isBorder && blurActive>.5){
        float3 D0=refract(r.incident,r.normal,1./1.519);
        float p0=r.zDiff/max(.18,saturate(-dot(D0,r.backNormal)));
        float3 e0=refract(D0,r.backNormal,1.519);
        float2 b0=D0.xy*p0;
        float2 l0=r.base+b0+e0.xy*(r.zPlusGap+D0.z*p0)/max(.29,-e0.z);
        float2 t0=l0-r.p;
        l0=r.p+t0*rsqrt(1.+dot(t0,t0)*(1./1600.));
        r.intGhost=samplePath(clamp(origin+l0+2.*b0+.5,.5,extent-.5)*texel,d,r.w1,r.w2);
    }
    return r;
}

float3 trace0(Surface r,float n,float3 env,bool useIntGhost,bool pureCenter,out float3 outG){
    float3 I=r.incident;
    float3 D=refract(I,r.normal,1./n);
    float cosIn=saturate(-dot(I,r.normal));
    float cosBack=saturate(-dot(D,r.backNormal));
    float path=r.zDiff/max(.18,cosBack);
    float3 exitRay=refract(D,r.backNormal,n);
    float front=fresnel(n,cosIn,saturate(-dot(D,r.normal)));
    float rear=fresnel(1./n,cosBack,saturate(-dot(exitRay,r.backNormal)));
    float2 back=D.xy*path;
    float remain=r.zPlusGap+D.z*path;
    float2 landing=r.base+back+exitRay.xy*remain/max(.29,-exitRay.z);
    float2 travel=landing-r.p;
    landing=r.p+travel*rsqrt(1.+dot(travel,travel)*(1./1600.));
    float2 uvT=clamp(origin+landing+.5,.5,extent-.5)*r.texel;
    float3 transmitted=pureCenter
        ? scattered.SampleLevel(smoothSampler,toBlurUV(uvT),0).rgb
        : samplePath(uvT,r.edge,r.w1,r.w2);
    outG=useIntGhost?r.intGhost:samplePath(clamp(origin+landing+2.*back+.5,.5,extent-.5)*r.texel,r.edge,r.w1,r.w2);
    float3 internal=lerp(outG*front,r.edgeLight,smoothstep(.10,.93,rear));
    float3 energy=lerp(transmitted*r.transmission,internal,rear)*exp(-path*.00039);
    return lerp(energy,env,front);
}
float3 traceAp(Surface r,float n,float2 ap,float3 env,float3 g0){
    float3 I=normalize(float3(r.slope+ap,-1));
    float3 D=refract(I,r.normal,1./n);
    float cosIn=saturate(-dot(I,r.normal));
    float cosBack=saturate(-dot(D,r.backNormal));
    float path=r.zDiff/max(.18,cosBack);
    float3 exitRay=refract(D,r.backNormal,n);
    float front=fresnel(n,cosIn,saturate(-dot(D,r.normal)));
    float rear=fresnel(1./n,cosBack,saturate(-dot(exitRay,r.backNormal)));
    float2 back=D.xy*path;
    float remain=r.zPlusGap+D.z*path;
    float2 landing=r.base+back+exitRay.xy*remain/max(.29,-exitRay.z);
    float2 travel=landing-r.p;
    landing=r.p+travel*rsqrt(1.+dot(travel,travel)*(1./1600.));
    float3 transmitted=samplePath(clamp(origin+landing+.5,.5,extent-.5)*r.texel,r.edge,r.w1,r.w2);
    float3 internal=lerp(g0*front,r.edgeLight,smoothstep(.10,.93,rear));
    float3 energy=lerp(transmitted*r.transmission,internal,rear)*exp(-path*.00039);
    return lerp(energy,env,front);
}

float3 glassBorder(float2 p,float2 n,float d,float2 eye,float2 texel,float2 uv,float pane,float acrossBell,int sIdx){
    bool prism=mode>=1;
    float spread=frac(mode);
    bool broad=spread>.44;
    Surface r=surfaceAt(p,n,d,texel,eye,prism?saturate(dispersion):0,true);
    float3 env=studio(reflect(r.incident,r.normal),uv,eye,1.+.65*smoothstep(3.,56.,d));
    env=lerp(.028+pane*.3,env,saturate(exp(-.84*max(0,d))+.055*bell((d-7.)/8.)+.24*smoothstep(6.,56.,d)));
    env=(env*lerp(.24,1.,exp(-max(d,0)*.62))+.67*pane+.08*acrossBell)*reflectionGain;
    float cone=(.0012+.047*spread)*(.68+.32*smoothstep(0,38,d))*(1.-smoothstep(10.,23.,d));
    float3 total=0;
    if(prism){
        float ds=dispersion*1.22;
        [loop]for(int j=0;j<7;j++){
            float nG=1.519+band[j]*ds;
            float3 g0;
            float3 light=trace0(r,nG,env,false,false,g0)*(broad?.12:.28);
            if(sIdx>=0 && !broad && blurActive>.5){
                float2 dir=cone*(((sIdx&1)==0)?float2(.91712082,.39860933):float2(-.39860933,.91712082));
                light+=.36*(traceAp(r,nG,dir,env,g0)+traceAp(r,nG,-dir,env,g0));
            }else{
                float w4=broad?.10:.18;
                float2 d0=cone*float2(.91712082,.39860933), d1=cone*float2(-.39860933,.91712082);
                light+=w4*(traceAp(r,nG,d0,env,g0)+traceAp(r,nG,-d0,env,g0)+traceAp(r,nG,d1,env,g0)+traceAp(r,nG,-d1,env,g0));
                if(broad){
                    [loop]for(int tap=0;tap<8;tap++){
                        float angle=.78539816*tap+.06;
                        light+=.06*traceAp(r,nG,cone*.56*float2(cos(angle),sin(angle)),env,g0);
                    }
                }
            }
            total+=weights[j]*light;
        }
    }else{
        float3 g0;
        total=(broad?.08:.20)*trace0(r,1.519,env,false,false,g0);
        float w8=broad?.055:.10;
        [loop]for(int m=0;m<8;m++){
            float a=.78539816*m+.15;
            total+=w8*traceAp(r,1.519,cone*float2(cos(a),sin(a)),env,g0);
        }
        if(broad){
            [loop]for(int tap=0;tap<8;tap++){
                float angle=.78539816*tap+.54;
                total+=.06*traceAp(r,1.519,cone*.56*float2(cos(angle),sin(angle)),env,g0);
            }
        }
    }
    return total;
}

#include "Corners.hlsli"

float3 ambientHue(float2 p,float2 texel,float2 eye,float2 n,float d){
    float2 center=lerp(p,size*.5,.05)+eye*14.-n*(10.*exp(-d*.07));
    float2 axis=float2(7.,3.5),side=float2(-3.5,7.);
    float3 light=.32*diffuseAt(center,texel)+.17*(
        diffuseAt(center+axis,texel)+diffuseAt(center-axis,texel)+
        diffuseAt(center+side,texel)+diffuseAt(center-side,texel));
    float high=max(light.r,max(light.g,light.b));
    float low=min(light.r,min(light.g,light.b));
    float span=high-low;
    return (light-low)*rcp(high+.35)*min(1.,1.35*smoothstep(0.,.35,span));
}

float poreHash(float2 p){
    float3 a=frac(p.xyx*float3(.1031,.1030,.0973));
    a+=dot(a,a.yzx+33.33);
    return frac((a.x+a.y)*a.z);
}
float oilNoise(float2 p){
    float2 i=floor(p),f=frac(p);
    f=f*f*(3.-2.*f);
    return lerp(lerp(poreHash(i),poreHash(i+float2(1,0)),f.x),
                lerp(poreHash(i+float2(0,1)),poreHash(i+1.),f.x),f.y);
}
float streak(float2 q,float2 a,float2 b,float width){
    float2 ab=b-a;
    return bell(length(q-a-ab*saturate(dot(q-a,ab)/dot(ab,ab)))/width);
}
float2 filmAt(float2 local,float2 tile){
    float2 xy=clamp((local+.5)*tile.x+16.,.5,255.5);
    return oilMap.SampleLevel(smoothSampler,(xy+float2(0,tile.y))/float2(256.,768.),0);
}
float pointerOil(float2 local,float2 motion,float seed,float age,float2 tile,float2 dims){
    float2 shift=float2(27.,63.)*seed;
    float patch=oilNoise(local*.32+shift);
    float pressure=oilNoise(.13*local+shift);
    float2 slipNoise=float2(patch,oilNoise(local*.25-shift))-.5;
    float2 pos=local+slipNoise*min(3.6,.56+.033*dims.y);
    float2 film=filmAt(pos,tile);
    float footprint=lerp(film.x,film.y,.14+.31*patch);
    float thin=saturate(2.9*(film.x-film.y));
    footprint*=1.+.43*thin;
    float2 p=(local+.5)*float2(29.,42.5)/max(dims,1.);
    float2 z=p-float2(8.1,14.6);
    z.x-=.445*(max(0.,z.y)+.27*min(z.y,0.));
    z.x+=.73*sin(.21*z.y)+.28*sin(.56*z.y);
    z.y+=.75*sin(.31*z.x);
    float y=.5*(z.y-sqrt(z.y*z.y+6.))+.17*z.y;
    float arc=sqrt(z.x*z.x+.83*y*y+1.1);
    float2 fork=z-float2(5.1,-3.4);
    float freq=clamp(min(dims.x/29.,dims.y/42.5),.12,2.);
    float phase=freq*(.115*max(0.,z.y-6.)+2.02*arc)+atan2(fork.y,fork.x)+.19*sin(z.y*.41)+.14*sin(z.x*.79);
    float pores=poreHash(floor(local)+shift);
    float ridges=smoothstep(-.86,.93,cos(phase+.3*(patch-.5)));
    float transfer=smoothstep(.02,.52,patch+.31*(pressure-.5)+.26*(pores-.5)+.20*(footprint-.6));
    float amount=footprint*(.17+1.08*ridges+.26*thin)*(.45+.55*transfer)*(.77+.45*pressure+.27*(pores-.5));
    amount+=film.y*(.033+.19*patch*pressure);
    float drift=length(motion);
    if(drift>1.){
        float2 dir=motion/drift;
        float weight=smoothstep(1.,18.,drift);
        float streaks=oilNoise(float2(dot(local,dir)*.09,dot(local,float2(dir.y,-dir.x))*.64)+shift);
        float smear=filmAt(pos-motion*.16,tile).y;
        amount=amount*(1.-.15*weight)+weight*.29*smear*streaks;
    }
    return amount*smoothstep(0.,.021,age)*(1.-smoothstep(.20,.99,age+.16*(.64-pressure)));
}
float3 residue(float3 c,float4 mark,float4 slide,float4 bounds,float2 p,float2 eye,float across,float d,float2 texel){
    [branch]if(mark.w<=0.)return c;
    float2 motion=slide.xy,stamp=p-mark.xy;
    float2 q=stamp-float2(7,10);
    bool pointer=cursorPressure>.5 && slide.z>0.;
    float2 local=stamp-bounds.xy;
    [branch]if(pointer ? any(abs(local-.5*bounds.zw)>.5*bounds.zw+19./max(slide.z,.001)) : any(abs(q)>float2(36,40)))return c;
    float seed=poreHash(mark.xy);
    float amount;
    [branch]if(pointer){
        amount=saturate(pointerOil(local,motion,seed,mark.z,slide.zw,bounds.zw)*mark.w*smoothstep(1.,8.,d));
    }else{
        float angle=.76*(seed-.5)-.29;
        float2 axis=float2(cos(angle),sin(angle));
        float2 u=float2(dot(q,axis),dot(q,float2(-axis.y,axis.x)));
        float2 pos=u/(.91+.12*mark.w);
        float2 key=float2(seed*37.,seed*93.);
        float pressure=oilNoise(pos*.106+key);
        float patch=oilNoise(pos*.278-key);
        float pores=poreHash(floor(q)+mark.xy);
        float radius=length((pos+float2(.10*pos.y,1.))*float2(.045,.035));
        float pad=1.-smoothstep(.42,1.1,radius+.16*(pressure-.5)+.055*(patch-.5));
        float contact=max(streak(stamp,float2(1,2),float2(2,19),5.9),
                          streak(stamp,float2(2,3),float2(17,17),5.5));
        contact=max(contact,streak(stamp,float2(6,14),float2(14,29),4.2));
        float mass=pad*(.58+.5*contact)*(.48+.82*pressure);
        float t=mark.z;
        float life=mark.w*smoothstep(0.,.021,t)*(1.-smoothstep(.18,.99,t+.14*(.68-pressure)))*smoothstep(1.,8.,d);
        float2 z=pos+float2(2.3+1.35*sin(.18*pos.y+seed*4.),2.8+1.35*sin(.15*pos.x));
        z.x+=.46*pos.y*smoothstep(-5.,17.,pos.y)+.7*(pressure-.5);
        float y=.5*(z.y-sqrt(z.y*z.y+11.))+.19*z.y;
        float arc=sqrt(z.x*z.x+y*y*.79+2.);
        float2 fork=z-float2(7.,-4.);
        float theta=atan2(fork.y,fork.x);
        float phase=arc*(2.05+.10*seed)+theta+.24*sin(.23*pos.y)+.36*(patch-.5);
        float ridge=smoothstep(-.46,.82,cos(phase));
        float broken=smoothstep(.10,.50,patch+.28*(pressure-.5)+.25*(pores-.44));
        float oil=mass*(.07+.91*ridge*broken)*(.70+.42*pores);
        float trail=bell((pos.y-12.)/11.)*bell((pos.x-1.+.17*pos.y)/13.);
        float drag=oilNoise(float2(.55*(pos.x+.17*pos.y),.072*pos.y)+key);
        float smear=trail*drag*drag*(.18+.20*pressure);
        float drift=length(motion);
        if(drift>1.){
            float2 direction=motion/drift;
            float2 along=float2(dot(direction,q),dot(float2(-direction.y,direction.x),q));
            float film=oilNoise(along*float2(.06,.79)+key);
            float slipWeight=smoothstep(1.,18.,drift)*smoothstep(-10.,7.,along.x);
            float feather=bell((along.x-drift*.75)/11.)*bell(along.y/11.);
            smear+=slipWeight*feather*(.06+.51*film*film);
            oil*=1.-.52*slipWeight;
        }
        amount=saturate(life*(oil+smear));
    }
    if(amount<.0001)return c;
    float2 uv=(p+.5)/size-.5;
    float panel=across+.29+.09*uv.y+.055*uv.y*uv.y;
    float sweep=bell(panel*6.1)+.78*bell((across-.31)*10.);
    float graze=bell((panel+.018*q.x+.008*q.y)*10.);
    float3 broad=studio(reflect(normalize(float3(uv*.51+eye*.53,-1)),float3(0,0,1)),uv,eye,2.6);
    float highlight=.012+.054*sweep+.032*graze+.026*min(1.,dot(broad,float3(.2126,.7152,.0722)));
    float2 off=normalize(float2(.66+seed,1.))*(3.5+2.5*seed);
    float3 wide=.5*(diffuseAt(p+off,texel)+diffuseAt(p-off,texel));
    float light=dot(c,float3(.2126,.7152,.0722));
    float bright=smoothstep(.19,.48,light);
    float scatter=highlight+cursorPressure*(.021+.026*sweep+.018*graze);
    float3 dirty=lerp(c,wide,.125)*(1.-.205+.042*sweep-.108*cursorPressure*bright)
                +scatter*reflectionGain;
    return lerp(c,dirty,amount);
}

[numthreads(4,8,1)]
void main(uint3 id:SV_DispatchThreadID){
    uint2 pix=id.xy+offsetPx;
    if(any(pix>=uint2(size)))return;
    uint w,h;scene.GetDimensions(w,h);
    float2 texel=1./float2(w,h);
    float2 p=pix,delta=p+.5-size*.5,uv=delta/size;
    float rad=min(cornerRadius,min(size.x,size.y)*.5);
    float2 q=abs(delta)-size*.5+rad;
    float2 v=max(0,q);
    float d=rad-length(v)-min(max(q.x,q.y),0);
    if(d<=-.708){ target[pix]=0u; return; }
    float2 n=sign(delta)*(any(v>0)?normalize(v):(q.x>q.y?float2(1,0):float2(0,1)));
    float2 eye=position*.62+tilt*2.18;
    float facing=dot(n,normalize(float2(-.6,-.8)+eye*.64));
    float across=uv.x+.47*uv.y+eye.x*.7+eye.y*.36;
    float ridge=across+.29+.09*uv.y+.055*uv.y*uv.y;
    float pane=bell(ridge*6.1)*smoothstep(-.2,-.095,ridge)*smoothstep(0,.6,.37-uv.y);
    float acrossBell=bell((across-.31)*12);
    float3 color=0;
    [branch]if(d>=23.){
        bool prism=mode>=1;
        Surface r=surfaceAt(p,n,d,texel,eye,prism?saturate(dispersion):0,false);
        float3 env=studio(reflect(r.incident,r.normal),uv,eye,1.+.65*smoothstep(3.,56.,d));
        env=lerp(.028+pane*.3,env,saturate(exp(-.84*d)+.055*bell((d-7.)/8.)+.24*smoothstep(6.,56.,d)));
        env=(env*lerp(.24,1.,exp(-d*.62))+.67*pane+.08*acrossBell)*reflectionGain;
        float3 dummy;
        bool useIG=blurActive>.5;
        bool pureCenter=useIG && d>=62.;
        if(!prism || dispersion<=0.)color=trace0(r,1.519,env,useIG,pureCenter,dummy);
        else{
            float ds=dispersion*1.22;
            [loop]for(int i=0;i<7;i++)color+=weights[i]*trace0(r,1.519+band[i]*ds,env,useIG,pureCenter,dummy);
        }
    }else{
        int ssCount=(d<8.)?4:1;
        float ssW=(d<8.)?.25:1.;
        [loop]for(int s=0;s<ssCount;s++){
            float st=(d<8.)?((s-1.5)*.25):0.;
            color+=ssW*glassBorder(p+n*st,n,d-st,eye,texel,uv,pane,acrossBell,(d<8.)?s:-1);
        }
    }
    float3 hue=0;
    if(bounce>0.){
        hue=bounce*ambientHue(p,texel,eye,n,d);
        float inner=bell(ridge*5.2);
        float bandLight=exp(-.065*max(0.,d))*(.136+.17*facing*facing);
        color+=reflectionGain*hue*(bandLight+.064*inner+.05*bell((across-.31)*9.))*(1.-saturate(color));
    }
    [branch]if(hasPrints>0.){
        int pCount=(int)hasPrints;
        [loop]for(int j=0;j<pCount;j++)color=residue(color,prints[j],slip[j],rects[j],p,eye,across,d,texel);
    }
    if(protect>0.){
        float innerMask=smoothstep(10.,38.,d);
        float Y=dot(color,float3(.2126,.7152,.0722));
        float compression=rcp(1.+Y*4.2*protect);
        float3 smoke=float3(.92,.97,1.05)*compression;
        color*=lerp(1.,smoke,innerMask*saturate(protect));
    }
    if(d<23.){
        float key=bell((across+.52)*5.8);
        float kick=bell((across-.53)*7);
        float rim=bell((d-.78)*1.55)*(.038+1.55*key+1.18*kick+.32*pow(abs(facing),9));
        float glint=bell((d-1.16)*.86)*bell((across+.476)*24);
        float glow=bell((d-4)*.28)*bell((across+.465)*14);
        float flare=bell((d-1.8)*.65)*bell((across-.56)*38);
        float3 rimTint=1.+1.12*(hue-max(hue.r,max(hue.g,hue.b))*.63);
        [branch] if(d<2.4 && all(q>0.)){
            float3 body=color+reflectionGain*(glint*.84+glow*.18*(1.+hue)+flare*.94);
            float3 radiance=reflectionGain*rimTint*(.038+1.55*key+1.18*kick+.32*pow(abs(facing),9));
            target[pix]=shadeCorner(pix,q,rad,d,body,radiance);
            return;
        }
        color=encode(color+reflectionGain*(rim*rimTint+glint*.84+glow*.18*(1.+hue)+flare*.94));
    }else{
        color=encode(color);
    }
    if(d<.5){
        float alpha=saturate(d+.5);
        uint3 c=round(saturate(color)*alpha*255.);
        target[pix]=((uint)round(255.*alpha)<<24)|(c.x<<16)|(c.y<<8)|c.z;
    }else{
        uint3 c=round(saturate(color)*255.);
        target[pix]=0xff000000u|(c.x<<16)|(c.y<<8)|c.z;
    }
}
