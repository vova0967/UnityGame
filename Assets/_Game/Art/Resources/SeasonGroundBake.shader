Shader "Hidden/CityBuilder/SeasonGroundBake"
{
    Properties
    {
        _MainTex ("Original ground", 2D) = "white" {}
        _SeasonWeights ("Spring Summer Autumn Winter", Vector) = (1,0,0,0)
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 2.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _SeasonWeights;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float4 source = tex2D(_MainTex, i.uv);
                float3 baseColor = source.rgb;
                #ifndef UNITY_COLORSPACE_GAMMA
                baseColor = LinearToGammaSpace(baseColor);
                #endif
                float lum = dot(baseColor, float3(.299,.587,.114));
                float green = saturate((baseColor.g - max(baseColor.r,baseColor.b)) * 3.5 + .32);
                float3 summer = lerp(baseColor, baseColor * float3(.91,.97,.78), green * .75);
                float3 autumn = lerp(baseColor * float3(1,.83,.66), float3(lum*1.27+.11,lum*.87+.065,lum*.40+.03), green);
                // Periodic detail, so snow remains seamless when the original UVs repeat.
                float2 p = i.uv * 6.28318530718;
                float textureNoise = sin(p.x*19 + p.y*7) * sin(p.y*23-p.x*11) * .013
                                   + sin(p.x*5-p.y*3) * .023;
                float frost = saturate(.91 + textureNoise + (lum-.5)*.11);
                float3 winter = frost * float3(.955,.98,1);
                float3 result = saturate(baseColor*_SeasonWeights.x + summer*_SeasonWeights.y + autumn*_SeasonWeights.z + winter*_SeasonWeights.w);
                #ifndef UNITY_COLORSPACE_GAMMA
                result = GammaToLinearSpace(result);
                #endif
                return fixed4(result, source.a);
            }
            ENDCG
        }
    }
    Fallback Off
}
