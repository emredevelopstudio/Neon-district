// Project-specific 360-degree latitude/longitude sky. The horizontal texture
// coordinate is periodic: derivatives across its wrap must take the short arc.
// Source image, HDR decode, tint, exposure and rotation remain unchanged.
Shader "NeonDistrict/PanoramicSeamless"
{
    Properties
    {
        _Tint ("Tint Color", Color) = (.5,.5,.5,.5)
        [Gamma] _Exposure ("Exposure", Range(0,8)) = 1
        _Rotation ("Rotation", Range(0,360)) = 0
        _DaySolarHaze ("Daylight aureole",Range(0,1))=0
        _DayGrade ("Cloud stops, shoulder start, shoulder strength, saturation", Vector) = (.83,1.15,.105,1)
        _SolarDirection ("Sun in panorama space", Vector) = (.554,.742,-.379,0)
        [NoScaleOffset] _DayCloudLight ("Photographed cloud lighting", 2D) = "gray" {}
        [NoScaleOffset] _HorizonProfiles ("Distant ridge elevations", 2D) = "black" {}
        [NoScaleOffset] _MainTex ("Spherical HDR", 2D) = "grey" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma multi_compile _ NEON_LOCAL_DAY
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex, _DayCloudLight, _HorizonProfiles;
            half4 _MainTex_HDR, _Tint;
            sampler2D _MainLightCookieTexture;
            float4x4 _MainLightWorldToLight;
            float _NeonLandDay;
            half _Exposure;
            float _Rotation;
            float4 _SolarDirection; half _DaySolarHaze; half4 _DayGrade;
            struct Input { float4 position:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 position:SV_POSITION; float3 direction:TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            Varyings Vert(Input input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float sine,cosine;
                sincos(radians(_Rotation),sine,cosine);
                float3 rotated=input.position.xyz;
                rotated.xz=mul(float2x2(cosine,-sine,sine,cosine),rotated.xz);
                output.position=UnityObjectToClipPos(float4(rotated,1));
                output.direction=input.position.xyz;
                return output;
            }
            // Intersect a horizontal sightline with a shell outside the 7 km world.
            // The skyline and nearer forest move relative to the far ridge as the observer travels.
            float2 ShellProfile(float2 bearing, float radius)
            {
                float2 eye = _WorldSpaceCameraPos.xz;
                float projection = dot(eye,bearing);
                float travel = max(1, sqrt(max(1, radius*radius-dot(eye,eye)+projection*projection))-projection);
                float2 shellXZ = eye + travel*bearing;
                return float2(.5-atan2(shellXZ.y,shellXZ.x)/(2*UNITY_PI),travel);
            }

            half4 Frag(Varyings input):SV_Target
            {
                float3 direction=normalize(input.direction);
                float2 uv=float2(.5-atan2(direction.z,direction.x)/(2*UNITY_PI),
                    1-acos(clamp(direction.y,-1,1))/UNITY_PI);
                float2 gradientX=ddx(uv),gradientY=ddy(uv);
                gradientX.x-=round(gradientX.x);
                gradientY.x-=round(gradientY.x);
                half4 encoded=tex2Dgrad(_MainTex,uv,gradientX,gradientY);
                half3 color=DecodeHDR(encoded,_MainTex_HDR)*_Tint.rgb*unity_ColorSpaceDouble.rgb*_Exposure;
                // Single scattering over a long low-elevation path. Preserve cloud structure
                // and the photographed solar disc while softening its HDR shoulder.
                float h=saturate(direction.y);
                half air=.095h*exp2(-h*10.0h);
                half y=dot(color,half3(.2126,.7152,.0722));
                color=lerp(y.xxx,color,.96h*_DayGrade.w);
                color *= lerp(.78h,1.07h,smoothstep(.13h,1.25h,y));
                color=lerp(color,half3(.57h,.52h,.47h),air);
                half cloudEV = tex2Dgrad(_DayCloudLight,float2(uv.x,saturate(uv.y*2-1)),
                    gradientX*float2(1,2),gradientY*float2(1,2)).r*3.8h-1;
                half cloud = smoothstep(.26h,1.5h,cloudEV)*smoothstep(0,.032h,h);
                half3 scatterLight = half3(1.12h,1.02h,.89h)*max(.18h,y)*exp2(min(cloudEV,2.5h)*_DayGrade.x);
                color = lerp(color,scatterLight,.82h*cloud);
                float sunCos=dot(direction,_SolarDirection.xyz);
                half aureole=exp2(-max(0.0,1.0-sunCos)*260.0);
                color+=half3(.48h,.37h,.23h)*aureole;
                // The sky is occluded by solid buildings and alpha-tested branches.
                // Bright gaps around the photographed sun feed the daytime bloom.
                color+=_DaySolarHaze*half3(1.0h,.78h,.47h)*exp2(-max(0.0,1.0-sunCos)*96.0);
                if (direction.y < .24)
                {
                    float horizontal = max(.001,length(direction.xz));
                    float2 bearing = direction.xz/horizontal;
                    float2 far = ShellProfile(bearing,10900);
                    float2 near = ShellProfile(bearing,6800);
                    float2 city = ShellProfile(bearing,5900);
                    float farHeight = tex2Dlod(_HorizonProfiles,float4(far.x,.5,0,0)).r*1080;
                    float nearHeight = tex2Dlod(_HorizonProfiles,float4(near.x,.5,0,0)).g*420;
                    float cityHeight = tex2Dlod(_HorizonProfiles,float4(city.x,.5,0,0)).b*400;
                    float slope = direction.y/horizontal;
                    float eye = _WorldSpaceCameraPos.y;
                    float3 delta = float3((farHeight-eye)/far.y,(nearHeight-eye)/near.y,(cityHeight-eye)/city.y)-slope;
                    float3 mask = smoothstep(-.0008,.0008,delta);
                    half warmth = saturate(dot(bearing,normalize(_SolarDirection.xz))*.5+.5);
                    half3 scatter = lerp(half3(.31,.39,.48),half3(.54,.49,.42),warmth);
                    half3 farRidge=scatter*(.94h+.07h*farHeight/1080);
                    half3 nearRidge=scatter*half3(.61,.72,.73)*(.85h+.17h*nearHeight/420);
                    if (_NeonLandDay>.5)
                    {
                        #if defined(NEON_LOCAL_DAY)
                        float phi=near.x*2*UNITY_PI;
                        float folds=.55*sin(phi*7+.7)+.29*sin(phi*13-1.8)+.16*cos(phi*27);
                        float shoulder=nearHeight*(.90+.22*folds)+40+72*folds;
                        float summit=farHeight*(.96+.12*sin(far.x*2*UNITY_PI*5-.6))+68*folds;
                        float farDepth=(summit-eye)/far.y-slope;
                        float nearDepth=(shoulder-eye)/near.y-slope;
                        mask.xy=float2(smoothstep(-.012,.016,farDepth),smoothstep(-.006,.011,nearDepth));
                        #endif
                        float2 groundXZ=_WorldSpaceCameraPos.xz+bearing*near.y;
                        float3 ridgeWS=float3(groundXZ.x,clamp(eye+slope*near.y,0,nearHeight),groundXZ.y);
                        float2 lightUV=mul(_MainLightWorldToLight,float4(ridgeWS,1)).xy*.5+.5;
                        half transmission=tex2Dlod(_MainLightCookieTexture,float4(frac(lightUV),0,0)).r;
                        // Distant extinction washes out local contrast. The nearer wooded
                        // ridge still catches the very same shadows as the valley floor.
                        half3 woods=lerp(half3(.094,.125,.102),half3(.20,.215,.166),warmth);
                        #if defined(NEON_LOCAL_DAY)
                        half valley=smoothstep(.004,.078,nearDepth);
                        half flank=.5h+.5h*sin(phi*19+nearDepth*47+folds*2.6);
                        nearRidge=lerp(woods*lerp(.85h,1.h,transmission)*lerp(.85h,1.08h,flank),
                            scatter,lerp(.57h,.32h,valley));
                        farRidge=lerp(scatter*.94h,color,.28h+.32h*(1-smoothstep(.003,.065,farDepth)));
                        #else
                        nearRidge=lerp(woods*lerp(.85h,1.h,transmission),scatter,.35h);
                        farRidge=lerp(scatter,farRidge,.55h);
                        #endif
                    }
                    color = lerp(color,farRidge,mask.x);
                    color = lerp(color,nearRidge,mask.y);
                    color = lerp(color,scatter*half3(.61,.64,.68),mask.z*step(3,cityHeight));
                }
                // Preserve coloured highlight gradients in both the sky and its specular capture.
                if (_NeonLandDay>.5) color/=1+_DayGrade.z*max(0,dot(color,half3(.2126,.7152,.0722))-_DayGrade.y);
                return half4(min(color,32.0h),1);
            }
            ENDCG
        }
    }
    Fallback Off
}
