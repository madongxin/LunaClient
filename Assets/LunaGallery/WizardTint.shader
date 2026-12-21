Shader "Luna/Gallery/WizardTint"
{
    Properties
    {
        _PolyArtAlbedo("Albedo", 2D) = "white" {}
        _PolyArtMask("Tint Mask", 2D) = "black" {}
        _Hair("Hair", Color) = (1,.5,.1,1)
        _InnerCloth("Inner", Color) = (.25,.35,.6,1)
        _OuterChlothes("Outer", Color) = (.2,.5,.6,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_PolyArtAlbedo); SAMPLER(sampler_PolyArtAlbedo);
            TEXTURE2D(_PolyArtMask); SAMPLER(sampler_PolyArtMask);
            CBUFFER_START(UnityPerMaterial)
                float4 _PolyArtAlbedo_ST, _PolyArtMask_ST;
                half4 _Hair, _InnerCloth, _OuterChlothes;
            CBUFFER_END
            struct Vary { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half3 norm:TEXCOORD1; };
            Vary Vert(float3 pos:POSITION, float3 n:NORMAL, float2 uv:TEXCOORD0)
            {
                Vary o;
                o.pos=TransformObjectToHClip(pos);
                o.norm=TransformObjectToWorldNormal(n);
                o.uv=uv;
                return o;
            }
            half4 Frag(Vary i):SV_Target
            {
                half3 base=SAMPLE_TEXTURE2D(_PolyArtAlbedo,sampler_PolyArtAlbedo,TRANSFORM_TEX(i.uv,_PolyArtAlbedo)).rgb;
                half3 m=SAMPLE_TEXTURE2D(_PolyArtMask,sampler_PolyArtMask,TRANSFORM_TEX(i.uv,_PolyArtMask)).rgb;
                half3 tint=min(m.rrr,_OuterChlothes.rgb)+min(m.ggg,_InnerCloth.rgb)+min(m.bbb,_Hair.rgb);
                base=lerp(base,saturate(base*tint)*2,saturate(m.r+m.g+m.b));
                Light sun=GetMainLight();
                half3 n=normalize(i.norm);
                return half4(base*(SampleSH(n)+sun.color*saturate(dot(n,sun.direction))),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
