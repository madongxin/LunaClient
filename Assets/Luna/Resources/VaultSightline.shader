Shader "Luna/VaultSightline"
{
    Properties
    {
        _Style("Vault skin",Float)=0
        _Charge("Charge",Float)=0
        _ZWrite("Write depth",Float)=0
        _MainTex("Albedo",2D)="white"{}
        _BaseColor("Tint",Color)=(1,1,1,1)
        _EmissionColor("Emission",Color)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" }
        Pass
        {
            ZWrite [_ZWrite]
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST, _BaseColor, _EmissionColor;
            float3 _HeroWorld;
            float _Veil, _Style, _Charge;
            struct F {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 w:TEXCOORD1; float3 n:TEXCOORD2; half4 tint:COLOR;};
            F vert(appdata_full v)
            {
                F o;
                o.tint=v.color; o.pos=UnityObjectToClipPos(v.vertex);
                o.w=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.uv=TRANSFORM_TEX(v.texcoord,_MainTex);
                o.n=UnityObjectToWorldNormal(v.normal);
                return o;
            }
            half4 frag(F i):SV_Target
            {
                float3 eyeRay=normalize(i.w-_WorldSpaceCameraPos);
                float3 pivot=_HeroWorld-_WorldSpaceCameraPos;
                // 将片元沿视线投到主角所在深度。只在前景开柔边窗口，转动镜头时范围随之变化。
                float3 delta=eyeRay*dot(pivot,eyeRay)-pivot;
                float2 axis=float2(dot(delta,UNITY_MATRIX_V[0].xyz),dot(delta,UNITY_MATRIX_V[1].xyz));
                float radius=length(axis/float2(1.02,1.49));
                float front=smoothstep(-.54,.12,dot(_HeroWorld-i.w,eyeRay));
                float window=(1-smoothstep(.82,1.29,radius))*front*_Veil;
                float3 n=normalize(i.n);
                float rim=pow(1-saturate(-dot(n,eyeRay)),3);
                float3 albedo=tex2D(_MainTex,i.uv).rgb*_BaseColor.rgb;
                float3 rgb=albedo*(.49+.8*saturate(dot(n,normalize(float3(-.6,.8,.4)))))+_EmissionColor.rgb;
                // 同一套光照同时用于实体与遮挡窗口，转动镜头时不会切换肤色。
                if (_Style>.5)
                {
                    float3 l=normalize(float3(.62,.76,-.35));
                    float diff=saturate(dot(n,l)*.65+.35);
                    float spec=pow(saturate(dot(n,normalize(l-eyeRay))),32);
                    float3 tex=tex2D(_MainTex,i.uv).rgb;
                    float lum=dot(tex,float3(.27,.60,.13));
                    float3 ice=float3(.13,.77,1.0);
                    float3 hot=float3(1,.32,.045);
                    float3 glow=lerp(ice,hot,_Charge);
                    if (_Style>2.5)
                    {
                        rgb=i.tint.rgb*(.44+.85*diff+spec)+rim*.27;
                        if(i.tint.a<.5) rgb=glow*(.49+.62*diff+rim+_Charge)+spec;
                    }
                    else
                    {
                        float3 skin;
                        if (_Style<1.5)
                        {
                            float gold=smoothstep(.045,.24,tex.r-tex.b);
                            skin=lerp(float3(.075,.155,.32),float3(.93,.51,.13),gold);
                            skin=skin*(.21+lum*2.2)+tex*.21;
                            rgb=skin*(.42+.83*diff)+spec*float3(1,.87,.6)*.88;
                        }
                        else
                        {
                            float blue=saturate(tex.r*2.2-tex.g);
                            skin=lerp(tex,float3(.016,.24,.62)*(.45+tex.r),blue);
                            rgb=skin*(.39+.89*diff)+spec*.67;
                            rgb+=ice*.26*blue*saturate(-n.y+.35);
                        }
                        rgb=rgb*_BaseColor.rgb+_EmissionColor.rgb+glow*(.34*rim+_Charge*(.1+.7*rim));
                    }
                }
                rgb+=rim*float3(.32,.61,.95)*window;
                return half4(rgb,lerp(1,.095+.29*rim,window));
            }
            ENDCG
        }
    }
}