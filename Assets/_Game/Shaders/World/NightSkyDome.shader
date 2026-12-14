Shader "Game/World/NightSkyDome"
{
    Properties
    {
        _ZenithColor("Zenith Color", Color) = (0.002, 0.006, 0.018, 1)
        _HorizonColor("Horizon Color", Color) = (0.012, 0.022, 0.04, 1)
        _Opacity("Opacity", Range(0, 1)) = 1
        _HorizonPower("Horizon Power", Range(0.5, 8)) = 1.6
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "HDRenderPipeline"
            "Queue" = "Transparent-200"
            "RenderType" = "Transparent"
        }

        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/SpaceTransforms.hlsl"

            float4 _ZenithColor;
            float4 _HorizonColor;
            float _Opacity;
            float _HorizonPower;

            struct Attributes
            {
                float3 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 directionOS : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.directionOS = normalize(input.positionOS);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float height01 = saturate(input.directionOS.y);
                float zenithBlend = pow(height01, max(0.001, _HorizonPower));
                float3 color = lerp(_HorizonColor.rgb, _ZenithColor.rgb, zenithBlend);

                // Slightly darken the lower hemisphere.
                if (input.directionOS.y < 0.0)
                    color *= 0.70;

                return float4(color, saturate(_Opacity));
            }
            ENDHLSL
        }
    }

    Fallback Off
}
