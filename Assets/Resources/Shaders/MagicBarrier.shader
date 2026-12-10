// 테레스 마법 방어막 셰이더 (URP).
// _LayerMode = 0: 입체 곡면(Spherical Cap) 위의 안티에일리어싱 육각 벌집 격자 + Fresnel 외곽광 + 충격 파동
// _LayerMode = 1: 반대 방향으로 회전하는 이중 마법진(육망성 룬 원 + 정밀 눈금 고리)
Shader "ProjectC/MagicBarrier"
{
    Properties
    {
        _MainColor  ("Main Color", Color) = (0.28, 0.78, 1.0, 1.0)
        _CoreColor  ("Core Flash Color", Color) = (0.85, 0.98, 1.0, 1.0)
        _Intensity  ("HDR Intensity", Float) = 2.0
        _Fade       ("Fade", Range(0, 1)) = 1.0
        _ShieldTime ("Unscaled Time", Float) = 0.0
        _Flash      ("Parry Flash", Range(0, 1)) = 0.0
        _ImpactWave ("Impact Ripple Progress", Range(0, 1.5)) = 0.0
        _LayerMode  ("Layer Mode (0=Dome, 1=Sigil)", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+10"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "MagicBarrier"
            Tags { "LightMode" = "UniversalForward" }

            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainColor;
                float4 _CoreColor;
                float  _Intensity;
                float  _Fade;
                float  _ShieldTime;
                float  _Flash;
                float  _ImpactWave;
                float  _LayerMode;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
            };

            float2 Mod2(float2 x, float2 y)
            {
                return x - y * floor(x / y);
            }

            float2 Rotate2D(float2 p, float a)
            {
                float s = sin(a);
                float c = cos(a);
                return float2(c * p.x - s * p.y, s * p.x + c * p.y);
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            // 육각형 벌집 타일 경계 거리(0 = 선, 0.5 = 중심) 및 타일 ID 반환
            float HexEdgeDist(float2 p, out float2 id)
            {
                const float2 r = float2(1.0, 1.7320508);
                const float2 h = r * 0.5;
                float2 a = Mod2(p, r) - h;
                float2 b = Mod2(p - h, r) - h;
                float2 gv = dot(a, a) < dot(b, b) ? a : b;
                id = p - gv;
                float2 q = abs(gv);
                float d = max(dot(q, float2(0.5, 0.8660254)), q.x);
                return 0.5 - d;
            }

            // 정삼각형 SDF 선 (육망성 구성용)
            float TriRing(float2 p, float radius, float thickness)
            {
                float lenP = length(p);
                if (lenP < 1e-4) return 0.0;
                float a = atan2(p.y, p.x);
                const float seg = 2.0943951; // 2*PI / 3
                float d = cos(floor(0.5 + a / seg) * seg - a) * lenP;
                return 1.0 - smoothstep(thickness * 0.4, thickness, abs(d - radius));
            }

            float CircleRing(float r, float radius, float thickness)
            {
                return 1.0 - smoothstep(thickness * 0.35, thickness, abs(r - radius));
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                VertexPositionInputs vpi = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = vpi.positionCS;
                output.positionWS = vpi.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float r = length(p);
                if (r > 1.02) discard;

                float outerFade = 1.0 - smoothstep(0.93, 1.0, r);
                float waveCenter = _ImpactWave;
                float impactBand = _ImpactWave > 0.001
                    ? exp(-pow((r - waveCenter) / 0.14, 2.0)) * (1.0 - smoothstep(0.95, 1.35, waveCenter))
                    : 0.0;

                float energy = 0.0;
                float baseAlpha = 0.0;

                if (_LayerMode < 0.5)
                {
                    // [Layer 0] 입체 곡면 육각 에너지 돔
                    float3 N = normalize(input.normalWS);
                    float3 V = normalize(_WorldSpaceCameraPos.xyz - input.positionWS);
                    float ndv = saturate(abs(dot(N, V)));
                    float fresnel = pow(1.0 - ndv, 2.0);

                    float2 hexId;
                    float hexDist = HexEdgeDist(p * 4.6, hexId);
                    float cellHash = Hash21(hexId);

                    float pulseWave = 0.5 + 0.5 * sin(r * 10.0 - _ShieldTime * 5.5 + cellHash * 3.0);
                    float hexLine = 1.0 - smoothstep(0.025, 0.085, hexDist);
                    float hexFill = (0.08 + 0.18 * pulseWave) * (0.45 + 0.55 * cellHash);

                    float rimGlow = smoothstep(0.45, 0.96, r) * (0.45 + 0.75 * fresnel);
                    float rimLine = CircleRing(r, 0.935, 0.038) + CircleRing(r, 0.875, 0.014) * 0.65;

                    energy = hexLine * (0.45 + 0.65 * fresnel + 0.85 * impactBand)
                           + hexFill * (0.35 + 0.65 * fresnel)
                           + rimGlow * 0.75
                           + rimLine * 1.1
                           + impactBand * 1.35;

                    baseAlpha = (0.14 + 0.24 * fresnel + 0.18 * impactBand) * outerFade;
                }
                else
                {
                    // [Layer 1] 회전하는 이중 아케인 마법진 (육망성 + 룬 눈금 고리)
                    float2 pCW  = Rotate2D(p, -_ShieldTime * 1.15);
                    float2 pCCW = Rotate2D(p,  _ShieldTime * 1.65);

                    float outerRingA = CircleRing(r, 0.89, 0.022);
                    float outerRingB = CircleRing(r, 0.77, 0.014);
                    float innerRing  = CircleRing(r, 0.55, 0.018);
                    float coreRing   = CircleRing(r, 0.20, 0.016);

                    // 외곽 룬 눈금 24개 + 주요 8방향 마름모 결절
                    float angCW = length(pCW) > 1e-4 ? atan2(pCW.y, pCW.x) : 0.0;
                    float bandMask = smoothstep(0.76, 0.79, r) * (1.0 - smoothstep(0.87, 0.90, r));
                    float ticks = pow(saturate(abs(cos(angCW * 12.0))), 10.0) * bandMask;
                    float nodes = pow(saturate(cos(angCW * 4.0) * 0.5 + 0.5), 14.0) * CircleRing(r, 0.83, 0.055);

                    // 내측 정교한 육망성(서로 반대 삼각형 2개)
                    float triA = TriRing(pCCW, 0.275, 0.018);
                    float triB = TriRing(Rotate2D(pCCW, 1.04719755), 0.275, 0.018); // +60도 회전
                    float centerGlow = exp(-r * r * 32.0) * (0.45 + 0.95 * _Flash);

                    energy = (outerRingA + outerRingB * 0.75 + innerRing + coreRing * 0.8) * 0.95
                           + (ticks * 0.9 + nodes * 1.4)
                           + (triA + triB) * 1.05
                           + centerGlow
                           + impactBand * 0.85;

                    baseAlpha = saturate(energy * 0.35) * outerFade;
                }

                float intensity = _Intensity * (1.0 + _Flash * 1.45 + impactBand * 0.85);
                float3 col = lerp(_MainColor.rgb, _CoreColor.rgb, saturate(energy * 0.38 + _Flash * 0.6 + impactBand * 0.5));
                float3 rgb = col * energy * outerFade * intensity * _Fade;
                float a = saturate(max(baseAlpha, saturate(energy * 0.45) * outerFade) * _Fade);

                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
}
