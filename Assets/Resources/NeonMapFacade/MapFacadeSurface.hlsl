#ifndef NEON_MAP_FACADE_SURFACE_INCLUDED
#define NEON_MAP_FACADE_SURFACE_INCLUDED
// Uses URP's original UnityPerMaterial CBUFFER without adding per-renderer
// properties. World/UV derivative anchors remain correct after static batching.
float _NeonOutdoorNight, _NeonWeatherWetness, _NeonNightPavementWetness;
TEXTURE2D(_WallDetailMap);SAMPLER(sampler_WallDetailMap);
float _NeonPremiumSurfaces;
TEXTURE2D(_WallDetailNormal);SAMPLER(sampler_WallDetailNormal);
TEXTURE2D(_WallDetailArm);SAMPLER(sampler_WallDetailArm);
void NeonNearWallDetail(float2 uv,float3 positionWS,inout SurfaceData surface)
{
#if defined(_NEON_DETAIL_BRICK) || defined(_NEON_DETAIL_CONCRETE) || defined(_NEON_DETAIL_PLASTER) || defined(_NEON_DETAIL_IRON) || defined(_NEON_DETAIL_PLATE)
    half fade=saturate((65-distance(GetCameraPositionWS(),positionWS))/35);
    UNITY_BRANCH if(fade>.001h)
    {
        float metres=3;
#if defined(_NEON_DETAIL_PLASTER)
        metres=2;
#elif defined(_NEON_DETAIL_IRON)
        metres=2.7;
#elif defined(_NEON_DETAIL_PLATE)
        metres=.5;
#endif
        // Recover the existing metric mesh UV before the original BaseMap
        // texture tiling. Tangent normal basis and all original UVs survive.
        float2 scale=_BaseMap_ST.xy;
        scale=float2(abs(scale.x)<.00001?1:scale.x,abs(scale.y)<.00001?1:scale.y);
        float2 detailUV=(uv-_BaseMap_ST.zw)/scale/metres;
        half3 albedo=SAMPLE_TEXTURE2D(_WallDetailMap,sampler_WallDetailMap,detailUV).rgb;
        half3 coarse=SAMPLE_TEXTURE2D_BIAS(_WallDetailMap,sampler_WallDetailMap,detailUV,1).rgb;
        // Bounded detail-band sharpening fades with the near-wall material.
        albedo+=clamp(albedo-coarse,-.10h,.10h)*.23h;
        half3 normal=UnpackNormalScale(SAMPLE_TEXTURE2D(_WallDetailNormal,sampler_WallDetailNormal,detailUV),lerp(.62h,.82h,_NeonPremiumSurfaces));
        half3 arm=SAMPLE_TEXTURE2D(_WallDetailArm,sampler_WallDetailArm,detailUV).rgb;
        // Bounded additional photographed relief, never replacement of the
        // original PBR textures, source normal maps or material scalar fields.
        half luma=max(.12h,dot(albedo,half3(.2126h,.7152h,.0722h)));
        half3 modulation=clamp(albedo/luma,.55h,1.5h)*lerp(.70h,1.26h,saturate(luma*1.5h));
        surface.albedo*=lerp(half3(1,1,1),modulation,.6h*fade);
        surface.normalTS=normalize(half3(surface.normalTS.xy+normal.xy*fade,surface.normalTS.z*lerp(1,normal.z,fade)));
        surface.occlusion*=lerp(1,arm.r,.65h*fade);
        surface.smoothness=lerp(surface.smoothness,saturate((1-arm.g-.5h)*(1+.32h*_NeonPremiumSurfaces)+.5h),lerp(.22h,.42h,_NeonPremiumSurfaces)*fade);
        if (_NeonOutdoorNight < .001h)
        {
            // Retain the scanned aggregate in grazing sunlight and bound the roughness extremes.
            surface.normalTS = normalize(half3(surface.normalTS.xy * (1 + .20h*fade), surface.normalTS.z));
            surface.smoothness = saturate(surface.smoothness + (.5h-arm.g)*.15h*fade);
        }
        surface.metallic=lerp(surface.metallic,arm.b,.14h*fade);
    }
#endif
}

float NeonPaneHash(float3 p){p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
void NeonMapFacadeSurface(float2 uv,float3 positionWS,half3 geometricNormal,out SurfaceData surface)
{
    InitializeStandardLitSurfaceData(uv,surface);
    NeonNearWallDetail(uv,positionWS,surface);
#if defined(_NEON_FACADE_ROOM)
    float3 px=ddx(positionWS),py=ddy(positionWS);
    float2 ux=ddx(uv),uy=ddy(uv);
    float det=ux.x*uy.y-ux.y*uy.x;
    float inv=(det>=0?1:-1)/max(abs(det),1e-10);
    float3 u=(px*uy.y-py*ux.y)*inv,v=(py*ux.x-px*uy.x)*inv;
    float3 corner=positionWS-u*uv.x-v*uv.y;
    half seed=NeonPaneHash(floor(corner*2+.37));
    half occupied=step(.43,seed);
    half3 kelvin=lerp(half3(1.4,.94,.54),half3(.91,1.12,1.35),step(.85,frac(seed*17.71)));
    half night=saturate(_NeonOutdoorNight);
    // Original room textures remain the visible room. Emission is bounded
    // and time-independent; no noise, flicker, extra light or extra sample.
    half3 lit=surface.albedo*kelvin*lerp(1.5,2.25,frac(seed*29.17));
    surface.emission+=lit*occupied*night;
    surface.albedo*=lerp(1,.12+occupied*.18,night);
#else
    // The native building roots sit at their individual foundation elevations.
    // Vertical faces collect splash water; glass and polished trim keep their BRDF.
    half masonry = (1-saturate(abs(geometricNormal.y)*2)) * (1-surface.metallic);
    float height = max(0, positionWS.y - GetObjectToWorldMatrix()._m13);
    float across = dot(positionWS.xz, float2(.815,.579));
    half stripes = saturate(1-abs(frac(across*.73)*2-1)*3.2);
    half drip = stripes*stripes * (1-smoothstep(.05,1.35,frac(height/3.0)*3.0));
    half foot = 1-smoothstep(.08,1.1+.23*stripes,height);
    half damp = foot*masonry*max(_NeonWeatherWetness,_NeonNightPavementWetness);
    surface.albedo *= 1 - masonry*(.24h*foot+.095h*drip) - .20h*damp;
    surface.smoothness = lerp(surface.smoothness,.71h,damp*.76h);
    surface.occlusion *= 1 - masonry*foot*.31h;
    if (_NeonOutdoorNight < .001h)
        surface.albedo *= 1 - masonry*(.13h*foot + .12h*drip);
#endif
    half air=(1-saturate(_NeonOutdoorNight))*smoothstep(145,550,distance(GetCameraPositionWS(),positionWS));
    surface.albedo=lerp(surface.albedo,half3(.36,.43,.53),air*.075h);
    surface.emission+=half3(.006,.009,.013)*air;
}

float NeonWallNoise(float3 p)
{
    float3 i=floor(p), f=frac(p);
    f=f*f*(3.0-2.0*f);
    float2 a=lerp(float2(NeonPaneHash(i),NeonPaneHash(i+float3(0,0,1))),
                  float2(NeonPaneHash(i+float3(1,0,0)),NeonPaneHash(i+float3(1,0,1))),f.x);
    i.y+=1;
    float2 b=lerp(float2(NeonPaneHash(i),NeonPaneHash(i+float3(0,0,1))),
                  float2(NeonPaneHash(i+float3(1,0,0)),NeonPaneHash(i+float3(1,0,1))),f.x);
    return lerp(lerp(a.x,a.y,f.z),lerp(b.x,b.y,f.z),f.y);
}

void NeonScannedFacade(float2 uv,float3 p,half3 geometricNormal,half4 tangent,out SurfaceData surface)
{
    NeonMapFacadeSurface(uv,p,geometricNormal,surface);
    half day=1-saturate(_NeonOutdoorNight);
    UNITY_BRANCH if (day > .001h)
    {
        half3 n=normalize(geometricNormal);
        half3 t=normalize(tangent.xyz - n*dot(tangent.xyz,n));
        half3 b=cross(n,t)*tangent.w;
        half3 across=normalize(cross(abs(n.y)<.92h ? half3(0,1,0) : half3(0,0,1),n));
        half3 up=cross(n,across);
        // The ordinary Lit detail slot provides each photograph's measured UV
        // scale in UnityPerMaterial and keeps the SRP batcher layout identical.
        float2 scanUV=float2(dot(p,across),dot(p,up))*_DetailAlbedoMap_ST.xy;
        half3 scan=SAMPLE_TEXTURE2D(_DetailAlbedoMap,sampler_DetailAlbedoMap,scanUV).rgb;
        half3 arm=SAMPLE_TEXTURE2D(_WallDetailArm,sampler_DetailAlbedoMap,scanUV).rgb;
        half3 relief=UnpackNormalScale(SAMPLE_TEXTURE2D(_WallDetailNormal,sampler_DetailAlbedoMap,scanUV),.85h);
        half3 nw=normalize(relief.x*across + relief.y*up + relief.z*n);
        float broad=NeonWallNoise(p*.082), streak=NeonWallNoise(p*float3(.9,.12,.9));
        float bottom=1-smoothstep(.12,.9+.55*streak,p.y-unity_RendererBounds_Min.y);
        float top=1-smoothstep(.03,.24+.72*streak,unity_RendererBounds_Max.y-p.y);
        half dirt=(1-abs(n.y))*saturate(.46*bottom+.32*top+.23*broad+.12*streak);
        half3 base=scan*lerp(half3(.90,.93,.96),half3(1.08,1.035,.98),broad);
        surface.albedo=lerp(surface.albedo,base*(1-.29h*dirt),day);
        surface.normalTS=normalize(lerp(surface.normalTS,half3(dot(nw,t),dot(nw,b),dot(nw,n)),day));
        surface.occlusion=lerp(surface.occlusion,lerp(1,arm.r,.90h)*(1-.10h*dirt),day);
        surface.metallic=lerp(surface.metallic,arm.b,day);
        surface.smoothness=lerp(surface.smoothness,1-clamp(arm.g+.085h*(broad-.5h)+.07h*dirt,.12h,.98h),day);
    }
}
#endif
