Shader "Luna/HeroEdge"
{
    Properties { _Pulse ("Pulse", Range(0,1)) = 1 }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZWrite Off Blend SrcAlpha One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half _Pulse;
            struct V { float4 pos:POSITION; float2 uv:TEXCOORD0; half4 tint:COLOR; };
            struct F { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; half4 tint:COLOR; };
            F vert(V v)
            {
                F o;
                o.pos=UnityObjectToClipPos(v.pos);
                o.uv=v.uv;
                o.tint=v.tint;
                return o;
            }
            half4 frag(F i):SV_Target
            {
                half edge=saturate(1-abs(i.uv.y-.78)*5);
                half halo=saturate(i.uv.y*1.9)*(1-smoothstep(.81,1,i.uv.y));
                half head=smoothstep(0,.09,i.uv.x)*smoothstep(0,.69,1-i.uv.x);
                return half4(i.tint.rgb*(.42+.58*halo)+edge*edge*.84,
                             _Pulse*head*(.38*halo+edge*.72)*i.tint.a);
            }
            ENDCG
        }
    }
}
