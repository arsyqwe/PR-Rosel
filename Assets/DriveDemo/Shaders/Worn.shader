// Road surface, kerbs and concrete with the marks of use. The fine grain comes from scanned pictures; repairs, sealed cracks, wheel
// tracks, dust, chipped paint and dirt are placed by position, so nothing repeats along the road.
Shader "Rosel/Worn"
{
    Properties
    {
        [MainTexture] _Base("Grain", 2D) = "gray" {}
        [Normal] _BaseNormal("Grain normals", 2D) = "bump" {}
        _Second("Second grain (smoother asphalt)", 2D) = "gray" {}
        [Normal] _SecondNormal("Second grain normals", 2D) = "bump" {}
        [MainColor] _Color("Colour", Color) = (0.3, 0.3, 0.3, 1)
        _Paint("Paint, alpha = how much is left", Color) = (1, 1, 1, 0)
        _Kind("0: kerb or concrete, 1: main road, 2: other tarmac, 3: plastered wall", Float) = 0
        _Size("Metres per unit of the mesh coordinates: across or along, along or up", Vector) = (1, 1, 0, 0)
        _Foot("Height of the ground in the up coordinate (m)", Float) = 0
        _Stone("Length of one kerb stone or barrier (m)", Float) = 1
        _Smooth("Smoothness", Range(0, 1)) = 0.15
        _Tinted("Colours of the mesh corners are used", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #define _SPECULAR_SETUP
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_Base); TEXTURE2D(_BaseNormal); TEXTURE2D(_Second); TEXTURE2D(_SecondNormal);
        SAMPLER(sampler_Base);
        CBUFFER_START(UnityPerMaterial)
            half4 _Color, _Paint;
            float4 _Size;
            float _Kind, _Foot, _Stone;
            half _Smooth, _Tinted;
        CBUFFER_END
        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; half4 tint : COLOR; };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; half3 normal : TEXCOORD1; float2 at : TEXCOORD2; half fog : TEXCOORD3; half3 tint : TEXCOORD4; };

        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.world = TransformObjectToWorld(v.position.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(v.normal);
            o.at = v.uv * _Size.xy;
            o.fog = ComputeFogFactor(o.clip.z);
            o.tint = _Tinted > 0.5 ? v.tint.rgb * v.tint.rgb : 1;      // stored as square roots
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
            #pragma target 3.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            #include "Lamps.hlsl"
            #define LANE 3.5
            #define INNER 1.0

            float Hash(float2 q) { q = frac(q * float2(0.1031, 0.1030)); q += dot(q, q.yx + 33.33); return frac((q.x + q.y) * q.x * 7.13); }
            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }
            float Rough(float2 p) { return 0.5 * Noise(p) + 0.3 * Noise(p * 2.3 + 17) + 0.2 * Noise(p * 5.1 + 5); }
            // A line of a given half width, as wide as a pixel at least but then fainter
            half Line(float off, float half_)
            {
                float px = max(fwidth(off), 1e-4), w = max(half_, 0.5 * px);
                return saturate((w - abs(off)) / px + 0.5) * saturate(half_ / w);
            }
            half Within(float2 q, float2 low, float2 high)
            {
                float2 d = min(q - low, high - q) / max(fwidth(q), 0.004);
                return saturate(min(d.x, d.y) + 0.5);
            }
            // Two sizes of one picture, turned against each other; relative to its mean
            half3 Grain(TEXTURE2D_PARAM(t, s), float2 p)
            {
                float2 b = float2(0.8 * p.x + 0.6 * p.y, 0.8 * p.y - 0.6 * p.x) * 0.31;
                half3 mean = max(SAMPLE_TEXTURE2D_LOD(t, s, p, 12).rgb, 0.02);
                return SAMPLE_TEXTURE2D(t, s, p).rgb / mean * lerp(1, SAMPLE_TEXTURE2D(t, s, b).rgb / mean, 0.6);
            }

            void Tarmac(Varyings i, out half3 albedo, out half smoothness, out half2 bump)
            {
                float2 q = i.at, g = i.world.xz;                   // q: metres from the inner edge, metres along
                half fresh = smoothstep(0.24, 0.44, Rough(g / float2(31, 31)));
                float2 a = g / 1.6, b = g / 1.9;
                half3 one = Grain(TEXTURE2D_ARGS(_Base, sampler_Base), a), two = Grain(TEXTURE2D_ARGS(_Second, sampler_Base), b);
                half3 grain = lerp(one, two, fresh);
                bump = lerp(UnpackNormal(SAMPLE_TEXTURE2D(_BaseNormal, sampler_Base, a)).xy, UnpackNormal(SAMPLE_TEXTURE2D(_SecondNormal, sampler_Base, b)).xy, fresh);
                albedo = _Color.rgb * grain * (0.90 + 0.20 * Rough(g / 13)) * lerp(1.06, 0.92, fresh);
                smoothness = _Smooth;
                float shift = Noise(float2(q.y / 1.7, 3)) + 0.5 * Noise(float2(q.y / 0.45, 9));

                // Repairs: darker rectangles with a line of tar around them
                float cell = 19, row = floor(q.y / cell);
                float2 h = float2(Hash(float2(row, 1.7)), Hash(float2(row, 8.3)));
                float left = _Kind < 1.5 ? INNER + (h.x > 0.5 ? LANE : 0) + 0.25 + 0.6 * h.y : 0.5 + 2 * h.y;
                float2 low = float2(left, row * cell + 2 + 5 * h.x), high = low + float2(h.y > 0.6 ? 2.9 : 1.3, 1.5 + 9 * h.y);
                float2 edge = q + 0.03 * (shift - 0.75);
                half patched = Hash(float2(row, 4.1)) < 0.12 ? Within(edge, low, high) : 0;
                half rim = patched * (1 - Within(edge, low + 0.05, high - 0.05));
                albedo *= 1 - 0.20 * patched;
                // Sealed cracks: along the joint between the lanes, and across at uneven distances
                float joint = q.x - (_Kind < 1.5 ? INNER + LANE + 0.42 : 3) - 0.09 * (shift - 0.75);
                half tar = Line(joint, 0.022) * smoothstep(0.62, 0.75, Noise(float2(q.y / 23, 31)));
                float every = 13, k = floor(q.y / every);
                float wander = 0.5 * (Noise(float2(q.x / 1.1, k)) - 0.5) + 0.16 * (Noise(float2(q.x / 0.22, k + 7)) - 0.5);
                float across = q.y - every * (k + 0.2 + 0.6 * Hash(float2(k, 5.5))) - wander;
                float ends = 9 * Hash(float2(k, 6.6));
                tar = max(tar, Line(across, 0.014 + 0.012 * Noise(q * 3)) * (Hash(float2(k, 2.2)) < 0.20) * smoothstep(-0.4, 0.4, k % 2 ? q.x - ends : 9.5 - ends - q.x));
                tar = max(tar, rim);

                if (_Kind < 1.5)
                {
                    float lane = frac((q.x - INNER) / LANE) * LANE - 0.5 * LANE;
                    half on = step(INNER - 0.3, q.x) * step(q.x, INNER + 2 * LANE + 0.3);
                    half track = on * (exp(-pow((abs(lane) - 0.8) / 0.34, 2))), oil = on * exp(-pow(lane / 0.3, 2)) * Rough(q / float2(1.1, 9));
                    albedo *= 1 - 0.05 * track - 0.08 * oil;
                    smoothness += 0.04 * track + 0.03 * oil;
                }
                albedo = lerp(albedo, 0.045, 0.8 * tar);
                smoothness = lerp(smoothness, 0.42, 0.7 * tar);
                bump *= 1 - 0.8 * tar;

                if (_Kind < 1.5)
                {
                    float dash = frac(q.y / 12) * 12;
                    half line_ = max(max(Line(q.x - INNER, 0.075), Line(q.x - INNER - 2 * LANE, 0.075)), Line(q.x - INNER - LANE, 0.075) * Within(float2(dash, 0), float2(1, -1), float2(4, 1)));
                    half stone = dot(grain, 1.0 / 3);
                    half left_ = saturate(1.0 - 0.9 * smoothstep(0.52, 0.85, Rough(q * float2(7, 2.6))) + 0.9 * (stone - 1)) * (0.72 + 0.28 * smoothstep(0.3, 0.6, Noise(q.yy / 37)));
                    albedo = lerp(albedo, half3(0.60, 0.60, 0.57) * (0.80 + 0.20 * stone), line_ * left_ * (1 - 0.8 * tar));
                    // Sand and dust gather outside the lanes
                    float out_ = max(INNER - q.x, q.x - INNER - 2 * LANE);
                    half dust = saturate(0.15 + 0.55 * out_ + 0.9 * (Rough(g / float2(2.3, 2.3)) - 0.55)) * smoothstep(0.05, 0.4, out_);
                    dust = max(dust, smoothstep(0.35, 0.02, min(q.x, 10 - q.x) + 0.25 * (Rough(g * 1.7) - 0.5)));
                    albedo = lerp(albedo, half3(0.27, 0.24, 0.20) * (0.55 + 0.45 * stone), 0.50 * dust);
                    smoothness *= 1 - 0.7 * dust;
                }
            }

            void Concrete(Varyings i, out half3 albedo, out half smoothness, out half2 bump)
            {
                float2 q = i.at;                                   // metres along, metres up the profile
                half3 grain = Grain(TEXTURE2D_ARGS(_Base, sampler_Base), q / 1.6);
                bump = UnpackNormal(SAMPLE_TEXTURE2D(_BaseNormal, sampler_Base, q / 1.6)).xy;
                float k = floor(q.x / _Stone), in_ = q.x - k * _Stone;
                half each = Hash(float2(k, 2.7)), up = q.y - _Foot;
                albedo = _Color.rgb * grain * (0.84 + 0.30 * each) * (0.80 + 0.40 * Rough(q / 0.9));
                // Paint: worn off along the edges and in spots, some stones have lost most of it
                half gone = Rough(q * 7) + 0.30 * Noise(q * 41) + 0.35 * (dot(grain, 1.0 / 3) - 1) + 0.30 * smoothstep(0.75, 1, each) + 0.22 * smoothstep(0.06, 0, min(in_, _Stone - in_)) + 0.25 * smoothstep(0.07, 0.02, up);
                half paint = _Paint.a * smoothstep(0.86, 0.74, gone);
                albedo = lerp(albedo, _Paint.rgb * (0.78 + 0.22 * dot(grain, 1.0 / 3)) * (0.75 + 0.35 * Rough(q * 1.3 + 40)), paint);
                // Rubber and dirt from the road below, streaks of rain above, moss in the joints
                half dirt = smoothstep(0.16, 0, up + 0.10 * (Rough(q * 5) - 0.5)) * 0.75;
                half streak = 0.35 * smoothstep(0.45, 0.8, Noise(float2(q.x * 6, q.y * 0.7))) * Noise(float2(q.x * 1.3, 2));
                albedo = lerp(albedo, half3(0.13, 0.115, 0.095), saturate(dirt + streak));
                albedo *= 1 - 0.75 * Line(min(in_, _Stone - in_), 0.008);
                smoothness = _Smooth * (1 - 0.7 * dirt);
            }

            void Plaster(Varyings i, out half3 albedo, out half smoothness, out half2 bump)
            {
                float2 q = i.at, g = float2(i.world.x + i.world.z, i.world.y);
                half3 grain = Grain(TEXTURE2D_ARGS(_Base, sampler_Base), q / 2.6);
                bump = UnpackNormal(SAMPLE_TEXTURE2D(_BaseNormal, sampler_Base, q / 2.6)).xy * 0.8;
                half up = q.y - _Foot;
                albedo = _Color.rgb * i.tint * lerp(1, grain, 0.7) * (0.90 + 0.20 * Rough(g / 2.3));
                // Splashes from the ground, rain that ran down, a few spots where the paint has come off
                half splash = smoothstep(0.75, 0.05, up + 0.5 * (Rough(g * 2.7) - 0.5)) * 0.5;
                half run = 0.24 * smoothstep(0.55, 0.85, Noise(float2(g.x * 4.5, g.y * 0.35))) * Noise(float2(g.x * 0.8, 4));
                albedo = lerp(albedo, half3(0.27, 0.235, 0.19), saturate(splash + run) * (_Tinted > 0.5 ? 0.6 : 1));
                half off = (_Tinted > 0.5 ? 0.12 : 1) * smoothstep(0.735, 0.76, Rough(g * 0.9 + 20) + 0.12 * (1 - saturate(up)));
                albedo = lerp(albedo, half3(0.36, 0.34, 0.31) * grain, off);
                smoothness = _Smooth;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 albedo; half smoothness; half2 bump;
                if (_Kind > 2.5) Plaster(i, albedo, smoothness, bump);
                else if (_Kind > 0.5) Tarmac(i, albedo, smoothness, bump); else Concrete(i, albedo, smoothness, bump);
                half3 n = normalize(i.normal);
                bump *= saturate(1.3 - distance(i.world, _WorldSpaceCameraPos) / 60);
                half3 side = normalize(cross(n, abs(n.y) > 0.7 ? half3(0, 0, 1) : half3(0, 1, 0)));
                n = normalize(n + bump.x * side + bump.y * cross(side, n));

                InputData d = (InputData)0;
                d.positionWS = i.world;
                d.positionCS = i.clip;
                d.normalWS = n;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.world);
                d.shadowCoord = TransformWorldToShadowCoord(i.world);
                d.fogCoord = i.fog;
                d.bakedGI = SampleSH(n);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.clip);
                d.shadowMask = 1;
                SurfaceData s = (SurfaceData)0;
                s.albedo = saturate(albedo);
                s.smoothness = saturate(smoothness);
                s.specular = _Kind > 0.5 && _Kind < 2.5 ? 0.010 : 0.04;      // rough stones shade each other: against the sun a road does not turn pale (by eye)
                if (_Kind > 0.5 && _Kind < 2.5) s.smoothness *= 0.25;
                s.occlusion = 1;
                s.alpha = 1;
                half4 c = UniversalFragmentPBR(d, s);
                if (_Kind > 0.5 && _Kind < 2.5) c.rgb += s.albedo * LampGraze(i.world, i.clip, normalize(i.normal));
                return half4(MixFog(c.rgb, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Cast
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float4 Cast(Attributes v) : SV_POSITION
            {
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(v.position.xyz), TransformObjectToWorldNormal(v.normal), _LightDirection)));
            }
            half4 Frag() : SV_Target { return 0; }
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
            half4 Frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normal), 0); }
            ENDHLSL
        }
    }
}
