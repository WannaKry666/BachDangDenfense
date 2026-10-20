// Mặt đất Bạch Đằng: dùng chung cho vùng chơi (Dia Hinh) và vòng backdrop.
//
// Vì sao một shader cho cả hai: chỗ nối giữa lưới chơi và backdrop chạy dọc
// hai bờ, ngay dưới camera. Hai shader khác nhau thì lệch màu, lệch độ lặp
// texture và mép nối lộ ra thành một đường thẳng. Cùng shader, cùng UV thế
// giới (XZ) thì mép nối biến mất.
//
// Sáu lớp PBR trong ba Texture2DArray (màu, pháp tuyến, mask):
//   0 cỏ   1 đất rừng   2 cát   3 bùn   4 đất sẫm   5 đá
// Trọng số lấy từ hai control map phủ cả thế giới (EnvGroundControl), cộng
// thêm đá theo độ dốc. Trộn theo chiều cao (height blend) để mép chuyển tự
// nhiên như concept: cát lọt vào kẽ cỏ chứ không nhoè như tô gradient.
//
// Thủy triều: bùn và cát dưới _TideWaterY tối và bóng, vệt ướt nhạt dần phía
// trên — người chơi nhìn bãi bồi là biết nước vừa rút tới đâu.

Shader "BachDang/Ground"
{
    Properties
    {
        [Header(Lop vat lieu)]
        [NoScaleOffset] _AlbedoArr ("Mau (2D Array)", 2DArray) = "" {}
        [NoScaleOffset] _NormalArr ("Phap tuyen (2D Array)", 2DArray) = "" {}
        [NoScaleOffset] _MaskArr ("Mask R bong G AO B cao (2D Array)", 2DArray) = "" {}
        _Tiling0 ("Kich thuoc o lap 0-3 (don vi)", Vector) = (4, 5, 6, 5)
        _Tiling1 ("Kich thuoc o lap 4-5 (don vi)", Vector) = (5, 8, 0, 0)
        _Tint0 ("Mau nhan 0-3 (co, rung, cat, bun)", Color) = (1,1,1,1)
        _NormalStrength ("Do manh phap tuyen", Range(0, 2)) = 1

        [Header(Control map)]
        [NoScaleOffset] _Control0 ("Control 0 (co, rung, cat, bun)", 2D) = "black" {}
        [NoScaleOffset] _Control1 ("Control 1 (dat sam, da)", 2D) = "black" {}
        _ControlRect ("Vung control (xmin, zmin, 1/rong, 1/sau)", Vector) = (0, 0, 0.01, 0.01)

        [Header(Tron)]
        _HeightBlend ("Do sac tron theo chieu cao", Range(0.01, 1)) = 0.18
        _RockSlopeMin ("Doc bat dau ra da", Range(0, 1)) = 0.38
        _RockSlopeMax ("Doc toan da", Range(0, 1)) = 0.62
        _MacroScale ("Kich thuoc mang mau lon", Float) = 0.035
        _MacroStrength ("Do manh mang mau lon", Range(0, 1)) = 0.22

        [Header(Uot theo trieu)]
        _WetTrail ("Vet uot tren mat nuoc", Float) = 0.7
        _DampBelowHigh ("Am duoi muc trieu cao", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        #include "EnvCommon.hlsl"

        TEXTURE2D_ARRAY(_AlbedoArr); SAMPLER(sampler_AlbedoArr);
        TEXTURE2D_ARRAY(_NormalArr); SAMPLER(sampler_NormalArr);
        TEXTURE2D_ARRAY(_MaskArr);   SAMPLER(sampler_MaskArr);
        TEXTURE2D(_Control0); SAMPLER(sampler_Control0);
        TEXTURE2D(_Control1);

        CBUFFER_START(UnityPerMaterial)
            float4 _Tiling0;
            float4 _Tiling1;
            float4 _Tint0;
            float4 _ControlRect;
            float  _NormalStrength;
            float  _HeightBlend;
            float  _RockSlopeMin;
            float  _RockSlopeMax;
            float  _MacroScale;
            float  _MacroStrength;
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
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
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
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return OUT;
            }

            struct Layer
            {
                float3 albedo;
                float3 normalTS;
                float  smoothness;
                float  ao;
                float  height;
            };

            Layer SampleLayer (float2 uv, int index)
            {
                Layer l;
                float4 a = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArr, sampler_AlbedoArr, uv, index);
                float4 n = SAMPLE_TEXTURE2D_ARRAY(_NormalArr, sampler_NormalArr, uv, index);
                float4 m = SAMPLE_TEXTURE2D_ARRAY(_MaskArr, sampler_MaskArr, uv, index);
                // Chống lặp ô: trộn thêm một lần lấy mẫu ở tỉ lệ lớn hơn ~3,7 lần,
                // xoay lệch. Nhìn từ camera RTS, cỏ lặp 3,5 đơn vị hiện thành ô
                // cờ rất rõ; hai tỉ lệ không chia hết nhau thì mắt không bắt nhịp.
                float2 uv2 = float2(uv.x * 0.8 - uv.y * 0.6, uv.x * 0.6 + uv.y * 0.8) * 0.27 + 0.37;
                float4 a2 = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArr, sampler_AlbedoArr, uv2, index);
                a.rgb = lerp(a.rgb, a2.rgb, 0.45);
                l.albedo = a.rgb;
                l.normalTS = UnpackNormalScale(n, _NormalStrength);
                l.smoothness = m.r;
                l.ao = m.g;
                l.height = m.b;
                return l;
            }

            // Đá dốc: chiếu ba mặt (triplanar), nếu không vách bờ bị kéo sọc.
            Layer SampleRockTriplanar (float3 p, float3 n, float tile)
            {
                float3 w = pow(abs(n), 4.0);
                w /= (w.x + w.y + w.z);
                Layer x = SampleLayer(p.zy / tile, 5);
                Layer y = SampleLayer(p.xz / tile, 5);
                Layer z = SampleLayer(p.xy / tile, 5);
                Layer r;
                r.albedo = x.albedo * w.x + y.albedo * w.y + z.albedo * w.z;
                // Pháp tuyến từng mặt chiếu không cùng hệ trục; ở khoảng cách
                // camera RTS chỉ cần độ gồ ghề, nên lấy trung bình là đủ.
                r.normalTS = normalize(x.normalTS * w.x + y.normalTS * w.y + z.normalTS * w.z);
                r.smoothness = x.smoothness * w.x + y.smoothness * w.y + z.smoothness * w.z;
                r.ao = x.ao * w.x + y.ao * w.y + z.ao * w.z;
                r.height = x.height * w.x + y.height * w.y + z.height * w.z;
                return r;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 p = IN.positionWS;
                float3 nGeo = normalize(IN.normalWS);

                float2 cuv = (p.xz - _ControlRect.xy) * _ControlRect.zw;
                float4 c0 = SAMPLE_TEXTURE2D(_Control0, sampler_Control0, cuv);
                float4 c1 = SAMPLE_TEXTURE2D(_Control1, sampler_Control0, cuv);

                float slope = 1.0 - nGeo.y;
                float rockSlope = smoothstep(_RockSlopeMin, _RockSlopeMax, slope);

                float w[6];
                w[0] = c0.r; w[1] = c0.g; w[2] = c0.b; w[3] = c0.a;
                w[4] = c1.r; w[5] = max(c1.g, rockSlope);
                // Chỗ dốc thì đá lấn các lớp khác chứ không chỉ cộng thêm.
                [unroll] for (int k = 0; k < 5; k++) w[k] *= (1.0 - rockSlope);

                float tiles[6] = { _Tiling0.x, _Tiling0.y, _Tiling0.z, _Tiling0.w, _Tiling1.x, _Tiling1.y };

                Layer L[6];
                float hmax = -1e5;
                [unroll] for (int i = 0; i < 6; i++)
                {
                    L[i] = (Layer)0;
                    if (w[i] > 0.003)
                    {
                        if (i == 5) L[i] = SampleRockTriplanar(p, nGeo, tiles[i]);
                        else        L[i] = SampleLayer(p.xz / tiles[i], i);
                        hmax = max(hmax, w[i] + L[i].height * _HeightBlend);
                    }
                }

                float3 albedo = 0; float3 nrm = 0; float sm = 0; float ao = 0; float wsum = 0;
                [unroll] for (int j = 0; j < 6; j++)
                {
                    if (w[j] > 0.003)
                    {
                        float bw = max(0.0, w[j] + L[j].height * _HeightBlend - hmax + _HeightBlend);
                        albedo += L[j].albedo * bw;
                        nrm += L[j].normalTS * bw;
                        sm += L[j].smoothness * bw;
                        ao += L[j].ao * bw;
                        wsum += bw;
                    }
                }
                wsum = max(wsum, 1e-4);
                albedo /= wsum; nrm = normalize(nrm); sm /= wsum; ao /= wsum;

                // Mảng màu lớn phá lặp texture khi nhìn từ xa.
                float macro = EnvFbm(p.xz * _MacroScale);
                albedo *= lerp(1.0 - _MacroStrength, 1.0 + _MacroStrength * 0.6, macro);
                albedo *= _Tint0.rgb;

                float wet = EnvWetness(p.y, _WetTrail, _DampBelowHigh);
                EnvApplyWet(wet, albedo, sm, nrm);

                // Pháp tuyến tiếp tuyến -> thế giới. UV lấy theo XZ nên hệ trục
                // tiếp tuyến gần như cố định: T = +X, B = +Z.
                // Vách đứng quay ±X (mép lưới vùng chơi ở x=0 / x=96): +X trừ hình
                // chiếu thành vector 0, normalize ra NaN → chấm đen, và nước khúc xạ
                // kéo nó thành vệt. Khi đó lấy +Z làm tiếp tuyến.
                float3 tRaw = float3(1, 0, 0) - nGeo * nGeo.x;
                float3 t = dot(tRaw, tRaw) > 1e-6 ? normalize(tRaw) : float3(0, 0, 1);
                float3 b = normalize(cross(nGeo, t));
                float3 normalWS = normalize(nrm.x * t + nrm.y * b + nrm.z * nGeo);

                InputData inputData = EnvInputData(p, normalWS, IN.positionCS, IN.fogFactor);
                SurfaceData s = (SurfaceData)0;
                s.albedo = albedo;
                s.metallic = 0;
                s.smoothness = sm;
                s.occlusion = ao;
                s.normalTS = nrm;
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
