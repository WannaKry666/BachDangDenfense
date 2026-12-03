// Núi khép thung lũng Bạch Đằng (EnvMountains): đồi rừng ở chân, núi đá vôi dựng phía sau.
//
// Một mesh độ cao lớn hàng trăm đơn vị nên không dùng UV: đá chiếu ba mặt
// theo toạ độ thế giới (như BachDang/Rock, có vân tầng đá vôi). Sườn thoải và
// gờ đá phủ TÁN RỪNG vẽ thủ tục — từng tán tròn sáng ở đỉnh, tối ở kẽ, gồ
// lên theo pháp tuyến giả — vì ở khoảng cách này rải cây thật là phí.
//
// Camera RTS có thể lùi ra ngoài thung lũng (zoom 140, ngẩng tay). Lúc đó
// sườn núi nằm giữa camera và điểm đang nhìn (_EnvFocus) bị HẠ THẤP xuống
// dưới tia nhìn, giống tấm bản đồ bị cắt mép — núi không bao giờ che trận.
// Mọi pass (màu, độ sâu) dùng chung một phép hạ để độ sâu khớp hình.

Shader "BachDang/Mountain"
{
    Properties
    {
        [NoScaleOffset] _BaseMap ("Mau da", 2D) = "white" {}
        [NoScaleOffset][Normal] _BumpMap ("Phap tuyen da", 2D) = "bump" {}
        [NoScaleOffset] _MaskMap ("Mask R bong G AO B cao", 2D) = "white" {}
        _BaseColor ("Mau nhan da", Color) = (0.82, 0.8, 0.76, 1)
        _Tile ("O lap da (don vi)", Float) = 14
        _BumpScale ("Do manh phap tuyen", Range(0, 2)) = 1
        _Strata ("Van tang da voi", Range(0, 1)) = 0.45
        _StrataScale ("Khoang cach van tang", Float) = 3.5

        [Header(Tan rung)]
        _CanopyDark ("Tan rung toi", Color) = (0.13, 0.18, 0.09, 1)
        _CanopyLight ("Tan rung sang", Color) = (0.27, 0.33, 0.15, 1)
        _CanopyDry ("Tan rung ua (dinh cao)", Color) = (0.33, 0.33, 0.2, 1)
        _CrownSize ("Co tan cay (don vi)", Float) = 4.5
        _CanopySlope ("Do doc toi da con rung (normal.y)", Range(0, 1)) = 0.62
        _CanopySoft ("Mem mep rung", Range(0.01, 0.5)) = 0.16
        _CanopyBump ("Do go tan", Range(0, 2)) = 0.9
        _ForestTop ("Rung thua dan tren do cao", Float) = 70

        [Header(Ha nui truoc camera)]
        _SinkClearance ("Khoang ho duoi tia nhin", Float) = 6
        _SinkFloor ("Ha thap nhat toi do cao", Float) = 2
        _SinkRelief ("Do go doi o phan bi ha", Float) = 7
        _ValleyRect ("Long thung lung (xmin zmin xmax zmax)", Vector) = (-45, -44, 124, 92)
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

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseColor;
            float4 _CanopyDark;
            float4 _CanopyLight;
            float4 _CanopyDry;
            float  _Tile;
            float  _BumpScale;
            float  _Strata;
            float  _StrataScale;
            float  _CrownSize;
            float  _CanopySlope;
            float  _CanopySoft;
            float  _CanopyBump;
            float  _ForestTop;
            float  _SinkClearance;
            float  _SinkFloor;
            float  _SinkRelief;
            float4 _ValleyRect;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
        };

        // Hạ sườn núi nằm giữa camera và điểm nhìn xuống dưới TIA ĐÁY khung hình
        // (tia nhìn thấp nhất): phần sát camera tụt hẳn ra khỏi khung, phần gần
        // điểm nhìn bẹt xuống ngang mặt đất. s = khoảng cách dọc hướng nhìn (XZ),
        // lat = lệch ngang. Trả về mức đã hạ (0..1) để phần màu trải rừng lên chỗ bẹt.
        float3 MountainSink (float3 p, out float sunk)
        {
            sunk = 0;
            if (_EnvFocus.w <= 0) return p;
            float3 cam = _WorldSpaceCameraPos;
            float2 toF = _EnvFocus.xz - cam.xz;
            float lenF = length(toF);
            if (lenF < 1) return p;
            // Chỉ hạ khi CAMERA đã ra ngoài lòng thung lũng (zoom xa, lùi qua đỉnh núi).
            // Camera còn trong thung lũng thì núi không thể nằm giữa nó và trận.
            float2 outside = max(_ValleyRect.xy - cam.xz, cam.xz - _ValleyRect.zw);
            float camOut = length(max(outside, 0));
            float gate = smoothstep(0, 12, camOut);
            if (gate <= 0) return p;
            float2 dir = toF / lenF;
            float2 rel = p.xz - cam.xz;
            float s = dot(rel, dir);
            float lat = abs(dot(rel, float2(-dir.y, dir.x)));
            float fore = 1 - smoothstep(lenF * 0.6, lenF * 0.9, s);
            fore *= 1 - smoothstep(lenF * 0.5 + 20, lenF * 0.8 + 45, lat);
            fore *= gate;
            // Góc tia đáy = góc cúi của camera + nửa góc nhìn dọc.
            float3 fwd = -UNITY_MATRIX_V[2].xyz;
            float down = asin(clamp(-fwd.y, -1, 1)) + atan(1.0 / max(UNITY_MATRIX_P[1][1], 1e-3));
            float bottom = cam.y - max(s, 0) * tan(clamp(down, 0.02, 1.5));
            float los = lerp(cam.y, _EnvFocus.y, saturate(s / lenF));
            float limit = max(min(bottom, los) - _SinkClearance, _SinkFloor);
            // Phần bị hạ không ép phẳng về một mặt: gợn thành đồi thấp DƯỚI mức giới hạn
            // (gò cao bằng giới hạn, trũng thấp hơn tới _SinkRelief), như dãy đồi rừng bị
            // cắt ngang. Gợn theo vị trí gốc nên không trượt khi camera xoay.
            float relief = EnvValueNoise(p.xz * 0.045) * 0.65 + EnvValueNoise(p.xz * 0.11 + 7.3) * 0.35;
            // Xa camera, tia đáy đã thấp hơn sàn: mọi thứ dồn về sàn và lộ ra thành một mặt
            // phẳng trơn. Sàn cũng gợn thành đồi thấp (cao hơn sàn tới 0,6 × _SinkRelief) —
            // không bao giờ xuống dưới sàn, vì đất nền dưới núi đã bị cắt (EnvMountains.TrimMeshes).
            float hills = _SinkFloor + relief * _SinkRelief * 0.6;
            float target = min(p.y, max(limit - (1 - relief) * _SinkRelief, hills));
            sunk = fore * saturate((p.y - target) / 4.0);
            p.y = lerp(p.y, target, fore);
            return p;
        }

        float3 MountainSink (float3 p) { float s; return MountainSink(p, s); }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            // Hạ núi có thể tạo mái hắt nhìn từ dưới lên: vẽ cả hai mặt để không thủng lỗ.
            Cull Off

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
                float  fogFactor  : TEXCOORD2;
                float3 origWS     : TEXCOORD3;   // vị trí trước khi hạ: vân đá, tán cây không trượt khi núi hạ
                float  sunk       : TEXCOORD4;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                float3 w = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.origWS = w;
                w = MountainSink(w, OUT.sunk);
                OUT.positionWS = w;
                OUT.positionCS = TransformWorldToHClip(w);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.fogFactor = ComputeFogFactor(OUT.positionCS.z);
                return OUT;
            }

            void Triplanar (float3 p, float3 n, float tile, float bumpScale,
                            out float3 albedo, out float3 normalWS, out float4 mask)
            {
                float3 w = pow(abs(n), 4.0);
                w /= (w.x + w.y + w.z);
                float2 ux = p.zy / tile, uy = p.xz / tile, uz = p.xy / tile;
                albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, ux).rgb * w.x
                       + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uy).rgb * w.y
                       + SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uz).rgb * w.z;
                mask = SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, ux) * w.x
                     + SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, uy) * w.y
                     + SAMPLE_TEXTURE2D(_MaskMap, sampler_BaseMap, uz) * w.z;
                float3 tx = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, ux), bumpScale);
                float3 ty = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, uy), bumpScale);
                float3 tz = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BaseMap, uz), bumpScale);
                tx = float3(tx.xy + n.zy, abs(tx.z) * n.x);
                ty = float3(ty.xy + n.xz, abs(ty.z) * n.y);
                tz = float3(tz.xy + n.xy, abs(tz.z) * n.z);
                normalWS = normalize(tx.zyx * w.x + ty.xzy * w.y + tz.xyz * w.z);
            }

            // Tán rừng: đốm tròn cỡ một tán cây, cộng lớp nhiễu lớn cho mảng đậm nhạt.
            float Crowns (float2 xz)
            {
                float2 q = xz / max(_CrownSize, 0.1);
                return EnvValueNoise(q) * 0.6 + EnvValueNoise(q * 2.3 + 17.0) * 0.4;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 p = IN.origWS;
                // Chỗ bị hạ: pháp tuyến gốc (vách dựng) không còn đúng. Lấy pháp tuyến hình học của
                // mặt đã hạ (đồi gợn), lật lên trên — để trải rừng và đổ sáng theo gò chứ không
                // thành phiến đá kéo dài.
                float3 geomN = normalize(cross(ddy(IN.positionWS), ddx(IN.positionWS)));
                geomN *= geomN.y < 0 ? -1 : 1;
                float3 n = normalize(lerp(normalize(IN.normalWS), geomN, IN.sunk));

                float3 albedo; float3 normalWS; float4 mask;
                Triplanar(p, n, _Tile, _BumpScale, albedo, normalWS, mask);
                albedo *= _BaseColor.rgb;
                float strata = sin((p.y + EnvValueNoise(p.xz * 0.03) * 6.0) * 6.2831 / max(_StrataScale, 0.01));
                albedo *= 1.0 + strata * _Strata * 0.2;
                // Đá khô, xa: gần như không bóng. Bóng cao thì vách dựng nhìn sượt thành gương phản trời.
                float smoothness = mask.r * 0.12;
                float ao = mask.g;

                // Rừng: sườn thoải, gờ đá; thưa dần lên cao; mép rừng lởm chởm theo nhiễu.
                float edgeNoise = EnvValueNoise(p.xz * 0.07) - 0.5;
                float forest = smoothstep(_CanopySlope - _CanopySoft, _CanopySlope + _CanopySoft, n.y + edgeNoise * 0.25);
                forest *= 1 - smoothstep(_ForestTop * 0.7, _ForestTop * 1.3, p.y + edgeNoise * 20);
                // Chỗ bị hạ là đồi rừng thấp, bất kể gốc là vách đá hay đỉnh cao trọc.
                forest = max(forest, IN.sunk);
                if (forest > 0.01)
                {
                    float c = Crowns(p.xz);
                    float big = EnvValueNoise(p.xz * 0.012 + 5.0);
                    float3 canopy = lerp(_CanopyDark.rgb, _CanopyLight.rgb, smoothstep(0.3, 0.8, c));
                    canopy = lerp(canopy, _CanopyDry.rgb, smoothstep(0.55, 0.9, big) * 0.5 + saturate((p.y - 40) / 80) * 0.25);
                    canopy *= 0.85 + 0.3 * big;
                    // Pháp tuyến gồ theo tán: mỗi tán một vòm tròn.
                    float e = _CrownSize * 0.25;
                    float cx = Crowns(p.xz + float2(e, 0)) - c, cz = Crowns(p.xz + float2(0, e)) - c;
                    float3 cn = normalize(float3(-cx * _CanopyBump * 4, 1, -cz * _CanopyBump * 4));
                    float3 canopyN = normalize(n + float3(cn.x, 0, cn.z));
                    albedo = lerp(albedo, canopy, forest);
                    normalWS = normalize(lerp(normalWS, canopyN, forest));
                    smoothness = lerp(smoothness, 0.05, forest);
                    ao = lerp(ao, lerp(0.55, 1.0, smoothstep(0.2, 0.7, c)), forest);
                }

                InputData inputData = EnvInputData(IN.positionWS, normalWS, IN.positionCS, IN.fogFactor);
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
            Cull Off
            ZWrite On ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            float4 vert (Attributes IN) : SV_POSITION
            {
                return TransformWorldToHClip(MountainSink(TransformObjectToWorld(IN.positionOS.xyz)));
            }
            half frag () : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            struct V { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            V vert (Attributes IN)
            {
                V o;
                o.positionCS = TransformWorldToHClip(MountainSink(TransformObjectToWorld(IN.positionOS.xyz)));
                o.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return o;
            }
            half4 frag (V i) : SV_Target { return half4(NormalizeNormalPerPixel(i.normalWS), 0); }
            ENDHLSL
        }
    }

    Fallback "Universal Render Pipeline/Lit"
}
