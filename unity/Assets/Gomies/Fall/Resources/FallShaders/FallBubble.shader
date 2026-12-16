// GOMIES — bulle du tube (port de la texture canvas de tube.js bubbleTex) :
// anneau clair translucide + reflet, dessiné à partir des UV de la particule.
Shader "Gomies/FallBubble"
{
    Properties { _BaseColor ("Teinte", Color) = (0.86, 0.98, 1, 1) }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _BaseColor;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.color = v.color; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float2 p = i.uv * 64.0;
                float d = distance(p, float2(32, 32));
                // dégradé radial 18 -> 30 px (0.05 -> 0.55 -> 0)
                float t = saturate((d - 18.0) / 12.0);
                float a = t < 0.75 ? lerp(0.05, 0.55, t / 0.75) : lerp(0.55, 0.0, (t - 0.75) / 0.25);
                a *= step(d, 30.0);
                // reflet
                float h = step(distance(p, float2(24, 41)), 5.0) * 0.9;
                a = max(a, h);
                return fixed4(lerp(_BaseColor.rgb, 1.0.xxx, h), a * i.color.a);
            }
            ENDCG
        }
    }
}
