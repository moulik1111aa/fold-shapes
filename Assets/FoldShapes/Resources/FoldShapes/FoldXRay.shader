// Flat see-through silhouette of a piece, drawn only where a block hides it, so nothing is ever lost behind the scenery.
Shader "FoldShapes/XRay"
{
    Properties
    {
        _Color ("Color", Color) = (0.08,0.08,0.08,0.4)
    }
    SubShader
    {
        // after the scenery has written depth, before the pieces themselves draw
        Tags { "RenderType"="Transparent" "Queue"="Geometry+1" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float4 sp : TEXCOORD0; };
            v2f vert (appdata v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.sp = ComputeScreenPos(o.pos); return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                // diagonal print stripes, so it reads as "behind" and never as a glow
                float2 px = i.sp.xy / max(i.sp.w, 1e-5) * _ScreenParams.xy;
                float band = frac((px.x + px.y) / 14.0);
                fixed4 c = _Color;
                c.a *= band < 0.5 ? 1.0 : 0.45;
                return c;
            }
            ENDCG
        }
    }
}
