Shader "NeonDistrict/TyreSmokeLit"
{
 Properties { _BaseMap("Volume atlas",2D)="white"{} }
 SubShader
 {
  Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
  Pass
  {
   Tags { "LightMode"="UniversalForward" }
   Blend SrcAlpha OneMinusSrcAlpha
   ZWrite Off Cull Off
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_fog
   #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
   #pragma multi_compile_fragment _ _SHADOWS_SOFT
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
   TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
   struct Attributes { float4 positionOS:POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; };
   struct Varyings { float4 positionCS:SV_POSITION; half4 color:COLOR; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; float eye:TEXCOORD2; half fog:TEXCOORD3; };
   Varyings Vert(Attributes v)
   {
    Varyings o; o.world=TransformObjectToWorld(v.positionOS.xyz); o.positionCS=TransformWorldToHClip(o.world);
    o.eye=-TransformWorldToView(o.world).z; o.color=v.color; o.uv=v.uv; o.fog=ComputeFogFactor(o.positionCS.z); return o;
   }
   half4 Frag(Varyings i):SV_Target
   {
    half4 volume=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv);
    half3 viewNormal=volume.rgb*2-1;
    float3 dx=ddx(i.world),dy=ddy(i.world);
    float2 tx=ddx(i.uv),ty=ddy(i.uv);
    float orientation=sign(tx.x*ty.y-tx.y*ty.x);
    float3 tangent=normalize(dx*ty.y-dy*tx.y)*orientation;
    float3 bitangent=normalize(dy*tx.x-dx*ty.x)*orientation;
    half3 normal=normalize(tangent*viewNormal.x+bitangent*viewNormal.y+GetWorldSpaceNormalizeViewDir(i.world)*viewNormal.z);
    Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
    half diffuse=.45+.55*saturate(dot(normal,sun.direction)*.5+.5);
    half3 ambient=max(SampleSH(normal),half3(.06,.065,.075));
    half3 lighting=ambient*.75+sun.color*diffuse*lerp(.5,1,sun.shadowAttenuation)*.62;
    float depth=LinearEyeDepth(SampleSceneDepth(i.positionCS.xy/_ScaledScreenParams.xy),_ZBufferParams);
    half soft=saturate((depth-i.eye)/.35)*saturate((i.eye-.12)/.65);
    half alpha=volume.a*i.color.a*soft;
    return half4(MixFog(i.color.rgb*lighting,i.fog),alpha);
   }
   ENDHLSL
  }
 }
}
