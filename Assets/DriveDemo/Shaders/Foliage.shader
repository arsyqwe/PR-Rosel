// Leaves and grass on flat cards: cut-out edges, light shining through, wind. Works with GPU instancing.
Shader "Rosel/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap("Picture, alpha = shape", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1, 1, 1, 1)
        _Cutoff("Cut-out", Range(0, 1)) = 0.4
        _Sway("Wind sway at 1 m height (m)", Float) = 0.02
        _Through("Light through the leaves", Range(0, 1)) = 0.5
        _Baked("1: many plants in one mesh, 2: one modelled plant; shade and height above the root in the second coordinates", Float) = 0
        _LandMap("Colour of the land, for grass", 2D) = "white" {}
        _LandArea("Area of the land map: x, z, width, height (m); width 0 = off", Vector) = (0, 0, 0, 0)
        _LandMean("Mean colour of the picture", Color) = (0.2, 0.25, 0.1, 1)
        _Dry("Share of dry, straw coloured plants", Range(0, 1)) = 0
        _Crown("1: picture of a whole tree", Float) = 0
        _FadeEnd("Shrinks to nothing at this distance (m), 0 = never", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap); TEXTURE2D(_LandMap); SAMPLER(sampler_LandMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _LandMean;
            float4 _LandArea;
            half _Cutoff, _Through, _Dry;
            float _Sway, _FadeEnd, _Baked, _Crown;
        CBUFFER_END

        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; float2 uv : TEXCOORD0; float2 baked : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
        struct Varyings
        {
            float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float3 world : TEXCOORD1; half3 normal : TEXCOORD2;
            half3 shadeAndFog : TEXCOORD3; half tone : TEXCOORD4; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO
        };

        float3 Place(Attributes v, out half shade)
        {
            float3 root = TransformObjectToWorld(float3(0, 0, 0));
            float3 p = TransformObjectToWorld(v.position.xyz);
            if (_FadeEnd > 0) p = lerp(root, p, saturate(5 * (1 - distance(root, _WorldSpaceCameraPos) / _FadeEnd)));
            float up = _Baked > 0 ? v.baked.y : max(0, v.position.y);
            if (_Baked > 1.5) up *= length(float3(UNITY_MATRIX_M._m01, UNITY_MATRIX_M._m11, UNITY_MATRIX_M._m21));
            else if (_Baked > 0) root = p;
            float gust = sin(_Time.y * 1.7 + root.x * 0.15 + root.z * 0.11) + 0.5 * sin(_Time.y * 4.3 + root.x * 1.3 + p.y);
            p.xz += _Sway * up * gust * float2(0.8, 0.6);
            shade = 0.78 + 0.44 * frac(sin(dot(floor(root.xz * 10), float2(12.9898, 78.233))) * 43758.5453);   // no two alike
            if (_Baked > 1.5) shade *= v.baked.x;
            else if (_Baked > 0) shade = v.baked.x;
            return p;
        }
        // A flat card seen from its edge would show as a stripe: let it vanish, the other cards of the plant stay
        half FacingCard(float3 world)
        {
            float3 across = normalize(cross(ddx(world), ddy(world)));
            return smoothstep(0.12, 0.38, abs(dot(across, normalize(_WorldSpaceCameraPos - world))));
        }
        half4 Sample(float2 uv)
        {
            half4 c = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv);
            c.rgb *= _BaseColor.rgb;
            return c;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.world = Place(v, o.shadeAndFog.x);
                o.clip = TransformWorldToHClip(o.world);
                o.uv = v.uv;
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.shadeAndFog.y = ComputeFogFactor(o.clip.z);
                float2 root = TransformObjectToWorld(float3(0, 0, 0)).xz;   // dry plants stand in groups, a few alone
                float alone = frac(sin(dot(floor(root * 10), float2(39.35, 11.13))) * 43758.5453), group = 0.5 + 0.25 * (sin(root.x * 0.43 + 2 * sin(root.y * 0.17)) + sin(root.y * 0.51 + 1.7 * sin(root.x * 0.21)));
                o.shadeAndFog.z = _Dry > 0 ? smoothstep(1 - _Dry, 1.25 - _Dry, 0.55 * alone + 0.55 * group) : 0;
                o.tone = _Baked > 1.5 || _Crown * (1 - _Baked) > 0.5 ? frac(sin(dot(floor(root * 7), float2(27.17, 61.7))) * 24634.6345) : _Baked > 0 ? frac(v.baked.x * 37.7) : 0.5;   // from yellowish to bluish green
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half4 c = Sample(i.uv);
                c.a *= FacingCard(i.world);
                c.a = saturate((c.a - _Cutoff) / max(fwidth(c.a), 0.001) + 0.5);
                clip(c.a - 0.05);
                half3 albedo = c.rgb * i.shadeAndFog.x * lerp(half3(1.22, 1.06, 0.80), half3(0.78, 0.94, 1.02), i.tone);
                if (_LandArea.z > 0)                              // far grass melts into the ground below it
                {
                    half3 land = SAMPLE_TEXTURE2D_LOD(_LandMap, sampler_LandMap, (i.world.xz - _LandArea.xy) / _LandArea.zw, 0).rgb;
                    half3 same = land * 0.78 * lerp(0.7, 1.15, saturate(dot(c.rgb, 1) / dot(_LandMean.rgb, 1) - 0.5));
                    albedo = lerp(albedo, same, 0.45 + 0.5 * saturate(distance(i.world, _WorldSpaceCameraPos) / 60));
                }
                albedo = lerp(albedo, dot(albedo, half3(0.3, 0.6, 0.1)) * half3(1.75, 1.32, 0.72), 0.85 * i.shadeAndFog.z);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 n = normalize(i.normal), view = GetWorldSpaceNormalizeViewDir(i.world);
                half facing = saturate(dot(n, sun.direction) * 0.6 + 0.4);
                half through = _Through * pow(saturate(dot(-view, sun.direction)), 4) * 1.5;
                half3 sky = lerp(unity_AmbientEquator.rgb, unity_AmbientSky.rgb, 0.5 + 0.5 * n.y);
                if (_Crown > 0) { sky *= 0.75; facing *= 0.62; }                 // leaves of a model shade each other
                half3 light = sky + sun.color * sun.shadowAttenuation * (facing + through);
                return half4(MixFog(albedo * light, i.shadeAndFog.y), c.a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            float3 _LightDirection;
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                o.world = Place(v, o.shadeAndFog.x);
                o.clip = ApplyShadowClamping(TransformWorldToHClip(o.world - _LightDirection * 0.05));
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { clip(Sample(i.uv).a - _Cutoff); return 0; }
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
            #pragma multi_compile_instancing
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                o.world = Place(v, o.shadeAndFog.x);
                o.clip = TransformWorldToHClip(o.world);
                o.uv = v.uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { clip(Sample(i.uv).a * FacingCard(i.world) - _Cutoff); return i.clip.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            Varyings Vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                o.world = Place(v, o.shadeAndFog.x);
                o.clip = TransformWorldToHClip(o.world);
                o.uv = v.uv;
                o.normal = TransformObjectToWorldNormal(v.normal);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { clip(Sample(i.uv).a * FacingCard(i.world) - _Cutoff); return half4(NormalizeNormalPerPixel(i.normal), 0); }
            ENDHLSL
        }
    }
}
