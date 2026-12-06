Shader "EmitTheBreak/Selection Outline"
{
    Properties { _BaseColor("Color", Color) = (0.1, 0.95, 1.0, 1) }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Pass
        {
            Cull Front
            ZWrite Off
            ZTest LEqual
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            CBUFFER_END

            float4 Vert(float3 position : POSITION, float3 normal : NORMAL) : SV_POSITION
            {
                float3 world = TransformObjectToWorld(position);
                world += TransformObjectToWorldNormal(normal) * 0.032;
                return TransformWorldToHClip(world);
            }

            half4 Frag() : SV_Target { return _BaseColor; }
            ENDHLSL
        }
    }
}
