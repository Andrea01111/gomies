// Ciel en dégradé 3 couleurs (CFG.render.skyTop/Mid/Bot du prototype).
// Utilisé comme Skybox (Lighting > Environment).
Shader "Gomies/SkyGradient"
{
    Properties
    {
        _TopColor ("Haut", Color) = (0.184, 0.561, 0.867, 1)
        _MidColor ("Horizon", Color) = (0.388, 0.741, 0.949, 1)
        _BottomColor ("Bas", Color) = (0.525, 0.804, 0.965, 1)
        _MidHeight ("Hauteur de l'horizon", Range(-1, 1)) = 0.05
        _Sharpness ("Douceur", Range(0.05, 2)) = 0.6
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _MidColor;
                half4 _BottomColor;
                half _MidHeight;
                half _Sharpness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half y = normalize(i.dir).y - _MidHeight;
                half up = saturate(y / _Sharpness);
                half down = saturate(-y / (_Sharpness * 0.5h));
                half3 c = lerp(_MidColor.rgb, _TopColor.rgb, up);
                c = lerp(c, _BottomColor.rgb, down);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
