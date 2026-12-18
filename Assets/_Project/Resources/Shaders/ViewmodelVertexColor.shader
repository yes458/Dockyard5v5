Shader "FpsTraining/ViewmodelVertexColor"
{
    // Explicit vertex-colour contract (Codex hard list): URP's Lit does not
    // read vertex colour, so the Blender models never use it. Imported
    // colours are decoded from slot/shade into real linear colour by
    // ViewmodelMeshData before this shader sees them. Emission is the
    // second material, driven per renderer through a MaterialPropertyBlock
    // (_EmissionColor / _ViewmodelEmissionIntensity), which takes those
    // few renderers out of the SRP Batcher - accepted, not claimed away.
    Properties
    {
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _ViewmodelEmissionIntensity ("Emission Intensity", Float) = 0
        _UseLighting ("Use Lighting", Float) = 1
        _Smoothness ("Smoothness", Range(0, 1)) = 0.45
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        LOD 200
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back
            ZWrite On
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EmissionColor;
                float _ViewmodelEmissionIntensity;
                float _UseLighting;
                float _Smoothness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS);
                output.positionCS = positions.positionCS;
                output.positionWS = positions.positionWS;
                output.normalWS = normals.normalWS;
                output.color = input.color;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half3 albedo = input.color.rgb * _BaseColor.rgb;
                float3 normalWS = normalize(input.normalWS);
                float3 viewWS = normalize(GetWorldSpaceViewDir(input.positionWS));

                Light mainLight = GetMainLight();
                float ndl = saturate(dot(normalWS, mainLight.direction));
                float3 halfDir = normalize(mainLight.direction + viewWS);
                float spec = pow(saturate(dot(normalWS, halfDir)),
                    exp2(10.0 * _Smoothness + 1.0)) * _Smoothness;
                // Hemisphere-ish ambient so a gun turned away from the sun
                // still reads; the viewmodel camera has its own key lights.
                float3 ambient = max(SampleSH(normalWS), float3(0.20, 0.21, 0.23));
                float3 lit = albedo * (ambient + mainLight.color * ndl)
                    + mainLight.color * spec * ndl * 0.35;

                #if defined(_ADDITIONAL_LIGHTS)
                uint count = GetAdditionalLightsCount();
                for (uint i = 0u; i < count; i++)
                {
                    Light light = GetAdditionalLight(i, input.positionWS);
                    float d = saturate(dot(normalWS, light.direction));
                    lit += albedo * light.color * (light.distanceAttenuation
                        * light.shadowAttenuation * d);
                }
                #endif

                float3 colour = lerp(albedo, lit, _UseLighting);
                // The rig writes theme colour * intensity into
                // _EmissionColor (and the plain intensity beside it for
                // inspection); multiplying again would square it.
                colour += _EmissionColor.rgb;
                return half4(colour, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack Off
}
