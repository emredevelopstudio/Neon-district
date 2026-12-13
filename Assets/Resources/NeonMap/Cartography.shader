Shader "Hidden/NeonDistrict/Cartography"
{
    Properties { _MainTex ("Captured scene", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Overlay" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float4 _MapWorldRect;
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct Output { float4 vertex:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            Output vert(Input v) { Output o; o.vertex=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.color=v.color; return o; }
            half NaturalSurface(half3 linearColor)
            {
                // Detect existing surface colours, preserving the photographed
                // positions. Bright lime roofs remain building footprints.
                half limeRoof=step(.31,linearColor.g)*step(.21,linearColor.r)*(1-step(.075,linearColor.b));
                return step(linearColor.r*.98,linearColor.g)*step(linearColor.b*1.15+.002,linearColor.g)*(1-limeRoof);
            }
            fixed4 frag(Output i):SV_Target
            {
                fixed4 pixel=tex2D(_MainTex,i.uv);
                half3 linearColor=pixel.rgb;
                // IMGUI's final backbuffer pass has no URP colour conversion.
                // Match the source photograph with explicit display encoding.
                #ifndef UNITY_COLORSPACE_GAMMA
                pixel.rgb=LinearToGammaSpace(pixel.rgb);
                #endif
                // A flat 2D cartographic palette. Large cast shadows and grass
                // photograph noise no longer imply an extruded 3D map.
                half natural=NaturalSurface(linearColor);
                half value=dot(pixel.rgb,half3(.2126,.7152,.0722));
                half band=floor(value*6+.5)/6;
                half3 built=lerp(half3(.20,.24,.26),half3(.48,.52,.53),band);
                half3 meadow=half3(.12,.20,.18)+(floor(value*8)/8-.3)*.10;
                half leaves=smoothstep(.055,.13,pixel.g-pixel.r)*smoothstep(.33,.55,pixel.g);
                half3 vegetation=lerp(meadow,half3(.10,.24,.19),leaves*.8);
                half3 colour=lerp(built,vegetation,natural);
                half blue=step(.06,pixel.b-pixel.r)*step(.025,pixel.b-pixel.g)*(1-natural);
                colour=lerp(colour,lerp(half3(.025,.105,.15),half3(.06,.20,.26),value),blue);
                // Fine outlines follow real colour boundaries in the captured
                // roofs/roads/ground; no schematic geometry is added.
                float2 stepUV=_MainTex_TexelSize.xy;
                half boundary=0;
                boundary=max(boundary,abs(natural-NaturalSurface(tex2D(_MainTex,i.uv+float2(stepUV.x,0)).rgb)));
                boundary=max(boundary,abs(natural-NaturalSurface(tex2D(_MainTex,i.uv-float2(stepUV.x,0)).rgb)));
                boundary=max(boundary,abs(natural-NaturalSurface(tex2D(_MainTex,i.uv+float2(0,stepUV.y)).rgb)));
                boundary=max(boundary,abs(natural-NaturalSurface(tex2D(_MainTex,i.uv-float2(0,stepUV.y)).rgb)));
                pixel.rgb=lerp(colour,half3(.055,.09,.10),boundary*.35);
                // The offline photograph already composites transparent leaves
                // over real ground. Alpha here masks empty scene, not foliage.
                pixel.a=saturate(pixel.a*8.0);
                // Suzuka's actual site lies east of the base world. Fade the
                // outer edge of its existing captured ground, not the circuit
                // coordinates, so the site does not end in a hard rectangle.
                float2 world=_MapWorldRect.xy+i.uv*_MapWorldRect.zw;
                float extension=smoothstep(4950.0,5050.0,world.x);
                float siteEdge=min(min(world.y+2410.0,-790.0-world.y),7740.0-world.x);
                float2 offset=(world-float2(6320.0,-1600.0))/float2(1500.0,850.0);
                float rounded=1.0-smoothstep(.65,1.15,length(offset));
                pixel.a*=lerp(1.0,smoothstep(0.0,180.0,siteEdge)*rounded,extension);
                return pixel*i.color;
            }
            ENDCG
        }
    }
}
