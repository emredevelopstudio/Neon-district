#ifndef NEON_WEATHER_WETNESS
#define NEON_WEATHER_WETNESS
float _NeonWeatherWetness;
float _NeonNightPavementWetness;
float _NeonWeatherRain;
TEXTURECUBE(_NeonWeatherReflection); SAMPLER(sampler_NeonWeatherReflection);
float4 _NeonWeatherReflection_HDR;
float _NeonWeatherReflectionStrength;
half3 NeonWetReflection(float3 normal, float3 view, half smoothness, float2 screenUV)
{
    // Most residual moisture is below the reflection threshold. Only puddles
    // and sufficiently polished patches need the local cubemap fetch.
    UNITY_BRANCH if (smoothness <= .65) return 0;
    half fresnel=.02h+.98h*pow(1-saturate(dot(normal,view)),5);
    half4 encoded=SAMPLE_TEXTURECUBE_LOD(_NeonWeatherReflection,sampler_NeonWeatherReflection,reflect(-view,normal),(1-smoothness)*6);
    return DecodeHDREnvironment(encoded,_NeonWeatherReflection_HDR)*fresnel*
        max(_NeonWeatherWetness, _NeonNightPavementWetness)*_NeonWeatherReflectionStrength*smoothstep(.65,.95,smoothness)*.65h;
}
float NeonWetHash(float2 p) { float3 h=frac(p.xyx*.1031); h+=dot(h,h.yzx+33.33); return frac((h.x+h.y)*h.z); }
float NeonWetNoise(float2 p)
{
    float2 i=floor(p), f=frac(p); f=f*f*(3-2*f);
    return lerp(lerp(NeonWetHash(i),NeonWetHash(i+float2(1,0)),f.x),lerp(NeonWetHash(i+float2(0,1)),NeonWetHash(i+1),f.x),f.y);
}
half NeonApplyWeather(float3 world, float3 geometricNormal, inout half3 albedo, inout half3 normal, inout half smoothness, inout half occlusion)
{
    // Spatially coherent metre-scale depressions continue across streamed cell seams.
    half horizontal=smoothstep(.65,.94,geometricNormal.y);
    half wet=saturate(max(_NeonWeatherWetness, _NeonNightPavementWetness))*horizontal;
    UNITY_BRANCH if(wet>.001)
    {
        float2 p=GetAbsolutePositionWS(world).xz;
        float basin=NeonWetNoise(p*.19)*.72+NeonWetNoise(p*.57)*.28;
        float threshold=lerp(.79,.43,wet);
        half puddle=smoothstep(threshold,threshold+.095,basin)*max(smoothstep(.22,.8,wet), _NeonNightPavementWetness*1.6h*horizontal);
        albedo*=lerp(1,.57,wet);
        smoothness=lerp(smoothness,max(smoothness,.72h),wet);
        smoothness=lerp(smoothness,.965h,puddle);
        // Capillary ripples disturb the water's reflection without distorting dry aggregate.
        half3 waterNormal=half3(0,1,0);
        UNITY_BRANCH if (_NeonWeatherRain > 0)
        {
            float2 wave=sin(p*float2(8.7,10.3)+_Time.y*float2(3.1,-3.8));
            waterNormal=normalize(half3(wave.x*.027*_NeonWeatherRain,1,wave.y*.027*_NeonWeatherRain));
        }
        normal=normalize(lerp(normal,waterNormal,puddle*.94));
        occlusion=lerp(occlusion,1,puddle*.65);
        return puddle;
    }
    return 0;
}
#endif
