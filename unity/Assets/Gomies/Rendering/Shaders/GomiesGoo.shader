// Gouttes de gelée (particules mesh de Gomies.Feedback) : même rampe toon
// 3 bandes que Gomies/Toon, teintée par la couleur de sommet (couleur de la
// particule), avec reflet spéculaire dur et liseré « gummy » pour lire la
// gelée même à petite taille. Pas d'ombre portée (coût mobile inutile).
Shader "Gomies/Goo"
{
    Properties
    {
        _BaseColor ("Couleur (multipliée par la particule)", Color) = (1, 1, 1, 1)
        _Gloss ("Reflet", Range(0, 1)) = 0.7
        _Rim ("Liseré", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half _Gloss;
                half _Rim;
            CBUFFER_END
            #include "GomiesToonCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : COLOR;
                half fog : TEXCOORD2;
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                // particules mesh non instanciées : sommets déjà en monde (matrice identité)
                VertexPositionInputs p = GetVertexPositionInputs(v.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normalWS);
                half3 albedo = _BaseColor.rgb * i.color.rgb;
                half3 col = GomiesToonLighting(albedo, i.positionWS, n);

                half3 viewDir = normalize(GetWorldSpaceViewDir(i.positionWS));
                Light sun = GetMainLight();
                half3 h = normalize(sun.direction + viewDir);
                half spec = step(0.93h, dot(n, h)) * _Gloss;               // reflet net de bonbon
                half rim = smoothstep(0.55h, 0.95h, 1.0h - saturate(dot(n, viewDir))) * _Rim;
                col += spec + rim * lerp(albedo, 1.0h, 0.5h);

                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
