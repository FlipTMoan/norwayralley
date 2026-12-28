#ifndef RALLY_ADDITIONAL_LIGHTS_INCLUDED
#define RALLY_ADDITIONAL_LIGHTS_INCLUDED
// The point and spot lights of the scene (the car's headlights, plan_20261209_seasons_daylight_weather phase 1) on the custom
// lit shaders, which otherwise read only the sun and the ambient. Forward+ (the clustered loop) or plain forward; the
// pass needs:  #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS  and  #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
// after Lighting.hlsl is included. No additional-light shadows (the URP asset has none). Without the keywords it is 0.
//
// Every spot light is a headlight beam (2026-12-10, "light up the road a couple of hundred meters"): instead of URP's
// 1/d² and plain Lambert (which on the road, lit at a grazing angle from 0.7 m up, falls as 1/d³ and is gone by 30 m) it
// gets a flatter falloff (half at a fraction of the range), a softened grazing term, a smooth end at the range and a cut
// above the beam axis. The numbers come from Rally.Core.HeadlightBeam (its Lit is the C# twin of RallyHeadlight: keep
// them the same). Point lights (exhaust flashes) keep URP's physical falloff.

float4 _RallyHeadlight;      // x 1/ReachFraction², y FadeFrom, z Wrap, w 1/RefDistance² (HeadlightBeam.ShaderParams)
float _RallyHeadlightCut;    // 1/softness² (radians) of the cut above the beam axis
float _RallySnowLamp;        // the picture's exposure over 1.3 (SkyAndTime)

// Snow in the headlights, light times colour: bright, never burnt out. The dark's exposure (up to 7 times) made one white sheet of it, the ridges and wheel marks gone (Tromsø at dusk, 28 Dec 2026). A soft shoulder that
// ends just under the picture's white; only for snow, asphalt and gravel give back a tenth of the light and keep all of it.
float3 RallyLampOnSnow(float3 lit) { return lit / (1 + _RallySnowLamp * max(lit.r, max(lit.g, lit.b))); }

#if defined(_ADDITIONAL_LIGHTS)
// One spot light shaped as a headlight: what positionWS receives before the (softened) Lambert term, per unit of the light colour,
// and the direction to the lamp. Reads URP's light data the way GetAdditionalPerObjectLight does.
float RallyHeadlight(int idx, float3 positionWS, out float3 L, out float3 color, out bool spot)
{
#if USE_STRUCTURED_BUFFER_FOR_LIGHT_DATA
    float4 lightPos = _AdditionalLightsBuffer[idx].position;
    color = _AdditionalLightsBuffer[idx].color.rgb;
    float4 att = _AdditionalLightsBuffer[idx].attenuation;
    float4 spotDir = _AdditionalLightsBuffer[idx].spotDirection;
#else
    float4 lightPos = _AdditionalLightsPosition[idx];
    color = _AdditionalLightsColor[idx].rgb;
    float4 att = _AdditionalLightsAttenuation[idx];
    float4 spotDir = _AdditionalLightsSpotDir[idx];
#endif
    spot = att.z > 0;                                           // point lights carry spot attenuation (0, 1)
    float3 v = lightPos.xyz - positionWS;
    float d2 = max(dot(v, v), 1e-6);
    L = v * rsqrt(d2);
    float u2 = d2 * att.x;                                      // (d / range)²
    float reach = 1 / (1 + u2 * _RallyHeadlight.x);
    float fade = 1 - smoothstep(_RallyHeadlight.y, 1, sqrt(u2));
    float above = max(0, spotDir.y - L.y);                      // spotDir points back to the lamp: forward.y = -spotDir.y
    float cut = 1 / (1 + above * above * _RallyHeadlightCut);
    float cone = AngleAttenuation(spotDir.xyz, L, att.zw);
    return reach * fade * cut * cone * _RallyHeadlight.w;
}
#endif

// Lambert from every additional light; retro: the light sent straight back to the viewer by a retroreflective face
// (sign faces), strongest when the eye is next to the lamp, as with headlights.
float3 RallyAdditionalLights(float3 positionWS, float3 normalWS, float4 positionCS, float3 viewWS, out float3 retro)
{
    float3 sum = 0;
    retro = 0;
#if defined(_ADDITIONAL_LIGHTS)
    InputData inputData = (InputData)0;
    inputData.positionWS = positionWS;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
    #if USE_CLUSTER_LIGHT_LOOP
        int idx = lightIndex;
    #else
        int idx = GetPerObjectLightIndex(lightIndex);
    #endif
        float3 L, color; bool spot;
        float k = RallyHeadlight(idx, positionWS, L, color, spot);
        if (spot)
        {
            float3 c = color * k;
            sum += c * saturate((dot(normalWS, L) + _RallyHeadlight.z) / (1 + _RallyHeadlight.z));
            retro += c * pow(saturate(dot(viewWS, L)), 6);
        }
        else
        {
            Light l = GetAdditionalPerObjectLight(idx, positionWS);
            float3 c = l.color * l.distanceAttenuation;
            sum += c * saturate(dot(normalWS, l.direction));
            retro += c * pow(saturate(dot(viewWS, l.direction)), 6);
        }
    LIGHT_LOOP_END
#endif
    return sum;
}

float3 RallyAdditionalLights(float3 positionWS, float3 normalWS, float4 positionCS)
{
    float3 retro;
    return RallyAdditionalLights(positionWS, normalWS, positionCS, normalWS, retro);
}
#endif
