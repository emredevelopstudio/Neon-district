Shader "NeonDistrict/Weather/Glass mask memory"
{
    Properties { _MainTex("Previous water",2D)="black"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            float4 _GlassSize, _BladeNow[2], _BladeBefore[2];
            float _Delta, _Rain, _Clock, _Wiping;
            struct A { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct V { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            V vert(A a) { V o; o.positionCS=TransformObjectToHClip(a.positionOS.xyz); o.uv=a.uv; return o; }
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float cross2(float2 a,float2 b) { return a.x*b.y-a.y*b.x; }
            bool inTriangle(float2 p,float2 a,float2 b,float2 c)
            {
                float area=cross2(b-a,c-a);
                if(abs(area)<1e-7) return false;
                float facing=sign(area);
                return facing*cross2(b-a,p-a)>=0 && facing*cross2(c-b,p-b)>=0 && facing*cross2(a-c,p-c)>=0;
            }
            half4 frag(V i):SV_Target
            {
                float water=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv).r;
                float2 flow=float2(i.uv.x<.5?-.19:.19,-.28);
                float2 upstream=i.uv-flow*_Delta;
                float runoff=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,saturate(upstream)).g*exp(-_Delta*2);
                runoff*=step(0,upstream.x)*step(upstream.x,1)*step(0,upstream.y)*step(upstream.y,1);
                float clock=floor(_Clock*8);
                float noise=hash(floor(i.uv*float2(84,44))+clock*float2(1.73,3.11));
                water=saturate(water+_Delta*(_Rain*(.25+noise*.22)-.055));
                float2 p=i.uv*_GlassSize.xy;
                if(_Wiping>.5)
                {
                    bool wiped=false;
                    float ridge=0;
                    [unroll] for(int n=0;n<2;n++)
                    {
                        float2 a=_BladeNow[n].xy, b=_BladeNow[n].zw;
                        float2 prevA=_BladeBefore[n].xy, prevB=_BladeBefore[n].zw;
                        float2 blade=b-a;
                        float along=saturate(dot(p-a,blade)/max(dot(blade,blade),1e-6));
                        float2 contact=lerp(a,b,along);
                        float2 delta=contact-lerp(prevA,prevB,along);
                        float2 normal=float2(-blade.y,blade.x)*rsqrt(max(dot(blade,blade),1e-6));
                        normal*=sign(dot(normal,delta));
                        wiped=wiped || length(p-contact)<.010 ||
                            inTriangle(p,prevA,prevB,b) || inTriangle(p,prevA,b,a);
                        // Only the leading edge carries the displaced water.
                        float dist=dot(p-contact,normal);
                        if(dist>.010 && dist<.024 && along>0 && along<1)
                        {
                            float bank=1-smoothstep(.003,.008,abs(dist-.016));
                            float2 oldWater=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,saturate((p+normal*.02)/_GlassSize.xy)).rg;
                            ridge=max(ridge,bank*saturate(oldWater.r*.70+oldWater.g*.32)*saturate(length(delta)*85));
                        }
                    }
                    if(wiped) { water=0; runoff=0; }
                    else runoff=max(runoff,ridge);
                }
                return half4(water,runoff,0,1);
            }
            ENDHLSL
        }
    }
}
