Shader "NeonDistrict/Weather/Windshield water"
{
    Properties { _DropMask("Water after wiper",2D)="black"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+30" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_DropMask); SAMPLER(sampler_DropMask);
            float4 _GlassSize; float _Clock, _Airflow;
            struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; float3 normalOS:NORMAL; };
            struct V { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; float3 positionWS:TEXCOORD1; float3 normalWS:TEXCOORD2; half fog:TEXCOORD3; };
            V vert(A a)
            {
                V o; o.positionWS=TransformObjectToWorld(a.positionOS.xyz); o.positionCS=TransformWorldToHClip(o.positionWS);
                o.normalWS=TransformObjectToWorldNormal(a.normalOS); o.uv=a.uv; o.fog=ComputeFogFactor(o.positionCS.z); return o;
            }
            float2 hash2(float2 p) { return frac(sin(float2(dot(p,float2(127.1,311.7)),dot(p,float2(269.5,183.3))))*43758.5453); }
            half4 frag(V i):SV_Target
            {
                float2 memory=SAMPLE_TEXTURE2D(_DropMask,sampler_DropMask,i.uv).rg;
                float water=memory.r, runoff=memory.g;
                float edge=smoothstep(0,.025,i.uv.x)*smoothstep(0,.025,1-i.uv.x)*smoothstep(0,.035,i.uv.y)*smoothstep(0,.035,1-i.uv.y);
                float2 p=i.uv*_GlassSize.xy*100;
                float2 id=floor(p), h=hash2(id);
                // New beads appear individually as a cleared patch gets wet again.
                float coverage=smoothstep(.10+h.y*.70,.22+h.y*.70,water);
                float travelling=step(.84,h.x);
                float flow=lerp(.11,-.85,_Airflow);
                float2 q=frac(p)-(.2+h*.6);
                q.y=lerp(q.y,frac(p.y-h.y+_Clock*flow*(.65+h.y)+.5)-.5,travelling);
                q*=float2(1.15,lerp(1.16,.56,travelling));
                float radius=lerp(.065,.27,h.x*h.x)*lerp(.58,1,coverage);
                float2 shape=q/radius;
                float r=length(shape);
                float aa=max(fwidth(r),.04);
                float bead=1-smoothstep(.93-aa,.93+aa,r);
                float rim=exp(-abs(r-.77)*9)*bead;
                half3 normal=normalize(i.normalWS);
                half3 view=GetWorldSpaceNormalizeViewDir(i.positionWS);
                half3 tangent=normalize(cross(half3(0,1,0),normal));
                half3 bitangent=cross(normal,tangent);
                half3 dropNormal=normalize(normal+tangent*shape.x*.8+bitangent*shape.y*.8);
                Light sun=GetMainLight();
                half glint=pow(saturate(dot(dropNormal,SafeNormalize(sun.direction+view))),40);
                half3 sky=SampleSH(dropNormal);
                half3 tint=lerp(half3(.06,.09,.12),sky+half3(.24,.29,.34),rim)+sun.color*glint;
                float2 fineP=mul(float2x2(.956,-.292,.292,.956),i.uv*_GlassSize.xy*167);
                float2 fineH=hash2(floor(fineP)+73);
                float fineR=length((frac(fineP)-(.15+fineH*.7))/lerp(.07,.19,fineH.x));
                float fineBead=1-smoothstep(.7,1,fineR);
                float fineCoverage=smoothstep(.24+fineH.y*.46,.36+fineH.y*.46,water);
                float ridge=saturate(runoff);
                tint=lerp(tint,sky+half3(.20,.25,.28),saturate(ridge+fineBead*.45));
                float alpha=((bead*.16+rim*.29+glint*bead*.45)*coverage+fineBead*fineCoverage*.16+ridge*.24)*edge;
                tint=MixFog(tint,i.fog); return half4(tint,alpha);
            }
            ENDHLSL
        }
    }
}
