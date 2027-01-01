// Lake: small waves that travel, sky mirrored in them, brown and see-through where it is shallow. Placed by world position.
Shader "Rosel/Water"
{
    Properties
    {
        [Normal] _Waves("Waves", 2D) = "bump" {}
        _Shore("Way to the shore, 1 = far", 2D) = "white" {}
        _Area("Area of the shore map: x, z, width, height (m)", Vector) = (0, 0, 1, 1)
        _Deep("Deep water", Color) = (0.020, 0.050, 0.055, 1)
        _Shallow("Shallow water over mud", Color) = (0.135, 0.125, 0.075, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_Waves); SAMPLER(sampler_Waves); TEXTURE2D(_Shore); SAMPLER(sampler_Shore);
        CBUFFER_START(UnityPerMaterial)
            float4 _Area;
            half4 _Deep, _Shallow;
        CBUFFER_END
        struct Attributes { float4 position : POSITION; };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; half fog : TEXCOORD1; };
        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.world = TransformObjectToWorld(v.position.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.fog = ComputeFogFactor(o.clip.z);
            return o;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include "Lamps.hlsl"
            TEXTURE2D(_LakeMirror); SAMPLER(sampler_LakeMirror);
            float4 _LakeMirrorLevel;
            half _RoselNight;

            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                #define H(q) frac(sin(dot(q, float2(127.1, 311.7))) * 43758.5453)
                return lerp(lerp(H(i), H(i + float2(1, 0)), f.x), lerp(H(i + float2(0, 1)), H(i + 1), f.x), f.y);
            }
            half2 Wave(float2 p, float metres, float2 way)
            {
                return UnpackNormal(SAMPLE_TEXTURE2D(_Waves, sampler_Waves, (p + way * _Time.y) / metres)).xy;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz, turned = float2(0.8 * p.x + 0.6 * p.y, 0.8 * p.y - 0.6 * p.x);
                half3 view = GetWorldSpaceNormalizeViewDir(i.world);
                float away = distance(i.world, _WorldSpaceCameraPos);
                half shore = SAMPLE_TEXTURE2D(_Shore, sampler_Shore, (p - _Area.xy) / _Area.zw).r;
                // Bands of calm and of rippled water, as gusts leave them
                half gust = smoothstep(0.25, 0.75, 0.6 * Noise(float2(p.x / 210 + _Time.y * 0.01, p.y / 55)) + 0.4 * Noise(turned / 38 + _Time.y * 0.02));
                half2 slope = (0.9 * Wave(p, 3.1, float2(0.35, 0.2)) + 0.8 * Wave(turned, 7.7, float2(-0.3, 0.45)) + 0.7 * Wave(p, 23, float2(0.6, 0.5))) * lerp(0.05, 0.16, gust) * lerp(0.4, 1, shore);
                slope *= 1 / (1 + away / 350);
                half3 n = normalize(half3(slope.x, 1, slope.y));
                half facing = saturate(dot(n, view));
                half mirror = 0.02 + 0.98 * pow(1 - facing, 5);
                mirror = min(mirror, lerp(0.75, 0.52, gust));                         // the waves turn some of it away
                half3 r = reflect(-view, n);
                r.y = abs(r.y) + 0.04 + 0.16 * gust;                                 // and show sky from higher up
                half3 sky = GlossyEnvironmentReflection(normalize(r), lerp(0.10, 0.35, gust), 1);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                if (_LakeMirrorLevel.y > 0.5 && abs(i.world.y - _LakeMirrorLevel.x) < 0.2)
                {
                    // The scene from below the water, upside down; waves pull it apart, mostly up and down
                    float2 at = GetNormalizedScreenSpaceUV(i.clip);
                    at.y = 1 - at.y;
                    half2 pull = slope * half2(0.22, 0.50) / (1 + away / 160);
                    half blur = lerp(0.6, 3.2, gust) * saturate(away / 30);
                    half3 seen = 0;
                    UNITY_UNROLL for (int k = -2; k <= 2; k++)
                        seen += SAMPLE_TEXTURE2D_LOD(_LakeMirror, sampler_LakeMirror, at + pull + float2(0, k * lerp(0.002, 0.011, gust)), blur).rgb;
                    sky = lerp(sky, seen / 5, _LakeMirrorLevel.z);                 // comes in little by little
                    mirror = lerp(mirror, min(0.03 + 0.97 * pow(1 - facing, 4), lerp(0.94, 0.72, gust)), _LakeMirrorLevel.z);
                }
                half murk = 0.85 + 0.3 * Noise(p / 31);
                half3 body = lerp(_Shallow.rgb, _Deep.rgb, smoothstep(0.0, 0.55, shore + 0.12 * (Noise(p / 9) - 0.5))) * murk;
                half3 colour = body * (unity_AmbientSky.rgb + sun.color * (0.35 + 0.65 * sun.shadowAttenuation) * saturate(sun.direction.y)) * (1 - mirror) + sky * mirror;
                half3 h = normalize(view + sun.direction);
                colour += sun.color * sun.shadowAttenuation * (mirror * 0.8 * pow(saturate(dot(n, h)), 700) * 14);
                colour += mirror * 0.5 * LampGlint(i.world, i.clip, n, view, 180);
                return half4(MixFog(colour, i.fog), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return i.clip.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}
