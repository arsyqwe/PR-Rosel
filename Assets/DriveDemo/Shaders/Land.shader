// Ground near and far: colour from the land map, fine and coarse detail from scanned pictures at several sizes, rows on tilled
// parcels, tree crowns where the forest is too far away for single trees. Everything is placed by world position.
Shader "Rosel/Land"
{
    Properties
    {
        _NearMap("Land colour, detailed area", 2D) = "gray" {}
        _NearCover("Forest, tilled, row direction", 2D) = "black" {}
        _FarMap("Land colour, all around", 2D) = "gray" {}
        _FarCover("Forest, tilled, row direction", 2D) = "black" {}
        _NearArea("Detailed area: x, z, width, height (m)", Vector) = (0, 0, 1, 1)
        _FarArea("Whole area: x, z, width, height (m)", Vector) = (0, 0, 1, 1)
        _Grass("Grass", 2D) = "gray" {}
        [Normal] _GrassNormal("Grass normals", 2D) = "bump" {}
        _Soil("Soil and stubble", 2D) = "gray" {}
        _Gravel("Gravel and yards", 2D) = "gray" {}
        _Tint("Tint", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        TEXTURE2D(_NearMap); TEXTURE2D(_NearCover); TEXTURE2D(_FarMap); TEXTURE2D(_FarCover); TEXTURE2D(_Grass); TEXTURE2D(_GrassNormal); TEXTURE2D(_Soil); TEXTURE2D(_Gravel);
        SAMPLER(sampler_NearMap); SAMPLER(sampler_Grass);
        CBUFFER_START(UnityPerMaterial)
            float4 _NearArea, _FarArea;
            half4 _Tint;
        CBUFFER_END
        struct Attributes { float4 position : POSITION; float3 normal : NORMAL; };
        struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; half3 normal : TEXCOORD1; half fog : TEXCOORD2; };

        Varyings Vert(Attributes v)
        {
            Varyings o;
            o.world = TransformObjectToWorld(v.position.xyz);
            o.clip = TransformWorldToHClip(o.world);
            o.normal = TransformObjectToWorldNormal(v.normal);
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
            #pragma target 3.5
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION

            float Noise(float2 p)
            {
                float2 i = floor(p), f = p - i;
                f = f * f * (3 - 2 * f);
                #define H(q) frac(sin(dot(q, float2(127.1, 311.7))) * 43758.5453)
                return lerp(lerp(H(i), H(i + float2(1, 0)), f.x), lerp(H(i + float2(0, 1)), H(i + 1), f.x), f.y);
            }
            // Picture divided by its own mean: keeps the detail, leaves the colour to the land map
            half3 Detail(TEXTURE2D_PARAM(t, s), float2 uv)
            {
                half3 ratio = SAMPLE_TEXTURE2D(t, s, uv).rgb / max(SAMPLE_TEXTURE2D_LOD(t, s, uv, 12).rgb, 0.02);
                return clamp(lerp(dot(ratio, 1.0 / 3), ratio, 0.35), 0.45, 1.45);   // pale stony spots would show as blots
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz;
                float away = distance(i.world, _WorldSpaceCameraPos);
                // The edges of the parcels waver a little, as on real land
                float2 q = p + 3 * float2(Noise(p / 9) - 0.5, Noise(p / 9 + 40) - 0.5);
                float2 n = (q - _NearArea.xy) / _NearArea.zw, f = (q - _FarArea.xy) / _FarArea.zw;
                float2 rim = min(n, 1 - n) * _NearArea.zw;
                half inside = saturate(min(rim.x, rim.y) / 120);
                half3 land = lerp(SAMPLE_TEXTURE2D(_FarMap, sampler_NearMap, f).rgb, SAMPLE_TEXTURE2D(_NearMap, sampler_NearMap, n).rgb, inside);
                half4 cover = lerp(SAMPLE_TEXTURE2D(_FarCover, sampler_NearMap, f), SAMPLE_TEXTURE2D(_NearCover, sampler_NearMap, n), inside);     // alpha 0: paved or trodden

                // Three sizes of the same pictures, turned against each other, so that no tile shows
                float2 a = p / 5.3, b = float2(0.8 * p.x + 0.6 * p.y, 0.8 * p.y - 0.6 * p.x) / 37, c = float2(0.6 * p.x - 0.8 * p.y, 0.6 * p.y + 0.8 * p.x) / 230;
                half close = saturate(1 - away / 90), mid = saturate(1.4 - away / 900);
                half3 grass = lerp(1, Detail(TEXTURE2D_ARGS(_Grass, sampler_Grass), a), 0.35 + 0.65 * close)
                    * lerp(1, Detail(TEXTURE2D_ARGS(_Grass, sampler_Grass), b), 0.30 * mid) * lerp(1, Detail(TEXTURE2D_ARGS(_Grass, sampler_Grass), c), 0.35);
                half3 soil = lerp(1, Detail(TEXTURE2D_ARGS(_Soil, sampler_Grass), a * 1.7), 0.35 + 0.65 * close)
                    * lerp(1, Detail(TEXTURE2D_ARGS(_Soil, sampler_Grass), b), 0.6 * mid) * lerp(1, Detail(TEXTURE2D_ARGS(_Grass, sampler_Grass), c), 0.5);
                half3 gravel = lerp(1, Detail(TEXTURE2D_ARGS(_Gravel, sampler_Grass), a * 1.9), 0.25 + 0.75 * close) * lerp(1, Detail(TEXTURE2D_ARGS(_Gravel, sampler_Grass), b), 0.4 * mid);
                half trodden = smoothstep(0.25, 0.6, 1 - cover.a + 0.3 * (Noise(p / 3.7) - 0.5));
                half3 albedo = land * lerp(lerp(grass, soil, cover.g), gravel, trodden);
                albedo *= 0.80 + 0.40 * Noise(p / 61) * Noise(p / 17 + 9) * 2;

                half3 tint = lerp(_Tint.rgb, 0.80, trodden);                 // only what grows is greener in June

                // Rows of the crop, until they get finer than a pixel
                float turn = cover.b * 3.14159265, across = dot(p, float2(cos(turn), -sin(turn)));
                float2 rows = float2(across / 2.4, across / 11);
                float2 sharp = saturate(1 - 2 * fwidth(rows));
                albedo *= 1 - cover.g * (0.16 * sharp.x * (0.5 + 0.5 * sin(6.2832 * rows.x)) + 0.14 * sharp.y * (0.5 + 0.5 * sin(6.2832 * rows.y)));

                half3 normal = normalize(i.normal);
                half2 bump = UnpackNormal(SAMPLE_TEXTURE2D(_GrassNormal, sampler_Grass, a)).xy * 0.8 * close
                    + UnpackNormal(SAMPLE_TEXTURE2D(_GrassNormal, sampler_Grass, b)).xy * 0.5 * mid;
                normal = normalize(normal + half3(bump.x, 0, bump.y));

                // Forest: dark floor under the trees nearby, round crowns on the slopes far away
                half wood = smoothstep(0.35, 0.65, cover.r + 0.35 * (Noise(p / 23) - 0.5));
                half crown = Noise(p / 7) * 0.6 + Noise(p / 3.1) * 0.4;
                half fine = saturate(1 - fwidth(p.x + p.y) / 14);
                albedo = lerp(albedo, land * lerp(1, 0.45 + 1.1 * crown, fine) * (0.8 + 0.4 * Noise(p / 45)), wood);

                Light sun = GetMainLight(TransformWorldToShadowCoord(i.world));
                half3 sky = lerp(unity_AmbientEquator.rgb, unity_AmbientSky.rgb, 0.5 + 0.5 * normal.y);
                #if defined(_SCREEN_SPACE_OCCLUSION)
                    sky *= SampleAmbientOcclusion(GetNormalizedScreenSpaceUV(i.clip));
                #endif
                half3 light = sky + sun.color * sun.shadowAttenuation * saturate(dot(normal, sun.direction));
                return half4(MixFog(albedo * tint * light, i.fog), 1);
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
            half4 Frag(Varyings i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normal), 0); }
            ENDHLSL
        }
    }
}
