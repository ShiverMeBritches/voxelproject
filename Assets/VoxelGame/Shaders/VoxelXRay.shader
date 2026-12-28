// Scanner overlay: translucent voxel cubes with bright edges, drawn through everything (additive).
// uv1.x = distance from the scan origin (voxel units): cubes only appear once the pulse has passed them,
// and flare for a moment right behind the pulse front.
Shader "VoxelGame/XRay"
{
    Properties
    {
        _Alpha ("Alpha", Range(0, 1)) = 1
        _Brightness ("Brightness", Float) = 1.6
        _EdgeWidth ("Edge Width", Range(0.01, 0.5)) = 0.14
        _FillAlpha ("Fill Alpha", Range(0, 1)) = 0.12
        _WaveRadius ("Wave Radius (voxels)", Float) = 100000000
        _FrontWidth ("Front Flare Width (voxels)", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "XRay"
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Back
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Alpha;
                float _Brightness;
                float _EdgeWidth;
                float _FillAlpha;
                float _WaveRadius;
                float _FrontWidth;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float2 uv1 : TEXCOORD1; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float dist : TEXCOORD1; float4 color : COLOR; };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.dist = IN.uv1.x;
                OUT.color = IN.color;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float behind = _WaveRadius - IN.dist;
                clip(behind);                                           // not reached by the pulse yet
                float front = 1.0 - saturate(behind / _FrontWidth);     // 1 right at the front, 0 further back
                float e = min(min(IN.uv.x, 1.0 - IN.uv.x), min(IN.uv.y, 1.0 - IN.uv.y));
                float edge = 1.0 - smoothstep(_EdgeWidth * 0.6, _EdgeWidth, e);
                float a = lerp(_FillAlpha, 1.0, max(edge, front * 0.5)) * IN.color.a * _Alpha;
                // Lift very dark materials (coal) so they still read on screen; a mild flare right behind the front.
                half3 c = max(IN.color.rgb, 0.12h) * _Brightness * (1.0h + 0.8h * front);
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
