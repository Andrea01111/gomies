// Corps des Gomies : portage de bodyMatFor + gummyPatch (prototype/js/gomie.js).
//  - toon 3 bandes (même rampe que Gomies/Toon)
//  - wobble gélatineux : déplacement le long des normales (_Wobble piloté par la vue)
//  - rim « gummy » (fresnel) + paillettes internes qui scintillent
//  - passe d'outline couleur du camp (coquille extrudée, faces arrière)
Shader "Gomies/Jelly"
{
    Properties
    {
        _BaseColor ("Couleur bonbon", Color) = (0.145, 0.588, 0.643, 1)
        _OwnerColor ("Couleur du camp (outline)", Color) = (0.208, 0.878, 1, 1)
        _OutlineWidth ("Épaisseur outline (unités objet)", Range(0, 0.1)) = 0.028
        _Wobble ("Wobble", Range(0, 0.2)) = 0
        _Seed ("Graine", Float) = 0
        _Sparkle ("Paillettes", Range(0, 2)) = 1
        _RimColor ("Rim gummy", Color) = (0.26, 0.30, 0.34, 1)
        _RimPower ("Rim exposant", Range(0.5, 6)) = 2.1
        _Flash ("Flash (rgb, a = force)", Color) = (1, 1, 1, 0)
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        // Réglages communs à tous les Gomies (matériau partagé).
        CBUFFER_START(UnityPerMaterial)
            half _Sparkle;
            half4 _RimColor;
            half _RimPower;
        CBUFFER_END

        // Valeurs propres à chaque Gomie, posées par MaterialPropertyBlock (GomieSkin) :
        // tableau d'instancing GPU → tous les Gomies qui partagent le maillage du corps
        // sont dessinés en un seul draw call par passe (au lieu d'un par Gomie et par passe).
        // Sans instancing (variante non instanciée), ce sont des constantes ordinaires.
        UNITY_INSTANCING_BUFFER_START(GomieProps)
            UNITY_DEFINE_INSTANCED_PROP(float4, _BaseColor)
            UNITY_DEFINE_INSTANCED_PROP(float4, _OwnerColor)
            UNITY_DEFINE_INSTANCED_PROP(float4, _Flash)
            UNITY_DEFINE_INSTANCED_PROP(float, _OutlineWidth)
            UNITY_DEFINE_INSTANCED_PROP(float, _Wobble)
            UNITY_DEFINE_INSTANCED_PROP(float, _Seed)
        UNITY_INSTANCING_BUFFER_END(GomieProps)
        #define GOMIE_PROP(name) UNITY_ACCESS_INSTANCED_PROP(GomieProps, name)

        // Déplacement gélatineux (formule identique au prototype).
        float3 JellyDisplace(float3 positionOS, float3 normalOS)
        {
            // UNITY_SETUP_INSTANCE_ID doit avoir été appelé (accès aux valeurs du Gomie)
            float t = _Time.y + GOMIE_PROP(_Seed);
            float w = sin(positionOS.y * 9.0 + positionOS.x * 3.0 + t * 15.0) * 0.6
                    + sin(positionOS.x * 7.3 - positionOS.z * 4.0 - t * 11.0) * 0.4;
            return positionOS + normalOS * (GOMIE_PROP(_Wobble) * w);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "GomiesToonCommon.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                half fog : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            // Paillette par cellule 3D (gSparkle du prototype).
            half Sparkle(float3 p, float t)
            {
                float3 id = floor(p);
                float h = Hash13(id + GOMIE_PROP(_Seed));
                float3 c = float3(Hash13(id + 17.1), Hash13(id + 31.7), Hash13(id + 51.3)) * 0.42 + 0.29;
                float d = length(frac(p) - c);
                float tw = 0.35 + 0.65 * (0.5 + 0.5 * sin(t * 2.6 + h * 44.0));
                return (half)(smoothstep(0.14, 0.0, d) * tw);
            }

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 pos = JellyDisplace(v.positionOS.xyz, v.normalOS);
                VertexPositionInputs p = GetVertexPositionInputs(pos);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.positionOS = v.positionOS.xyz;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.fog = ComputeFogFactor(p.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 n = normalize(i.normalWS);
                half3 v = normalize(GetWorldSpaceViewDir(i.positionWS));
                half3 col = GomiesToonLighting((half3)GOMIE_PROP(_BaseColor).rgb, i.positionWS, n);

                half fres = pow(1.0h - abs(dot(n, v)), _RimPower);
                half sp = Sparkle(i.positionOS * 6.5, _Time.y + GOMIE_PROP(_Seed)) * _Sparkle;
                col += fres * _RimColor.rgb + sp * half3(0.42h, 0.42h, 0.40h) * (0.5h + fres);
                half4 flash = (half4)GOMIE_PROP(_Flash);
                col += flash.rgb * flash.a;
                col = MixFog(col, i.fog);
                return half4(col, 1);
            }
            ENDHLSL
        }

        // Outline couleur du camp (remplace la coquille BackSide scale 1.055 du prototype).
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half fog : TEXCOORD0;
                half3 color : TEXCOORD1; // couleur du camp, lue au sommet (pas d'instancing au fragment)
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 n = normalize(v.normalOS);
                float3 pos = JellyDisplace(v.positionOS.xyz, n) + n * GOMIE_PROP(_OutlineWidth);
                o.positionCS = TransformObjectToHClip(pos);
                o.color = (half3)GOMIE_PROP(_OwnerColor).rgb;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return half4(MixFog(i.color, i.fog), 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "GomiesShadowCaster.hlsl"
            Varyings vert(Attributes v) { UNITY_SETUP_INSTANCE_ID(v); return ShadowVert(v, JellyDisplace(v.positionOS.xyz, v.normalOS)); }
            half4 frag(Varyings i) : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "GomiesShadowCaster.hlsl"
            Varyings vert(Attributes v) { UNITY_SETUP_INSTANCE_ID(v); return DepthVert(v, JellyDisplace(v.positionOS.xyz, v.normalOS)); }
            half4 frag(Varyings i) : SV_Target { return i.positionCS.z; }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
