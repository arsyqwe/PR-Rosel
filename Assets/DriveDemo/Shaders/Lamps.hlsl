// Light of lamps and headlights for the shaders that work out their light themselves. By day there are none.
#ifndef ROSEL_LAMPS
#define ROSEL_LAMPS
// wrap: 0 = a hard surface, more = light also reaches faces turned away (leaves, grass)
half3 LampLight(float3 world, float4 clip, half3 n, half wrap)
{
    half3 sum = 0;
    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
    InputData inputData = (InputData)0;
    inputData.positionWS = world;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(clip);
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light lamp = GetAdditionalLight(lightIndex, world, half4(1, 1, 1, 1));
        sum += lamp.color * lamp.distanceAttenuation * lamp.shadowAttenuation * saturate((dot(n, lamp.direction) + wrap) / (1 + wrap));
    LIGHT_LOOP_END
    #endif
    return sum;
}
// Headlights on a road: its stones turn little faces towards the car, so that it stays visible where the light only grazes it
half3 LampGraze(float3 world, float4 clip, half3 n)
{
    half3 sum = 0;
    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
    InputData inputData = (InputData)0;
    inputData.positionWS = world;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(clip);
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light lamp = GetAdditionalLight(lightIndex, world, half4(1, 1, 1, 1));
        half facing = dot(n, lamp.direction);
        sum += lamp.color * lamp.distanceAttenuation * lamp.shadowAttenuation * max(0, 0.075 - facing) * step(0, facing);
    LIGHT_LOOP_END
    #endif
    return sum;
}
// Glints of lamps on something smooth: water, wet or worn tarmac
half3 LampGlint(float3 world, float4 clip, half3 n, half3 view, half power)
{
    half3 sum = 0;
    #if defined(_ADDITIONAL_LIGHTS) || USE_CLUSTER_LIGHT_LOOP
    InputData inputData = (InputData)0;
    inputData.positionWS = world;
    inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(clip);
    uint count = GetAdditionalLightsCount();
    LIGHT_LOOP_BEGIN(count)
        Light lamp = GetAdditionalLight(lightIndex, world, half4(1, 1, 1, 1));
        sum += lamp.color * lamp.distanceAttenuation * pow(saturate(dot(n, normalize(view + lamp.direction))), power);
    LIGHT_LOOP_END
    #endif
    return sum;
}
#endif
