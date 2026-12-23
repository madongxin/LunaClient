Shader "Luna/Windmill Valley/Woodsmoke"
{
    Properties { _MainTex ("Smoke sheet",2D)="white"{} }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            struct Vary {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 tint:COLOR;};
            Vary Vert(float4 pos:POSITION,float2 uv:TEXCOORD0,half4 tint:COLOR)
            {
                Vary o; o.pos=TransformObjectToHClip(pos.xyz); o.uv=uv; o.tint=tint; return o;
            }
            half4 Frag(Vary i):SV_Target
            {
                half4 s=SAMPLE_TEXTURE2D(_MainTex,sampler_MainTex,i.uv);
                float2 cell=float2(frac(i.uv.x*4),i.uv.y)*2-1;
                half opacity=1-smoothstep(.14,1.0,dot(cell,cell));
                return half4(lerp(half3(.58,.54,.49),half3(.96,.89,.78),s.r),s.a*i.tint.a*(.24+.76*opacity));
            }
            ENDHLSL
        }
    }
}
