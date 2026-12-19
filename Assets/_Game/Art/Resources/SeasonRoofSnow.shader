Shader "CityBuilder/SeasonRoofSnow"
{
    Properties
    {
        _SnowAmount ("Snow coverage", Range(0,1)) = 0
        _SnowMinY ("Minimum world height", Float) = -100000
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-10" "RenderType"="Transparent" }
        Pass
        {
            Name "RoofSnow"
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _SnowAmount;
                float _SnowMinY;
            CBUFFER_END
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half fog : TEXCOORD2;
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                float4 screenPos : TEXCOORD3;
                #endif
            };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(o.positionCS.z);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                o.screenPos = ComputeScreenPos(o.positionCS);
                #endif
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                // Snow adheres to sloped and horizontal upper surfaces, not vertical walls or undersides.
                half slope = smoothstep(.30h,.69h,n.y);
                half heightMask = smoothstep(_SnowMinY,_SnowMinY+.06,i.positionWS.y);
                half alpha = saturate(_SnowAmount) * slope * heightMask * .92h;
                clip(alpha - .003h);
                float4 shadowCoord = TransformWorldToShadowCoord(i.positionWS);
                #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                shadowCoord = i.screenPos;
                #endif
                Light sun = GetMainLight(shadowCoord);
                half3 light = max(half3(.24h,.24h,.24h), SampleSH(n) + sun.color * saturate(dot(n,sun.direction)) * sun.shadowAttenuation);
                half grain = .97h + .03h * sin(i.positionWS.x*37.0 + i.positionWS.z*23.0);
                half3 snow = min(half3(1,1,1), half3(.88h,.93h,.98h) * grain * light);
                return half4(MixFog(snow,i.fog),alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
