// The bright spot of a lamp: a card that faces the camera and never gets smaller than some pixels. Works with GPU instancing.
Shader "Rosel/Glow"
{
    Properties { [HDR] _Color("Light", Color) = (6, 4, 2, 1) _Size("Size (m)", Float) = 0.9 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One One ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Size;
            CBUFFER_END
            struct Attributes { float4 position : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 clip : SV_POSITION; float2 at : TEXCOORD0; half much : TEXCOORD1; };
            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                float3 middle = TransformObjectToWorld(float3(0, 0, 0)), toEye = _WorldSpaceCameraPos - middle;
                float away = length(toEye), least = away * 0.0042, size = max(_Size, least);
                o.at = v.position.xy * 2;
                float3 view = TransformWorldToView(middle + toEye / away * 0.35);
                view.xy += o.at * size;
                o.clip = TransformWViewToHClip(view);
                o.much = saturate(pow(_Size / size, 1.2)) * exp(-away / 2600);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half r = saturate(1 - length(i.at));
                return half4(_Color.rgb * i.much * (0.10 * r * r + smoothstep(0.72, 0.95, r)), 0);
            }
            ENDHLSL
        }
    }
}
