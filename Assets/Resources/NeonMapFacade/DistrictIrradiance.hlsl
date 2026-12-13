#ifndef NEON_DISTRICT_IRRADIANCE
#define NEON_DISTRICT_IRRADIANCE
TEXTURE2D(_NeonDistrictIrradiance);
TEXTURE2D(_NeonDistrictNightIrradiance);
SAMPLER(sampler_NeonDistrictIrradiance);
float _NeonIrradianceReady;

half3 NeonProbeFace(TEXTURE2D_PARAM(atlas, atlasSampler), float2 xz, float level, float row)
{
    // 33x33 XZ planes, 12 heights across, six directions per district down.
    float2 uv = (float2(floor(level),row)*33 + xz + .5) / float2(396,1188);
    half3 a = SAMPLE_TEXTURE2D_LOD(atlas,atlasSampler,uv,0).rgb;
    uv.x += 1.0/12.0;
    half3 b = SAMPLE_TEXTURE2D_LOD(atlas,atlasSampler,uv,0).rgb;
    return lerp(a*a,b*b,frac(level));
}

half3 NeonAmbientCube(TEXTURE2D_PARAM(atlas,atlasSampler),float2 grid,float level,float3 rows,half3 n)
{
    return NeonProbeFace(TEXTURE2D_ARGS(atlas,atlasSampler),grid,level,rows.x)*n.x*n.x
         + NeonProbeFace(TEXTURE2D_ARGS(atlas,atlasSampler),grid,level,rows.y)*n.y*n.y
         + NeonProbeFace(TEXTURE2D_ARGS(atlas,atlasSampler),grid,level,rows.z)*n.z*n.z;
}

half3 NeonScenarioLight(float2 grid,float level,float3 rows,half3 n,half night)
{
    half3 light=0;
    UNITY_BRANCH if(night<1) light=(1-night)*NeonAmbientCube(TEXTURE2D_ARGS(_NeonDistrictIrradiance,sampler_NeonDistrictIrradiance),grid,level,rows,n);
    UNITY_BRANCH if(night>0) light+=(.125h*night)*NeonAmbientCube(TEXTURE2D_ARGS(_NeonDistrictNightIrradiance,sampler_NeonDistrictIrradiance),grid,level,rows,n);
    return light;
}

half3 NeonDistrictGI(float3 p, half3 n, half3 fallback, half night)
{
    if (_NeonIrradianceReady <= 0) return fallback;
    float site = p.z > 1700 ? 2 : (p.x < -1098 ? 1 : 0);
    float2 centre = site == 2 ? float2(-313,2749) : site == 1 ? float2(-1268,707) : float2(-929,664);
    float2 delta = abs(p.xz-centre);
    float edge=max(delta.x,delta.y);
    float weight = (1-smoothstep(232,256,edge)) * (1-smoothstep(58,66,p.y));
    UNITY_BRANCH if (weight > 0)
    {
        // Bias towards the exterior side to avoid an interpolation path through a wall.
        float3 local=float3(p.x-centre.x,p.y-.15,p.z-centre.y)+n*float3(.75,.5,.75);
        float3 rows = site*6 + float3(0,1,2) + 3*step(n,0);
        half fine=(1-smoothstep(52,64,edge))*(1-smoothstep(29,33,p.y));
        half3 light=0;
        UNITY_BRANCH if (fine>0)
            light=fine*NeonScenarioLight(clamp(local.xz*.25+16,0,32),clamp(local.y/3,0,10.999),rows,n,night);
        UNITY_BRANCH if (fine<1)
            light+=(1-fine)*NeonScenarioLight(clamp(local.xz/16+16,0,32),clamp(local.y/6,0,10.999),rows+18,n,night);
        fallback = lerp(fallback,light,weight*lerp(.80h,.19h,night));
    }
    return fallback;
}
#endif
