Shader "Game/World/MoonDisc"
{
    Properties
    {
        _MoonColor("Moon Color", Color) = (0.74, 0.82, 1, 1)
        _Opacity("Opacity", Range(0, 1)) = 1
        _Intensity("Intensity", Range(0, 4)) = 1.25
        _GlowStrength("Glow Strength", Range(0, 1)) = 0.22
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "HDRenderPipeline"
            "Queue" = "Transparent+50"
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

            float4 _MoonColor;
            float _Opacity;
            float _Intensity;
            float _GlowStrength;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv - 0.5;
                float d = length(p) * 2.0;

                float disc = 1.0 - smoothstep(0.88, 1.0, d);
                float glow = 1.0 - smoothstep(0.65, 1.35, d);
                glow *= _GlowStrength;

                float alpha = saturate((disc + glow) * _Opacity);
                float3 color = _MoonColor.rgb * (_Intensity + glow * 0.6);

                return float4(color, alpha);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
