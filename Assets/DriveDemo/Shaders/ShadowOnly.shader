// For the plain shapes that throw the shadows of detailed houses, see ShadowBuilder
Shader "Rosel/ShadowOnly"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            Cull Off
            HLSLPROGRAM
            #pragma vertex Cast
            #pragma fragment Frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection, _LightPosition;
            struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
            float4 Cast(Attributes v) : SV_POSITION
            {
                float3 p = TransformObjectToWorld(v.position.xyz);
                #ifdef _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 way = normalize(_LightPosition - p);
                #else
                    float3 way = _LightDirection;
                #endif
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(p, normalize(v.normal), way)));
            }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
