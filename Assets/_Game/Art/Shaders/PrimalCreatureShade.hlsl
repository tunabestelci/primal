// Primal / Creature aydinlatmasi (Lighting.hlsl'den sonra include edilir)
#ifndef PRIMAL_CREATURE_SHADE
#define PRIMAL_CREATURE_SHADE
half PrimalWrap(half ndl) { return saturate((ndl + _Wrap) / (1.0 + _Wrap)); }

// gloss: 0 deri, 0.45 boynuz/dis, 1 goz. furH: kurk kabugu yuksekligi (govde 0).
// skin: x = islaklik (burun, dudak: yumusak islak parlama), y = incelik (kulak, burun ucu: arkadan isikta kizil
// isik gecirgenligi), z = AO (pisirilmis ortam golgesi; ortam isigini kisar, albedoyu kirletmez)
half3 PrimalShade(half3 albedo, float3 n, float3 posWS, float4 positionCS, half gloss, half skinSpec, half furH, half3 skin)
{
    float3 v = GetWorldSpaceNormalizeViewDir(posWS);
    float4 shadowCoord = TransformWorldToShadowCoord(posWS);
    half4 shadowMask = half4(1, 1, 1, 1);
    Light L = GetMainLight(shadowCoord, posWS, shadowMask);

    float2 screenUV = GetNormalizedScreenSpaceUV(positionCS);
    half indirectAO = 1.0, directAO = 1.0;
    #if defined(_SCREEN_SPACE_OCCLUSION)
        AmbientOcclusionFactor ao = GetScreenSpaceAmbientOcclusion(screenUV);
        indirectAO = lerp(1.0, ao.indirectAmbientOcclusion, _OcclusionStrength);
        directAO = lerp(1.0, ao.directAmbientOcclusion, _OcclusionStrength);
    #endif
    half wet = skin.x, thin = skin.y;
    half bakedAO = lerp(1.0, skin.z, _AOStrength);
    indirectAO *= bakedAO;
    directAO *= lerp(1.0, bakedAO, 0.35);

    half ndl = dot(n, L.direction);
    half shadow = L.shadowAttenuation * L.distanceAttenuation * directAO;
    half lit = PrimalWrap(ndl) * shadow;
    // golge sinirinda sicak saclim (canli deri); ince yerlerde daha genis ve kizil
    half sss = thin * _SSS;
    half term = saturate(1.0 - abs(ndl * 1.6 - 0.15)) * (_Scatter + sss * 0.6) * lerp(0.4, 1.0, shadow);

    half3 sky = SampleSH(n) * _AmbientStrength;
    half down = saturate(-n.y * 0.5 + 0.5);
    half3 amb = lerp(sky, sky * 0.6 + _GroundBounce.rgb * 0.5, down * down) * indirectAO;
    half3 tint = lerp(_ShadowTint.rgb, half3(1, 1, 1), lit);
    half3 lighting = amb * tint + L.color * (lit + term * lerp(_ScatterColor.rgb, _SSSColor.rgb, saturate(sss)));

    #if defined(_ADDITIONAL_LIGHTS)
        uint cnt = GetAdditionalLightsCount();
        InputData inputData = (InputData)0;
        inputData.positionWS = posWS;
        inputData.normalWS = n;
        inputData.viewDirectionWS = v;
        inputData.shadowCoord = shadowCoord;
        inputData.normalizedScreenSpaceUV = screenUV;
        #if USE_CLUSTER_LIGHT_LOOP
        [loop] for (uint lightIndex = 0; lightIndex < min(URP_FP_DIRECTIONAL_LIGHTS_COUNT, MAX_VISIBLE_LIGHTS); lightIndex++)
        {
            Light dl = GetAdditionalLight(lightIndex, posWS, shadowMask);
            lighting += dl.color * PrimalWrap(dot(n, dl.direction)) * dl.distanceAttenuation * dl.shadowAttenuation;
        }
        #endif
        LIGHT_LOOP_BEGIN(cnt)
            Light al = GetAdditionalLight(lightIndex, posWS, shadowMask);
            lighting += al.color * PrimalWrap(dot(n, al.direction)) * al.distanceAttenuation * al.shadowAttenuation;
        LIGHT_LOOP_END
    #endif

    half3 col = albedo * lighting;

    // isik gecirgenligi: gunes kulagin/burun ucunun arkasindayken kizil parlama (gozden gecen isik)
    float3 th = normalize(L.direction + n * 0.35);
    half trans = pow(saturate(dot(v, -th)), 3.0) * (0.35 + 0.65 * L.shadowAttenuation);
    col += albedo * _SSSColor.rgb * L.color * (trans * sss * 1.6);

    half nv = saturate(dot(n, v));
    half fres = pow(1.0 - nv, _RimPower);
    half facingSun = pow(saturate(dot(-v, L.direction)), 2.0);
    // kurk ucunda gunese karsi hale daha guclu (isik killarin arasindan gecer)
    half halo = _BackRim * facingSun * L.shadowAttenuation * (1.0 + furH * 1.5);
    col += _RimColor.rgb * L.color * fres * (_RimStrength * (0.35 + 0.65 * lit) + halo) * (1.0 - gloss * 0.5) * indirectAO;

    float3 h = normalize(L.direction + v);
    // deri/pul: genis yumusak yag parlamasi; islak burun/dudak: daha keskin parlama; goz-boynuz: keskin (gloss)
    half wg = wet * _WetGloss;
    half g = max(max(gloss, wg * 0.8), skinSpec * 0.25);
    half spec = pow(saturate(dot(n, h)), lerp(10.0, 160.0, g)) * max(lerp(skinSpec * 0.18, 1.0, gloss), wg * 0.75) * _SpecStrength;
    col += L.color * spec * shadow;
    half3 refl = SampleSH(reflect(-v, n));
    col += refl * max(gloss, wg * 0.6) * _SkyReflect * (0.3 + 0.7 * fres) * indirectAO;
    return col;
}

#endif
