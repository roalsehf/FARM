Shader "Grid Farm/Deposit Zone"
{
    Properties
    {
        _Tint ("Color", Color) = (0.20, 0.90, 0.65, 0.85)
        _Activity ("Loading", Range(0, 1)) = 0
        _Phase ("Time", Float) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent-10" }
        Pass
        {
            Name "DepositRing"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float _Activity;
                float _Phase;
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
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2 - 1;
                float d = length(p);
                float aa = max(fwidth(d), .004);
                float inside = 1 - smoothstep(.985 - aa, .985 + aa, d);
                float outline = smoothstep(.870 - aa, .870 + aa, d);
                float ring = smoothstep(.896 - aa, .896 + aa, d) * (1 - smoothstep(.953 - aa, .953 + aa, d));

                float angle = atan2(p.y, p.x) / 6.2831853;
                float dash = step(.23, frac(angle * 20 - _Phase * _Activity * 1.2));
                float track = (1 - smoothstep(.010, .010 + aa, abs(d - .78))) * dash;

                float sweep = frac(_Phase * 1.18);
                float ripple = _Activity * (1 - sweep) * (1 - smoothstep(.020, .044, abs(d - sweep * .82)));
                float brightness = saturate(ring + track * .8 + ripple * .65);
                half3 baseColor = lerp(_Tint.rgb * .48, half3(.014, .037, .023), outline);
                half3 color = lerp(baseColor, _Tint.rgb, brightness);
                half opacity = inside * _Tint.a * saturate(.14 + outline * .62 + track * .42 + ripple * .36);
                return half4(color, opacity);
            }
            ENDHLSL
        }
    }
}
