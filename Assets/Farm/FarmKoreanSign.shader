Shader "Grid Farm/Korean Sign"
{
    Properties
    {
        _MainTex ("Lettering", 2D) = "white" {}
        _Tint ("Letter Tint", Color) = (1, 1, 1, 1)
        _Billboard ("Face Camera", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent" }
        Pass
        {
            Name "Lettering"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Back
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Billboard;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                float3 worldPosition = TransformObjectToWorld(input.positionOS);
                if (_Billboard > 0.5)
                {
                    float3 center = TransformObjectToWorld(float3(0, 0, 0));
                    float3 right = cross(GetWorldSpaceViewDir(center), float3(0, 1, 0));
                    float rightLength = length(right);
                    right = rightLength > 0.0001 ? right / rightLength : float3(1, 0, 0);
                    float width = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                    float height = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                    worldPosition = center + right * (input.positionOS.x * width);
                    worldPosition.y += input.positionOS.y * height;
                }

                Varyings output;
                output.positionCS = TransformWorldToHClip(worldPosition);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                return SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _Tint;
            }
            ENDHLSL
        }
    }
}
