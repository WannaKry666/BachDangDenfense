// Bầu trời Bạch Đằng: CHỈ có trời.
//
// Lấy nửa trên từ HDRI trời trống (như Skybox/Cubemap), còn quanh và dưới
// đường chân trời thay bằng dải mù đúng màu sương của cảnh (unity_FogColor).
// Mọi thứ ở xa — mặt biển, núi — đều nhạt dần về đúng màu đó, nên không
// còn đường nối giữa đất và trời, cũng không còn "đồng cát" của nửa dưới
// HDRI. Phía mặt trời dải mù ửng nắng (tán xạ) cho khớp ánh chiều.
Shader "BachDang/SkyHorizon"
{
    Properties
    {
        [NoScaleOffset] _Tex ("Bau troi (HDRI cubemap)", Cube) = "grey" {}
        [Gamma] _Tint ("Mau nhan", Color) = (0.5, 0.5, 0.5, 0.5)
        _Exposure ("Phoi sang", Range(0, 8)) = 1
        _Rotation ("Xoay (do)", Range(0, 360)) = 0
        [Header(Mu chan troi)]
        _HazeBottom ("Duoi goc nay la mu dac (do)", Range(-20, 10)) = -3
        _HazeTop ("Tren goc nay la troi that (do)", Range(0, 40)) = 12
        _HazeCurve ("Do cong chuyen tiep", Range(0.3, 4)) = 1.4
        _HazeLift ("Sang them cua dai mu", Range(0.5, 2)) = 1
        _SunGlow ("Ung nang phia mat troi", Range(0, 3)) = 0.6
        _SunGlowPower ("Do gom cua vung ung nang", Range(1, 64)) = 6
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURECUBE(_Tex); SAMPLER(sampler_Tex);

            CBUFFER_START(UnityPerMaterial)
                half4 _Tex_HDR;
                half4 _Tint;
                half  _Exposure;
                float _Rotation;
                float _HazeBottom;
                float _HazeTop;
                float _HazeCurve;
                float _HazeLift;
                float _SunGlow;
                float _SunGlowPower;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; float3 rotDir : TEXCOORD1; };

            V vert (A i)
            {
                V o;
                float r = _Rotation * PI / 180.0;
                float s, c; sincos(r, s, c);
                float3 p = i.positionOS.xyz;
                o.rotDir = float3(c * p.x - s * p.z, p.y, s * p.x + c * p.z);
                o.dir = p;
                o.positionCS = TransformObjectToHClip(p);
                return o;
            }

            half4 frag (V i) : SV_Target
            {
                float3 d = normalize(i.dir);
                // Như Skybox/Cubemap: màu nhấn 0,5 (gamma) là trung tính (×4,59 trong không gian tuyến tính).
                half4 tex = SAMPLE_TEXTURECUBE(_Tex, sampler_Tex, i.rotDir);
                half3 sky = DecodeHDREnvironment(tex, _Tex_HDR) * _Tint.rgb * 4.59479 * _Exposure;

                float elev = degrees(asin(clamp(d.y, -1, 1)));
                float t = pow(saturate((elev - _HazeBottom) / max(_HazeTop - _HazeBottom, 0.01)), _HazeCurve);
                t = t * t * (3 - 2 * t);

                Light sun = GetMainLight();
                float glow = pow(saturate(dot(d, sun.direction)), _SunGlowPower) * _SunGlow;
                half3 haze = unity_FogColor.rgb * _HazeLift + sun.color * unity_FogColor.rgb * glow;
                return half4(lerp(haze, sky, t), 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
