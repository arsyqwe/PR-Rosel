// Drawn over the whole picture by the script Atmosphere: first the dark corners, then the haze
Shader "Rosel/Atmosphere"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        float4 _HazeColour, _HazeSun, _HazeSunWay, _HazeThick, _CarShape;
        float4x4 _CarInverse;
        float _Corners;
        struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; };
        Varyings Vert(uint id : SV_VertexID)
        {
            Varyings o;
            o.clip = GetFullScreenTriangleVertexPosition(id);
            o.uv = GetFullScreenTriangleTexCoord(id);
            return o;
        }
        float3 World(float2 uv, float depth) { return ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP); }
        ENDHLSL

        Pass
        {
            Name "Corners"
            Blend Zero SrcColor
            Stencil { Ref 1 Comp NotEqual }                        // leaves and grass have their own shade
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5
            half4 Frag(Varyings i) : SV_Target
            {
                float depth = SampleSceneDepth(i.uv);
                float away = LinearEyeDepth(depth, _ZBufferParams);
                if (away > 160) discard;
                float3 p = World(i.uv, depth);
                float2 px = 1 / _ScaledScreenParams.xy;
                // Of the neighbours on either side take the one on the same surface
                float3 l = World(i.uv - float2(px.x, 0), SampleSceneDepth(i.uv - float2(px.x, 0))) - p, r = World(i.uv + float2(px.x, 0), SampleSceneDepth(i.uv + float2(px.x, 0))) - p;
                float3 d = World(i.uv - float2(0, px.y), SampleSceneDepth(i.uv - float2(0, px.y))) - p, u = World(i.uv + float2(0, px.y), SampleSceneDepth(i.uv + float2(0, px.y))) - p;
                float3 a = dot(l, l) < dot(r, r) ? -l : r, b = dot(d, d) < dot(u, u) ? -d : u;
                float3 n = normalize(cross(b, a));
                if (dot(n, _WorldSpaceCameraPos - p) < 0) n = -n;

                float turn = 6.2832 * InterleavedGradientNoise(i.clip.xy, 0), hidden = 0;
                const int COUNT = 14;
                for (int k = 0; k < COUNT; k++)
                {
                    float t = (k + 0.5) / COUNT, angle = turn + 2.39996 * k;
                    float reach = lerp(0.10, 1.5, t * t);                                            // small joints and large corners
                    float2 at = i.uv + float2(cos(angle), sin(angle)) * reach * float2(UNITY_MATRIX_P._m00, abs(UNITY_MATRIX_P._m11)) * 0.5 / away;
                    float3 v = World(at, SampleSceneDepth(at)) - p;
                    float far = length(v);
                    hidden += saturate(dot(v, n) / max(far, 1e-4) - 0.12 - 0.0015 * away) * saturate(1.6 - far / max(reach, 0.25)) * (saturate(at.x) == at.x && saturate(at.y) == at.y);
                }
                half open = 1 - _Corners * saturate(1.9 * hidden / COUNT) * saturate(2 - away / 80);

                // Under the car hardly any light of the sky arrives
                float3 c = mul(_CarInverse, float4(p, 1)).xyz;
                float2 out_ = max(abs(c.xz - float2(0, _CarShape.z)) - _CarShape.xy, 0);
                float under = saturate(1 - length(out_) / 0.30) * step(abs(c.y), 0.13) * smoothstep(0.6, 0.95, n.y);
                open *= 1 - 0.80 * under * under * (3 - 2 * under);
                return half4(lerp(half3(0.02, 0.025, 0.03), 1, open), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Haze"
            Blend One SrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            half4 Frag(Varyings i) : SV_Target
            {
                float depth = SampleSceneDepth(i.uv);
                float3 way = World(i.uv, depth) - _WorldSpaceCameraPos;
                float far = length(way);
                way /= far;
                #if UNITY_REVERSED_Z
                    bool sky = depth <= 0;
                #else
                    bool sky = depth >= 1;
                #endif
                if (sky) far = 30000;
                // Haze that thins out upwards, summed along the line of sight
                float rise = way.y * _HazeThick.y, k = abs(rise) * far < 1e-3 ? far : (1 - exp(-max(rise * far, -3))) / rise;
                float through = exp(-_HazeThick.x * k);
                if (sky) through = lerp(1, through, 0.75);                                            // the photograph has its own haze
                float facing = saturate(dot(way, _HazeSunWay.xyz));
                float3 colour = _HazeColour.rgb + _HazeSun.rgb * (0.05 * facing * facing + 0.16 * pow(facing, 8) + 0.25 * pow(facing, 48));
                return half4(colour * (1 - through), through);
            }
            ENDHLSL
        }
    }
}
