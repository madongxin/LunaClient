Shader "Luna/VaultWarning"
{
    SubShader
    {
        Tags { "Queue"="Transparent+140" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct V { float4 pos:SV_POSITION; float2 p:TEXCOORD0; };
            V vert(float4 pos:POSITION)
            {
                V o;
                o.pos=UnityObjectToClipPos(pos);
                o.p=pos.xz;
                return o;
            }
            half4 frag(V i):SV_Target
            {
                float r=length(i.p);
                float a=atan2(i.p.y,i.p.x+.00001);
                float pulse=.5+.5*sin(_Time.y*10);
                float angle=abs(frac(a*1.90986+.5)-.5);
                float arrow=step(abs(r-.76-angle*.55),.026)*step(angle,.22);
                float hot=max(arrow,step(abs(r-.951),.012));
                float edge=smoothstep(.87,.93,r);
                float3 rgb=lerp(float3(.84,.017,.018),float3(1,.12,.025),pulse);
                rgb=lerp(rgb,float3(1,.78,.32),hot);
                return half4(rgb,saturate(.19+pulse*.085+edge*.7+hot));
            }
            ENDCG
        }
    }
}