Shader "NeonDistrict/City/Facade windows"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+3" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _NeonOutdoorNight, _NeonWeatherRain;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float2 style : TEXCOORD1; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float2 style : TEXCOORD3;
                half fog : TEXCOORD4;
            };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.style = input.style;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.uv;
                float edge = min(min(uv.x, 1-uv.x), min(uv.y, 1-uv.y));
                float aa = max(fwidth(edge), .003);
                half opening = smoothstep(.045-aa, .045+aa, edge);
                half mullion = smoothstep(.013-aa, .013+aa, abs(uv.x - .5));
                half transom = smoothstep(.018-aa, .018+aa, abs(uv.y - .72));
                half frame = 1 - opening * mullion * transom;
                half3 ray = reflect(-GetWorldSpaceNormalizeViewDir(input.positionWS), normalize(input.normalWS));
                half sky = saturate(.5 + ray.y * 2);
                half3 cool = lerp(half3(.022,.034,.038), half3(.13,.19,.23), sky);
                cool *= lerp(.86, 1.12, input.style.x) * lerp(.88, 1.08, uv.y);
                cool *= lerp(1, .73, _NeonWeatherRain);
                half3 interior = lerp(half3(.12,.069,.028), half3(.56,.33,.13), uv.y);
                half lit = step(.66, input.style.y) * _NeonOutdoorNight;
                half3 glass = lerp(cool * lerp(1,.28,_NeonOutdoorNight), interior, lit);
                half3 trim = half3(.072,.068,.06) * lerp(1,.43,_NeonOutdoorNight);
                return half4(MixFog(lerp(glass, trim, frame), input.fog), 1);
            }
            ENDHLSL
        }
    }
}
