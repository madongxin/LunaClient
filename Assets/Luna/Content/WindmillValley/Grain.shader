Shader "Luna/Windmill Valley/Grain"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct Input { float4 position:POSITION; half4 color:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Vary { float4 clipPos:SV_POSITION; float3 world:TEXCOORD0; half3 tint:COLOR; half fog:TEXCOORD1; };
            Vary Vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Vary o;
                float3 p=TransformObjectToWorld(v.position.xyz);
                float w=sin(dot(p.xz,float2(.82,.42))-_Time.y*2.3)+.32*sin(p.z*3.1+_Time.y*2.6);
                p.xz+=v.color.a*v.color.a*float2(.145,.053)*(w+.4);
                o.world=p;
                o.clipPos=TransformWorldToHClip(p);
                float shade=.84+.16*sin(p.z*.46+sin(p.x*.47)+p.x*.59);
                o.tint=v.color.rgb*half3(.86,.77,.68)*shade*(.98+w*.05);
                o.fog=ComputeFogFactor(o.clipPos.z);
                return o;
            }
            half4 Frag(Vary i):SV_Target
            {
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 lit=SampleSH(half3(0,1,0))*.91 + sun.color*(.53*sun.shadowAttenuation);
                return half4(MixFog(i.tint*lit,i.fog),1);
            }
            ENDHLSL
        }
    }
}
