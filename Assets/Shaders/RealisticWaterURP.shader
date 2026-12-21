Shader "Custom/RealisticWaterURP"
{
    Properties
    {
        [Header(Water Colors)]
        _ShallowColor("Shallow Water Color (Caribbean Cyan)", Color) = (0.04, 0.72, 0.78, 0.45)
        _DeepColor("Deep Water Color (Royal Navy)", Color) = (0.01, 0.12, 0.36, 0.95)
        _AbyssColor("Abyss Water Color (Deep Ocean)", Color) = (0.005, 0.06, 0.18, 0.98)
        _FoamColor("Foam Color", Color) = (0.96, 0.98, 1.0, 0.92)
        _SSSColor("Subsurface Scattering Color", Color) = (0.08, 0.85, 0.75, 1.0)
        
        [Header(Surface Properties)]
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.96
        _Metallic("Metallic", Range(0.0, 1.0)) = 0.05
        _FresnelPower("Fresnel Power", Range(1.0, 8.0)) = 4.5
        
        [Header(Wave Normals)]
        _BumpMap("Wave Normal Map", 2D) = "bump" {}
        _NormalStrength("Normal Strength", Range(0.0, 2.5)) = 1.15
        _WaveSpeed1("Wave Speed 1 (XY)", Vector) = (0.025, 0.018, 0.0, 0.0)
        _WaveSpeed2("Wave Speed 2 (XY)", Vector) = (-0.020, 0.022, 0.0, 0.0)
        _WaveScale1("Wave Tiling 1 (World-Space)", Float) = 0.035
        _WaveScale2("Wave Tiling 2 (World-Space)", Float) = 0.085
        _WaveScale3("Wave Tiling 3 (Micro-Sparkles)", Float) = 0.220
        
        [Header(Shoreline and Wave Foam)]
        _FoamTex("Foam Texture", 2D) = "white" {}
        _FoamTiling("Foam Tiling (World-Space)", Float) = 0.075
        _FoamDistance("Shoreline Foam Distance", Float) = 1.35
        _DepthDistance("Depth Absorption Distance", Float) = 4.5
    }

    SubShader
    {
        Tags 
        { 
            "RenderType"="Transparent" 
            "Queue"="Transparent-10" 
            "RenderPipeline"="UniversalPipeline" 
            "IgnoreProjector"="True"
        }
        
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            struct Attributes
            {
                float4 positionOS   : POSITION;
                float3 normalOS     : NORMAL;
                float4 tangentOS    : TANGENT;
                float2 uv           : TEXCOORD0;
                float4 color        : COLOR; // r: Wave Dampening (0 inland, 1 open ocean)
            };

            struct Varyings
            {
                float4 positionCS   : SV_POSITION;
                float3 positionWS   : TEXCOORD0;
                float3 geomNormWS   : TEXCOORD1;
                float4 screenPos    : TEXCOORD2;
                float3 viewDirWS    : TEXCOORD3;
                float  dampening    : TEXCOORD4;
                float  fogFactor     : TEXCOORD5;
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _ShallowColor;
                float4 _DeepColor;
                float4 _AbyssColor;
                float4 _FoamColor;
                float4 _SSSColor;
                float  _Smoothness;
                float  _Metallic;
                float  _FresnelPower;
                float  _NormalStrength;
                float4 _WaveSpeed1;
                float4 _WaveSpeed2;
                float  _WaveScale1;
                float  _WaveScale2;
                float  _WaveScale3;
                float  _FoamTiling;
                float  _FoamDistance;
                float  _DepthDistance;
            CBUFFER_END

            TEXTURE2D(_BumpMap);
            SAMPLER(sampler_BumpMap);

            TEXTURE2D(_FoamTex);
            SAMPLER(sampler_FoamTex);

            // 3D Gerstner Waves Physics in Vertex Shader:
            void EvaluateGerstner(float3 posWS, float damp, out float3 disp, out float3 norm)
            {
                disp = float3(0.0, 0.0, 0.0);
                norm = float3(0.0, 1.0, 0.0);
                if (damp <= 0.005) return;

                // 3 ta turli yo'nalishli okean to'lqini (Gerstner Waves):
                float2 d1 = normalize(float2(0.75, 0.66));
                float2 d2 = normalize(float2(-0.55, 0.83));
                float2 d3 = normalize(float2(0.35, -0.93));

                float a1 = 0.36 * damp; float wl1 = 34.0; float sp1 = 1.25;
                float a2 = 0.20 * damp; float wl2 = 17.0; float sp2 = 1.65;
                float a3 = 0.11 * damp; float wl3 = 8.5;  float sp3 = 2.30;

                float w1 = 6.283185 / wl1; float ph1 = sp1 * w1;
                float w2 = 6.283185 / wl2; float ph2 = sp2 * w2;
                float w3 = 6.283185 / wl3; float ph3 = sp3 * w3;

                float t = _Time.y;
                float dot1 = dot(d1, posWS.xz);
                float dot2 = dot(d2, posWS.xz);
                float dot3 = dot(d3, posWS.xz);

                float c1 = cos(w1 * dot1 - ph1 * t); float s1 = sin(w1 * dot1 - ph1 * t);
                float c2 = cos(w2 * dot2 - ph2 * t); float s2 = sin(w2 * dot2 - ph2 * t);
                float c3 = cos(w3 * dot3 - ph3 * t); float s3 = sin(w3 * dot3 - ph3 * t);

                float q = 0.42; // To'lqin o'tkirligi koeffitsienti
                disp.x = (q * a1 * d1.x * c1) + (q * a2 * d2.x * c2) + (q * a3 * d3.x * c3);
                disp.z = (q * a1 * d1.y * c1) + (q * a2 * d2.y * c2) + (q * a3 * d3.y * c3);
                disp.y = (a1 * s1) + (a2 * s2) + (a3 * s3);

                norm.x = -(d1.x * w1 * a1 * c1 + d2.x * w2 * a2 * c2 + d3.x * w3 * a3 * c3);
                norm.z = -(d1.y * w1 * a1 * c1 + d2.y * w2 * a2 * c2 + d3.y * w3 * a3 * c3);
                norm.y = 1.0 - (q * (w1 * a1 * s1 + w2 * a2 * s2 + w3 * a3 * s3));
                norm = normalize(norm);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                
                // Orol ichkarisida suv to'lqinlanmaydi (dampening = color.r):
                float damp = input.color.r;
                if (input.positionOS.y < -15.0) damp = 0.0;

                float3 waveDisp;
                float3 waveNorm;
                EvaluateGerstner(posWS, damp, waveDisp, waveNorm);

                posWS += waveDisp;

                output.positionCS = TransformWorldToHClip(posWS);
                output.positionWS = posWS;
                output.geomNormWS = waveNorm;
                output.screenPos  = ComputeScreenPos(output.positionCS);
                output.viewDirWS  = GetWorldSpaceNormalizeViewDir(posWS);
                output.dampening  = damp;
                output.fogFactor  = ComputeFogFactor(output.positionCS.z);

                return output;
            }

            float4 frag(Varyings input) : SV_Target
            {
                // 1. Dunyo koordinatalari bo'yicha to'lqin normallari (3-qatlamli dinamik to'lqin):
                float2 uv1 = input.positionWS.xz * _WaveScale1 + _WaveSpeed1.xy * _Time.y;
                float2 uv2 = input.positionWS.xz * _WaveScale2 + _WaveSpeed2.xy * _Time.y;
                float2 uv3 = input.positionWS.xz * _WaveScale3 + float2(_WaveSpeed1.y, -_WaveSpeed2.x) * _Time.y * 1.5;

                float3 n1 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv1), _NormalStrength);
                float3 n2 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv2), _NormalStrength * 0.72);
                float3 n3 = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uv3), _NormalStrength * 0.38);

                float3 combinedTS = normalize(float3(n1.xy + n2.xy + n3.xy, n1.z * n2.z * n3.z));

                // Geometrik Gerstner to'lqin normali bilan mikrotasvir normallari uyg'unlashuvi:
                float3 baseNormWS = (input.geomNormWS.y < 0.0) ? -input.geomNormWS : input.geomNormWS;
                if (length(baseNormWS) < 0.1) baseNormWS = float3(0.0, 1.0, 0.0);
                float3 normalWS = normalize(baseNormWS + float3(combinedTS.x * 0.38, 0.0, combinedTS.y * 0.38));

                // 2. Optik sinish va chuqurlik (Depth & Refraction):
                float2 screenUV = input.screenPos.xy / max(input.screenPos.w, 0.0001);
                float2 refractOffset = combinedTS.xy * 0.020;
                
                float rawDepth = SampleSceneDepth(screenUV + refractOffset);
                float sceneDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                float waterDepth = sceneDepth - input.screenPos.w;

                if (waterDepth < 0.0)
                {
                    rawDepth = SampleSceneDepth(screenUV);
                    sceneDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    waterDepth = max(0.0, sceneDepth - input.screenPos.w);
                    refractOffset = float2(0.0, 0.0);
                }

                // Quruqlik/sayoz chegarada depth aniqligi sabab suv quruq maysaga sizib chiqmasligi uchun:
                if (waterDepth <= 0.015 && input.dampening < 0.05)
                {
                    discard;
                }

                float3 opaqueScene = SampleSceneColor(screenUV + refractOffset);

                // 3. Chuqurlik bo'yicha rang yutilishi (Beer-Lambert: Sayoz Firuza -> Chuqur Okean -> Abyss):
                float depth01 = 1.0 - exp(-waterDepth / max(_DepthDistance * 0.65, 0.4));
                float abyss01 = 1.0 - exp(-max(0.0, waterDepth - _DepthDistance) / 9.0);
                float3 waterColor = lerp(_ShallowColor.rgb, _DeepColor.rgb, depth01);
                waterColor = lerp(waterColor, _AbyssColor.rgb, abyss01);

                Light mainLight = GetMainLight();

                // Sayoz suv tubida quyosh nuri to'lqinlari (Caustics):
                float2 cUV1 = input.positionWS.xz * 0.19 + n1.xy * 0.14 + float2(_Time.y * 0.032, _Time.y * 0.021);
                float2 cUV2 = input.positionWS.xz * 0.24 - n2.xy * 0.12 - float2(_Time.y * 0.027, _Time.y * 0.036);
                float c1 = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, cUV1).r;
                float c2 = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, cUV2).r;
                float causticPattern = pow(saturate(c1 * c2 * 2.2), 2.4);
                float causticMask = exp(-waterDepth * 0.75) * saturate(waterDepth * 2.5);
                float3 shallowScene = opaqueScene + mainLight.color * causticPattern * causticMask * 0.42;

                // Sohildagi billur tiniqlik: qum, tosh va dengiz tubi aniq ko'rinadi:
                float clarity = 1.0 - saturate(waterDepth / 1.9);
                float3 baseWaterColor = lerp(waterColor, shallowScene * lerp(_ShallowColor.rgb * 1.18, _DeepColor.rgb, saturate(waterDepth / 2.2)), clarity * 0.62);

                // 4. Haqiqiy to'lqin ko'pigi (Shoreline Foam & Wave Crest Foam):
                float foamWash = sin((input.positionWS.x + input.positionWS.z) * 1.6 + _Time.y * 2.2) * 0.20;
                float shoreFoamFactor = 1.0 - saturate((waterDepth + foamWash) / max(_FoamDistance, 0.25));

                float2 foamUV1 = input.positionWS.xz * _FoamTiling + float2(_Time.y * 0.045, _Time.y * 0.028);
                float2 foamUV2 = input.positionWS.xz * (_FoamTiling * 1.7) - float2(_Time.y * 0.035, _Time.y * 0.052);
                float foamTex1 = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, foamUV1).r;
                float foamTex2 = SAMPLE_TEXTURE2D(_FoamTex, sampler_FoamTex, foamUV2).r;
                float foamTex = saturate(foamTex1 + foamTex2 * 0.65);

                float shoreFoam = smoothstep(0.35, 0.88, shoreFoamFactor * 1.10 * foamTex);

                // To'lqin cho'qqisidagi mayin ko'pik (Faqat ochiq okean sathi -2.5m < Y < 2.5m va dampening > 0 da):
                float waveCrestHeight = (input.dampening > 0.02 && abs(input.positionWS.y) < 2.5) ? saturate((input.positionWS.y - 0.36) * 2.5) : 0.0;
                float crestFoam = smoothstep(0.55, 0.96, waveCrestHeight * foamTex1) * 0.35 * input.dampening;
                float totalFoam = saturate(shoreFoam * 0.85 + crestFoam);

                float3 colorWithFoam = lerp(baseWaterColor, _FoamColor.rgb, totalFoam * _FoamColor.a);

                // 5. Fresnel va Haqiqiy Dinamik Osmon/Atrof-muhit Akslanishi:
                float3 vDir = normalize(input.viewDirWS);
                float VdotN = saturate(dot(vDir, normalWS));
                float fresnel = pow(1.0 - VdotN, _FresnelPower);
                fresnel = clamp(fresnel, 0.06, 0.92);

                float3 reflectDir = reflect(-vDir, normalWS);
                reflectDir.y = abs(reflectDir.y);
                float3 envRefl = GlossyEnvironmentReflection(reflectDir, input.positionWS, 1.0 - _Smoothness, 1.0);
                float3 ambientSH = SampleSH(normalWS);
                float3 skyReflection = max(envRefl, ambientSH * 0.65);

                // 6. Quyosh nuri jilvasi (Ikki qatlamli Specular & Subsurface Scattering):
                float3 lightDir = normalize(mainLight.direction);
                float3 halfDir = normalize(lightDir + vDir);
                float NdotH = saturate(dot(normalWS, halfDir));
                float specTight = pow(NdotH, 384.0) * _Smoothness * 3.4;
                float specBroad = pow(NdotH, 42.0) * _Smoothness * 0.35;
                float3 specColor = mainLight.color * (specTight + specBroad) * (1.0 - totalFoam * 0.75);

                // Subsurface Scattering (To'lqin cho'qqilaridan nur o'tishi):
                float sss = saturate(dot(vDir, -lightDir)) * saturate((input.positionWS.y + 0.15) * 1.4) * 0.35 * input.dampening;
                float3 sssColor = _SSSColor.rgb * sss * mainLight.color;

                float NdotL = saturate(dot(normalWS, lightDir));
                float3 litWaterBody = colorWithFoam * (ambientSH * 0.55 + mainLight.color * (0.45 + 0.55 * NdotL));
                float3 finalColor = lerp(litWaterBody, skyReflection, fresnel * 0.68) + specColor + sssColor;

                // Tuman (Fog):
                finalColor = MixFog(finalColor, input.fogFactor);

                // Uzoq dengiz ufqida quyuq tuman bilan birikish (to'rtburchak chetlar ko'rinmasligi uchun):
                float seaDist = length(input.positionWS.xz - _WorldSpaceCameraPos.xz);
                float farSeaMist = smoothstep(260.0, 1050.0, seaDist);
                farSeaMist = farSeaMist * farSeaMist;
                finalColor = lerp(finalColor, unity_FogColor.rgb, farSeaMist * 0.96);

                float edgeFade = smoothstep(0.02, 0.35, waterDepth);
                float finalAlpha = lerp(0.0, 0.98, saturate(edgeFade * (0.65 + 0.35 * depth01)));
                finalAlpha = max(finalAlpha, totalFoam * 0.92 * smoothstep(0.02, 0.20, waterDepth));
                float mistAlphaWeight = (input.dampening > 0.05) ? farSeaMist : (farSeaMist * edgeFade);
                finalAlpha = lerp(finalAlpha, 1.0, mistAlphaWeight);

                return float4(finalColor, finalAlpha);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
