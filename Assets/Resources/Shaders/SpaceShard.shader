// 깨져 흩어지는 공간 조각 (URP). SpaceCrackFx의 조각 파티클(삼각형 메시)에 씁니다.
// 조각 안에는 뒤 화면(카메라 Opaque Texture)을 어긋나게 비추고, 가장자리는 빛나게 그립니다.
//   어긋나는 방향은 파티클 색의 R·G(0.5 = 안 어긋남), 진하기는 파티클 알파로 받습니다.
//   메시 UV는 삼각형 꼭짓점이 (0,0) (1,0) (0,1)이어야 가장자리를 찾을 수 있습니다.
Shader "ProjectC/SpaceShard"
{
    Properties
    {
        _Shift ("Shift (화면 비율)", Range(0, 0.2)) = 0.04
        [HDR] _EdgeColor ("Edge Glow", Color) = (1.2, 1.4, 1.8, 1)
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
            Name "SpaceShard"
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
                float  _Shift;
                float4 _EdgeColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color      : COLOR;
                float2 uv         : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float2 offset = (input.color.rg - 0.5) * 2.0 * _Shift;
                offset.x *= _ScreenParams.y / _ScreenParams.x;

                float2 uv = GetNormalizedScreenSpaceUV(input.positionCS);
                float3 color = SampleSceneColor(uv - offset) * 1.15;

                float edgeDist = min(min(input.uv.x, input.uv.y), 1.0 - input.uv.x - input.uv.y);
                color += _EdgeColor.rgb * (1.0 - smoothstep(0.0, 0.1, edgeDist));

                return half4(color, input.color.a);
            }
            ENDHLSL
        }
    }
}
