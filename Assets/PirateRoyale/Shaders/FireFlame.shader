Shader "PirateRoyale/FireFlame"
{
    Properties
    {
        _CoreColor ("Core Color", Color) = (1.0, 0.96, 0.68, 1.0)
        _MidColor ("Mid Color", Color) = (1.0, 0.46, 0.05, 1.0)
        _TipColor ("Tip Color", Color) = (0.86, 0.12, 0.02, 1.0)
        _Speed ("Scroll Speed", Float) = 6.0
        _NoiseScale ("Noise Scale", Float) = 4.5
        _Intensity ("Intensity", Float) = 2.1
        _Wobble ("Vertex Wobble", Float) = 0.06
        _AlphaBoost ("Alpha Boost", Float) = 1.25
        _SrcBlend ("Src Blend", Float) = 5.0
        _DstBlend ("Dst Blend", Float) = 10.0
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+2" }
        Pass
        {
            Name "FireFlameForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_SrcBlend] [_DstBlend]
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MidColor;
                half4 _TipColor;
                half _Speed;
                half _NoiseScale;
                half _Intensity;
                half _Wobble;
                half _AlphaBoost;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 viewDirWS : TEXCOORD2;
            };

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

            float Fbm(float2 p)
            {
                float v = 0.0;
                v += 0.55 * ValueNoise(p);
                v += 0.30 * ValueNoise(p * 2.13 + float2(3.7, 1.9));
                v += 0.15 * ValueNoise(p * 4.41 - float2(2.1, 5.3));
                return v;
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                float t = _Time.y * _Speed;
                float axial = saturate(IN.uv.y);
                float3 pos = IN.positionOS.xyz;
                float wave1 = sin(axial * 9.0 - t * 1.4 + IN.uv.x * 6.28318);
                float wave2 = cos(axial * 5.5 - t * 1.1 - IN.uv.x * 12.56636);
                pos += IN.normalOS * (_Wobble * axial * (0.65 * wave1 + 0.35 * wave2));
                pos.x += _Wobble * 0.65 * axial * axial * sin(t * 1.3 + axial * 4.0);

                VertexPositionInputs vpi = GetVertexPositionInputs(pos);
                OUT.positionCS = vpi.positionCS;
                OUT.uv = IN.uv;
                OUT.normalWS = TransformObjectToWorldNormal(IN.normalOS);
                OUT.viewDirWS = GetWorldSpaceNormalizeViewDir(vpi.positionWS);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float t = _Time.y * _Speed;
                float y = saturate(IN.uv.y); // 0 = hot head/mouth, 1 = wispy tail/tip

                // Seamless cylindrical U wrapping via cos/sin sample
                float ang = IN.uv.x * 6.2831853;
                float2 nUv = float2(cos(ang) * 0.75 + sin(ang) * 0.35, y * _NoiseScale - t * 0.55);
                float n1 = Fbm(nUv * 1.6);
                float n2 = Fbm(float2(sin(ang) * 1.1, y * _NoiseScale * 1.7 - t * 0.95));
                float n = saturate(n1 * 0.62 + n2 * 0.38);

                // Soft Fresnel rim so cone edges feather cleanly
                float ndv = saturate(abs(dot(normalize(IN.normalWS), normalize(IN.viewDirWS))));
                float fresnel = pow(ndv, 0.55);

                // Flame erosion intensifies toward the tail/tip
                float erode = smoothstep(y * 0.85 - 0.15, y * 0.95 + 0.32, n + (1.0 - y) * 0.42);
                float tipFade = smoothstep(1.0, 0.62, y);
                float headSoft = smoothstep(0.0, 0.06, y);
                float alpha = saturate(erode * fresnel * tipFade * (0.4 + 0.6 * headSoft) * _AlphaBoost);

                // Three-stop thermal palette: Core (white-gold) -> Mid (orange) -> Tip (crimson)
                float heat = saturate((1.0 - y * 0.82) * 0.75 + n * 0.38);
                half3 col = lerp(_TipColor.rgb, _MidColor.rgb, smoothstep(0.18, 0.58, heat));
                col = lerp(col, _CoreColor.rgb, smoothstep(0.58, 0.92, heat));
                col *= _Intensity * (0.85 + 0.3 * n);

                return half4(col, alpha * _CoreColor.a);
            }
            ENDHLSL
        }
    }
}
