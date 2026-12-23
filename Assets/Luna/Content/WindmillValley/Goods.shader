Shader "Luna/Windmill Valley/Farm goods"
{
    Properties
    {
        _BaseColor("Dye",Color)=(1,1,1,1)
        _TintVertex("Vertex colour",Float)=0
        _TextureScale("Fibre scale",Float)=18
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float _TintVertex;
                float _TextureScale;
            CBUFFER_END
            struct Input {float4 v:POSITION;half4 tint:COLOR;float3 n:NORMAL;};
            struct Vary {float4 pos:SV_POSITION;half3 n:TEXCOORD3;half3 col:COLOR;float3 p:TEXCOORD0;float3 local:TEXCOORD1;half fog:TEXCOORD2;};
            Vary Vert(Input i)
            {
                Vary o;
                o.local=i.v.xyz;
                o.p=TransformObjectToWorld(i.v.xyz);
                o.pos=TransformWorldToHClip(o.p);
                o.n=TransformObjectToWorldNormal(i.n);
                o.col=lerp(half3(1,1,1), i.tint.rgb, _TintVertex)*_BaseColor.rgb;
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 Frag(Vary i):SV_Target
            {
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.p));
                half3 n=normalize(i.n);
                float3 f=i.local*_TextureScale;
                float threadPhase=f.y*6.283+sin(f.x*1.1+f.z*.74)*.8;
                float strength=1-smoothstep(.4,3.1,fwidth(threadPhase));
                float pattern=.94+strength*(.074*sin(threadPhase)+.053*sin(threadPhase*3.3+f.z*.4+f.x*.1));
                half3 light=SampleSH(n)*.9+sun.color*(saturate(dot(n,sun.direction))*.62*sun.shadowAttenuation);
                return half4(MixFog(i.col*light*pattern,i.fog),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
