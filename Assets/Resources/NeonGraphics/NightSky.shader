Shader "NeonDistrict/Night Sky"
{
    Properties
    {
        _HorizonColor("Fog horizon", Color) = (.183,.228,.312,1)
        _ZenithColor("Night zenith", Color) = (.130,.177,.268,1)
        _Exposure("Transition exposure", Float) = 1
        [NoScaleOffset] _CloudPanorama("Cloud structure", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _HorizonColor, _ZenithColor;
                half _Exposure;
            CBUFFER_END
            TEXTURE2D(_CloudPanorama); SAMPLER(sampler_CloudPanorama);
            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };
            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.direction = positionOS;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 d=normalize(i.direction);
                half elevation=d.y;
                float2 uv=float2(.5-atan2(d.z,d.x)/6.2831853+.069444,1-acos(clamp(d.y,-1,1))/3.14159265);
                half3 radiance=SAMPLE_TEXTURE2D_LOD(_CloudPanorama,sampler_CloudPanorama,uv,3).rgb;
                half clouds=smoothstep(.18h,.94h,dot(radiance,half3(.21,.72,.07)));
                half blend = smoothstep(0.0h, .48h, elevation);
                return half4(lerp(_HorizonColor.rgb, _ZenithColor.rgb * lerp(.71h,1.19h,clouds), blend) * _Exposure, 1);
            }
            ENDHLSL
        }
    }
}
