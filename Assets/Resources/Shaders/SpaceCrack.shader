// 공간이 유리처럼 금 가는 연출 (URP). SpaceCrackFx가 카메라를 향한 사각형(Quad) 위에 그립니다.
// 가운데(맞은 자리)에서 사방으로 뻗는 금 + 동심원 금으로 조각을 나누고,
// 조각마다 뒤 화면(카메라 Opaque Texture)을 조금씩 다른 방향으로 어긋나게 다시 그려 깨진 유리 너머처럼 보이게 합니다.
//   _Progress: 금이 퍼진 반지름 (0~1, 사각형 반지름 기준)
//   _Shift   : 조각이 어긋나는 세기 (화면 비율)
//   _Fade    : 전체 진하기
//   _Sectors : 사방으로 뻗는 금의 수 / _Rings: 동심원 금의 수 / _Width: 금의 두께 / _Seed: 무늬를 바꾸는 값
// 투명 물체(UI, 다른 이펙트)는 Opaque Texture에 없으므로 비치지 않습니다.
Shader "ProjectC/SpaceCrack"
{
    Properties
    {
        _Progress ("Crack Spread", Range(0, 1)) = 1
        _Shift    ("Shard Shift (화면 비율)", Range(0, 0.2)) = 0.02
        _Fade     ("Fade", Range(0, 1)) = 1
        _Sectors  ("Radial Cracks", Float) = 11
        _Rings    ("Ring Cracks", Float) = 3
        _Width    ("Crack Width", Range(0.001, 0.1)) = 0.015
        _Seed     ("Seed", Float) = 0
        [HDR] _EdgeColor ("Crack Glow", Color) = (1.2, 1.4, 1.8, 1)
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
            Name "SpaceCrack"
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
                float  _Progress;
                float  _Shift;
                float  _Fade;
                float  _Sectors;
                float  _Rings;
                float  _Width;
                float  _Seed;
                float4 _EdgeColor;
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

            float Hash11(float n) { return frac(sin(n * 127.1) * 43758.5453); }
            float Hash21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                float a01 = atan2(p.y, p.x) / (2.0 * PI) + 0.5;

                // 사방으로 뻗는 금: 반지름 구간마다 각도를 조금씩 비틀어 지그재그로
                float jag = (Hash11(floor(r * 18.0) + _Seed) - 0.5) * 0.35;
                float s = a01 * _Sectors + _Seed * 7.3 + jag;
                float sector = floor(s);
                float sf = frac(s);

                // 동심원 금: 조각마다 반지름을 다르게 해서 계단처럼 어긋나게
                float rr = r * _Rings + (Hash11(sector + _Seed * 3.1) - 0.5) * 0.6;
                float ring = floor(rr);
                float rf = frac(rr);

                // 가장 가까운 금까지 거리 (사각형 반지름 1 기준)
                float dSector = min(sf, 1.0 - sf) * (2.0 * PI * r / _Sectors);
                float dRing = (ring >= 1.0 ? min(rf, 1.0 - rf) : 1.0 - rf) / _Rings; // 가장 안쪽 조각은 바깥 금만
                float edgeDist = min(dSector, dRing);
                float width = _Width * saturate(1.3 - r);
                float crack = 1.0 - smoothstep(width * 0.3, width, edgeDist);

                float spread = 1.0 - smoothstep(_Progress * 0.92, _Progress, r);
                float quadEdge = 1.0 - smoothstep(0.9, 1.0, r);

                // 조각마다 바깥쪽 + 옆으로 조금씩 다르게 어긋남 (가운데는 거의 안 움직임)
                float2 cell = float2(sector, ring);
                float rnd = Hash21(cell + _Seed);
                float rnd2 = Hash21(cell.yx + _Seed * 1.7);
                float2 radial = r > 1e-4 ? p / r : float2(0, 0);
                float2 side = float2(-radial.y, radial.x);
                float2 offset = (radial * (0.4 + rnd) + side * (rnd2 - 0.5)) * _Shift * saturate(r * 3.0);
                offset.x *= _ScreenParams.y / _ScreenParams.x; // 화면 비율 보정

                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float3 color = SampleSceneColor(uv - offset);
                color *= 1.0 + (rnd2 - 0.5) * 0.35;              // 조각마다 빛 받는 정도가 조금씩 다름
                color += _EdgeColor.rgb * crack;                  // 금에서 새어 나오는 빛
                color += _EdgeColor.rgb * exp(-r * r * 300.0) * 2.0; // 맞은 점

                return half4(color, spread * quadEdge * _Fade);
            }
            ENDHLSL
        }
    }
}
