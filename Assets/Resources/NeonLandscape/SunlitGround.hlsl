// Daylight reflectance of the six photographed layers, the residual tint below a
// closed canopy and the skylight that still reaches shaded soil. Owned by
// NeonDayLandscape.ApplyGroundGrade: no layer may fall to black in shade.
half4 _NeonDayClover,_NeonDayDry,_NeonDayHumus,_NeonDayMoss,_NeonDayLitter,_NeonDayGravel;
half4 _NeonDayCanopy,_NeonDayBounce;
NeonGroundWeights NeonWeights(float2 p,float3 habitat,float kind)
{
    NeonGroundWeights g;
    float wide=LandNoise(p*.028);
    float patch=LandNoise(p*.19+wide*1.7);
    float vergeMetres=habitat.r*30;
    float2 local=(p-float2(1976,1931))/512;
    float localFade=saturate(min(min(local.x,local.y),min(1-local.x,1-local.y))*80);
    if(localFade>0)
        vergeMetres=lerp(vergeMetres,SAMPLE_TEXTURE2D_LOD(_NeonForestShoulder,sampler_LinearClamp,local,0).r*8-2,localFade);
    float rim=.18+.55*patch+.27*LandNoise(p*1.3);
    float edge=1-smoothstep(rim-.3,rim+.32,vergeMetres);
    float stand=SAMPLE_TEXTURE2D_LOD(_NeonWoodland,sampler_LinearClamp,(p+float2(2110,5110))/10240,0).r;
    float wood=max(stand,smoothstep(.08,.72,habitat.g+(patch-.5)*.18));
    // In the forest the elevated parcel and the native ground use the same
    // mixture along their boundary. A straight polygon edge cannot print through.
    wood=max(wood,localFade*saturate(.80+.19*wide));
    if(kind>1.5)wood=max(wood,(1-localFade)*.86);
    float leaf=lerp(.58,.91,smoothstep(.22,.77,wide*.58+patch*.42));
    float grass=1-edge;
    g.gravel=edge*(.32+.33*patch);
    g.litter=grass*wood*leaf;
    g.moss=grass*wood*(1-leaf)*smoothstep(.18,.8,1-wide*.7+patch*.2)*.91;
    g.humus=grass*wood*(1-leaf)-g.moss+(edge-g.gravel);
    float dry=lerp(.58,.86,smoothstep(.25,.78,wide*.62+patch*.38+edge*.24));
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
        UNITY_BRANCH if(relief>.001h){ \
            slopes+=UnpackNormalScale(SAMPLE_TEXTURE2D_GRAD(name##Normal,sampler_NeonLitter,q,dx*scale,dy*scale),.96h).xy*(weight*relief); \
            finish+=(SAMPLE_TEXTURE2D_GRAD(name##Mask,sampler_NeonLitter,q,dx*scale,dy*scale).ag-half2(.12,.90))*(weight*relief); } }
void NeonGround(NeonGroundWeights g, float distanceMetres,out half3 albedo,out half2 slopes,out half2 finish)
{
    albedo=0;slopes=0;finish=half2(.12,.90);
    half relief=1-smoothstep(26,56,distanceMetres);
    float2 dx=ddx(g.uv),dy=ddy(g.uv);
    NEON_LAYER(_NeonClover,g.clover,.43,1.7,_NeonDayClover.rgb)
    NEON_LAYER(_NeonDry,g.dry,.55,4.3,_NeonDayDry.rgb)
    NEON_LAYER(_NeonHumus,g.humus,.47,7.1,_NeonDayHumus.rgb)
    NEON_LAYER(_NeonMoss,g.moss,.333,12.8,_NeonDayMoss.rgb)
    NEON_LAYER(_NeonLitter,g.litter,.44,2.4,_NeonDayLitter.rgb)
    NEON_LAYER(_NeonGravel,g.gravel,.52,6.3,_NeonDayGravel.rgb)
    // Humus and moss underneath a continuous needle canopy stay slightly deeper
    // than the verge. Sun shadows and contact occlusion provide the actual shade.
    albedo*=lerp(half3(1,1,1),_NeonDayCanopy.rgb,smoothstep(.50,.93,g.litter+g.moss));
}
// Filter the exact same photographic layers to a root-sized footprint.
#define NEON_ROOT(name,weight,scale,offset,tint) \
    UNITY_BRANCH if(weight>.02) colour+=SAMPLE_TEXTURE2D_LOD(name,sampler_NeonLitter,g.uv*scale+offset,6).rgb*tint*weight;
half3 NeonRootColor(NeonGroundWeights g)
{
    half3 colour=0;
    NEON_ROOT(_NeonClover,g.clover,.43,1.7,_NeonDayClover.rgb)
    NEON_ROOT(_NeonDry,g.dry,.55,4.3,_NeonDayDry.rgb)
    NEON_ROOT(_NeonHumus,g.humus,.47,7.1,_NeonDayHumus.rgb)
    NEON_ROOT(_NeonMoss,g.moss,.333,12.8,_NeonDayMoss.rgb)
    NEON_ROOT(_NeonLitter,g.litter,.44,2.4,_NeonDayLitter.rgb)
    NEON_ROOT(_NeonGravel,g.gravel,.52,6.3,_NeonDayGravel.rgb)
    return colour;
}
