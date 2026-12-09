#ifndef RALLY_ADDITIONAL_LIGHTS_INCLUDED
#define RALLY_ADDITIONAL_LIGHTS_INCLUDED
// The point and spot lights of the scene (the car's headlights, plan_20261209_seasons_daylight_weather phase 1) on the custom
// lit shaders, which otherwise read only the sun and the ambient. Forward+ (the clustered loop) or plain forward; the
// pass needs:  #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS  and  #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
// after Lighting.hlsl is included. No additional-light shadows (the URP asset has none). Without the keywords it is 0.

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
        Light l = GetAdditionalLight(lightIndex, positionWS);
        float3 c = l.color * l.distanceAttenuation;
        sum += c * saturate(dot(normalWS, l.direction));
        retro += c * pow(saturate(dot(viewWS, l.direction)), 6);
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
