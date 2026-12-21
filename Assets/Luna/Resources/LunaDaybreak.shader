Shader "Luna/Daybreak"
{
    Properties { _SunDir ("Sun direction", Vector) = (0.4,0.25,-0.8,0) }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _SunDir;
            struct v2f { float4 vertex : SV_POSITION; float3 ray : TEXCOORD0; };
            v2f vert(float4 v : POSITION)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v);
                o.ray = v.xyz;
                return o;
            }
            float hash21(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.1030,.0973));
                q += dot(q, q.yzx + 33.33);
                return frac((q.x+q.y)*q.z);
            }
            float noise(float2 p)
            {
                float2 i=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                return lerp(lerp(hash21(i),hash21(i+float2(1,0)),f.x),
                    lerp(hash21(i+float2(0,1)),hash21(i+1),f.x),f.y);
            }
            half4 frag(v2f i) : SV_Target
            {
                float3 d=normalize(i.ray);
                float h=saturate(d.y);
                float sun=saturate(dot(d,normalize(_SunDir.xyz)));
                float3 sky=lerp(float3(.64,.51,.57),float3(.12,.32,.65),smoothstep(0,.32,h));
                sky=lerp(sky,float3(.018,.058,.21),smoothstep(.2,.94,h));
                float2 p=d.xz/(h+.095)*float2(2.2,4.2)+_Time.y*float2(.010,.004);
                float f=.53*noise(p)+.27*noise(p*2.13)+.14*noise(p*4.28)+.06*noise(p*8.4);
                float clouds=smoothstep(.48,.71,f)*smoothstep(.025,.19,h);
                sky=lerp(sky,lerp(float3(.51,.57,.82),float3(1,.77,.52),pow(sun,6)),clouds*.75);
                sky+=float3(1,.49,.19)*(.28*pow(sun,12)+.46*pow(sun,170)+1.6*smoothstep(.99945,.99965,sun));
                #ifdef UNITY_COLORSPACE_GAMMA
                    sky=LinearToGammaSpace(sky);
                #endif
                return half4(sky,1);
            }
            ENDCG
        }
    }
}
