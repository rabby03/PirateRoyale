Shader "PirateRoyale/Water"
{
    Properties
    {
        _BaseColor ("Deep Water", Color) = (0.03, 0.30, 0.42, 1)
        _SurfaceColor ("Surface Tint", Color) = (0.015, 0.58, 0.72, 1)
        _ShallowColor ("Shallow Tint", Color) = (0.10, 0.66, 0.68, 1)
        _FoamColor ("Foam", Color) = (0.72, 0.98, 0.98, 1)
        _HorizonColor ("Horizon Reflection", Color) = (0.22, 0.72, 0.82, 1)
        _SkyColor ("Sky Reflection", Color) = (0.62, 0.9, 0.94, 1)
        _WaveScale ("Wave Scale", Float) = 0.42
        _WaveHeight ("Wave Height", Float) = 0.055
        _WaveSpeed ("Wave Speed", Float) = 0.72
        _FoamStrength ("Foam Strength", Range(0, 1)) = 0.32
        _ReflectionStrength ("Reflection Strength", Range(0, 1)) = 0.62
        _RefractionStrength ("Refraction Strength", Range(0, 1)) = 0.08
        _Absorption ("Light Absorption", Range(0, 2)) = 0.35
        _SubsurfaceStrength ("Subsurface Scattering", Range(0, 2)) = 0.32
        _CausticsStrength ("Caustics", Range(0, 2)) = 0
        _ShorelineWidth ("Shoreline Foam Width", Range(0, 3)) = 0.8
        _Smoothness ("Smoothness", Range(0, 1)) = 0.92
        _Metallic ("Metallic", Range(0, 1)) = 0.08
        _ReflectionProbeStrength ("Reflection Probe Strength", Range(0, 2)) = 1
        _GlintStrength ("Broad Glint", Range(0, 1)) = 0.14
        _RippleStrength ("Fragment Ripple", Range(0, 2)) = 0.5
        _SparkleStrength ("Sparkle", Range(0, 1)) = 0.35
        _Opacity ("Water Opacity", Range(0, 1)) = 0.64
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }
        Pass
        {
            Name "WaterForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GlobalIllumination.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _SurfaceColor;
                half4 _ShallowColor;
                half4 _FoamColor;
                half4 _HorizonColor;
                half4 _SkyColor;
                half _WaveScale;
                half _WaveHeight;
                half _WaveSpeed;
                half _FoamStrength;
                half _ReflectionStrength;
                half _RefractionStrength;
                half _Absorption;
                half _SubsurfaceStrength;
                half _CausticsStrength;
                half _ShorelineWidth;
                half _Smoothness;
                half _Metallic;
                half _ReflectionProbeStrength;
                half _GlintStrength;
                half _RippleStrength;
                half _SparkleStrength;
                half _Opacity;
                int _WakeCount;
                float4 _WakePoints[16];
                float4 _WakeData[16]; // x=expanded ring radius, y=strength, z=foam age frac, w=age seconds
                float4 _SurfaceSize;
                half _WakeWaveHeight;
                half _WakePropSpeed;
                half _WakeWaveLifetime;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half fogFactor : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                half waveH : TEXCOORD4;
            };

            float Wave(float2 p, float2 direction, float scale, float speed)
            {
                return sin(dot(p, direction) * scale + _Time.y * speed);
            }

            // Vertex swell only: large, balanced waves. Fine detail lives in
            // the fragment shader (see RippleGradient), because the coarse
            // 40x56 mesh over a 40x120 surface cannot resolve short waves and
            // aliased them into diagonal stripes.
            // Expanding ripple rings from wakes/splashes (mirrors
            // WaterSurfaceController.WakeWaveHeightAt). _WakeData.x is the
            // ring radius already expanded by age*propagation speed on CPU.
            float WakeWaveHeight(float2 p)
            {
                float sum = 0.0;
                for (int i = 0; i < 16; i++)
                {
                    if (i < _WakeCount)
                    {
                        float age = _WakeData[i].w;
                        float life = max(0.01, _WakeWaveLifetime);
                        float fade = saturate(1.0 - age / life);
                        float dist = distance(p, _WakePoints[i].xy);
                        float dd = dist - _WakeData[i].x;
                        float width = 0.16 + age * 0.22;
                        float envelope = exp(-(dd * dd) / (2.0 * width * width));
                        sum += _WakeWaveHeight * _WakeData[i].y * fade * envelope * sin(dd * 16.0 - age * 7.0);
                    }
                }
                return sum;
            }

            float WaveHeight(float2 p)
            {
                float a = Wave(p, normalize(float2(1.0, 0.24)), _WaveScale * 3.1, _WaveSpeed * 1.15);
                float b = Wave(p, normalize(float2(-0.32, 1.0)), _WaveScale * 5.0, _WaveSpeed * 0.78);
                float c = Wave(p, normalize(float2(0.72, 0.68)), _WaveScale * 8.5, _WaveSpeed * 1.62);
                float d = Wave(p * 1.7, normalize(float2(-0.8, 0.35)), _WaveScale * 13.0, _WaveSpeed * 0.56);
                return (a * 0.32 + b * 0.30 + c * 0.22 + d * 0.16) * _WaveHeight;
            }

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                float2 u = f * f * (3.0 - 2.0 * f);
                float a = Hash21(i);
                float b = Hash21(i + float2(1.0, 0.0));
                float c = Hash21(i + float2(0.0, 1.0));
                float d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
            }

            // Analytic gradient of three scrolling sine layers, evaluated per
            // fragment so ripples stay crisp regardless of mesh density.
            float2 RippleGradient(float2 p)
            {
                float t = _Time.y * _WaveSpeed;
                float2 g = 0.0;
                // layer 1: wind chop along +x/+z drift
                {
                    float2 dir = normalize(float2(1.0, 0.35));
                    float ph = dot(p, dir) * 2.1 + t * 1.6;
                    g += dir * (cos(ph) * 2.1 * 0.45);
                }
                // layer 2: cross chop
                {
                    float2 dir = normalize(float2(-0.45, 1.0));
                    float ph = dot(p, dir) * 3.4 - t * 1.1;
                    g += dir * (cos(ph) * 3.4 * 0.28);
                }
                // layer 3: fine sparkle chop
                {
                    float2 dir = normalize(float2(0.7, -0.7));
                    float ph = dot(p * 1.6, dir) * 3.1 + t * 2.3;
                    g += dir * (cos(ph) * 3.1 * 1.6 * 0.16);
                }
                return g;
            }

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float topMask = saturate(input.normalOS.y * 4.0);
                float h = WaveHeight(positionWS.xz) + WakeWaveHeight(positionWS.xz);
                positionWS.y += h * topMask;
                float eps = 0.08;
                float hL = WaveHeight(positionWS.xz - float2(eps, 0));
                float hR = WaveHeight(positionWS.xz + float2(eps, 0));
                float hD = WaveHeight(positionWS.xz - float2(0, eps));
                float hU = WaveHeight(positionWS.xz + float2(0, eps));
                float3 waveNormal = normalize(float3(hL - hR, eps * 2.0, hD - hU));
                output.positionWS = positionWS;
                output.positionCS = TransformWorldToHClip(positionWS);
                output.screenPos = ComputeScreenPos(output.positionCS);
                output.normalWS = normalize(lerp(TransformObjectToWorldNormal(input.normalOS), waveNormal, topMask * 0.9));
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                output.waveH = saturate(h / max(0.001, _WaveHeight) * 0.5 + 0.5);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 baseNormal = normalize(input.normalWS);
                float2 p = input.positionWS.xz;
                float camDist = length(_WorldSpaceCameraPos - input.positionWS);
                // Fade fragment ripples with distance: at the far end of the
                // portrait frame they would shimmer/alias.
                half rippleFade = 1.0 - smoothstep(10.0, 30.0, camDist);
                float2 grad = RippleGradient(p);
                half3 normal = normalize(baseNormal + half3(-grad.x, 0.0, -grad.y) * _RippleStrength * 0.055 * rippleFade);

                half3 viewDir = SafeNormalize(GetWorldSpaceViewDir(input.positionWS));
                Light mainLight = GetMainLight();
                half3 lightDir = normalize(mainLight.direction);
                half ndl = saturate(dot(normal, -lightDir));
                half facing = saturate(dot(normal, viewDir));
                // Dielectric water has a low normal-incidence reflectance and
                // becomes reflective at grazing angles.  Use Schlick Fresnel
                // rather than a purely artistic pow curve so the reflection
                // response remains physically plausible as the wave normal
                // changes.
                half f0 = lerp(0.02h, 0.08h, saturate(_Metallic));
                half fresnel = f0 + (1.0h - f0) * pow(1.0h - facing, 5.0h);
                half distHorizon = smoothstep(6.0, 26.0, camDist) * 0.38;

                // --- large-scale depth variation (domain-warped value noise)
                float warp = ValueNoise(p * 0.11) - 0.5;
                float depthVar = ValueNoise(p * 0.045 + warp * 1.8);
                half3 water = lerp(_BaseColor.rgb * 0.82, _BaseColor.rgb * 1.18, depthVar);

                // --- shallow tint: around the centre island (ellipse SDF in
                // Unity units; radii 2.32 x 1.40 centred at (0.15, -0.07):
                // slightly outside the collider ellipse (2.13 x 1.24) so the
                // foam ring clears the mesh's diagonal lobes instead of
                // intersecting the rock (which flickered with the waves).
                float islandE = length((p - float2(0.15, -0.07)) / float2(2.32, 1.40));
                half islandShallow = 1.0 - smoothstep(1.0, 1.45, islandE);
                half shoreShallow = smoothstep(3.9, 5.4, abs(p.x)) * 0.45;
                half shallowMask = saturate(islandShallow + shoreShallow);
                water = lerp(water, _ShallowColor.rgb, shallowMask * 0.55);

                water = lerp(water, _SurfaceColor.rgb, saturate(ndl * 0.55 + fresnel * 0.7));
                half3 fallbackReflection = lerp(_HorizonColor.rgb, _SkyColor.rgb, saturate(normal.y * 0.5 + 0.5));
                half3 probeReflection = GlossyEnvironmentReflection(
                    reflect(-viewDir, normal), input.positionWS,
                    saturate(1.0h - _Smoothness), 1.0h);
                // Reflection probes are authoritative when present; retain a
                // restrained sky fallback for scenes without a baked/runtime
                // probe so the sea never turns black.
                half probeLuma = dot(probeReflection, half3(0.2126h, 0.7152h, 0.0722h));
                half3 reflection = lerp(fallbackReflection, probeReflection,
                    saturate(probeLuma * 4.0h) * _ReflectionProbeStrength);
                water = lerp(water, reflection,
                    saturate(fresnel * _ReflectionStrength + distHorizon * _ReflectionStrength * 0.6h));

                float2 screenUV = input.screenPos.xy / max(0.0001, input.screenPos.w);
                float2 refractUV = saturate(screenUV + normal.xz * _RefractionStrength * 0.08);
                half3 refractedScene = SampleSceneColor(refractUV);
                water = lerp(water, refractedScene, _RefractionStrength * (1.0 - fresnel));
                half backLight = pow(saturate(dot(lightDir, -normal)), 2.0) * _SubsurfaceStrength;
                water += _SurfaceColor.rgb * backLight;
                half caustics = saturate(sin(p.x * 2.1 + _Time.y) * sin(p.y * 1.7 - _Time.y * 0.8) * 0.5 + 0.5);
                water += _HorizonColor.rgb * caustics * _CausticsStrength * 0.08;
                water *= exp(-_Absorption * (1.0 - facing) * 0.08);

                // --- crest highlight on swell peaks (subtle, height based)
                half crest = smoothstep(0.62, 0.97, input.waveH) * (1.0 - islandShallow);
                water = lerp(water, _SurfaceColor.rgb * 1.25, crest * 0.10);

                // --- broad sun sheen (low power: a wide sheen, not the old
                // pow72 pinpoint hotspots) plus sparse noise sparkle.
                half3 halfVector = SafeNormalize(-lightDir + viewDir);
                half ndh = saturate(dot(normal, halfVector));
                half sheen = pow(ndh, 20.0) * _GlintStrength * (0.35 + 0.65 * rippleFade);
                float sparkleNoise = ValueNoise(p * 2.7 + float2(_Time.y * _WaveSpeed * 0.7, _Time.y * _WaveSpeed * 0.25));
                half sparkle = smoothstep(0.80, 0.96, sparkleNoise) * pow(ndh, 6.0) * _SparkleStrength * rippleFade;
                water += mainLight.color * (sheen * 0.55 + sparkle * 0.35);

                // --- foam: outer shoreline, island ring, wakes, drift flecks
                half foam = 0.0;
                float2 local = TransformWorldToObject(input.positionWS).xz;
                float2 edgeDistance = _SurfaceSize.xy * 0.5 - abs(local);
                half shorelineFoam = 1.0 - smoothstep(0.0, max(0.01, _ShorelineWidth), min(edgeDistance.x, edgeDistance.y));
                foam += shorelineFoam * _FoamStrength * 0.9;

                // Island foam ring just outside the sand, animated and broken
                // up by noise so it laps instead of reading as a painted oval.
                float lap = 0.55 + 0.45 * sin(_Time.y * 1.4 - islandE * 16.0 + ValueNoise(p * 1.6) * 5.0);
                half islandFoam = smoothstep(1.02, 1.10, islandE) * (1.0 - smoothstep(1.14, 1.34, islandE));
                foam += islandFoam * lap * _FoamStrength * 1.15;

                // Sparse wind-drifted foam flecks, distance faded.
                float fleckNoise = ValueNoise(p * 1.35 + float2(_Time.y * _WaveSpeed * 0.22, _Time.y * _WaveSpeed * 0.09));
                half flecks = smoothstep(0.84, 0.97, fleckNoise) * 0.35 * rippleFade;
                foam += flecks * _FoamStrength * 1.6;

                for (int i = 0; i < 16; i++)
                {
                    if (i < _WakeCount)
                    {
                        float dist = distance(input.positionWS.xz, _WakePoints[i].xy);
                        float ring = 1.0 - smoothstep(_WakeData[i].x * 0.2, _WakeData[i].x, dist);
                        float fade = 1.0 - _WakeData[i].z;
                        foam += ring * fade * _WakeData[i].y * _FoamStrength;
                    }
                }
                foam = saturate(foam);
                water = lerp(water, _FoamColor.rgb, foam);
                water = MixFog(water, input.fogFactor);
                // Keep the animated surface visible while allowing the sand,
                // terrain and other underwater dressing to show through.
                return half4(water, _Opacity);
            }
            ENDHLSL
        }
    }
}
