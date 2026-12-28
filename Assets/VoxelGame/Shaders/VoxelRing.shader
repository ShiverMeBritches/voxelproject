// Planetary ring: a flat two-sided dust disc. Alpha and colour come from a procedural band texture
// (u = radial position), lit by the main light with a soft wrap so it reads from both faces.
Shader "VoxelGame/Ring"
{
    Properties
    {
        _MainTex ("Band Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _Opacity ("Opacity", Range(0, 1)) = 0.85
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "Ring"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Color;
                float _Opacity;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 positionWS : TEXCOORD2; };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                half4 band = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                Light sun = GetMainLight();
                float ndl = abs(dot(normalize(IN.normalWS), sun.direction));
                half3 lit = band.rgb * _Color.rgb * sun.color * (0.25h + 0.75h * ndl);
                // Dust scatters light forward: brighten when looking toward the sun through the ring.
                float3 v = normalize(GetCameraPositionWS() - IN.positionWS);
                float forward = saturate(dot(-v, sun.direction));
                lit += band.rgb * sun.color * pow(forward, 6.0) * 0.6h;
                return half4(lit, band.a * _Color.a * _Opacity);
            }
            ENDHLSL
        }
    }
}
