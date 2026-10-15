// Sương sông và mây rìa map.
//
// Tấm trong suốt nằm ngang, nhiễu trôi chậm. Mờ dần ở chỗ cắt vào mặt đất
// (so độ sâu cảnh — "soft particle") để không lộ đường cắt thẳng, và mờ dần
// khi camera lại gần để sương không che mất trận đánh lúc zoom vào.
// Sương dày hơn khi triều thấp (_TideWaterY thấp): bãi bồi lộ ra bốc hơi.

Shader "BachDang/Mist"
{
    Properties
    {
        _Color ("Mau suong", Color) = (0.86, 0.84, 0.78, 1)
        _Density ("Do day", Range(0, 1)) = 0.45
        _NoiseScale ("Kich thuoc mang suong", Float) = 0.025
        _Scroll ("Toc do troi (xy)", Vector) = (0.6, 0.15, 0, 0)
        _SoftDepth ("Do mem cho cat mat dat", Float) = 2.5
        _NearFade ("Mo khi camera gan (bat dau, het)", Vector) = (25, 60, 0, 0)
        _EdgeFade ("Mo o mep tam (theo UV)", Range(0.01, 0.5)) = 0.3
        _LowTideBoost ("Day them khi trieu thap", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+50" }

        Pass
        {
            Name "Mist"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "EnvCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float4 _Scroll;
                float4 _NearFade;
                float  _Density;
                float  _NoiseScale;
                float  _SoftDepth;
                float  _EdgeFade;
                float  _LowTideBoost;
            CBUFFER_END

            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct V
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float fog : TEXCOORD3;
            };

            V vert (A i)
            {
                V o;
                VertexPositionInputs p = GetVertexPositionInputs(i.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.uv = i.uv;
                o.screenPos = ComputeScreenPos(p.positionCS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag (V i) : SV_Target
            {
                float2 w = i.positionWS.xz * _NoiseScale;
                float t = _Time.y * 0.01;
                float n = EnvFbm(w + _Scroll.xy * t);
                n = n * 0.65 + EnvFbm(w * 2.3 - _Scroll.yx * t * 1.7) * 0.35;
                float cover = smoothstep(0.35, 0.8, n);

                float2 e = min(i.uv, 1 - i.uv);
                float edge = smoothstep(0, _EdgeFade, min(e.x, e.y));

                float2 suv = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float scene = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                float soft = saturate((scene - i.screenPos.w) / max(_SoftDepth, 0.01));

                float camDist = distance(_WorldSpaceCameraPos, i.positionWS);
                float near = smoothstep(_NearFade.x, _NearFade.y, camDist);

                float low = saturate((_EnvHighTideY - _TideWaterY) / 2.0) * _LowTideBoost;
                float a = cover * edge * soft * near * saturate(_Density + low);

                // Sương bắt màu nắng chiều ở phía ngược sáng.
                Light sun = GetMainLight();
                float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                float back = pow(saturate(dot(-v, sun.direction)), 4);
                float3 col = _Color.rgb * (SampleSH(float3(0, 1, 0)) * 0.9 + sun.color * (0.35 + back * 0.6));
                col = MixFog(col, i.fog);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
