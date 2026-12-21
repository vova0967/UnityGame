#ifndef GARAGE_TALES_VILLAGE_WET_SURFACE
#define GARAGE_TALES_VILLAGE_WET_SURFACE

// Keep the installed HDRP Lit implementation for maps, decals, alpha, GI and normals.
#define GetSurfaceAndBuiltinData GT_GetDrySurfaceAndBuiltinData
#include "Packages/com.unity.render-pipelines.high-definition/Runtime/Material/Lit/LitData.hlsl"
#undef GetSurfaceAndBuiltinData

// Globals deliberately stay outside Properties and UnityPerMaterial.
// Response: darkening multiplier, smoothness target, mask minimum, mask maximum.
float _WorldWetness;
float4 _GTWetResponse;
float4 _GTToRain;

void GT_ApplyWeather(inout SurfaceData surface)
{
    float moisture = saturate(_WorldWetness);
    if (moisture <= 0.0) return;

    // Use the geometric normal for orientation and the detailed normal for fine
    // variations. Rain wets roofs faster than walls and largely misses undersides.
    float up = surface.geomNormalWS.y;
    float facing = saturate(dot(surface.normalWS, _GTToRain.xyz));
    float exposure = smoothstep(-0.6, 0.05, up) * lerp(0.3, 1.0, facing);
    float wet = moisture * exposure;
    float drySmoothness = saturate(surface.perceptualSmoothness);

    // Porous materials absorb light. Bare metal retains its reflectance.
    float absorb = (1.0 - saturate(surface.metallic)) * (1.0 - 0.45 * drySmoothness);
    surface.baseColor *= lerp(1.0, _GTWetResponse.x, wet * absorb);

    // Preserve roughness variation from the underlying mask. A continuous
    // water film develops later than the first colour change.
#if defined(_MASKMAP)
    float target = lerp(_GTWetResponse.z, _GTWetResponse.w, drySmoothness);
#else
    float target = _GTWetResponse.y;
#endif
    float film = wet * smoothstep(0.0, 0.55, moisture);
    surface.perceptualSmoothness = lerp(drySmoothness, max(drySmoothness, target), film);
}

void GetSurfaceAndBuiltinData(FragInputs input, float3 V, inout PositionInputs posInput,
                              out SurfaceData surfaceData, out BuiltinData builtinData)
{
    GT_GetDrySurfaceAndBuiltinData(input, V, posInput, surfaceData, builtinData);
    GT_ApplyWeather(surfaceData);
}
#endif
