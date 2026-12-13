Shader "Hidden/NeonDistrict/Day Sun Shafts"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Occluded daylight"
            Blend One One ColorMask RGB
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 _NeonShaftDirection;
            struct V { float4 pos:SV_POSITION; float2 disc:TEXCOORD0; float2 sunUV:TEXCOORD1; };
            V Vert(uint id:SV_VertexID)
            {
                const float2 corners[6]={float2(-1,-1),float2(1,-1),float2(1,1),float2(-1,-1),float2(1,1),float2(-1,1)};
                float4 h=TransformWorldToHClip(GetCameraPositionWS()+_NeonShaftDirection.xyz*100);
                float2 centre=h.xy/h.w;
                V o;
                o.disc=corners[id];
                o.pos=float4(centre+o.disc*.86*float2(_ScaledScreenParams.y/_ScaledScreenParams.x,1),0,1);
                o.sunUV=centre*float2(.5,
                #if UNITY_UV_STARTS_AT_TOP
                    -.5
                #else
                    .5
                #endif
                )+.5;
                return o;
            }
            half skyAt(float2 uv)
            {
                float depth=SampleSceneDepth(saturate(uv));
                #if UNITY_REVERSED_Z
                    return step(depth,.000015);
                #else
                    return step(.999985,depth);
                #endif
            }
            half4 Frag(V i):SV_Target
            {
                float r2=dot(i.disc,i.disc);
                clip(1-r2);
                float2 uv=GetNormalizedScreenSpaceUV(i.pos);
                // Only broken silhouettes scatter: uninterrupted sky and solid
                // foreground both have zero variance along the ray.
                half aperture=0;
                [unroll] for (int j=0;j<8;j++)
                    aperture+=skyAt(lerp(uv,i.sunUV,(j+.35)/8.8));
                aperture*=.125h;
                half rays=4*aperture*(1-aperture)*(1-r2)*(1-r2);
                return half4(half3(.185,.133,.065)*rays*_NeonShaftDirection.w,0);
            }
            ENDHLSL
        }
    }
}
