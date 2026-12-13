Shader "NeonDistrict/MapFacade/Distant windows"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+3" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/EntityLighting.hlsl"
            #include "MapFacadeWindowPane.hlsl"

            float _NeonOutdoorNight, _NeonWeatherRain, _NeonPremiumSurfaces;
            float PaneSeed(float3 p){p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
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
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half3 ray = reflect(-view, normalize(input.normalWS));
                half sky = saturate(.5 + ray.y * 2);
                half3 cool = lerp(half3(.022,.034,.038), half3(.13,.19,.23), sky);
                cool *= lerp(.86, 1.12, input.style.x) * lerp(.88, 1.08, uv.y);
                cool *= lerp(1, .73, _NeonWeatherRain);
                float3 px=ddx(input.positionWS),py=ddy(input.positionWS);
                float2 ux=ddx(input.uv),uy=ddy(input.uv);
                float det=ux.x*uy.y-ux.y*uy.x;
                float inv=(det>=0?1:-1)/max(abs(det),1e-10);
                float3 u=(px*uy.y-py*ux.y)*inv,v=(py*ux.x-px*uy.x)*inv;
                float3 corner=input.positionWS-u*input.uv.x-v*input.uv.y;
                half seed=PaneSeed(floor(corner*2+.37));
                half lit=step(.44,seed)*_NeonOutdoorNight;
                half facing = saturate(abs(dot(input.normalWS,view)));
                half alongPane = dot(view,u*rsqrt(max(dot(u,u),1e-6)));
                half3 glass = NeonWindowPane(uv,aa,seed,lit,alongPane,facing,cool,_NeonOutdoorNight);
                if (_NeonOutdoorNight < .001h)
                {
                    half4 sampleHDR = SAMPLE_TEXTURECUBE_LOD(unity_SpecCube0, samplerunity_SpecCube0, ray, 1.5);
                    half3 reflection = DecodeHDREnvironment(sampleHDR, unity_SpecCube0_HDR);
                    half parallaxX = uv.x - .11h*alongPane/max(.35h,facing);
                    half width = .08h + frac(seed*19.7h)*.32h;
                    half curtain = 1-smoothstep(width-aa,width+aa,min(parallaxX,1-parallaxX));
                    half folds = .70h+.30h*cos(parallaxX*46);
                    half3 room = lerp(.12h*cool,half3(.18,.15,.12)*folds,curtain);
                    half fresnel = .09h + .70h*pow(1-facing,4);
                    glass = lerp(room, min(reflection,8), fresnel);
                }
                half3 trim = half3(.072,.068,.06) * lerp(1,.43,_NeonOutdoorNight);
                UNITY_BRANCH if (_NeonPremiumSurfaces > .5 && _NeonOutdoorNight > .5)
                {
                    half bevel = 1 - smoothstep(aa, aa * 3 + .018, abs(edge-.052));
                    half grazing = 1-facing;
                    glass += half3(.04,.084,.13) * grazing * grazing * (1-lit);
                    trim += half3(.072,.088,.105) * bevel * saturate(.25+sky);
                }
                return half4(MixFog(lerp(glass, trim, frame), input.fog), 1);
            }
            ENDHLSL
        }
    }
}
