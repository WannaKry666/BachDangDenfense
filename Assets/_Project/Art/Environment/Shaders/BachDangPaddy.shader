// Ruộng lúa quanh làng (EnvRiceFields): mỗi thửa một mặt phẳng có bờ đất bao quanh.
//
// Mesh không cần texture: màu vẽ thủ tục theo UV của thửa (u chạy dọc hàng lúa,
// đơn vị thế giới) và màu đỉnh do công cụ ghi:
//   r = độ chín của thửa (0 nước mới cấy, 0,5 lúa xanh, 1 lúa chín vàng)
//   g = số ngẫu nhiên riêng thửa (lệch màu, lệch hướng gió)
//   b = 1 trên bờ đất / váy đất, 0 trên mặt ruộng
// Lúa non thì giữa các hàng lộ nước ruộng phản trời; lúa càng lớn càng kín.

Shader "BachDang/Paddy"
{
    Properties
    {
        _WaterColor ("Nuoc ruong", Color) = (0.22, 0.26, 0.2, 1)
        _YoungColor ("Lua non", Color) = (0.36, 0.5, 0.16, 1)
        _GreenColor ("Lua xanh", Color) = (0.24, 0.38, 0.1, 1)
        _RipeColor ("Lua chin", Color) = (0.66, 0.56, 0.24, 1)
        _BundColor ("Bo dat", Color) = (0.36, 0.3, 0.22, 1)
        _RowSpacing ("Khoang cach hang lua (don vi)", Float) = 0.45
        _WindWave ("Song gio tren lua", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        #include "EnvCommon.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _WaterColor;
            float4 _YoungColor;
            float4 _GreenColor;
            float4 _RipeColor;
            float4 _BundColor;
            float  _RowSpacing;
            float  _WindWave;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float2 uv         : TEXCOORD0;
            float4 color      : COLOR;
        };
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float4 color      : TEXCOORD3;
                float  fogFactor  : TEXCOORD4;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 p = IN.positionWS;
                float3 n = normalize(IN.normalWS);
                float stage = IN.color.r, rnd = IN.color.g, bund = IN.color.b;

                float3 albedo; float smoothness; float ao = 1;
                if (bund > 0.5)
                {
                    // Bờ đất: nâu, lốm đốm cỏ mọc dọc bờ.
                    float g = EnvValueNoise(p.xz * 1.7);
                    albedo = lerp(_BundColor.rgb, _YoungColor.rgb * 0.8, smoothstep(0.55, 0.8, g) * 0.6);
                    albedo *= 0.85 + 0.3 * EnvValueNoise(p.xz * 5.0);
                    smoothness = 0.08;
                }
                else
                {
                    // Hàng lúa: dải theo u, khóm lúa đứt quãng theo v.
                    float row = abs(frac(IN.uv.x / _RowSpacing) - 0.5) * 2;      // 0 giữa hàng
                    float clump = abs(frac(IN.uv.y / _RowSpacing + rnd * 7) - 0.5) * 2;
                    // Hàng là chính; khóm chỉ làm hàng đứt quãng nhẹ — khóm đậm thì ra ô bàn cờ.
                    float plant = 1 - smoothstep(0.3, 0.7, row);
                    plant *= 1 - 0.4 * smoothstep(0.6, 0.95, clump);
                    // Mép hàng gợn theo nhiễu cho khỏi thành kẻ ô thước.
                    plant *= 0.75 + 0.25 * EnvValueNoise(p.xz * 2.3 + rnd * 13);
                    // Lúa lớn thì tán khép kín, nước không lộ nữa.
                    float cover = saturate(plant + smoothstep(0.25, 0.75, stage));

                    float3 rice = stage < 0.5
                        ? lerp(_YoungColor.rgb, _GreenColor.rgb, stage * 2)
                        : lerp(_GreenColor.rgb, _RipeColor.rgb, (stage - 0.5) * 2);
                    rice *= 0.88 + 0.24 * rnd;
                    // Sóng gió lướt trên ruộng: mảng sáng tối trôi theo hướng gió chung.
                    float2 windDir = normalize(_EnvWind.xy + float2(1e-4, 0));
                    float wave = EnvValueNoise(p.xz * 0.12 - windDir * _Time.y * max(_EnvWind.w, 0.2) * 0.6);
                    rice *= 1 + (wave - 0.5) * _WindWave * smoothstep(0.2, 0.6, stage);
                    rice *= 0.9 + 0.2 * EnvValueNoise(p.xz * 3.1);

                    albedo = lerp(_WaterColor.rgb, rice, cover);
                    smoothness = lerp(0.9, 0.12, cover);
                    ao = lerp(1, 0.75, (1 - plant) * cover);
                }

                InputData inputData = EnvInputData(p, n, IN.positionCS, IN.fogFactor);
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.smoothness = smoothness;
                s.occlusion = ao;
                s.normalTS = float3(0, 0, 1);
                s.alpha = 1;
                half4 color = UniversalFragmentPBR(inputData, s);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return half4(color.rgb, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float4 vert (Attributes IN) : SV_POSITION
            {
                return EnvShadowPositionCS(TransformObjectToWorld(IN.positionOS.xyz),
                                           TransformObjectToWorldNormal(IN.normalOS));
            }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 vert (Attributes IN) : SV_POSITION { return TransformObjectToHClip(IN.positionOS.xyz); }
            half frag () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };
            V vert (Attributes IN)
            {
                V o;
                o.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return o;
            }
            half4 frag (V i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Lit"
}
