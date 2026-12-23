Shader "Luna/Windmill Valley/Distant mist"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-50" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Off ZWrite Off ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Vary { float4 pos:SV_POSITION; float3 world:TEXCOORD0; };
            Vary Vert(float4 pos:POSITION)
            {
                Vary o;
                o.world=TransformObjectToWorld(pos.xyz);
                o.pos=TransformWorldToHClip(o.world);
                return o;
            }
            half4 Frag(Vary i):SV_Target
            {
                float3 camera=GetCameraPositionWS();
                half elevation=normalize(i.world-camera).y;
                float2 margin=float2(96,80)-abs(camera.xz-float2(176,256));
                half fade=smoothstep(0.,24.,min(margin.x,margin.y));
                half h=smoothstep(.00,.39,elevation);
                half3 tint=lerp(half3(.52,.61,.76),half3(.36,.47,.68),h);
                return half4(tint,.48*(1-h)*fade);
            }
            ENDHLSL
        }
    }
}
