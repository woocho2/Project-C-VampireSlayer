// 충격파 공간 뒤틀림 (URP).
// 사각형(Quad) 위에 고리 모양의 띠를 그리고, 그 띠가 지나가는 자리의 화면(카메라 Opaque Texture)을
// 바깥쪽으로 밀어서 다시 그립니다 → 띠 부분만 배경이 휘어 보이는 굴절 효과.
// 투명 물체(UI, 다른 이펙트)는 Opaque Texture에 없으므로 휘지 않습니다.
// 사용: DistortionWave.cs가 머티리얼을 만들어 _Radius·_Fade를 움직입니다. (카메라의 Opaque Texture도 켜 줌)
Shader "ProjectC/ShockwaveDistortion"
{
    Properties
    {
        _Radius   ("Ring Radius (0~0.5, 사각형 기준)", Range(0, 0.5)) = 0.25
        _Width    ("Ring Width", Range(0.001, 0.5)) = 0.08
        _Strength ("Distortion Strength (화면 비율)", Range(0, 0.2)) = 0.04
        _Chroma   ("Chromatic Split", Range(0, 1)) = 0.35
        _Tint     ("Edge Tint (알파 = 진하기)", Color) = (1, 0.9, 0.9, 0.12)
        _Fade     ("Fade", Range(0, 1)) = 1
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
            Name "Distortion"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float  _Radius;
                float  _Width;
                float  _Strength;
                float  _Chroma;
                float4 _Tint;
                float  _Fade;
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

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                // 사각형 중심에서의 거리와 방향
                float2 p = input.uv - 0.5;
                float d = length(p);
                float2 dir = d > 1e-4 ? p / d : float2(0, 0);

                // 고리 띠: 반지름 위치에서 1, 띠 바깥은 0 (부드럽게)
                float x = (d - _Radius) / _Width;
                float band = saturate(1.0 - x * x);
                band = band * band;

                // 띠의 바깥쪽은 밖으로, 안쪽은 안으로 밀어 렌즈처럼 휘게
                float push = band * _Strength * _Fade * sign(x + 1e-4) * (0.35 + 0.65 * abs(x));
                float2 offset = dir * push;
                offset.x *= _ScreenParams.y / _ScreenParams.x; // 화면 비율 보정 (원이 찌그러지지 않게)

                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float3 color;
                color.r = SampleSceneColor(uv - offset * (1.0 + _Chroma)).r;
                color.g = SampleSceneColor(uv - offset).g;
                color.b = SampleSceneColor(uv - offset * (1.0 - _Chroma)).b;

                // 가장자리에 아주 옅은 빛
                color = lerp(color, _Tint.rgb, _Tint.a * band * _Fade);

                float alpha = saturate(band * 3.0) * _Fade;
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}
