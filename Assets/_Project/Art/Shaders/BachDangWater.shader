// Mặt nước sông Bạch Đằng.
//
// Bốn thứ shader này phải làm, theo thứ tự quan trọng với lối chơi:
//
//  1. NHÌN XUYÊN ĐƯỢC. Bãi cọc nằm dưới đáy và người chơi phải thấy nó lộ dần
//     khi triều rút — đó là toàn bộ cơ chế lõi. Nước đục kín là hỏng game chứ
//     không phải xấu. Độ đục tăng dần theo bề dày cột nước.
//  2. KHÚC XẠ. Lệch ảnh nền theo gợn sóng, đủ để mặt nước không phẳng lì.
//  3. BỌT Ở ĐƯỜNG GIAO. Viền trắng nơi nước chạm bờ, chạm cọc, chạm thân
//     thuyền — đây là thứ nói cho người chơi biết cọc đã nhô lên tới đâu.
//  4. GỢN SÓNG. Tổng vài sóng sin lệch pha, không dùng texture.
//
// Cần Depth Texture và Opaque Texture bật trong URP asset. PC_RPAsset đã bật.

Shader "BachDang/Water"
{
    Properties
    {
        [Header(Mau nuoc)]
        _ShallowColor ("Mau cho nong", Color) = (0.30, 0.52, 0.52, 1)
        _DeepColor    ("Mau cho sau",  Color) = (0.05, 0.14, 0.18, 1)
        _DepthFade    ("Be day dat mau sau", Float) = 3.5
        _MaxAlpha     ("Do duc toi da", Range(0,1)) = 0.86

        [Header(Bot o duong giao)]
        _FoamColor    ("Mau bot", Color) = (0.86, 0.90, 0.88, 1)
        _FoamDistance ("Be rong vien bot", Float) = 0.55
        _FoamCutoff   ("Nguong bot", Range(0,1)) = 0.35

        [Header(Song)]
        _WaveScale    ("Mat do song", Float) = 0.35
        _WaveSpeed    ("Toc do song", Float) = 0.35
        _WaveStrength ("Do gon", Float) = 0.06

        [Header(Khuc xa va bong sang)]
        _Refraction   ("Do lech khuc xa", Float) = 0.22
        _Smoothness   ("Do bong", Range(0,1)) = 0.88
        _SpecStrength ("Cuong do bong nang", Float) = 1.6

        [Header(Song lung va song bo)]
        _SwellHeight ("Bien do song lung (don vi)", Float) = 0.07
        _SwellLength ("Buoc song lung (don vi)", Float) = 11
        _SwellSpeed ("Toc do song lung", Float) = 1.1
        _SwellDir ("Huong song lung (xy)", Vector) = (-1, 0.25, 0, 0)
        _EdgeCalm ("Lang song sat mep luoi (don vi)", Float) = 6
        _DetailStrength ("Gon chi tiet", Float) = 0.35
        _DetailScale ("Mat do gon chi tiet", Float) = 1.6
        _ShoreWaves ("Song bot xo vao bo", Range(0, 1)) = 0.6
        _ShoreWidth ("Be rong vung song bo", Float) = 1.4
        _WakeStrength ("Vet song sau thuyen", Range(0, 1)) = 0.55

        [Header(Dong chay)]
        [NoScaleOffset] _FlowMap ("Ban do dong chay (EnvFlowMapBaker)", 2D) = "gray" {}
        _FlowRect ("Vung flow map (xmin zmin 1/rong 1/dai)", Vector) = (0, 0, 0, 0)
        _FlowSpeed ("Nhip dong chay", Float) = 0.3
        _FlowStretch ("Quang troi moi nhip (don vi)", Float) = 1.6
        _FlowStreaks ("Vet bot troi theo dong", Range(0, 1)) = 0.16
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }

            // ZWrite tắt: nước là mặt trong suốt, ghi chiều sâu là nó tự che
            // mất phần khúc xạ của chính mình.
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float  _DepthFade;
                float  _MaxAlpha;
                float4 _FoamColor;
                float  _FoamDistance;
                float  _FoamCutoff;
                float  _WaveScale;
                float  _WaveSpeed;
                float  _WaveStrength;
                float  _Refraction;
                float  _Smoothness;
                float  _SpecStrength;
                float  _SwellHeight;
                float  _SwellLength;
                float  _SwellSpeed;
                float4 _SwellDir;
                float  _EdgeCalm;
                float  _DetailStrength;
                float  _DetailScale;
                float  _ShoreWaves;
                float  _ShoreWidth;
                float  _WakeStrength;
                float4 _FlowRect;
                float  _FlowSpeed;
                float  _FlowStretch;
                float  _FlowStreaks;
            CBUFFER_END

            TEXTURE2D(_FlowMap); SAMPLER(sampler_FlowMap);
            // Chiều và độ mạnh dòng chảy theo con nước (TideShaderBridge): dương = xuôi ra
            // biển, âm = triều lên đẩy nước ngược vào sông.
            float _TideFlow;

            // Vệt sóng sau thuyền: WaterWakes đẩy tối đa 16 thuyền.
            // xy = vị trí XZ, zw = vận tốc XZ (đơn vị/giây).
            float4 _WakePoints[16];
            float  _WakeCount;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float4 screenPos   : TEXCOORD1;
                float3 normalWS    : TEXCOORD2;
            };

            // Sóng lừng: hai sóng lệch hướng, chỉ dịch dọc để bọt mép bờ (so độ
            // sâu) không bị kéo lệch. Lặng dần sát mép lưới nước: mặt nước mở
            // rộng ngoài biển chỉ có 8 đỉnh, dập dềnh lệch nhau ở chỗ nối là lộ khe.
            float SwellMask (float3 p)
            {
                float dx = min(p.x, 96.0 - p.x);
                float dz = min(p.z + 10.0, 66.0 - p.z);   // vùng chơi z −10..66
                return saturate(min(dx, dz) / max(_EdgeCalm, 0.01));
            }

            float3 Swell (float3 p, out float3 n)
            {
                float2 d1 = normalize(_SwellDir.xy + 1e-4);
                float2 d2 = float2(d1.x * 0.8 - d1.y * 0.6, d1.x * 0.6 + d1.y * 0.8);
                float k1 = 6.2831 / max(_SwellLength, 0.1), k2 = k1 * 1.63;
                float t = _Time.y * _SwellSpeed;
                float ph1 = dot(d1, p.xz) * k1 - t;
                float ph2 = dot(d2, p.xz) * k2 - t * 1.27 + 1.7;
                float a1 = _SwellHeight, a2 = _SwellHeight * 0.45;
                float mask = SwellMask(p);
                float h = (sin(ph1) * a1 + sin(ph2) * a2) * mask;
                float2 g = (d1 * cos(ph1) * a1 * k1 + d2 * cos(ph2) * a2 * k2) * mask;
                n = normalize(float3(-g.x, 1, -g.y));
                return float3(0, h, 0);
            }

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                float3 ws = TransformObjectToWorld(IN.positionOS.xyz);
                float3 swellN;
                ws += Swell(ws, swellN);
                OUT.positionWS = ws;
                OUT.positionCS = TransformWorldToHClip(ws);
                OUT.screenPos  = ComputeScreenPos(OUT.positionCS);
                OUT.normalWS   = normalize(TransformObjectToWorldNormal(IN.normalOS) + (swellN - float3(0, 1, 0)));
                return OUT;
            }

            float WHash (float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float WNoise (float2 p)
            {
                float2 i = floor(p), f = frac(p); float2 u = f * f * (3 - 2 * f);
                return lerp(lerp(WHash(i), WHash(i + float2(1, 0)), u.x), lerp(WHash(i + float2(0, 1)), WHash(i + 1), u.x), u.y);
            }

            // Gợn chi tiết: đạo hàm hai lớp nhiễu trôi ngược nhau — phá độ đều
            // của ba sóng sin, mặt nước lấp lánh li ti như gió lướt.
            float2 DetailSlope (float2 p, float t)
            {
                float e = 0.15;
                float2 a = p * _DetailScale + float2(t * 0.35, t * 0.2);
                float2 b = p * _DetailScale * 1.9 - float2(t * 0.25, -t * 0.3);
                float h0 = WNoise(a) + WNoise(b) * 0.5;
                float hx = WNoise(a + float2(e, 0)) + WNoise(b + float2(e, 0)) * 0.5;
                float hz = WNoise(a + float2(0, e)) + WNoise(b + float2(0, e)) * 0.5;
                return float2(hx - h0, hz - h0) / e;
            }

            // Bọt lốm đốm trôi theo dòng. Nhiễu đẳng hướng: kéo giãn theo hướng dòng thì chỗ
            // dòng đổi hướng (vũng, mũi cồn) vân cuộn thành vòng tròn đồng tâm. Cảm giác "chảy"
            // đến từ việc bị cuốn đi (off0/off1), không từ hình vệt.
            float Streak (float2 q)
            {
                float n = WNoise(q * 0.42) * (0.55 + 0.45 * WNoise(q * 1.35 + 5.1));
                return smoothstep(0.56, 0.78, n);
            }

            // Vệt sóng chữ V sau mỗi thuyền đang chạy + bọt trắng quanh thân.
            float Wakes (float2 p)
            {
                float foam = 0;
                int count = (int)_WakeCount;
                [loop] for (int i = 0; i < count; i++)
                {
                    float2 pos = _WakePoints[i].xy, vel = _WakePoints[i].zw;
                    float speed = length(vel);
                    if (speed < 0.2) continue;
                    float2 fwd = vel / speed, side = float2(-fwd.y, fwd.x);
                    float2 d = p - pos;
                    float along = -dot(d, fwd);          // dương = phía sau thuyền
                    float across = abs(dot(d, side));
                    float len = 2.5 + min(speed, 5.0) * 0.7;
                    if (along < -1.5 || along > len || across > len * 0.5) continue;
                    // Hai cánh chữ V mở góc ~19,5° (góc Kelvin).
                    float arm = abs(across - max(along, 0) * 0.35);
                    float fade = saturate(1 - along / len); fade *= fade * saturate(speed / 2.0);
                    // Cánh sóng mảnh, nhoè dần về cuối, đứt quãng theo nhiễu như bọt thật.
                    float vArm = saturate(1 - arm / (0.07 + along * 0.02)) * (0.35 + 0.65 * WNoise(float2(along * 1.3, across * 2.0) + _Time.y * 0.6));
                    float churn = saturate(1 - length(d) / 0.9) * 0.45 * WNoise(p * 4.0 + _Time.y * 1.5);
                    float streak = saturate(1 - across / 0.3) * saturate(1 - along / (len * 0.35)) * 0.3 * WNoise(float2(along * 2.0, across * 5.0) - _Time.y);
                    float grain = 0.6 + 0.4 * WNoise(p * 3.5 + _Time.y * 0.8);
                    foam = max(foam, (vArm * 0.8 + churn + streak) * fade * grain);
                }
                return saturate(foam);
            }

            // Tổng ba sóng sin lệch hướng và lệch pha. Ba là đủ để mắt không
            // bắt được nhịp lặp, thêm nữa chỉ tốn phép tính.
            float2 WaveSlope (float2 p, float t)
            {
                float2 slope = 0;
                slope += float2(cos(p.x * 1.00 + t * 1.10), cos(p.y * 0.90 - t * 0.90)) * 1.00;
                slope += float2(cos(p.y * 1.70 - t * 1.60), cos(p.x * 1.50 + t * 1.30)) * 0.55;
                slope += float2(cos((p.x + p.y) * 2.60 + t * 2.10),
                                cos((p.x - p.y) * 2.30 - t * 1.90)) * 0.28;
                return slope;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // Dòng chảy: gợn chi tiết bị cuốn theo flow map, hai lớp lệch nửa nhịp
                // đan chéo nhau để không thấy chỗ lớp bị kéo về đầu.
                float2 xz = IN.positionWS.xz;
                float2 flowUV = (xz - _FlowRect.xy) * _FlowRect.zw;
                float inRect = all(flowUV > 0) && all(flowUV < 1) ? 1 : 0;
                float4 fm = SAMPLE_TEXTURE2D(_FlowMap, sampler_FlowMap, flowUV);
                float2 flow = (fm.rg * 2 - 1) * fm.b * inRect * _TideFlow;
                float flowLen = length(flow);
                float cycle = _Time.y * _FlowSpeed;
                float ph0 = frac(cycle), ph1 = frac(cycle + 0.5);
                float w0 = 1 - abs(1 - 2 * ph0);
                float2 off0 = flow * ph0 * _FlowStretch;
                float2 off1 = flow * ph1 * _FlowStretch + saturate(flowLen * 4) * float2(3.7, 1.9);
                float2 detail = DetailSlope(xz - off0, _Time.y) * w0 + DetailSlope(xz - off1, _Time.y) * (1 - w0);

                float2 wave = xz * _WaveScale;
                float2 slope = WaveSlope(wave, _Time.y * _WaveSpeed) + detail * _DetailStrength;

                float3 normalWS = normalize(IN.normalWS
                                  + float3(slope.x, 0, slope.y) * _WaveStrength);

                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 1e-5);
                float surfaceEye = IN.screenPos.w;

                // Bề dày cột nước = khoảng cách từ mặt nước xuống thứ nằm dưới.
                float sceneEye = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float thickness = max(sceneEye - surfaceEye, 0);

                // Khúc xạ: lệch theo gợn sóng, mạnh dần theo bề dày. Chỗ nước
                // nông gần như không lệch, nếu không viền bờ sẽ bị kéo nhoè.
                float2 offset = slope * _Refraction * 0.01 * saturate(thickness);
                float2 refractUV = screenUV + offset;

                // Nếu chỗ vừa lệch tới lại là vật NẰM TRƯỚC mặt nước thì bỏ,
                // không thì thân thuyền bị bôi loang ra ngoài mạn.
                float refractEye = LinearEyeDepth(SampleSceneDepth(refractUV), _ZBufferParams);
                if (refractEye < surfaceEye) refractUV = screenUV;

                float3 behind = SampleSceneColor(refractUV);

                // Càng sâu càng đục. Đây là thứ để người chơi vẫn đọc được bãi
                // cọc dưới đáy chứ không chỉ để đẹp.
                float fade = saturate(thickness / max(_DepthFade, 0.01));
                float3 waterTint = lerp(_ShallowColor.rgb, _DeepColor.rgb, fade);
                float alpha = fade * _MaxAlpha;
                float3 color = lerp(behind, waterTint, alpha);

                // Bọt ở đường giao: dải hẹp nơi bề dày cột nước gần bằng 0,
                // tức mép bờ, chân cọc, thân thuyền.
                //
                // Gợn bọt dùng tần số thấp và biên độ nhỏ. Tần số cao ăn vào
                // lưới pixel dọc mép bờ và sinh vân moiré — nhìn ra đường kẻ
                // sọc chứ không ra bọt.
                float edge = 1.0 - saturate(thickness / max(_FoamDistance, 0.01));
                float ripple = 0.5 + 0.5 * sin((IN.positionWS.x + IN.positionWS.z) * 0.9
                                               + _Time.y * 1.6 + slope.x * 1.2);
                float foam = smoothstep(_FoamCutoff, 1.0, edge * (0.80 + 0.20 * ripple));
                // Sóng bọt xô vào bờ: dải bọt chạy từ ngoài vào theo bề dày cột
                // nước, vỡ ra khi tới mép. Nhiễu chặt từng đoạn cho khỏi thành vòng đều.
                float shoreZone = saturate(1 - thickness / max(_ShoreWidth, 0.01));
                float band = frac(thickness / max(_ShoreWidth, 0.01) * 2.2 + _Time.y * 0.35
                                  + WNoise(IN.positionWS.xz * 0.35) * 1.5);
                float crest = smoothstep(0.78, 0.95, band) * (1 - smoothstep(0.95, 1.0, band));
                float breakUp = smoothstep(0.35, 0.65, WNoise(IN.positionWS.xz * 1.7 + _Time.y * 0.2));
                foam = max(foam, crest * shoreZone * breakUp * _ShoreWaves);

                if (flowLen > 0.02)
                {
                    // Vệt bọt trôi theo dòng, chỉ chỗ nước đủ sâu (sát bờ đã có bọt bờ).
                    float streak = Streak(xz - off0) * w0 + Streak(xz - off1) * (1 - w0);
                    foam = max(foam, streak * _FlowStreaks * saturate(flowLen * 1.5) * saturate(thickness - 0.4));
                }
                foam = max(foam, Wakes(IN.positionWS.xz) * _WakeStrength);
                color = lerp(color, _FoamColor.rgb, foam);

                // Bóng nắng trên mặt nước, tính từ đèn chính.
                Light mainLight = GetMainLight();
                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 halfDir = normalize(mainLight.direction + viewDir);
                float spec = pow(saturate(dot(normalWS, halfDir)), exp2(_Smoothness * 10.0) + 1.0);
                color += mainLight.color * spec * _SpecStrength;

                // Mép bờ mờ dần cho khỏi thấy đường cắt, chỗ có bọt thì đặc lại.
                float outAlpha = saturate(max(saturate(thickness / 0.25), foam));
                // Sương xa như mọi vật khác trong cảnh: mặt biển nhạt dần vào đúng
                // màu dải mù chân trời của skybox (BachDang/SkyHorizon) — không còn
                // vệt nước sẫm cắt ngang chân trời.
                color = MixFog(color, ComputeFogFactor(TransformWorldToHClip(IN.positionWS).z));
                return half4(color, outAlpha);
            }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Unlit"
}
