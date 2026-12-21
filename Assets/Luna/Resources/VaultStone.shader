Shader "Luna/VaultStone"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct V { float4 pos:POSITION; float3 normal:NORMAL; float4 tint:COLOR; };
            struct F { float4 pos:SV_POSITION; float3 world:TEXCOORD0; float3 normal:TEXCOORD1; float4 tint:COLOR; float fog:TEXCOORD2; };
            F vert(V v)
            {
                F o;
                o.world=TransformObjectToWorld(v.pos.xyz);
                o.pos=TransformWorldToHClip(o.world);
                o.normal=v.normal;
                o.tint=v.tint;
                o.fog=ComputeFogFactor(o.pos.z);
                return o;
            }
            float hash(float2 p)
            {
                float3 q=frac(p.xyx*.1031);
                q+=dot(q,q.yzx+33.33);
                return frac((q.x+q.y)*q.z);
            }
            float grainField(float2 v)
            {
                float2 p=floor(v), t=frac(v);
                t=t*t*(3-2*t);
                return lerp(lerp(hash(p),hash(p+float2(1,0)),t.x),
                    lerp(hash(p+float2(0,1)),hash(p+1),t.x),t.y);
            }
            float fillet(float x,float thickness)
            {
                float d=max(.003,fwidth(x));
                return 1-smoothstep(thickness,thickness+d,abs(x));
            }
            float3 marble(float2 p)
            {
                float r=length(p);
                float2 tile=(p+float2(0,1.25))/2.5;
                float2 uv=abs(frac(tile)-.5);
                float seam=.5-max(uv.x,uv.y);
                float grain=hash(floor(p*48));
                float vein=sin(p.x*4+sin(p.y*2+sin(p.x*3)))+cos(p.y*2.3);
                float clouds=grainField(p*1.2)+.42*grainField(p*4+.7*vein);
                float3 base=lerp(float3(.027,.046,.102),float3(.116,.177,.257),
                    hash(floor(tile))*.45+.045*vein+.14*grain+.36*clouds);
                base+=smoothstep(.965,1,cos(vein+clouds*5))*.019;
                base*=.79+.21*smoothstep(.013,.078,seam);
                base*=.48+.52*smoothstep(.003,.016,seam);
                base+=fillet(seam-.012,.002)*.035;
                float a=atan2(p.y,p.x+.0001);
                float radial=abs(frac(a*3.819719+.5)-.5);
                float band=1-smoothstep(.43,.47,abs(r-9.6));
                float lane=step(p.x,-9.9)*fillet(abs(p.y)-3.6,.1);
                float ornament=fillet(r-8.96,.048)+fillet(r-10.18,.08)+fillet(r-10.41,.022)+lane;
                ornament+=band*fillet(abs(r-9.6)+radial*.84-.36,.035);
                ornament+=fillet(r-5.6,.027)*.75+fillet(r-5.86,.04)*.5;
                ornament+=fillet(r-3.5-1.85*cos(8*a),.028)*.56;
                base=lerp(base,float3(.61,.355,.11),saturate(ornament)*.86);
                base+=float3(.045,.43,.59)*band*fillet(r-9.6,.07)*fillet(radial,.085);
                base+=float3(.10,.065,.02)*exp(-abs(abs(p.y)-4.9)*.53)*step(p.x,-10);
                // 院内灯火与立柱接触阴影。折叠到最近的扇区，避免逐灯遍历。
                float brazier=length(float2(cos(a-round((a-.261799)/.523599)*.523599-.261799)*r-19,
                    sin(a-round((a-.261799)/.523599)*.523599-.261799)*r));
                float theta=a-round((a-.15708)/.314159)*.314159-.15708;
                float pillar=length(float2(cos(theta)*r-30,sin(theta)*r));
                base+=float3(.43,.155,.028)*exp(-brazier*.61)*(.95+.05*sin(_Time.y*5+r));
                base*=.4+.6*smoothstep(.5,1.45,brazier);
                base*=.45+.55*smoothstep(1,3.3,pillar);
                base+=float3(.018,.043,.08)*exp(-abs(r-9.6));
                float3 eye=normalize(_WorldSpaceCameraPos-float3(p.x,-.244,p.y-7.25));
                float sheen=pow(saturate(dot(eye,normalize(float3(-.91,.38,.1)))),19);
                base+=float3(.22,.13,.078)*sheen*(.21+clouds*.57)*smoothstep(.003,.022,seam);
                base+=float3(.34,.20,.045)*saturate(ornament)*(.25+sheen);
                return base;
            }
            half4 frag(F i):SV_Target
            {
                float3 col;
                if(i.tint.a<.1)
                {
                    col=marble(i.world.xz+float2(0,7.25));
                    Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                    col*=lerp(float3(.39,.48,.68),float3(1.12,1.04,1),sun.shadowAttenuation);
                }
                else
                {
                    float3 eye=normalize(_WorldSpaceCameraPos-i.world);
                    float3 n=normalize(i.normal);
                    if(dot(n,eye)<0) n=-n;
                    float3 dir=normalize(float3(.62,.67,-.4));
                    float light=.24+.77*saturate(dot(dir,n))+.16*saturate(n.y);
                    float2 face=float2(i.world.x+i.world.z*.87,i.world.y);
                    float noise=grainField(face*3.5)*.7+.3*grainField(face*19);
                    float brass=step(.73,i.tint.r);
                    float cloth=step(.65,i.tint.b)*(1-step(.2,i.tint.r));
                    float glint=pow(saturate(dot(n,normalize(dir+eye))),16);
                    float fres=pow(1-saturate(dot(n,eye)),3);
                    col=i.tint.rgb*i.tint.rgb*light*(.73+.45*noise);
                    col+=float3(.23,.37,.53)*(.36*fres+.19*glint);
                    col+=brass*float3(1,.59,.21)*(.13+.65*glint+.43*fres+.09*sin(i.world.y*13));
                    if (cloth>.5)
                    {
                        float r=atan2(i.world.z+7.25,i.world.x)*29.63;
                        float wave=sin(r*7+.35*sin(i.world.y+_Time.y));
                        col*=.82+.26*wave;
                        col+=float3(.08,.38,.52)*fillet(frac(i.world.y*.5+r*.7)-.5,.017)*.23;
                    }
                    if(i.tint.a<.5) col=i.tint.rgb*(.82+.3*light+.14*sin(_Time.y*2+i.world.y*3));
                    // 贴近镜头的装饰柱淡出中轴，保留战斗视野。
                    float2 uv=i.pos.xy/_ScreenParams.xy-.5;
                    clip(distance(i.world,_WorldSpaceCameraPos)-max(4,14-27*length(uv)));
                    if(i.tint.a<.5 && i.tint.b<.3)
                        col*=1.2+.22*sin(_Time.y*7+i.world.x*8+i.world.y*3);
                }
                return half4(MixFog(col,i.fog),1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags {"LightMode"="ShadowCaster"}
            Cull Off ColorMask 0 ZWrite On
            HLSLPROGRAM
            #pragma vertex vertShadow
            #pragma fragment fragShadow
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 vertShadow(float3 position:POSITION):SV_POSITION
            {
                return TransformObjectToHClip(position);
            }
            half4 fragShadow():SV_Target { return 0; }
            ENDHLSL
        }
    }
}