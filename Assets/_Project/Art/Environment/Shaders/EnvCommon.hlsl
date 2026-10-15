// Phần dùng chung cho các shader môi trường Bạch Đằng (mặt đất, thực vật, đá).
//
// Ba thứ mọi bề mặt ngoài trời đều phải khớp nhau, nên gom về một chỗ:
//  - Vệt ướt theo thủy triều: đọc _TideWaterY do TideShaderBridge đẩy lên.
//    Bùn, rễ đước, chân đá đều phải tối và bóng đúng cùng một mực nước.
//  - Gió: một hướng và một nhịp chung (_EnvWind), cây cỏ lắc cùng pha lớn.
//  - Bóng đổ: pass ShadowCaster tự viết để không phụ thuộc CBUFFER của Lit.

#ifndef BACHDANG_ENV_COMMON_INCLUDED
#define BACHDANG_ENV_COMMON_INCLUDED

// Mực nước hiện tại (TideShaderBridge) và mực triều cao (EnvironmentGlobals).
float _TideWaterY;
float _EnvHighTideY;
// xy: hướng gió trên mặt phẳng XZ, z: cường độ, w: tốc độ.
float4 _EnvWind;
// Điểm camera đang nhìn (xyz) và bán kính vùng làm mờ (w). EnvironmentGlobals đặt.
float4 _EnvFocus;

// Cây nằm giữa camera và điểm đang nhìn thì bị đục lỗ dither theo điểm ảnh:
// người chơi luôn thấy thuyền, bệ xây, Ngô Quyền dưới tán rừng. Dither chứ
// không trong suốt để vẫn là vật liệu đục (rẻ, không phải sắp xếp).
// Thêm: MỌI thực vật sát ống kính (dưới ~6 đơn vị) cũng bị đục, để camera
// hạ thấp 12° hay lướt qua mép rừng không bị một tàu lá che kín màn hình.
void EnvOccluderClip(float3 positionWS, float4 positionCS, float amount)
{
    float3 cam = _WorldSpaceCameraPos;
    float nearFade = 1 - smoothstep(2.5, 6.0, distance(positionWS, cam));
    float fade = nearFade;
    if (amount > 0 && _EnvFocus.w > 0)
    {
        float3 seg = _EnvFocus.xyz - cam;
        float t = saturate(dot(positionWS - cam, seg) / max(dot(seg, seg), 1e-3));
        float d = length(positionWS - (cam + seg * t));
        fade = max(fade, (1 - smoothstep(_EnvFocus.w * 0.55, _EnvFocus.w, d)) * (1 - smoothstep(0.82, 0.97, t)) * amount * 0.92);
    }
    if (fade <= 0) return;
    const float bayer[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    uint2 p = uint2(positionCS.xy) % 4;
    float threshold = (bayer[p.y * 4 + p.x] + 0.5) / 16.0;
    clip(threshold - fade);
}

float EnvHash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

// Nhiễu giá trị 2D, đủ để phá lặp texture và tạo mảng màu lớn.
float EnvValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * (3.0 - 2.0 * f);
    float a = EnvHash21(i);
    float b = EnvHash21(i + float2(1, 0));
    float c = EnvHash21(i + float2(0, 1));
    float d = EnvHash21(i + float2(1, 1));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float EnvFbm(float2 p)
{
    float v = 0.0;
    float a = 0.5;
    [unroll] for (int k = 0; k < 4; k++)
    {
        v += a * EnvValueNoise(p);
        p = p * 2.03 + 17.1;
        a *= 0.5;
    }
    return v;
}

// Độ ướt 0..1 tại cao độ y.
//  - Dưới mặt nước: ướt hẳn.
//  - Trên mặt nước: nhạt dần trong dải trailHeight (nước vừa rút còn đọng).
//  - Dưới mực triều cao: luôn ẩm một phần — bãi bồi ngày nào cũng ngập.
float EnvWetness(float y, float trailHeight, float dampAmount)
{
    float above = y - _TideWaterY;
    float wet = above < 0 ? 1.0 : saturate(1.0 - above / max(trailHeight, 0.001));
    wet *= wet;
    float damp = saturate((_EnvHighTideY + 0.15 - y) / 0.6) * dampAmount;
    return max(wet, damp);
}

// Áp độ ướt lên vật liệu PBR: tối màu, tăng bóng, làm phẳng pháp tuyến.
void EnvApplyWet(float wet, inout float3 albedo, inout float smoothness, inout float3 normalTS)
{
    albedo *= lerp(1.0, 0.52, wet);
    smoothness = lerp(smoothness, 0.82, wet * 0.9);
    normalTS = normalize(lerp(normalTS, float3(0, 0, 1), wet * 0.6));
}

// ---------------------------------------------------------------- bóng đổ
float3 _LightDirection;
float3 _LightPosition;

float4 EnvShadowPositionCS(float3 positionWS, float3 normalWS)
{
#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
#else
    float3 lightDirectionWS = _LightDirection;
#endif
    float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
#if UNITY_REVERSED_Z
    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#else
    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
#endif
    return positionCS;
}

// Điền InputData cho UniversalFragmentPBR.
InputData EnvInputData(float3 positionWS, float3 normalWS, float4 positionCS, float fogFactor)
{
    InputData d = (InputData)0;
    d.positionWS = positionWS;
    d.positionCS = positionCS;
    d.normalWS = normalWS;
    d.viewDirectionWS = SafeNormalize(GetWorldSpaceViewDir(positionWS));
    d.shadowCoord = TransformWorldToShadowCoord(positionWS);
    d.fogCoord = fogFactor;
    d.vertexLighting = half3(0, 0, 0);
    d.bakedGI = SampleSH(normalWS);
    d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(positionCS);
    d.shadowMask = half4(1, 1, 1, 1);
    return d;
}

#endif
