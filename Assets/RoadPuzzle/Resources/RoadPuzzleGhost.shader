// Placement preview: a see-through copy of the carried block, drawn as one clean silhouette (a depth pre-pass keeps
// its own faces from stacking up). Lives in Resources so Shader.Find also works in player builds.
Shader "RoadPuzzle/Ghost"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Color ("Tint (a = opacity)", Color) = (1,1,1,0.45)
        _VertexMix ("How much of the model's own colour shows", Range(0,1)) = 0.55
        _Tint ("Overlay tint (a = amount): green = can land, red = can't", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }

        Pass
        {
            ZWrite On
            ZTest LEqual      // hidden behind whatever stands in front of it, like a real block
            Offset -1, -1     // wins against the block already standing on that cell
            ColorMask 0
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert (float4 v : POSITION) : SV_POSITION { return UnityObjectToClipPos(v); }
            fixed4 frag () : SV_Target { return 0; }
            ENDCG
        }

        Pass
        {
            ZWrite Off
            ZTest LEqual
            Offset -1, -1
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex; float4 _MainTex_ST; fixed4 _Color; float _VertexMix; fixed4 _Tint;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; fixed4 color : COLOR; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; fixed4 col : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                float3 n = UnityObjectToWorldNormal(v.normal);
                float light = 0.72 + 0.28 * saturate(dot(n, normalize(float3(-0.4, 1.0, -0.3))));
                fixed3 c = lerp(fixed3(1,1,1), v.color.rgb, _VertexMix) * _Color.rgb * light;
                o.col = fixed4(c, _Color.a);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed4 t = tex2D(_MainTex, i.uv);
                fixed3 c = i.col.rgb * lerp(1, t.rgb, _VertexMix);
                return fixed4(lerp(c, _Tint.rgb, _Tint.a), i.col.a);
            }
            ENDCG
        }
    }
}
