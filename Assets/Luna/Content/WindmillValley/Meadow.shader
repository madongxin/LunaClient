Shader "Luna/Windmill Valley/Ground"
{
    Properties
    {
        _Grass("Meadow",2D)="white"{}
        _Dirt("Packed earth",2D)="white"{}
        _Soil("Woodland",2D)="white"{}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry+5" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Grass); SAMPLER(sampler_Grass);
            TEXTURE2D(_Dirt); SAMPLER(sampler_Dirt);
            TEXTURE2D(_Soil); SAMPLER(sampler_Soil);
            struct Input { float4 position:POSITION; float3 normal:NORMAL; half4 color:COLOR; };
            struct Vary { float4 clipPos:SV_POSITION; float3 world:TEXCOORD0; half4 masks:COLOR; half3 normal:TEXCOORD1; half fog:TEXCOORD2; };
            Vary Vert(Input v)
            {
                Vary o;
                o.world = TransformObjectToWorld(v.position.xyz);
                o.clipPos = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.masks = v.color;
                o.fog = ComputeFogFactor(o.clipPos.z);
                return o;
            }
            half4 Frag(Vary i):SV_Target
            {
                float2 p=i.world.xz;
                half3 grass = SAMPLE_TEXTURE2D(_Grass,sampler_Grass,p*.19).rgb;
                half3 coarse = SAMPLE_TEXTURE2D(_Grass,sampler_Grass,p*.051).rgb;
                half3 mud = SAMPLE_TEXTURE2D(_Dirt,sampler_Dirt,p*.19).rgb;
                half3 soil = SAMPLE_TEXTURE2D(_Soil,sampler_Soil,p*.24).rgb;
                clip(i.masks.a + (coarse.g-.19)*.62 - .19);
                half road = smoothstep(.18,.79,i.masks.r+(mud.g-.16)*.68);
                half3 turf = lerp(grass,coarse,.26)*lerp(half3(.99,.81,.67),half3(1.82,1,.91),i.masks.b);
                turf*=lerp(.85,1.13,smoothstep(.13,.59,coarse.g));
                turf=lerp(turf,soil*half3(1.12,.84,.56), i.masks.g);
                float beds=smoothstep(171.9,173.45,p.x)*(1-smoothstep(178.95,180.45,p.x))*smoothstep(236.5,237.5,p.y)*(1-smoothstep(242.3,243.4,p.y));
                half furrow=sin((p.y-.21*p.x+.08*sin(p.x*2))*10.4);
                turf=lerp(turf,(mud*half3(.98,.89,.66)+half3(.045,.022,.009))*(.86+.20*furrow),beds);
                half3 albedo=lerp(turf,mud*half3(1.52,1.59,1.29)+half3(.093,.057,.029),road);
                half3 n=normalize(i.normal);
                Light sun=GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 light=SampleSH(n)+sun.color*(saturate(dot(n,sun.direction))*.64*sun.shadowAttenuation);
                return half4(MixFog(albedo*light,i.fog),1);
            }
            ENDHLSL
        }
    }
}
