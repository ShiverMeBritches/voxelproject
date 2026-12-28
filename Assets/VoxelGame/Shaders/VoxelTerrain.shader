// Smooth voxel terrain: triplanar PBR from procedural texture arrays, vertex AO, URP lit with shadows,
// Forward+ additional lights, SSAO and fog. uv0 = (top slice, side slice) per vertex, colour.r = AO.
Shader "VoxelGame/Terrain"
{
    Properties
    {
        _AlbedoArray ("Albedo Array", 2DArray) = "" {}
        _NormalArray ("Normal Array", 2DArray) = "" {}
        _Tiling ("Tiling (repeats per metre)", Float) = 0.5
        _NormalStrength ("Normal Strength", Range(0, 2)) = 1.0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.12
        _AOStrength ("Vertex AO Strength", Range(0, 1)) = 0.9
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _SectionOffset ("Section Offset (voxels, set per section)", Vector) = (0, 0, 0, 0)
        _VoxelSize ("Voxel Size", Float) = 0.25
        _EmissiveSlice ("Emissive Slice (lava), -1 = none", Float) = -1
        _EmissiveStrength ("Emissive Strength", Float) = 1.1
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "IgnoreProjector" = "True" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Tiling;
            float _NormalStrength;
            float _Smoothness;
            float _AOStrength;
            half4 _BaseColor;
            float4 _SectionOffset;
            float _VoxelSize;
            float _EmissiveSlice;
            float _EmissiveStrength;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D_ARRAY(_AlbedoArray); SAMPLER(sampler_AlbedoArray);
            TEXTURE2D_ARRAY(_NormalArray); SAMPLER(sampler_NormalArray);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                float4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                nointerpolation float2 slices : TEXCOORD2;
                float4 fogAndVertexLight : TEXCOORD3;
                float3 positionBody : TEXCOORD4;   // metres in the body's own frame: textures stay put while it orbits
                float4 color : COLOR;
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs pos = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = pos.positionCS;
                OUT.positionWS = pos.positionWS;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.slices = IN.uv;
                OUT.color = IN.color;
                OUT.positionBody = (IN.positionOS.xyz + _SectionOffset.xyz) * _VoxelSize;
                half3 vertexLight = VertexLighting(pos.positionWS, OUT.normalWS);
                OUT.fogAndVertexLight = float4(ComputeFogFactor(pos.positionCS.z), vertexLight);
                return OUT;
            }

            half4 SampleAlbedo(float2 uv, float slice)
            {
                return SAMPLE_TEXTURE2D_ARRAY(_AlbedoArray, sampler_AlbedoArray, uv, slice);
            }

            half3 SampleNormal(float2 uv, float slice)
            {
                half3 n = SAMPLE_TEXTURE2D_ARRAY(_NormalArray, sampler_NormalArray, uv, slice).rgb * 2.0h - 1.0h;
                n.xy *= _NormalStrength;
                return normalize(n);
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float3 n = normalize(IN.normalWS);
                float3 blend = pow(abs(n), 4.0);
                blend /= max(blend.x + blend.y + blend.z, 1e-4);

                float3 p = IN.positionBody * _Tiling;
                float2 uvX = p.zy, uvY = p.xz, uvZ = p.xy;
                float sideSlice = IN.slices.y;
                float ySlice = n.y > 0.0 ? IN.slices.x : sideSlice;

                half4 albedoA = SampleAlbedo(uvX, sideSlice) * blend.x
                              + SampleAlbedo(uvY, ySlice) * blend.y
                              + SampleAlbedo(uvZ, sideSlice) * blend.z;
                half3 albedo = albedoA.rgb;
                // Lava: the albedo alpha is a glow mask painted by the texture generator.
                half emissive = (abs(sideSlice - _EmissiveSlice) < 0.5) ? albedoA.a * _EmissiveStrength : 0.0h;

                // Whiteout triplanar normal blend.
                half3 tnX = SampleNormal(uvX, sideSlice);
                half3 tnY = SampleNormal(uvY, ySlice);
                half3 tnZ = SampleNormal(uvZ, sideSlice);
                tnX = half3(tnX.xy + n.zy, abs(tnX.z) * n.x);
                tnY = half3(tnY.xy + n.xz, abs(tnY.z) * n.y);
                tnZ = half3(tnZ.xy + n.xy, abs(tnZ.z) * n.z);
                float3 normalWS = normalize(tnX.zyx * blend.x + tnY.xzy * blend.y + tnZ.xyz * blend.z);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = albedo * _BaseColor.rgb;
                surface.metallic = 0.0h;
                surface.specular = 0.0h;
                surface.smoothness = _Smoothness;
                surface.occlusion = lerp(1.0h, IN.color.r, _AOStrength);
                surface.alpha = 1.0h;
                surface.normalTS = half3(0, 0, 1);
                surface.emission = albedo * emissive;

                InputData inputData = (InputData)0;
                inputData.positionWS = IN.positionWS;
                inputData.positionCS = IN.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord = IN.fogAndVertexLight.x;
                inputData.vertexLighting = IN.fogAndVertexLight.yzw;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT;
                float3 positionWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(IN.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 lightDirectionWS = normalize(_LightPosition - positionWS);
            #else
                float3 lightDirectionWS = _LightDirection;
            #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
            #if UNITY_REVERSED_Z
                positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #else
                positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
            #endif
                OUT.positionCS = positionCS;
                return OUT;
            }

            half4 ShadowFrag(Varyings IN) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half DepthFrag(Varyings IN) : SV_Target { return IN.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; };

            Varyings DepthNormalsVert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                return OUT;
            }

            half4 DepthNormalsFrag(Varyings IN) : SV_Target
            {
                return half4(normalize(IN.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
