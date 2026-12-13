Shader "NeonDistrict/MapFacade/Compact grid windows"
{
 SubShader
 {
  Tags {"RenderPipeline"="UniversalPipeline" "RenderType"="TransparentCutout" "Queue"="Geometry+3"}
  Pass
  {
   Tags {"LightMode"="UniversalForwardOnly"}
   Cull Back ZWrite On
   HLSLPROGRAM
   #pragma target 3.5
   #pragma vertex Vert
   #pragma fragment Frag
   #pragma multi_compile_fog
   #pragma multi_compile_instancing
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   #include "MapFacadeWindowPane.hlsl"
   float _NeonOutdoorNight,_NeonWeatherRain;
   struct Attributes{float4 positionOS:POSITION;float3 normalOS:NORMAL;float2 uv:TEXCOORD0;float4 grid:TEXCOORD1;float4 metrics:TEXCOORD2;UNITY_VERTEX_INPUT_INSTANCE_ID};
   struct Varyings{float4 positionCS:SV_POSITION;float3 positionWS:TEXCOORD0;half3 normalWS:TEXCOORD1;float2 uv:TEXCOORD2;nointerpolation float4 grid:TEXCOORD3;nointerpolation float4 metrics:TEXCOORD4;half fog:TEXCOORD5;UNITY_VERTEX_OUTPUT_STEREO};
   float Seed(float3 p){p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
   Varyings Vert(Attributes a){Varyings o;UNITY_SETUP_INSTANCE_ID(a);UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);o.positionWS=TransformObjectToWorld(a.positionOS.xyz);o.positionCS=TransformWorldToHClip(o.positionWS);o.normalWS=TransformObjectToWorldNormal(a.normalOS);o.uv=a.uv;o.grid=a.grid;o.metrics=a.metrics;o.fog=ComputeFogFactor(o.positionCS.z);return o;}
   half4 Frag(Varyings i):SV_Target
   {
    float2 cell=frac(i.uv*i.grid.xy);
    float2 uv=(cell-float2(.5-i.grid.z*.5,i.metrics.z-i.grid.w*.5))/i.grid.zw;
    float edge=min(min(uv.x,1-uv.x),min(uv.y,1-uv.y));clip(edge);
    float aa=max(fwidth(edge),.003);
    half frame=1-smoothstep(.045-aa,.045+aa,edge)*smoothstep(.013-aa,.013+aa,abs(uv.x-.5))*smoothstep(.018-aa,.018+aa,abs(uv.y-.72));
    half3 normal=normalize(i.normalWS);float3 right=normalize(cross(float3(0,1,0),normal));
    float3 corner=i.positionWS+right*uv.x*i.metrics.x-float3(0,1,0)*uv.y*i.metrics.y;
    half seed=Seed(floor(corner*2+.37));
    float3 center=corner-right*i.metrics.x*.5+float3(0,1,0)*i.metrics.y*.5;
    uint variant=(uint)((int)round(center.x*100)*73856093^(int)round(center.y*100)*19349663^(int)round(center.z*100)*83492791);variant^=variant>>16;
    half3 view=GetWorldSpaceNormalizeViewDir(i.positionWS);
    half sky=saturate(.5+reflect(-view,normal).y*2);
    half3 cool=lerp(half3(.022,.034,.038),half3(.13,.19,.23),sky);
    cool*=lerp(.86,1.12,(variant&255)/255.0)*lerp(.88,1.08,uv.y)*lerp(1,.73,_NeonWeatherRain);
    half lit=step(.44,seed)*_NeonOutdoorNight*(1-i.metrics.w);
    half3 glass=NeonWindowPane(uv,aa,seed,lit,dot(view,-right),abs(dot(normal,view)),cool,_NeonOutdoorNight);
    half3 trim=half3(.072,.068,.06)*lerp(1,.43,_NeonOutdoorNight);
    return half4(MixFog(lerp(glass,trim,frame),i.fog),1);
   }
   ENDHLSL
  }
 }
}
