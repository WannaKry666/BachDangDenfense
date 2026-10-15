// Đá Bạch Đằng: cồn đá, tảng đá bờ, núi đá vôi.
//
// Chiếu ba mặt theo toạ độ thế giới nên không cần UV: đá sinh thủ tục
// (EnvRockFactory) và núi hàng trăm đơn vị dùng chung một vật liệu, chỉ đổi
// kích thước ô lặp. Mặt trên phủ rêu theo độ hướng lên, chân đá ướt theo
// thủy triều giống bùn (EnvCommon).

Shader "BachDang/Rock"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Mau da", 2D) = "white" {}
        [NoScaleOffset][Normal] _BumpMap ("Phap tuyen da", 2D) = "bump" {}
        [NoScaleOffset] _MaskMap ("Mask R bong G AO B cao", 2D) = "white" {}
        _BaseColor ("Mau nhan", Color) = (1,1,1,1)
        _Tile ("Kich thuoc o lap (don vi)", Float) = 4
        _BumpScale ("Do manh phap tuyen", Range(0, 2)) = 1
        _Strata ("Van tang da voi", Range(0, 1)) = 0.25
        _StrataScale ("Khoang cach van tang", Float) = 1.2

        [Header(Reu)]
        [NoScaleOffset] _MossMap ("Mau reu", 2D) = "white" {}
        [NoScaleOffset][Normal] _MossNormal ("Phap tuyen reu", 2D) = "bump" {}
        _MossTile ("O lap reu", Float) = 3
        _MossAmount ("Luong reu", Range(0, 1)) = 0.45
        _MossSharpness ("Do sac mep reu", Range(1, 16)) = 6
        _MossColor ("Mau nhan reu", Color) = (0.75, 0.8, 0.6, 1)

        [Header(Uot theo trieu)]
        _WetTrail ("Vet uot tren mat nuoc", Float) = 0.6
        _DampBelowHigh ("Am duoi muc trieu cao", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        #include "EnvCommon.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap);
        TEXTURE2D(_MaskMap);
        TEXTURE2D(_MossMap);
        TEXTURE2D(_MossNormal);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _MossColor;
            float  _Tile;
            float  _BumpScale;
            float  _Strata;
            float  _StrataScale;
            float  _MossTile;
            float  _MossAmount;
            float  _MossSharpness;
            float  _WetTrail;
            float  _DampBelowHigh;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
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
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return OUT;
            }

            // Triplanar có định hướng pháp tuyến (whiteout blend) để vân đá
            // không bị lật ngược trên mặt âm trục.
            void Triplanar (TEXTURE2D_PARAM(albedoTex, samp), TEXTURE2D_PARAM(normalTex, samp2),
                            float3 p, float3 n, float tile, float bumpScale,
                            out float3 albedo, out float3 normalWS, out float4 mask)
            {
                float3 w = pow(abs(n), 4.0);
                w /= (w.x + w.y + w.z);
                float2 ux = p.zy / tile, uy = p.xz / tile, uz = p.xy / tile;

                albedo = SAMPLE_TEXTURE2D(albedoTex, samp, ux).rgb * w.x
                       + SAMPLE_TEXTURE2D(albedoTex, samp, uy).rgb * w.y
                       + SAMPLE_TEXTURE2D(albedoTex, samp, uz).rgb * w.z;
                mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, ux) * w.x
                     + SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, uy) * w.y
                     + SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, uz) * w.z;

                float3 tx = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex, samp2, ux), bumpScale);
                float3 ty = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex, samp2, uy), bumpScale);
                float3 tz = UnpackNormalScale(SAMPLE_TEXTURE2D(normalTex, samp2, uz), bumpScale);
                tx = float3(tx.xy + n.zy, abs(tx.z) * n.x);
                ty = float3(ty.xy + n.xz, abs(ty.z) * n.y);
                tz = float3(tz.xy + n.xy, abs(tz.z) * n.z);
                normalWS = normalize(tx.zyx * w.x + ty.xzy * w.y + tz.xyz * w.z);
            }

            half4 frag (Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 p = IN.positionWS;
                float3 n = normalize(IN.normalWS);

                float3 albedo; float3 normalWS; float4 mask;
                Triplanar(TEXTURE2D_ARGS(_BaseMap, sampler_BaseMap), TEXTURE2D_ARGS(_BumpMap, sampler_BaseMap),
                          p, n, _Tile, _BumpScale, albedo, normalWS, mask);
                albedo *= _BaseColor.rgb;

                // Vân tầng của đá vôi: dải sáng tối nằm ngang, lượn nhẹ.
                float strata = sin((p.y + EnvValueNoise(p.xz * 0.05) * 3.0) * 6.2831 / max(_StrataScale, 0.01));
                albedo *= 1.0 + strata * _Strata * 0.18;

                float smoothness = mask.r;
                float ao = mask.g;

                // Rêu: theo độ hướng lên, cắt mép bằng chiều cao vân đá.
                float up = saturate(normalWS.y);
                float mossMask = saturate((pow(up, _MossSharpness) * (1.0 + _MossAmount) - (1.0 - _MossAmount))
                                          + (mask.b - 0.5) * 0.6);
                mossMask *= saturate((p.y - _EnvHighTideY) * 2.0 + 0.5);   // rêu không mọc dưới mực triều
                if (mossMask > 0.01)
                {
                    float3 mAlb; float3 mNrm; float4 mMask;
                    Triplanar(TEXTURE2D_ARGS(_MossMap, sampler_BaseMap), TEXTURE2D_ARGS(_MossNormal, sampler_BaseMap),
                              p, n, _MossTile, 1.0, mAlb, mNrm, mMask);
                    albedo = lerp(albedo, mAlb * _MossColor.rgb, mossMask);
                    normalWS = normalize(lerp(normalWS, mNrm, mossMask));
                    smoothness = lerp(smoothness, 0.15, mossMask);
                }

                float3 dummyTS = float3(0, 0, 1);
                float wet = EnvWetness(p.y, _WetTrail, _DampBelowHigh);
                EnvApplyWet(wet, albedo, smoothness, dummyTS);
                normalWS = normalize(lerp(normalWS, n, wet * 0.5));

                InputData inputData = EnvInputData(p, normalWS, IN.positionCS, IN.fogFactor);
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
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            float4 vert (Attributes IN) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(IN);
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
            #pragma multi_compile_instancing

            float4 vert (Attributes IN) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                return TransformObjectToHClip(IN.positionOS.xyz);
            }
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
            #pragma multi_compile_instancing

            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            V vert (Attributes IN)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(IN);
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
