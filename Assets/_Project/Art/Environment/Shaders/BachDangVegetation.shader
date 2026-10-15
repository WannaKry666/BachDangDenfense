// Thực vật Bạch Đằng: thân cây, lá, cỏ, lau, tre, dừa nước, impostor.
//
// Một shader cho mọi loại cây để gió, màu và vệt ướt khớp nhau. Mesh sinh bởi
// EnvTreeFactory ghi sẵn dữ liệu vào màu đỉnh:
//   R  độ lắc cành (0 ở gốc, 1 ở ngọn) — lắc cả khối theo gió
//   G  độ rung lá (0 thân, 1 lá)       — rung nhỏ, nhanh
//   B  lệch pha                         — để các lá không rung đồng loạt
//   A  AO đỉnh                          — trong tán tối hơn ngoài tán
//
// Hoạt ảnh "grounded, weighty": gió chậm, biên độ nhỏ, cây lớn lắc chậm hơn
// cây nhỏ (nhịp theo chiều cao đối tượng). Không để lá phấp phới như cờ.

Shader "BachDang/Vegetation"
{
    Properties
    {
        [MainTexture] _BaseMap ("Mau (RGB) Alpha (A)", 2D) = "white" {}
        [MainColor] _BaseColor ("Mau nhan", Color) = (1,1,1,1)
        _ColorVariation ("Mau lech ngau nhien theo cay", Color) = (0.85, 0.9, 0.7, 1)
        _VariationAmount ("Muc lech mau", Range(0, 1)) = 0.35
        [NoScaleOffset][Normal] _BumpMap ("Phap tuyen", 2D) = "bump" {}
        _BumpScale ("Do manh phap tuyen", Range(0, 2)) = 1
        [NoScaleOffset] _MaskMap ("Mask R bong G AO", 2D) = "white" {}
        _Smoothness ("Do bong", Range(0, 1)) = 0.35
        _Cutoff ("Nguong alpha", Range(0, 1)) = 0.4
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Cat alpha (la)", Float) = 1

        [Header(Anh sang la)]
        _Translucency ("Nang xuyen la", Range(0, 2)) = 0.6
        _TranslucencyColor ("Mau nang xuyen", Color) = (0.75, 0.85, 0.35, 1)
        _VertexAO ("Do manh AO dinh", Range(0, 1)) = 0.7

        [Header(Gio)]
        _WindBend ("Bien do lac (don vi)", Float) = 0.12
        _WindFlutter ("Bien do rung la", Float) = 0.03
        _WindFrequency ("Nhip lac", Float) = 0.6

        [Header(Uot theo trieu)]
        _WetAmount ("Muc bi uot (re duoc, than)", Range(0, 1)) = 0
        _WetTrail ("Vet uot tren mat nuoc", Float) = 0.5

        [Header(Gameplay)]
        _OccluderFade ("Lam mo khi che tam nhin", Range(0, 1)) = 0

        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        #include "EnvCommon.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
        TEXTURE2D(_MaskMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseColor;
            float4 _ColorVariation;
            float4 _TranslucencyColor;
            float  _VariationAmount;
            float  _BumpScale;
            float  _Smoothness;
            float  _Cutoff;
            float  _Translucency;
            float  _VertexAO;
            float  _WindBend;
            float  _WindFlutter;
            float  _WindFrequency;
            float  _WetAmount;
            float  _WetTrail;
            float  _OccluderFade;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float4 tangentOS  : TANGENT;
            float2 uv         : TEXCOORD0;
            float4 color      : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        // Gió trong không gian thế giới. Cây to (scale lớn) lắc chậm hơn.
        float3 ApplyWind (float3 positionWS, float3 normalWS, float4 vc)
        {
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float scale = length(float3(UNITY_MATRIX_M[0].x, UNITY_MATRIX_M[1].x, UNITY_MATRIX_M[2].x));
            float strength = max(_EnvWind.z, 0.0);
            float speed = max(_EnvWind.w, 0.01) * _WindFrequency / sqrt(max(scale, 0.3));
            float2 dir = _EnvWind.xy;

            float t = _Time.y * speed + dot(origin.xz, float2(0.071, 0.053));
            // Hai sóng lệch nhịp cho khỏi đều như con lắc.
            float gust = 0.65 + 0.35 * sin(t * 0.37 + origin.x * 0.013);
            float sway = (sin(t) * 0.7 + sin(t * 2.31 + 1.3) * 0.3) * gust;

            float bend = vc.r * vc.r;
            float3 offset = float3(dir.x, 0, dir.y) * (bend * _WindBend * scale * strength * (0.6 + 0.4 * sway));
            // Ngọn cong xuống một chút khi bị đẩy, giữ cảm giác có trọng lượng.
            offset.y -= bend * _WindBend * 0.25 * scale * strength * abs(sway);

            float flutter = sin(_Time.y * speed * 7.0 + vc.b * 6.2831 + positionWS.x * 2.1 + positionWS.z * 1.7);
            offset += normalWS * (vc.g * _WindFlutter * strength * flutter);
            return positionWS + offset;
        }

        float3 InstanceTint (float3 albedo)
        {
            float3 origin = TransformObjectToWorld(float3(0, 0, 0));
            float h = EnvHash21(origin.xz * 0.37 + 11.3);
            return albedo * lerp(float3(1, 1, 1), _ColorVariation.rgb, h * _VariationAmount * 2.0);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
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
                float4 tangentWS  : TEXCOORD2;
                float2 uv         : TEXCOORD3;
                float4 color      : TEXCOORD4;
                float  fogFactor  : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                positionWS = ApplyWind(positionWS, normalWS, IN.color);
                OUT.positionWS = positionWS;
                OUT.positionCS = TransformWorldToHClip(positionWS);
                OUT.normalWS = normalWS;
                OUT.tangentWS = float4(TransformObjectToWorldDir(IN.tangentOS.xyz), IN.tangentOS.w * GetOddNegativeScale());
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                OUT.color = IN.color;
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            half4 frag (Varyings IN, bool front : SV_IsFrontFace) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                EnvOccluderClip(IN.positionWS, IN.positionCS, _OccluderFade);
                float4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv) * _BaseColor;
            #if defined(_ALPHATEST_ON)
                clip(base.a - _Cutoff);
            #endif
                float3 albedo = InstanceTint(base.rgb);
                float4 mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, IN.uv);
                float smoothness = _Smoothness * mask.r;
                float ao = mask.g * lerp(1.0, IN.color.a, _VertexAO);

                float3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, IN.uv), _BumpScale);
                float3 n = normalize(IN.normalWS);
                float3 t = normalize(IN.tangentWS.xyz);
                if (!front) { n = -n; nTS.z = -nTS.z; }
                float3 b = cross(n, t) * IN.tangentWS.w;
                float3 normalWS = normalize(nTS.x * t + nTS.y * b + nTS.z * n);

                if (_WetAmount > 0)
                {
                    float wet = EnvWetness(IN.positionWS.y, _WetTrail, 0.4) * _WetAmount;
                    EnvApplyWet(wet, albedo, smoothness, nTS);
                }

                InputData inputData = EnvInputData(IN.positionWS, normalWS, IN.positionCS, IN.fogFactor);
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.smoothness = smoothness;
                s.occlusion = ao;
                s.normalTS = nTS;
                s.alpha = 1;
                half4 color = UniversalFragmentPBR(inputData, s);

                // Nắng xuyên lá: nhìn ngược sáng thì tán sáng viền vàng xanh,
                // thứ làm cảnh chiều trông "điện ảnh" nhất.
                Light mainLight = GetMainLight(inputData.shadowCoord);
                float back = pow(saturate(dot(inputData.viewDirectionWS, -mainLight.direction)), 3.0);
                float wrap = saturate(dot(-normalWS, mainLight.direction) * 0.5 + 0.5);
                color.rgb += albedo * _TranslucencyColor.rgb * mainLight.color
                           * (back * 0.8 + wrap * 0.2) * _Translucency * IN.color.g
                           * mainLight.shadowAttenuation;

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
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            V vert (Attributes IN)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
                positionWS = ApplyWind(positionWS, normalWS, IN.color);
                o.positionCS = EnvShadowPositionCS(positionWS, normalWS);
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return o;
            }
            half4 frag (V i) : SV_Target
            {
            #if defined(_ALPHATEST_ON)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 positionWS : TEXCOORD1; };

            V vert (Attributes IN)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                positionWS = ApplyWind(positionWS, TransformObjectToWorldNormal(IN.normalOS), IN.color);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.positionWS = positionWS;
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return o;
            }
            half frag (V i) : SV_Target
            {
                EnvOccluderClip(i.positionWS, i.positionCS, _OccluderFade);
            #if defined(_ALPHATEST_ON)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
            #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_instancing

            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };

            V vert (Attributes IN)
            {
                V o;
                UNITY_SETUP_INSTANCE_ID(IN);
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                positionWS = ApplyWind(positionWS, o.normalWS, IN.color);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.positionWS = positionWS;
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return o;
            }
            half4 frag (V i, bool front : SV_IsFrontFace) : SV_Target
            {
                EnvOccluderClip(i.positionWS, i.positionCS, _OccluderFade);
            #if defined(_ALPHATEST_ON)
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a * _BaseColor.a - _Cutoff);
            #endif
                float3 n = normalize(i.normalWS) * (front ? 1 : -1);
                return half4(NormalizeNormalPerPixel(n), 0);
            }
            ENDHLSL
        }

        // Pass nướng impostor (EnvImpostorBaker gọi thẳng bằng CommandBuffer,
        // không bao giờ chạy trong render thường). _EnvBakeMode = 0: màu + alpha,
        // 1: pháp tuyến trong không gian camera nướng (= không gian tiếp tuyến
        // của tấm impostor).
        Pass
        {
            Name "EnvBake"
            Tags { "LightMode" = "EnvBake" }
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON

            float _EnvBakeMode;

            struct V
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalVS : TEXCOORD1;
                float4 tangentVS : TEXCOORD2;
                float4 color : TEXCOORD3;
            };

            V vert (Attributes IN)
            {
                V o;
                o.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                o.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                o.normalVS = mul((float3x3)UNITY_MATRIX_V, TransformObjectToWorldNormal(IN.normalOS));
                o.tangentVS = float4(mul((float3x3)UNITY_MATRIX_V, TransformObjectToWorldDir(IN.tangentOS.xyz)), IN.tangentOS.w);
                o.color = IN.color;
                return o;
            }

            half4 frag (V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
            #if defined(_ALPHATEST_ON)
                clip(base.a - _Cutoff);
            #endif
                float ao = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, i.uv).g * lerp(1.0, i.color.a, _VertexAO);
                if (_EnvBakeMode < 0.5)
                    return half4(base.rgb * ao, 1);

                float3 nTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, i.uv), _BumpScale);
                float3 n = normalize(i.normalVS);
                float3 t = normalize(i.tangentVS.xyz);
                if (!front) { n = -n; nTS.z = -nTS.z; }
                float3 b = cross(n, t) * i.tangentVS.w;
                // Không gian camera của Unity nhìn về -Z, nên pháp tuyến quay về
                // phía camera có z dương — trùng quy ước tiếp tuyến của tấm
                // impostor (X phải, Y lên, Z về phía người nhìn).
                float3 nv = normalize(nTS.x * t + nTS.y * b + nTS.z * n);
                return half4(nv * 0.5 + 0.5, 1);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Simple Lit"
}
