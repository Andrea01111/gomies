// GOMIES — halo transparent de la phase de chute (repli de Gomies/Glow).
// Couleur + alpha (_BaseColor.a) animable par FallMaterials.SetAlpha.
Shader "Gomies/FallGlow"
{
    Properties { _BaseColor ("Couleur", Color) = (1, 1, 1, 0.5) }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Blend SrcAlpha One
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _BaseColor;
            float4 vert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
            fixed4 frag () : SV_Target { return _BaseColor; }
            ENDCG
        }
    }
}
