Shader "Luna/Gallery/AstralLight"
{
    SubShader
    {
        Tags {"RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent"}
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct V {float3 pos:POSITION; float3 uv:TEXCOORD0; float4 color:COLOR;};
            float3 _HeadWorld;
            struct F {float4 pos:SV_POSITION; float3 uv:TEXCOORD0; float4 color:COLOR; float2 face:TEXCOORD1;};
            F Vert(V i)
            {
                F o;
                o.pos=TransformObjectToHClip(i.pos);
                o.color=i.color;
                // 把前景光轨投到头部所在深度，沿脸部轮廓渐隐，远端法环不受影响。
                float3 head=TransformWorldToView(_HeadWorld);
                float3 viewPos=TransformWorldToView(TransformObjectToWorld(i.pos));
                o.face=viewPos.xy*(head.z/min(viewPos.z,-.01))-head.xy;
                o.uv=i.uv;
                return o;
            }
            half4 Frag(F i):SV_Target
            {
                half2 p=abs(i.uv.xy);
                half r=length(p);
                half halo=pow(saturate(1-r),2.8h);
                half core=1-smoothstep(.015h,.125h,r);
                if(i.uv.z>.5h)
                {
                    half star=(exp2(-p.x*68)*pow(saturate(1-p.y),3)+exp2(-p.y*68)*pow(saturate(1-p.x),3));
                    halo+=star*1.8h;
                    core=core+star*.52h;
                }
                half visibility=lerp(.085h,1.h,smoothstep(.135,.345,length(i.face)));
                return half4(visibility*(i.color.rgb*(halo+core*.5h)+core*.22h)*i.color.a,0);
            }
            ENDHLSL
        }
    }
}
