Shader "RoadPuzzle/Backdrop"
{
    // Vertical theme gradient (vertex colours) with a soft spotlight around the map:
    // full brightness behind the island, fading darker towards the screen edges.
    Properties
    {
        _Spot ("Spot centre (uv xy), aspect (z)", Vector) = (0.5, 0.5, 0.5625, 0)
        _SpotRadius ("Inner / outer radius", Vector) = (0.25, 0.65, 0, 0)
        _SpotDark ("Edge brightness", Range(0,1)) = 0.45
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Plane" }
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Spot; float4 _SpotRadius; float _SpotDark;
            struct v2f { float4 pos : SV_POSITION; fixed4 col : COLOR; float2 uv : TEXCOORD0; };
            v2f vert (appdata_full v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.col = v.color; o.uv = v.texcoord.xy; return o; }
            fixed4 frag (v2f i) : SV_Target
            {
                float2 d = (i.uv - _Spot.xy) * float2(_Spot.z, 1);
                float k = smoothstep(_SpotRadius.x, _SpotRadius.y, length(d));
                return fixed4(i.col.rgb * lerp(1, _SpotDark, k), i.col.a);
            }
            ENDCG
        }
    }
}
