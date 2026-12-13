#ifndef NEON_LANDSCAPE_DAY_INCLUDED
#define NEON_LANDSCAPE_DAY_INCLUDED

float _NeonLandDay;
TEXTURE2D(_NeonHabitat);
TEXTURE2D(_NeonWoodland);
TEXTURE2D(_NeonForestShoulder);
#define NEON_SCAN(name) TEXTURE2D(name); TEXTURE2D(name##Normal); TEXTURE2D(name##Mask)
NEON_SCAN(_NeonClover);
NEON_SCAN(_NeonDry);
NEON_SCAN(_NeonHumus);
NEON_SCAN(_NeonMoss);
NEON_SCAN(_NeonLitter);
NEON_SCAN(_NeonGravel);
SAMPLER(sampler_NeonLitter);

float3 NeonHabitat(float2 xz)
{
    float2 uv=(xz+float2(2110,5110))/10240;
    return SAMPLE_TEXTURE2D_LOD(_NeonHabitat,sampler_LinearClamp,uv,0).rgb;
}
float LandNoise(float2 p)
{
    float2 cell=floor(p),f=frac(p);
    f=f*f*(3-2*f);
    float4 d=dot(cell,float2(127.1,311.7))+float4(0,127.1,311.7,438.8);
    float4 n=frac(sin(d)*43758.5453);
    return lerp(lerp(n.x,n.y,f.x),lerp(n.z,n.w,f.x),f.y);
}
struct NeonGroundWeights { float clover,dry,humus,moss,litter,gravel; float2 uv; };
#if defined(NEON_LOCAL_DAY)
#include "Assets/Resources/NeonLandscape/SunlitGround.hlsl"
#else
NeonGroundWeights NeonWeights(float2 p,float3 habitat,float kind)
{
    NeonGroundWeights g;
    float wide=LandNoise(p*.028);
    float patch=LandNoise(p*.19+wide*1.7);
    float edge=1-smoothstep(.01,.15+patch*.14, habitat.r);
    float wood=smoothstep(.04,.65,habitat.g+(patch-.5)*.15);
    if(kind>.5 && kind<1.5) edge=max(edge,.78+.17*wide);
    if(kind>1.5) { wood=max(wood,.91); edge*=.18; }
    float leaf=kind>1.5 && kind<2.5?.95:lerp(.26,.88,smoothstep(.22,.77,wide*.58+patch*.42));
    float grass=1-edge;
    g.gravel=edge*(.65+.20*patch);
    g.litter=grass*wood*leaf;
    g.moss=grass*wood*(1-leaf)*smoothstep(.18,.8,1-wide*.7+patch*.2)*.91;
    g.humus=grass*wood*(1-leaf)-g.moss+(edge-g.gravel);
    float dry=lerp(.28,.91,smoothstep(.25,.78,wide*.62+patch*.38+edge*.24));
    g.dry=grass*(1-wood)*dry;
    g.clover=grass*(1-wood)*(1-dry);
    // Slow continuous domain warp breaks repeated scan features without seams.
    g.uv=float2(dot(p,float2(.891,.454)),dot(p,float2(-.454,.891))) + float2(wide*1.4,patch*.32);
    return g;
}
#define NEON_LAYER(name,weight,scale,offset,tint) \
    UNITY_BRANCH if(weight>.003) { \
        float2 q=g.uv*scale+offset; \
        half3 rgb=SAMPLE_TEXTURE2D_GRAD(name,sampler_NeonLitter,q,dx*scale,dy*scale).rgb; \
        albedo+=rgb*tint*weight; \
        slopes+=UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(name##Normal,sampler_NeonLitter,q,dx*scale,dy*scale),.96h).xy*weight; \
        finish+=SAMPLE_TEXTURE2D_GRAD(name##Mask,sampler_NeonLitter,q,dx*scale,dy*scale).ag*weight; }
void NeonGround(NeonGroundWeights g,out half3 albedo,out half2 slopes,out half2 finish)
{
    albedo=0;slopes=0;finish=0;
    float2 dx=ddx(g.uv),dy=ddy(g.uv);
    NEON_LAYER(_NeonClover,g.clover,.43,1.7,half3(.99,.96,.84))
    NEON_LAYER(_NeonDry,g.dry,.55,4.3,half3(.91,.91,.77))
    NEON_LAYER(_NeonHumus,g.humus,.47,7.1,half3(.89,.95,.78))
    NEON_LAYER(_NeonMoss,g.moss,.333,12.8,half3(.94,.98,.85))
    NEON_LAYER(_NeonLitter,g.litter,.44,2.4,half3(.98,.97,.86))
    NEON_LAYER(_NeonGravel,g.gravel,.52,6.3,half3(.79,.76,.68))
}
// The mid/far tuft spans multiple photographic texels. This is the linear-light
// integral of the same six sRGB scans and tints, mixed with the local ground weights.
half3 NeonAverageRoot(NeonGroundWeights g)
{
    return g.clover*half3(0.3204,0.2292,0.0911)
        + g.dry*half3(0.1178,0.1488,0.0272)
        + g.humus*half3(0.1387,0.1052,0.0515)
        + g.moss*half3(0.2807,0.1774,0.0505)
        + g.litter*half3(0.0707,0.0455,0.0159)
        + g.gravel*half3(0.3395,0.3102,0.2398);
}
// Filter the exact same photographic layers to a root-sized footprint.
#define NEON_ROOT(name,weight,scale,offset,tint) \
    UNITY_BRANCH if(weight>.02) colour+=SAMPLE_TEXTURE2D_LOD(name,sampler_NeonLitter,g.uv*scale+offset,6).rgb*tint*weight;
half3 NeonRootColor(NeonGroundWeights g)
{
    half3 colour=0;
    NEON_ROOT(_NeonClover,g.clover,.43,1.7,half3(.99,.96,.84))
    NEON_ROOT(_NeonDry,g.dry,.55,4.3,half3(.91,.91,.77))
    NEON_ROOT(_NeonHumus,g.humus,.47,7.1,half3(.89,.95,.78))
    NEON_ROOT(_NeonMoss,g.moss,.333,12.8,half3(.94,.98,.85))
    NEON_ROOT(_NeonLitter,g.litter,.44,2.4,half3(.98,.97,.86))
    NEON_ROOT(_NeonGravel,g.gravel,.52,6.3,half3(.79,.76,.68))
    return colour;
}
#endif
half3 NeonAerial(half3 colour,float3 ws)
{
    float3 eye=GetCameraPositionWS();
    float d=length(eye-ws);
    float density=exp2(-max(0,(eye.y+ws.y)*.5)*.009);
    half haze=(1-exp2(-max(0,d-100)*.00095*density))*.53h;
    return lerp(colour,unity_FogColor.rgb,haze*_NeonLandDay);
}
#endif
