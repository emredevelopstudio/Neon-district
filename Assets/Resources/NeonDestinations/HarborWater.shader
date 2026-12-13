Shader "NeonDistrict/Harbor Water"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Pass
        {
            Name "Harbor basin"
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 world : TEXCOORD0; half fog : TEXCOORD1; };
            Varyings Vert(Attributes input)
            {
                Varyings o;
                o.world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz;
                float t = _Time.y;
                float2 warp = float2(sin(dot(p, float2(.13, .047)) + t * .21), sin(dot(p, float2(-.053, .115)) - t * .19));
                p += warp * 1.75;
                float slow = cos(dot(p, float2(.71, .28)) + t * .64);
                float crossWave = cos(dot(p, float2(-.48, .97)) - t * .82);
                float fine = cos(dot(p, float2(1.37, -.59)) + t * 1.14);
                float3 n = normalize(float3(.047 * slow + .025 * fine, 1, .041 * crossWave - .017 * fine));
                float3 v = SafeNormalize(_WorldSpaceCameraPos - i.world);
                Light sun = GetMainLight();
                half day = saturate(max(sun.color.r, sun.color.g) * .72 + .10);
                half fresnel = Pow4(1 - saturate(dot(v, n)));
                half sheen = pow(saturate(dot(n, SafeNormalize(v + sun.direction))), 120);
                half3 depth = lerp(half3(.012,.038,.046), half3(.033,.117,.139), day);
                half3 reflected = lerp(half3(.043,.066,.099), half3(.176,.274,.361), day);
                half3 col = lerp(depth, reflected, .18 + fresnel * .69);
                col += (slow + crossWave + fine) * .0026 * day + sun.color * sheen * .32;
                return half4(MixFog(col, i.fog), 1);
            }
            ENDHLSL
        }
    }
}
