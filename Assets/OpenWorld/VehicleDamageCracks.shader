Shader "NeonDistrict/CrackedVehicleGlass"
{
    Properties { _Scale ("Crack cells per metre", Float) = 10 }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Scale;
            CBUFFER_END
            struct Output { float4 clip : SV_POSITION; float3 local : TEXCOORD0; float3 normal : TEXCOORD1; };
            Output Vert(float3 position : POSITION, float3 normal : NORMAL)
            {
                Output o;
                o.clip = TransformObjectToHClip(position);
                o.local = position * float3(length(TransformObjectToWorldDir(float3(1,0,0),false)),
                    length(TransformObjectToWorldDir(float3(0,1,0),false)),length(TransformObjectToWorldDir(float3(0,0,1),false)));
                o.normal = normal;
                return o;
            }
            half4 Frag(Output i) : SV_Target
            {
                float3 n = abs(i.normal);
                float2 p = (n.x > n.y && n.x > n.z) ? i.local.yz : ((n.y > n.z) ? i.local.xz : i.local.xy);
                p *= _Scale;
                float nearest = 10, next = 10;
                [unroll] for (int y=-1;y<=1;y++) [unroll] for (int x=-1;x<=1;x++)
                {
                    float2 cell = floor(p) + float2(x,y);
                    float2 jitter = frac(sin(float2(dot(cell,float2(127.1,311.7)),dot(cell,float2(269.5,183.3))))*43758.5453);
                    float2 v = cell + .12 + .76*jitter - p;
                    float d = dot(v,v);
                    next = min(next,max(nearest,d)); nearest=min(nearest,d);
                }
                float gap = next - nearest;
                half crack = 1-smoothstep(.008, .018 + min(.10,fwidth(gap)),gap);
                return half4(lerp(half3(.09,.14,.16),half3(.82,.88,.91),crack),lerp(.29,.94,crack));
            }
            ENDHLSL
        }
    }
}
