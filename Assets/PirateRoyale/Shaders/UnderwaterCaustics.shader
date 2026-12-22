Shader "Hidden/PirateRoyale/UnderwaterCaustics"
{
    Properties { _Tint ("Tint", Color) = (0.03, 0.25, 0.3, 0.28) _Intensity ("Intensity", Float) = 0.28 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Overlay" }
        Pass
        {
            ZTest Always ZWrite Off Cull Off Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            half4 _Tint; half _Intensity; half _TimeSeed;
            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(Attributes input) { Varyings o; o.positionCS = float4(input.positionOS.xy * 2.0 - 1.0, 0.0, 1.0); o.uv = input.positionOS.xy; return o; }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv * 18.0;
                float caustic = sin(p.x + _TimeSeed * 1.4) * sin(p.y * 1.31 - _TimeSeed * 1.1);
                caustic = saturate(caustic * 0.5 + 0.5) * saturate(1.0 - input.uv.y * 0.65);
                return half4(_Tint.rgb + caustic * 0.08, saturate(_Tint.a * _Intensity * (0.72 + caustic * 0.65)));
            }
            ENDHLSL
        }
    }
}
