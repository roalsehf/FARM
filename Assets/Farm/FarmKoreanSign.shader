Shader "Grid Farm/Korean Sign"
{
    Properties
    {
        _MainTex ("Lettering", 2D) = "white" {}
        _Tint ("Letter Tint", Color) = (1, 1, 1, 1)
        _Billboard ("Face Camera", Float) = 0
        [HideInInspector] _TextScale ("Text Scale", Float) = 1
        [HideInInspector] _GlyphAtlas ("Glyph Atlas", Float) = 0
        [HideInInspector] _GlyphTexelSize ("Glyph Texel Size", Vector) = (0, 0, 0, 0)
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
                float _TextScale;
                float _GlyphAtlas;
                float4 _GlyphTexelSize;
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
                float3 localPosition = input.positionOS * _TextScale;
                float3 worldPosition = TransformObjectToWorld(localPosition);
                if (_Billboard > 0.5)
                {
                    float3 center = TransformObjectToWorld(float3(0, 0, 0));
                    float3 right = cross(GetWorldSpaceViewDir(center), float3(0, 1, 0));
                    float rightLength = length(right);
                    right = rightLength > 0.0001 ? right / rightLength : float3(1, 0, 0);
                    float width = length(TransformObjectToWorldDir(float3(1, 0, 0), false));
                    float height = length(TransformObjectToWorldDir(float3(0, 1, 0), false));
                    worldPosition = center + right * (localPosition.x * width);
                    worldPosition.y += localPosition.y * height;
                }

                Varyings output;
                output.positionCS = TransformWorldToHClip(worldPosition);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 lettering = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                if (_GlyphAtlas < 0.5)
                    return lettering * _Tint;

                float2 texel = _GlyphTexelSize.xy * 1.2;
                half fill = lettering.a;
                half edge = max(fill, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(texel.x, 0)).a);
                edge = max(edge, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv - float2(texel.x, 0)).a);
                edge = max(edge, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv + float2(0, texel.y)).a);
                edge = max(edge, SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv - float2(0, texel.y)).a);
                half3 color = lerp(half3(0.07, 0.10, 0.08), _Tint.rgb, fill / max(edge, 0.001));
                return half4(color, edge * _Tint.a);
            }
            ENDHLSL
        }
    }
}
