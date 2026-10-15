// Chắn nước trong lòng thuyền hở.
//
// Mặt nước là tấm phẳng xuyên qua mọi thứ: thuyền độc mộc hở nóc thì nhìn
// vào lòng thuyền thấy luôn mặt nước (và bọt mép) như thuyền đang ngập. Tấm
// này nằm ngay trên mực nước, phủ đúng hình lòng thuyền, chỉ GHI ĐỘ SÂU chứ
// không vẽ màu, vẽ trước nước một nhịp: đáy thuyền (đã vẽ) vẫn thấy, còn mặt
// nước nằm dưới tấm thì trượt phép thử độ sâu và bị bỏ.
Shader "BachDang/WaterMask"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-1" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert (A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return TransformObjectToHClip(i.positionOS.xyz); }
            half4 frag () : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
