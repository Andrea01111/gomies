// Éclairage toon partagé par Gomies/Toon et Gomies/Jelly.
// Portage du MeshToonMaterial + gradientMap 3 marches du prototype
// (visuals.js : 90/165/255 → 0.35/0.65/1.0), avec des bords de bande
// légèrement adoucis pour éviter l'aliasing sur mobile.
#ifndef GOMIES_TOON_COMMON_INCLUDED
#define GOMIES_TOON_COMMON_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

// Rampe 3 marches sur la demi-lambert (comme three.js : uv = N.L * 0.5 + 0.5).
half GomiesToonRamp(half halfLambert)
{
    const half soft = 0.025h;
    half r = 0.35h;
    r = lerp(r, 0.65h, smoothstep(1.0h / 3.0h - soft, 1.0h / 3.0h + soft, halfLambert));
    r = lerp(r, 1.00h, smoothstep(2.0h / 3.0h - soft, 2.0h / 3.0h + soft, halfLambert));
    return r;
}

// albedo : couleur de base ; renvoie la couleur éclairée (sans brouillard).
half3 GomiesToonLighting(half3 albedo, float3 positionWS, half3 normalWS)
{
#if defined(_MAIN_LIGHT_SHADOWS_SCREEN) && !defined(_SURFACE_TYPE_TRANSPARENT)
    float4 shadowCoord = ComputeScreenPos(TransformWorldToHClip(positionWS));
#else
    float4 shadowCoord = TransformWorldToShadowCoord(positionWS);
#endif
    Light mainLight = GetMainLight(shadowCoord);
    half nl = dot(normalWS, mainLight.direction);
    // l'ombre portée assombrit d'une bande, sans tomber au noir
    half lit = (nl * 0.5h + 0.5h) * lerp(0.55h, 1.0h, mainLight.shadowAttenuation);
    half ramp = GomiesToonRamp(lit);

    half3 ambient = SampleSH(normalWS);
    half3 color = albedo * (ambient + mainLight.color * ramp * mainLight.distanceAttenuation);
    return color;
}

#endif
