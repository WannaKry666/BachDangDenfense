// Khối sương biển che cửa sông phía địch (điểm sinh thuyền Nam Hán).
//
// Tấm sương phẳng chỉ đặc khi nhìn ngang; camera RTS nhìn xuống 30–85° thì
// nhìn xuyên qua tấm. Ở đây tính sương THEO THỂ TÍCH: lấy đoạn tia nhìn nằm
// trong hộp (cắt bởi độ sâu cảnh — thuyền, đảo trong sương bị nuốt dần theo
// độ sâu), tích phân mật độ dọc đoạn đó. Mật độ:
//  - tăng dần theo trục X từ _RampStart tới _RampEnd (thuyền ló ra từ sương),
//  - giảm theo độ cao (sương sát mặt nước, đỉnh tơi),
//  - cuộn bằng nhiễu trôi chậm theo gió để không thành bức tường phẳng.
// Màu bắt nắng chiều (ngược sáng thì sáng vàng), hoà vào sương cảnh.
Shader "BachDang/FogVolume"
{
    Properties
    {
        _Color ("Mau suong", Color) = (0.80, 0.80, 0.76, 1)
        _Density ("Mat do (moi don vi)", Float) = 0.35
        _RampStart ("Bat dau day (x)", Float) = 84
        _RampEnd ("Day hoan toan (x)", Float) = 98
        _HeightFalloff ("Mong dan theo do cao", Float) = 0.18
        _NoiseScale ("Kich thuoc cuon suong", Float) = 0.06
        _NoiseStrength ("Do cuon", Range(0, 1)) = 0.55
        _Drift ("Troi theo gio (xz)", Vector) = (-0.6, 0.15, 0, 0)
        _Steps ("So buoc tich phan", Range(4, 24)) = 8
        _EdgeWobble ("Mep suong loi lom (don vi)", Float) = 14
        _WallStart ("Bat dau dung thanh tuong (x)", Float) = 125
        _WallEnd ("Tuong suong cao nhat (x)", Float) = 170
        _FarStart ("Bat dau tan ra phia bien (x)", Float) = 100000
        _FarEnd ("Tan het (x)", Float) = 100001
        _TopWobble ("Dinh suong nhap nho (don vi)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+40" }

        Pass
        {
            Name "FogVolume"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "EnvCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Drift;
                float  _Density;
                float  _RampStart;
                float  _RampEnd;
                float  _HeightFalloff;
                float  _NoiseScale;
                float  _NoiseStrength;
                float  _Steps;
                float  _EdgeWobble;
                float  _WallStart;
                float  _WallEnd;
                float  _FarStart;
                float  _FarEnd;
                float  _TopWobble;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float4 screenPos : TEXCOORD1; };

            V vert (A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.screenPos = ComputeScreenPos(p.positionCS);
                return o;
            }

            float DensityAt (float3 p, float t)
            {
                // Mép sương lồi lõm theo z VÀ theo độ cao (trôi chậm): hai lớp nhiễu,
                // để mép trong không thành bức tường thẳng đứng. Biên độ tổng ±1,3 × _EdgeWobble.
                float wob = (EnvValueNoise(float2(p.z * 0.06, p.y * 0.09 + t * 0.012)) - 0.5) * 2.0 * _EdgeWobble
                          + (EnvValueNoise(float2(p.z * 0.17 + 7.0, p.y * 0.2 - t * 0.02)) - 0.5) * 0.6 * _EdgeWobble;
                float ramp = smoothstep(_RampStart, _RampEnd, p.x + wob);
                ramp *= ramp;
                // Phía ngoài khơi dải mù tan dần: chỉ trùm cửa sông (điểm sinh thuyền),
                // còn biển xa để lộ ra và nhạt vào chân trời theo sương chung của cảnh.
                ramp *= 1 - smoothstep(_FarStart, _FarEnd, p.x - wob * 0.6);
                // Hai mép Bắc/Nam mờ dần về phía hai bờ xa: khỏi thành cột sương thẳng khi nhìn từ bên.
                float3 bmin = TransformObjectToWorld(float3(-0.5, -0.5, -0.5));
                float3 bmax = TransformObjectToWorld(float3(0.5, 0.5, 0.5));
                float edgeZ = min(p.z - min(bmin.z, bmax.z), max(bmin.z, bmax.z) - p.z);
                edgeZ += (EnvValueNoise(float2(p.x * 0.07, t * 0.01 + 3.0)) - 0.5) * 16.0;
                ramp *= smoothstep(0.0, 28.0, edgeZ);
                float topY = max(bmin.y, bmax.y);
                // Đỉnh sương thấp ở mép trong (đủ trùm kỳ hạm ~9) rồi dâng dần ra biển:
                // nhìn từ bên là một dải sương cuộn vào chứ không phải bức tường đứng.
                float topHere = min(topY, lerp(13.0, topY, smoothstep(_RampEnd, _WallEnd, p.x)));
                // Đỉnh nhấp nhô thành từng cuộn, không phẳng như mặt bàn.
                topHere += (EnvValueNoise(p.xz * 0.05 + _Drift.xy * t * 0.01) - 0.5) * 2.0 * _TopWobble;
                ramp *= smoothstep(0.0, 6.0, topHere - p.y);
                float baseY = _TideWaterY;
                // Xa dần về phía biển, sương dựng thành vách cao: che chân trời
                // (skybox chụp sẵn ở hướng này có đảo, thuyền không khớp góc nhìn).
                float wall = smoothstep(_WallStart, _WallEnd, p.x);
                float h = exp(-max(p.y - baseY, 0) * _HeightFalloff * lerp(1.0, 0.08, wall));
                // 2 lớp nhiễu thay vì fbm 4 tầng: rẻ gấp 3, ở tầm camera RTS không thấy khác.
                float n = EnvValueNoise(p.xz * _NoiseScale + _Drift.xy * t * 0.02) * 0.65
                        + EnvValueNoise(float2(p.x + p.y * 3.0, p.z) * _NoiseScale * 2.7 + _Drift.xy * t * 0.035) * 0.35;
                float roll = lerp(1, saturate(n * 1.6 - 0.15), _NoiseStrength);
                return _Density * ramp * h * roll;
            }

            half4 frag (V i) : SV_Target
            {
                // Hộp trong không gian thế giới (đối tượng không xoay).
                float3 bmin = TransformObjectToWorld(float3(-0.5, -0.5, -0.5));
                float3 bmax = TransformObjectToWorld(float3(0.5, 0.5, 0.5));
                float3 lo = min(bmin, bmax), hi = max(bmin, bmax);

                float3 ro = _WorldSpaceCameraPos;
                float3 rd = normalize(i.positionWS - ro);
                float3 inv = 1.0 / (rd + (rd == 0) * 1e-6);
                float3 t0 = (lo - ro) * inv, t1 = (hi - ro) * inv;
                float tNear = max(max(min(t0.x, t1.x), min(t0.y, t1.y)), max(min(t0.z, t1.z), 0));
                float tFar = min(min(max(t0.x, t1.x), max(t0.y, t1.y)), max(t0.z, t1.z));

                // Cắt bởi độ sâu cảnh: vật trong sương bị che dần theo khoảng cách.
                float2 suv = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float sceneEye = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float3 camFwd = -UNITY_MATRIX_V[2].xyz;
                float sceneT = sceneEye / max(dot(rd, camFwd), 1e-4);
                tFar = min(tFar, sceneT);
                // Cắt đầu đoạn tia ở mặt phẳng x = mép sương (mật độ trước đó bằng 0).
                float xEdge = _RampStart - _EdgeWobble * 1.3;
                if (abs(rd.x) > 1e-4)
                {
                    float tx = (xEdge - ro.x) / rd.x;
                    if (rd.x > 0) tNear = max(tNear, tx); else tFar = min(tFar, tx);
                }
                else if (ro.x < xEdge) return 0;
                if (tFar <= tNear) return 0;

                int steps = (int)_Steps;
                float dt = (tFar - tNear) / steps;
                // Lệch bước theo điểm ảnh (cố định theo thời gian): khử vân tầng mà không nháy sạn.
                float jitter = EnvHash21(floor(i.positionCS.xy)) * dt;
                float optical = 0;
                [loop] for (int k = 0; k < steps; k++)
                {
                    float3 p = ro + rd * (tNear + jitter + dt * k);
                    optical += DensityAt(p, _Time.y) * dt;
                }
                float alpha = 1 - exp(-optical);

                Light sun = GetMainLight();
                float back = pow(saturate(dot(rd, -sun.direction)), 5);
                float3 col = _Color.rgb * (SampleSH(float3(0, 1, 0)) * 0.85 + sun.color * (0.35 + back * 0.7));
                col = lerp(col, unity_FogColor.rgb, 0.5);
                return half4(col, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
