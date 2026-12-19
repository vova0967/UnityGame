Shader "WildTown/Sunvale"
{
    Properties
    {
        [MainColor] _BaseColor("Tint",Color)=(1,1,1,1)
        [HideInInspector] _Cull("Cull",Float)=2
        [HideInInspector] _Cutoff("Cutoff",Float)=0
        [HideInInspector] _BaseMap("White",2D)="white" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "Sunny"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                float4 _BaseMap_ST;
                half _Cutoff;
                half _Cull;
            CBUFFER_END
            half4 _SunvaleCalendar;
            struct V {float4 p:POSITION; half3 n:NORMAL; half4 c:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct O {float4 p:SV_POSITION; float3 wp:TEXCOORD0; half3 c:TEXCOORD1; half4 lightFog:TEXCOORD2;};
            O Vert(V v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                O o;
                o.wp=TransformObjectToWorld(v.p.xyz);
                o.p=TransformWorldToHClip(o.wp);
                half3 n=TransformObjectToWorldNormal(v.n);
                half3 col=v.c.rgb;
                // Alpha identifies broadleaf and evergreen foliage. No lookup map is needed.
                if(v.c.a < .75h)
                {
                    half evergreen=step(.4h,v.c.a);
                    col*=lerp(half3(1,1,1),half3(.90h,.98h,.87h),_SunvaleCalendar.y);
                    half3 autumn=lerp(half3(1.25h,.69h,.24h)*col.g,col*half3(1,.86h,.92h),evergreen);
                    col=lerp(col,autumn,_SunvaleCalendar.z);
                    col=lerp(col,half3(.79h,.90h,.96h)*(.58h+col.g*.44h),_SunvaleCalendar.w*(.52h+.45h*saturate(n.y)));
                }
                #ifndef UNITY_COLORSPACE_GAMMA
                    col=SRGBToLinear(col);
                #endif
                o.c=col*_BaseColor.rgb;
                Light sun=GetMainLight();
                half diffuse=saturate(dot(n,sun.direction));
                o.lightFog=half4(diffuse*sun.color,ComputeFogFactor(o.p.z));
                return o;
            }
            half4 Frag(O i):SV_Target
            {
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                    float4 sc=float4(GetNormalizedScreenSpaceUV(i.p),0,1);
                #else
                    float4 sc=TransformWorldToShadowCoord(i.wp);
                #endif
                half sh=MainLightRealtimeShadow(sc);
                #ifdef UNITY_COLORSPACE_GAMMA
                    half3 light=half3(.73h,.74h,.81h)+.33h*i.lightFog.rgb*sh;
                #else
                    half3 light=half3(.49h,.50h,.62h)+.68h*i.lightFog.rgb*sh;
                #endif
                return half4(MixFog(i.c*light,i.lightFog.w),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }
}
