Shader "Luna/VaultEmbers"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-100" }
        Pass
        {
            Blend One One
            ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct F {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 col:COLOR;};
            F vert(float4 vertex:POSITION,float2 uv:TEXCOORD0,float4 tint:COLOR)
            {
                F o;
                float3 pos=vertex.xyz-float3(uv,0);
                float size=abs(uv.x);
                float phase=dot(pos,float3(1.7,3.2,4.6));
                float t=_Time.y;
                float fade=1;
                if(size<.3)
                {
                    float u=frac(phase+t*(tint.b<.3?.36:.095));
                    pos.y+=3*u-1;
                    pos.x+=.43*sin(phase+t*1.7);
                    fade=sin(3.14159*u);
                }
                float3 v=UnityObjectToViewPos(pos);
                fade*=smoothstep(3,11,-v.z);
                o.pos=mul(UNITY_MATRIX_P,float4(v+float3(uv,0),1));
                o.uv=uv/size;
                o.col=tint.rgb*fade*(size<.3?1.65:.55)*(.9+.1*sin(t*5+phase));
                return o;
            }
            half4 frag(F i):SV_Target
            {
                float r=dot(i.uv,i.uv);
                return half4(i.col*(exp(-r*6)*.62+exp(-r*40)*.95),0);
            }
            ENDCG
        }
    }
}