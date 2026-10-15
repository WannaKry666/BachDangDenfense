// Vệt nước ướt để lại trên cọc khi triều rút.
//
// Cọc Bạch Đằng nằm chìm suốt lúc triều cao rồi nhô dần lên khi nước rút, và
// ngưỡng 40% là toàn bộ cơ chế lõi của game. Người chơi cần biết cọc đã lộ ra
// tới đâu — nhưng mặt nước nhìn từ camera nghiêng 50 độ thì gần như một đường
// mảnh, rất khó đọc.
//
// Vệt ướt giải đúng việc đó: phần thân cọc vừa ra khỏi nước còn sẫm và bóng,
// khô dần lên phía trên. Người chơi đọc được "nước vừa rút bao nhiêu" ngay
// trên chính cái cọc, không phải suy từ mặt nước.
//
// Mực nước vào shader qua biến toàn cục _TideWaterY, do TideShaderBridge đẩy
// xuống mỗi khung hình. Dùng biến toàn cục chứ không phải thuộc tính vật liệu
// để mọi vật dùng shader này luôn khớp nhau, khỏi phải đi cập nhật từng cái.

Shader "BachDang/WetLine"
{
    Properties
    {
        _BaseMap ("Texture mau", 2D) = "white" {}
        _BaseColor ("Mau nen", Color) = (1,1,1,1)

        [Header(Vet uot)]
        _WetTint ("Mau nhan luc uot", Color) = (0.42, 0.44, 0.48, 1)
        _TrailHeight ("Chieu cao vet uot", Float) = 0.9
        _LineWidth ("Be day duong muc nuoc", Float) = 0.06
        _LineTint ("Mau duong muc nuoc", Color) = (0.72, 0.78, 0.74, 1)

        [Header(Do bong)]
        _WetSmoothness ("Bong luc uot", Range(0,1)) = 0.85
        _DrySmoothness ("Bong luc kho", Range(0,1)) = 0.15
        _SpecStrength ("Cuong do bong nang", Float) = 0.8
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float4 _WetTint;
                float4 _LineTint;
                float  _TrailHeight;
                float  _LineWidth;
                float  _WetSmoothness;
                float  _DrySmoothness;
                float  _SpecStrength;
            CBUFFER_END

            // Mực nước hiện tại, tính bằng toạ độ thế giới. Nằm ngoài CBUFFER
            // vì đây là biến toàn cục, không phải thuộc tính của vật liệu.
            float _TideWaterY;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _BaseMap);
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, IN.uv).rgb
                              * _BaseColor.rgb;

                // Cao hơn mặt nước bao nhiêu. Âm nghĩa là còn chìm.
                float above = IN.positionWS.y - _TideWaterY;

                // Chìm thì ướt hẳn; vừa nhô lên thì còn ướt và khô dần theo
                // chiều cao. Đây là xấp xỉ: đúng ra phải nhớ mực nước cao nhất
                // gần đây, nhưng triều rút đều nên khoảng cách tới mặt nước
                // chính là thước đo "vừa ra khỏi nước bao lâu".
                float wet = above < 0
                          ? 1.0
                          : saturate(1.0 - above / max(_TrailHeight, 0.001));
                wet = wet * wet;   // khô nhanh ở gần mép, kéo đuôi nhạt lên trên

                albedo = lerp(albedo, albedo * _WetTint.rgb, wet);

                // Đường sáng mảnh ngay tại mặt nước — chỗ nước đọng bám vào.
                // Đừng đặt tên biến là 'line': HLSL giữ chỗ từ đó cho kiểu
                // primitive của geometry shader, dùng làm tên biến là lỗi cú pháp.
                // Pha nhẹ thôi (0.28). Để 0.55 thì ra vạch sơn trắng vòng quanh
                // cọc chứ không ra ngấn nước.
                float waterLine = 1.0 - saturate(abs(above) / max(_LineWidth, 0.001));
                albedo = lerp(albedo, albedo * _LineTint.rgb * 1.6, waterLine * 0.28);

                float smoothness = lerp(_DrySmoothness, _WetSmoothness, wet);

                float3 normalWS = normalize(IN.normalWS);
                float4 shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                Light mainLight = GetMainLight(shadowCoord);

                float ndotl = saturate(dot(normalWS, mainLight.direction));
                float3 lit = mainLight.color * ndotl * mainLight.shadowAttenuation;
                float3 ambient = SampleSH(normalWS);

                float3 viewDir = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float3 halfDir = normalize(mainLight.direction + viewDir);
                float spec = pow(saturate(dot(normalWS, halfDir)), exp2(smoothness * 9.0) + 1.0);

                float3 color = albedo * (lit + ambient)
                             + mainLight.color * spec * _SpecStrength * smoothness
                               * mainLight.shadowAttenuation;

                return half4(color, 1.0);
            }
            ENDHLSL
        }

        // Cọc vẫn phải đổ bóng như mọi vật khác.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
    }

    Fallback "Universal Render Pipeline/Lit"
}
