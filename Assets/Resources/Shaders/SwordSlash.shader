Shader "ProjectC/SwordSlash"
{
    Properties
    {
        _MainColor ("Outer Color", Color) = (1, 0.55, 0.15, 1)
        _CoreColor ("Core Edge Color", Color) = (1, 0.96, 0.85, 1)
        _Progress  ("Sweep Progress (0..1)", Range(0, 1)) = 0
        _Intensity ("HDR Intensity", Float) = 2.6
        _StreakFreq ("Arc Streak Freq", Float) = 18.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SwordSlash"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _MainColor;
                half4 _CoreColor;
                float _Progress;
                float _Intensity;
                float _StreakFreq;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float u = input.uv.x; // 0 (tail) -> 1 (tip)
                float v = input.uv.y; // 0 (inner) -> 1 (outer blade edge)

                // 양 끝단과 안쪽/바깥 경계 부드럽게 감쇠
                float tipFade = smoothstep(0.0, 0.14, u) * smoothstep(1.0, 0.84, u);

                // 진행도 0..0.34 구간에서 u=0->1로 빠르게 베고 지나감, 이후 0.25..1.0에서 꼬리 쪽이 소멸
                float head = smoothstep(0.0, 0.34, _Progress);
                float tail = smoothstep(0.24, 1.0, _Progress);

                float headMask = 1.0 - smoothstep(head - 0.16, head + 0.02, u);
                float dissolveNoise = ValueNoise(float2(u * 10.0 - _Progress * 3.0, v * 16.0));
                float tailMask = smoothstep(tail - 0.22 + dissolveNoise * 0.18, tail + 0.08, u);
                float sweepMask = saturate(headMask * tailMask);

                // 호를 따라 흐르는 날카로운 검기 섬유질 줄무늬
                float s1 = ValueNoise(float2(u * _StreakFreq - _Progress * 5.0, v * 7.0));
                float s2 = ValueNoise(float2(u * (_StreakFreq * 1.9) - _Progress * 8.0, v * 14.0));
                float streaks = saturate(s1 * 0.65 + s2 * 0.55);

                // 바깥쪽 날(v ~ 0.84)에 날카로운 고휘도 백금 코어, 안쪽으로 넓은 플라즈마 잔상
                float innerAura = smoothstep(0.0, 0.68, v) * smoothstep(1.0, 0.86, v);
                float edgeBand = exp(-pow((v - 0.82) * 7.5, 2.0));
                float body = innerAura * (0.35 + streaks * 0.95);
                float core = edgeBand * (0.75 + 0.45 * streaks);

                float globalFade = 1.0 - smoothstep(0.70, 1.0, _Progress);
                float alpha = saturate((body + core) * tipFade * sweepMask * globalFade);

                half3 col = _MainColor.rgb * body + _CoreColor.rgb * core * 1.45h;
                return half4(col * alpha * _Intensity, 0);
            }
            ENDHLSL
        }
    }
}
