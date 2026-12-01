// 시공간이 잠깐 뒤틀리는 화면 연출 (URP). TimeWarpFx가 화면을 다 덮는 사각형을 맞은 자리에 세우고 값을 움직입니다.
// 뒤 화면(카메라 Opaque Texture)을 다시 그리면서
//   - 사각형 중심(맞은 자리) 둘레를 소용돌이처럼 비틀고(_Swirl), 안쪽으로 빨아들이거나 밀어냄(_Pinch)
//   - 퍼져 나가는 굴절 충격파(_RingRadius·_RingStrength)
//   - 맞은 자리로 빨려 드는 물결(_Ripple, 위상 _Phase는 C#이 현실 시간으로 돌림 → 히트스톱 중에도 흐름)
//   - 색 갈라짐(_Chroma), 흑백(_Desat), 맞은 자리의 빛(_Flash), 가장자리 어둡게(_Vignette)
// 반지름·충격파 위치는 화면 세로 높이 기준 비율입니다. (원이 찌그러지지 않게 화면 비율 보정)
// 불투명 물체 바로 다음(2501)에 깊이와 상관없이 그려서, 캐릭터·배경 전체가 함께 흑백·비틀림을 받고
// 그 뒤에 그려지는 이펙트·체력바는 영향을 받지 않습니다.
Shader "ProjectC/TimeWarp"
{
    Properties
    {
        _Radius       ("Warp Radius (화면 높이 비율)", Float) = 0.2
        _Swirl        ("Swirl (라디안)", Float) = 0
        _Pinch        ("Pinch (+ 빨아들임 / - 밀어냄)", Float) = 0
        _Chroma       ("Chromatic Split", Float) = 0
        _Desat        ("Desaturate", Range(0, 1)) = 0
        _Flash        ("Impact Flash", Float) = 0
        _Ripple       ("Ripple Strength", Float) = 0
        _Phase        ("Ripple Phase", Float) = 0
        _Vignette     ("Vignette", Range(0, 1)) = 0
        _RingRadius   ("Shock Ring Radius (화면 높이 비율)", Float) = 0
        _RingWidth    ("Shock Ring Width", Float) = 0.05
        _RingStrength ("Shock Ring Strength", Float) = 0
        _MonoTint     ("Mono Tint", Color) = (0.92, 0.96, 1.06, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+1"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "TimeWarp"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float  _Radius;
                float  _Swirl;
                float  _Pinch;
                float  _Chroma;
                float  _Desat;
                float  _Flash;
                float  _Ripple;
                float  _Phase;
                float  _Vignette;
                float  _RingRadius;
                float  _RingWidth;
                float  _RingStrength;
                float4 _MonoTint;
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
                float4 screen     : TEXCOORD1;
                float4 center     : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                output.screen = ComputeScreenPos(output.positionCS);
                output.center = ComputeScreenPos(TransformObjectToHClip(float3(0, 0, 0)));
                return output;
            }

            float2 Rotate(float2 v, float a)
            {
                float s = sin(a), c = cos(a);
                return float2(v.x * c - v.y * s, v.x * s + v.y * c);
            }

            half4 frag(Varyings input) : SV_Target
            {
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float2 screenUV = input.screen.xy / input.screen.w;
                float2 centerUV = input.center.xy / input.center.w;

                // 화면 세로 높이 기준 좌표 (가로는 비율 보정)
                float2 v = (screenUV - centerUV) * float2(aspect, 1.0);
                float d = length(v);
                float2 dir = d > 1e-5 ? v / d : float2(0, 0);

                float r = max(_Radius, 1e-4);
                float w = exp(-(d * d) / (r * r) * 1.6);          // 맞은 자리에서 멀어질수록 약해짐

                // 소용돌이 + 빨아들임/밀어냄. 한가운데(맞은 몸)는 덜 비틀어 형체가 남고, 그 둘레 공간이 가장 크게 감김
                float around = smoothstep(0.0, r * 0.55, d);
                float2 warped = Rotate(v, _Swirl * w * around) * (1.0 + _Pinch * w * (0.4 + 0.6 * around));

                // 맞은 자리로 빨려 드는 물결 (바깥 → 안쪽으로 흐름)
                float wide = exp(-(d * d) / (r * r) * 0.5);
                warped += dir * sin(d * 70.0 + _Phase) * _Ripple * wide;

                // 굴절 충격파: 고리 바깥은 밖으로, 안쪽은 안으로 (부호가 부드럽게 바뀌어 이음매가 생기지 않음)
                float x = (d - _RingRadius) / max(_RingWidth, 1e-4);
                float band = exp(-x * x);
                warped += dir * _RingStrength * x * band * 1.6;

                // 색 갈라짐: 비틀림이 센 곳과 충격파 위에서 크게, 화면 가장자리로 갈수록 아주 조금
                float split = _Chroma * (w * 0.8 + band * 1.0 + d * 0.08) * 0.1;
                float2 toUV = 1.0 / float2(aspect, 1.0);
                float3 color;
                color.r = SampleSceneColor(centerUV + warped * (1.0 + split) * toUV).r;
                color.g = SampleSceneColor(centerUV + warped * toUV).g;
                color.b = SampleSceneColor(centerUV + warped * (1.0 - split) * toUV).b;

                // 시간이 멈춘 세계: 흑백 (선형 색 공간이라 밝기는 그대로 두고 색만 뺌, 하이라이트도 자르지 않음)
                float luma = dot(color, float3(0.2126, 0.7152, 0.0722));
                color = lerp(color, luma * _MonoTint.rgb, _Desat);

                // 맞은 자리의 빛 (가운데가 가장 밝고 빠르게 줄어듦)
                color += _Flash * exp(-(d * d) / (r * r) * 40.0) * float3(1.0, 0.97, 1.0);

                // 가장자리 어둡게
                float edge = length((screenUV - 0.5) * float2(aspect, 1.0));
                color *= 1.0 - _Vignette * smoothstep(0.45, 1.1, edge);

                // 사각형 가장자리(화면 밖)에서 부드럽게
                float2 q = input.uv * 2.0 - 1.0;
                float quadEdge = 1.0 - smoothstep(0.9, 1.0, max(abs(q.x), abs(q.y)));
                return half4(color, quadEdge);
            }
            ENDHLSL
        }
    }
}
