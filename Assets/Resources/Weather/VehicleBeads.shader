Shader "NeonDistrict/Weather/Surface attached water beads"
{
    Properties { _WaterAmount("Surface water",Range(0,1))=0 _Rain("Rain",Range(0,1))=0 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+25" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _WaterAmount,_Rain;
            CBUFFER_END
            struct A { float4 positionOS:POSITION; float3 normalOS:NORMAL; float2 uv:TEXCOORD0; float3 variation:TEXCOORD1; };
            struct V { float4 positionCS:SV_POSITION; float3 world:TEXCOORD0; half3 normal:TEXCOORD1; float2 uv:TEXCOORD2; float3 variation:TEXCOORD3; half fog:TEXCOORD4; };
            V vert(A a)
            {
                V o;o.world=TransformObjectToWorld(a.positionOS.xyz);o.positionCS=TransformWorldToHClip(o.world);
                o.normal=TransformObjectToWorldNormal(a.normalOS);o.uv=a.uv;o.variation=a.variation;o.fog=ComputeFogFactor(o.positionCS.z);return o;
            }
            half4 frag(V i):SV_Target
            {
                float2 q=i.uv*2-1;
                float seed=i.variation.x;
                // Capillary beads remain pinned; larger teardrops gather and creep down their patch.
                q.y+=(i.variation.y>1.5?sin(_Time.y*(.45+seed)+seed*30)*.22:0);
                float radius=length(q),aa=max(fwidth(radius),.025);
                float bead=1-smoothstep(.94-aa,.94+aa,radius);clip(bead-.01);
                float visible=smoothstep(seed*.45,seed*.45+.25,_WaterAmount);
                half3 view=GetWorldSpaceNormalizeViewDir(i.world);
                half3 baseNormal=normalize(i.normal);
                if(i.variation.z<.5 && dot(baseNormal,view)<-.03) discard;
                if(dot(baseNormal,view)<0)baseNormal=-baseNormal;
                half3 tangent=normalize(cross(abs(baseNormal.y)>.95?half3(0,0,1):half3(0,1,0),baseNormal));
                half3 bitangent=cross(baseNormal,tangent);
                half3 normal=normalize(baseNormal*sqrt(saturate(1-dot(q,q)*.7))+tangent*q.x*.65+bitangent*q.y*.65);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 halfway=SafeNormalize(sun.direction+view);
                half glint=pow(saturate(dot(normal,halfway)),90)*sun.shadowAttenuation;
                half rim=exp(-abs(radius-.78)*15);
                half3 environment=GlossyEnvironmentReflection(reflect(-view,normal),i.world,.08h,1,GetNormalizedScreenSpaceUV(i.positionCS));
                half3 colour=environment*.55+sun.color*glint*1.6+half3(.12,.16,.19)*rim;
                half alpha=(.035+rim*.24+glint*.65)*bead*visible;
                return half4(MixFog(colour,i.fog),alpha);
            }
            ENDHLSL
        }
    }
}
