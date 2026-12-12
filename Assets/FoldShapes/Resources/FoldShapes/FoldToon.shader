// Flat three-tone shading in the Shapes theme. No lighting, works in URP and the built-in pipeline.
Shader "FoldShapes/Toon"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Shade ("Shadow tone", Range(0,1)) = 0.76
        _Hi ("Side tone", Range(0,1)) = 0.9
        _Toon ("Use tones", Float) = 1
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Cull [_Cull]
            ZWrite On
            ZTest LEqual
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            float _Shade;
            float _Hi;
            float _FoldFlat; // global: 1 while the world is folded flat, so faces toward the camera show exact colours
            float _Toon;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; };
            struct v2f { float4 pos : SV_POSITION; float3 n : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                // light is fixed to the camera, so every side of the world looks the same
                o.n = mul((float3x3)UNITY_MATRIX_V, UnityObjectToWorldNormal(v.normal));
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                float3 L = normalize(float3(-0.35, 0.9, 0.55));
                float3 n = normalize(i.n);
                float d = dot(n, L);
                float k = d > 0.72 ? 1.0 : (d > 0.02 ? _Hi : _Shade);
                // view space: +z points back at the camera
                k = lerp(k, 1.0, _FoldFlat * saturate(n.z * 1.5 - 0.5));
                k = lerp(1.0, k, _Toon);
                return fixed4(_Color.rgb * k, 1);
            }
            ENDCG
        }
        // Depth only, for URP renderers that draw a depth prepass (depth priming, SSAO).
        Pass
        {
            Tags { "LightMode"="DepthOnly" }
            Cull [_Cull]
            ZWrite On
            ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
            fixed4 frag () : SV_Target { return 0; }
            ENDCG
        }
    }
}
