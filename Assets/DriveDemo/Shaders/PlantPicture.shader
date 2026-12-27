// Used once in the editor: a modelled plant without light, for the pictures that stand for it far away.
Shader "Hidden/Rosel/PlantPicture"
{
    Properties { _BaseMap("", 2D) = "white" {} _Cutoff("", Float) = 0.4 _Tint("", Color) = (1, 1, 1, 1) }
    SubShader
    {
        Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "UnityCG.cginc"
            sampler2D _BaseMap; float _Cutoff; float4 _Tint;
            struct Varyings { float4 clip : SV_POSITION; float2 uv : TEXCOORD0; float shade : TEXCOORD1; };
            Varyings Vert(float4 p : POSITION, float2 uv : TEXCOORD0, float2 baked : TEXCOORD1, float3 normal : NORMAL)
            {
                Varyings o;
                o.clip = UnityObjectToClipPos(p);
                o.uv = uv;
                float up = saturate(0.5 + 0.5 * normal.y), out_ = saturate(length(p.xz) * 3);     // light falls on the top and the outside of the crown
                o.shade = baked.x * lerp(0.30, 1.15, up * up) * lerp(0.65, 1, out_);
                return o;
            }
            float4 Frag(Varyings i) : SV_Target
            {
                float4 c = tex2D(_BaseMap, i.uv);
                clip(c.a - _Cutoff);
                return float4(c.rgb * _Tint.rgb * i.shade, 1);
            }
            ENDHLSL
        }
    }
}
