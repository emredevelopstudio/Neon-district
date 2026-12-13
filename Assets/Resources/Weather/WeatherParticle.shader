Shader "NeonDistrict/Weather/Particle"
{
    Properties { _Shape("Streak / mist / ring", Float) = 1 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+20" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Shape;
            CBUFFER_END
            float4x4 _NeonWeatherCarMatrix;
            float4 _NeonWeatherCabin0, _NeonWeatherCabin1;
            float _NeonWeatherCabinRear;
            int _NeonWeatherCabinCount;
            float4x4 _NeonWeatherCabinMatrices[8];
            float4 _NeonWeatherCabinShapes[8],_NeonWeatherCabinBounds[8],_NeonWeatherCabinCenters[8];
            struct A { float4 positionOS:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
            struct V { float4 positionCS:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; half fog:TEXCOORD1; float3 world:TEXCOORD2; };
            V vert(A a)
            {
                V o; o.positionCS=TransformObjectToHClip(a.positionOS.xyz); o.uv=a.uv;
                o.color=a.color; o.world=TransformObjectToWorld(a.positionOS.xyz); o.fog=ComputeFogFactor(o.positionCS.z); return o;
            }
            bool InsideCabin(float3 p,float4 shape,float4 bounds)
            {
                float height=saturate((p.y-shape.x)/max(.1,shape.z));
                float front=shape.y+shape.w*height+.07;
                return abs(p.x)<bounds.x&&p.z<front&&p.z>bounds.w&&p.y>bounds.y&&p.y<bounds.z;
            }
            half4 frag(V i):SV_Target
            {
                float2 q=i.uv*2-1;
                half alpha;
                if(_Shape>.5 && _Shape<1.5 && _NeonWeatherCabin1.w>.5)
                {
                    float3 p=mul(_NeonWeatherCarMatrix,float4(i.world,1)).xyz;
                    if(InsideCabin(p,_NeonWeatherCabin0,float4(_NeonWeatherCabin1.xyz,_NeonWeatherCabinRear)))discard;
                }
                if(_Shape>.5 && _Shape<1.5)
                {
                    for(int n=0;n<_NeonWeatherCabinCount;n++)
                    {
                        float3 delta=i.world-_NeonWeatherCabinCenters[n].xyz;
                        if(dot(delta,delta)>_NeonWeatherCabinCenters[n].w)continue;
                        float3 p=mul(_NeonWeatherCabinMatrices[n],float4(i.world,1)).xyz;
                        if(InsideCabin(p,_NeonWeatherCabinShapes[n],_NeonWeatherCabinBounds[n]))discard;
                    }
                }
                if(_Shape>.5 && _Shape<1.5)
                {
                    half core = saturate(1-abs(q.x));
                    alpha = core * core * smoothstep(-1,-.64,q.y) * (1-smoothstep(.38,1,q.y));
                }
                else if(_Shape>1.5) alpha=exp(-abs(length(q)-.65)*19)*saturate(1-length(q));
                else alpha=pow(saturate(1-dot(q,q)),2);
                Light sun=GetMainLight();
                half3 light=max(half3(.20,.24,.28),SampleSH(half3(0,1,0))+sun.color*.36);
                half3 colour=MixFog(i.color.rgb*light,i.fog);
                return half4(colour,alpha*i.color.a);
            }
            ENDHLSL
        }
    }
}
