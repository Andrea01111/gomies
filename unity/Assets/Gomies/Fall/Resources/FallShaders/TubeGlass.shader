// GOMIES — verre du tube (port du ShaderMaterial de prototype/js/tube.js).
// Colonne d'eau qui fonce avec la profondeur, caustiques animées,
// graduations tous les 12 u, nervures verticales, liseré fresnel.
// Face avant (vue de l'extérieur) : seulement le liseré, pour ne pas
// voiler le Gomie quand la caméra de chute sort du verre.
// Unlit sans LightMode : rendu par URP (SRPDefaultUnlit) comme par le Built-in.
Shader "Gomies/TubeGlass"
{
    Properties
    {
        _RimColor ("Liseré", Color) = (0.624, 0.910, 1, 1)
        _TopColor ("Eau (haut)", Color) = (0.498, 0.847, 1, 1)
        _DeepColor ("Eau (fond)", Color) = (0.110, 0.435, 0.690, 1)
        _Top ("y haut du tube", Float) = 300
        _Exit ("y sortie du tube", Float) = 70
        _TubeTime ("Temps (piloté par FallTube)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _RimColor, _TopColor, _DeepColor;
            float _Top, _Exit, _TubeTime;

            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 nW : TEXCOORD0;
                float3 vW : TEXCOORD1;
                float y : TEXCOORD2;
                float ang : TEXCOORD3;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityWorldToClipPos(wp);
                o.nW = UnityObjectToWorldNormal(v.normal);
                o.vW = _WorldSpaceCameraPos - wp;
                o.y = wp.y;
                o.ang = atan2(v.vertex.z, v.vertex.x);
                return o;
            }

            fixed4 frag (v2f i, fixed facing : VFACE) : SV_Target
            {
                float f = pow(1.0 - abs(dot(normalize(i.nW), normalize(i.vW))), 3.4);
                // colonne d'eau : plus on descend, plus l'eau est profonde
                float depth = saturate((_Top - i.y) / (_Top - _Exit));
                float3 water = lerp(_TopColor.rgb, _DeepColor.rgb, depth);
                float c1 = sin(i.ang * 7.0 + i.y * 0.35 + _TubeTime * 0.9);
                float c2 = sin(i.ang * 11.0 - i.y * 0.22 - _TubeTime * 0.7);
                float caus = smoothstep(0.55, 1.0, c1 * c2);
                water += caus * 0.22;
                // graduations tous les 12 u + nervures verticales
                float band = smoothstep(0.86, 0.98, frac(i.y / 12.0));
                float rib = smoothstep(0.93, 1.0, abs(sin(i.ang * 12.0)));
                // normales du cylindre vers l'extérieur : facing > 0 = vu de dehors
                float inner = facing > 0 ? 0.0 : 1.0;
                float aw = (lerp(0.34, 0.52, depth) + caus * 0.06) * inner;
                float3 col = lerp(water, _RimColor.rgb, f * 0.8) + band * 0.12;
                float a = min(0.85, aw + f * 0.22 + (band * 0.06 + rib * 0.035) * inner);
                return fixed4(col, a);
            }
            ENDCG
        }
    }
    Fallback Off
}
