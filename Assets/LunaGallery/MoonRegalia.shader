Shader "Luna/Gallery/MoonRegalia"
{
    Properties
    {
        _BaseMap("Albedo",2D)="white"{}
        [Normal] _BumpMap("Normal",2D)="bump"{}
        _MetallicGlossMap("Metal",2D)="black"{}
        _MainDye("Cloth",Color)=(.8,.1,.04,1)
        _Thread("Trim",Color)=(1,.68,.19,1)
        _HairDye("Hair",Color)=(.7,.4,.18,1)
        _Part("Part",Float)=0
        _Fringe("Fringe",Float)=0
        _Iris("Iris",Vector)=(0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap); SAMPLER(sampler_MetallicGlossMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _MainDye, _Thread, _HairDye, _Iris;
                half _Part,_Fringe;
            CBUFFER_END
            struct Input {float3 pos:POSITION; float3 n:NORMAL; float4 tan:TANGENT; float2 uv:TEXCOORD0; half4 color:COLOR;};
            struct Output {float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; half3 n:TEXCOORD2; half4 t:TEXCOORD3; half4 color:COLOR;};
            Output Vert(Input i)
            {
                Output o;
                o.color=i.color;
                o.world=TransformObjectToWorld(i.pos);
                o.world.y+=_Fringe;
                o.pos=TransformWorldToHClip(o.world);
                o.n=TransformObjectToWorldNormal(i.n);
                o.t=half4(TransformObjectToWorldDir(i.tan.xyz),i.tan.w*GetOddNegativeScale());
                o.uv=TRANSFORM_TEX(i.uv,_BaseMap);
                return o;
            }
            half4 Frag(Output i):SV_Target
            {
                half3 rgb=SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,i.uv).rgb;
                half3 v=SafeNormalize(GetWorldSpaceViewDir(i.world));
                half3 n=normalize(i.n);
                half3 map=UnpackNormal(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,i.uv));
                n=normalize(n+.47h*(map.x*i.t.xyz+map.y*i.t.w*cross(n,i.t.xyz)));
                half metal=SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_MetallicGlossMap,i.uv).r;
                half l=dot(rgb,half3(.28,.55,.17));
                half hi=max(max(rgb.r,rgb.g),rgb.b);
                half sat=(hi-min(min(rgb.r,rgb.g),rgb.b))/(hi+.001h);
                half shade=clamp(sqrt(l)*1.95h,.06h,1.4h);
                half3 a=rgb;
                half gloss=.1h;
                half edge=.095h;
                // HeadParts 的男脸沿 45 度排布，女脸横置。按各自图集局部坐标着色，转头时眉眼不漂移。
                if(_Part<.5h)
                {
                    float2 atlas=float2(i.uv.x,1-i.uv.y)*960;
                    bool female=_Iris.w<0;
                    float2 tile=atlas-float2(_Iris.w,676);
                    float2 f=female?float2(atlas.y-132.7,atlas.x-534):
                        float2(tile.x+tile.y,tile.y-tile.x)*.70710678;
                    float2 sym=float2(abs(f.x),f.y);
                    float2 eye=(sym-(female?float2(14.1,1.9):float2(20.25,.15)))/
                        (female?float2(4.5,5.9):float2(5.75,5.45));
                    float2 cheek=(sym-(female?float2(17,-5.3):float2(23,-9)))/
                        (female?float2(7.6,4.4):float2(10.4,5.6));
                    float2 nose=(sym-(female?float2(0,-4.8):float2(0,-10.7)))/
                        (female?float2(4.2,3.7):float2(6.4,5.1));
                    half skin=smoothstep(.043h,.245h,l);
                    half3 base=rgb*half3(.9,1.15,1.25)+half3(.09,.077,.08);
                    a=lerp(rgb*half3(.93,.78,.82)+half3(.014,.008,.016),base,skin);
                    a=lerp(a,half3(.99,.19,.19),(female?.32h:.18h)*skin*saturate(1-dot(cheek,cheek)));
                    a=lerp(a,half3(.93,.43,.28),.46h*saturate(1-dot(nose,nose)));
                    // 软化原贴图过黑的鼻尖和眉尾，保留眉弓形状与眼线。
                    float tip=length((sym-(female?float2(0,-5.2):float2(0,-13.7)))/(female?float2(4.8,2.6):float2(7,3.1)));
                    a=lerp(a,half3(.43,.15,.095),.72h*(1-smoothstep(.52,1.04,tip))*(1-skin));
                    float arch=female?8.6:10.8;
                    half brow=smoothstep(arch-2,arch+.4,sym.y)*(1-smoothstep(arch+6,arch+10,sym.y));
                    half3 browTint=half3(.068,.03,.029)+.18h*_HairDye.rgb;
                    a=lerp(a,browTint,brow*(1-skin)*(female?.72h:.36h));
                    // 淡化眉心墨色和嘴角暗线，避免远看眉眼连成一条黑带。
                    float2 inner=(sym-(female?float2(6.8,7.25):float2(11,8.9)))/
                        (female?float2(5,3.1):float2(4.7,3.3));
                    a=lerp(a,half3(.78,.39,.24),saturate(1-dot(inner,inner))*(female?.87h:.46h));
                    if(!female)
                    {
                        float2 mouth=(sym-float2(0,-24.8))/float2(17.8,5.8);
                        half mouthMask=saturate((1-dot(mouth,mouth))*2.5h)*(1-skin);
                        a=lerp(a,half3(.29,.075,.062),mouthMask*.6h);
                    }
                    if(female)
                    {
                        // 收细外侧眉线，眉峰稍微上抬，和原贴图的睫毛留出间隙。
                        float u=saturate((sym.x-5.8)/18.6);
                        float lift=9.72+1.23*sin(PI*u)+1.04*u;
                        half weight=saturate(sin(PI*u)*3.6);
                        half detail=weight*(1-smoothstep(.3,1.38,abs(sym.y-lift)));
                        a=lerp(a,half3(.94,.53,.31),.68*weight*smoothstep(7.18,9.05,sym.y)*(1-smoothstep(10.8,13,sym.y)));
                        a=lerp(a,browTint*.53,detail);
                        float2 lip=float2(sym.x/6.5,(sym.y+12.25-.76*pow(saturate(sym.x/6),2))/1.93);
                        a=lerp(a,half3(.56,.044,.091),.59h*saturate((1-dot(lip,lip))*2.1));
                        float2 gleam=(f-float2(-.45,-13.2))/float2(2.9,.7);
                        a+=half3(.4,.2,.125)*saturate(1-dot(gleam,gleam));
                    }
                    // 外圈保留深色轮廓，上眼睑遮光，下方透出职业色，双眼共用同一入光方向。
                    float radius=length(eye);
                    half iris=1-smoothstep(.77,1.03,radius);
                    half3 ink=half3(.009,.005,.018);
                    half3 jewel=ink+_Iris.rgb*(.085h+.48h*saturate(.22-eye.y));
                    jewel=lerp(jewel,ink,1-smoothstep(.39,.54,length(eye-float2(.05,.13))));
                    float2 h=eye*float2(sign(f.x),1);
                    float d=length(h-float2(-.29,.34));
                    float e=length(h-float2(.32,-.43));
                    jewel+=half3(1,.98,.94)*((1-smoothstep(.13,.33,d))+.64*(1-smoothstep(.04,.19,e)));
                    a=lerp(a,jewel,iris);
                    gloss=.018h;
                    edge=.045h;
                }
                else if(_Part>4.5h)
                {
                    // 按发束方向铺细丝，裙摆用独立的一圈 UV 描金，转身时纹样跟着网格移动。
                    a=i.color.rgb;
                    if(i.uv.x<1.5)
                    {
                        float u=i.uv.x*6.283185;
                        float t=i.uv.y;
                        float wave=u+.05*sin(t*5+u*2);
                        float lines=.12*sin(wave*11)+.085*sin(wave*23)+.052*sin(wave*39);
                        float sheen=saturate(1-abs(t-.34-.066*cos(3*u))*10);
                        a*=.77+lines+.19*sin(PI*t);
                        a+=sheen*.14*(a+.1);
                        gloss=.066h;
                    }
                    else
                    {
                        float2 tile=float2(abs(frac(i.uv.x*24+.5)-.5),i.uv.y);
                        float diamond=abs(tile.y-.71)*3.9+tile.x;
                        float thread=1-smoothstep(.03,.073,abs(diamond-.32));
                        thread=max(thread,1-smoothstep(.008,.023,abs(tile.y-.848)));
                        thread=max(thread,1-smoothstep(.008,.023,abs(tile.y-.234)));
                        a*=.68+.15*sin(PI*tile.y)+.035*sin(i.uv.x*3100);
                        a=lerp(a,_Thread.rgb*.90h,thread*.85h);
                        gloss=.044h+.15h*thread;
                    }
                    edge=.09h;
                }
                else if(_Part<1.5h)
                {
                    a=_HairDye.rgb*(.22h+1.04h*l)+half3(.025,.021,.019)*l;
                    half strand=dot(n,normalize(half3(.14,.78,-.55)));
                    half shine=saturate(1-abs(strand-.75h)*7);
                    a+=shine*shine*(.04h+.115h*_HairDye.rgb);
                    gloss=.095h;
                }
                else
                {
                    half trim=smoothstep(.025h,.17h,rgb.r-rgb.b)*smoothstep(.10h,.45h,rgb.g/(rgb.r+.008h));
                    half3 cloth=lerp(_MainDye.rgb,_Thread.rgb,trim);
                    half3 steel=lerp(half3(.055,.066,.082),half3(.47,.52,.57),saturate(1.5h*l));
                    a=lerp(steel*shade,cloth*shade,saturate(.40h+sat*1.28h));
                    if(_Part>2.5h)
                    {
                        metal=max(metal,.55h);
                        half edging=smoothstep(.55h,.88h,l)*.6h+trim*.65h;
                        a=lerp(steel*shade,_Thread.rgb*max(.52h,shade),saturate(.12h+edging));
                        edge=.26h;
                    }
                    if(_Part>3.5h)
                    {
                        half3 enamel=lerp(_MainDye.rgb,_Thread.rgb,trim);
                        a=lerp(steel*shade,enamel*shade,saturate(sat*1.17h));
                        a+=.035h*_MainDye.rgb;
                    }
                    a=lerp(a,rgb,.035h);
                    gloss=.075h+.34h*metal;
                }
                half3 sun=normalize(half3(-.5,.84,-.65));
                half diffuse=saturate(dot(sun,n)*.57h+.48h);
                half3 key=lerp(half3(.53,.57,.74),half3(1.46,1.34,1.24),diffuse);
                if(_Part<.5h)
                {
                    // 图鉴补光只作用于脸，降低帽檐下和侧光时的冷灰阴影。
                    key=lerp(key,half3(1.07,1.02,1.01),.52h);
                    key+=.072h*saturate(dot(n,v));
                }
                half3 result=a*key;
                half3 hv=normalize(v+sun);
                result+=lerp(half3(1,.9,.78),_Thread.rgb,.25h)*gloss*pow(saturate(dot(n,hv)),32);
                half fres=pow(1-saturate(dot(n,v)),2.7h);
                result+=fres*(_Part<.5h?.32h:1.h)*(edge+smoothstep(.1h,.87h,n.x+.26h*n.y)*.56h)*lerp(half3(.54,.78,1),_Thread.rgb,.40h);
                half peak=max(result.r,max(result.g,result.b));
                if(peak>.56h) result*=(.56h+.43h*(1-exp(-2.32h*(peak-.56h))))/peak;
                return half4(result,1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
