// The scanner pulse: an expanding translucent shell with latitude/longitude lines, drawn through terrain.
Shader "VoxelGame/ScanWave"
{
    Properties
    {
        _Color ("Colour", Color) = (0.3, 0.9, 1, 1)
        _Alpha ("Alpha", Range(0, 1)) = 1
        _LineDensity ("Line Density", Float) = 10
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Overlay" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "ScanWave"
            Tags { "LightMode" = "UniversalForward" }
            ZTest Always
            ZWrite Off
            Cull Off
            Blend SrcAlpha One

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Alpha;
                float _LineDensity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; float3 positionWS : TEXCOORD1; float3 normalWS : TEXCOORD2; };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS = TransformObjectToWorldNormal(normalize(IN.positionOS.xyz));
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float3 p = normalize(IN.positionOS);
                float lat = asin(clamp(p.y, -1.0, 1.0));
                float lon = atan2(p.z, p.x);
                float lines = smoothstep(0.93, 1.0, abs(sin(lat * _LineDensity))) + smoothstep(0.93, 1.0, abs(sin(lon * _LineDensity)));
                float3 v = normalize(GetCameraPositionWS() - IN.positionWS);
                float rim = 1.0 - abs(dot(normalize(IN.normalWS), v));
                float a = (0.02 + 0.22 * saturate(lines) + 0.18 * rim * rim) * _Alpha;
                return half4(_Color.rgb * 0.9h, a);
            }
            ENDHLSL
        }
    }
}
