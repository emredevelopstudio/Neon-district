Shader "NeonDistrict/Pool Water"
{
 Properties { _Tint("Water absorption",Color)=(0.025,0.31,0.38,1) _WaveScale("Ripple scale",Float)=1 _WaveSpeed("Ripple speed",Float)=0.7 }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass
  {
   Name "Water" Tags { "LightMode"="UniversalForward" }
   Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile _ _REFLECTION_PROBE_BLENDING
   #pragma multi_compile _ _REFLECTION_PROBE_BOX_PROJECTION
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   CBUFFER_START(UnityPerMaterial)
   half4 _Tint;float _WaveScale,_WaveSpeed;
   CBUFFER_END
   struct Attributes { float4 positionOS:POSITION; };
   struct Varyings { float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0; };
   float Height(float2 p,float t)
   {return .014*sin(p.x*2.6+p.y*1.7+t)+.009*sin(p.x*4.1-p.y*3.3-t*.8);}
   Varyings Vert(Attributes v)
   {
    Varyings o;o.positionWS=TransformObjectToWorld(v.positionOS.xyz);o.positionWS.y+=Height(o.positionWS.xz*_WaveScale,_Time.y*_WaveSpeed);o.positionCS=TransformWorldToHClip(o.positionWS);return o;
   }
   half4 Frag(Varyings i):SV_Target
   {
    float2 p=i.positionWS.xz*_WaveScale;float t=_Time.y*_WaveSpeed;
    float dx=.0364*cos(p.x*2.6+p.y*1.7+t)+.0369*cos(p.x*4.1-p.y*3.3-t*.8);
    float dz=.0238*cos(p.x*2.6+p.y*1.7+t)-.0297*cos(p.x*4.1-p.y*3.3-t*.8);
    dx+=.035*sin(p.y*18+p.x*12+t*2.1);dz+=.035*cos(p.x*16-p.y*13-t*1.6);
    half3 n=normalize(half3(-dx,1,-dz));half3 v=SafeNormalize(GetWorldSpaceViewDir(i.positionWS));
    half fresnel=.025+.975*pow(1-saturate(dot(n,v)),5);
    half3 reflection=GlossyEnvironmentReflection(reflect(-v,n),i.positionWS,.065h,1.0h);
    Light sun=GetMainLight();half sparkle=pow(saturate(dot(n,SafeNormalize(sun.direction+v))),220)*.65;
    half3 water=_Tint.rgb*(.65+.35*saturate(dot(n,sun.direction)));
    half3 color=lerp(water,reflection,saturate(.28+fresnel*.72))+sun.color*sparkle;
    return half4(color,saturate(.30+fresnel*.65));
   }
   ENDHLSL
  }
 }
}
