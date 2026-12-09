// White "materialise" shell for pieces that appear (the original's effect): parts of the piece's surface show up
// as glowing white patches that grow into the whole piece, then the patches shrink away and show the real colours.
Shader "RoadPuzzle/Dissolve"
{
    Properties
    {
        _Color ("Color", Color) = (0.93, 0.97, 1, 1)
        _Edge ("Edge", Color) = (1, 1, 1, 1)
        _Cut ("Cut", Range(0, 1)) = 0.5
        _Scale ("Noise scale", Float) = 3.2
        _Width ("Edge width", Float) = 0.12
        _Origin ("Origin", Vector) = (0, 0, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Geometry+20" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        Pass
        {
            Cull Back
            ZWrite On
            ZTest LEqual
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color, _Edge;
            float _Cut, _Scale, _Width;
            float4 _Origin;

            struct v2f { float4 pos : SV_POSITION; float3 p : TEXCOORD0; float3 n : TEXCOORD1; };

            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.p = mul(unity_ObjectToWorld, v.vertex).xyz - _Origin.xyz;
                o.n = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float hash (float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float vnoise (float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash(i + float3(0,0,0)), hash(i + float3(1,0,0)), f.x),
                                 lerp(hash(i + float3(0,1,0)), hash(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(hash(i + float3(0,0,1)), hash(i + float3(1,0,1)), f.x),
                                 lerp(hash(i + float3(0,1,1)), hash(i + float3(1,1,1)), f.x), f.y), f.z);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 q = i.p * _Scale;
                float n = vnoise(q) * 0.65 + vnoise(q * 2.3 + 7.1) * 0.35;
                n = saturate((n - 0.18) / 0.64);
                clip(n - _Cut);
                float e = saturate(1.0 - (n - _Cut) / _Width);
                // a little shading so the white still reads as a block; the dissolve front is pure white
                float3 n3 = normalize(i.n);
                float sh = 0.78 + 0.22 * saturate(dot(n3, normalize(float3(-0.3, 1, -0.45))));
                return lerp(_Color * sh, _Edge, e);
            }
            ENDCG
        }
    }
}
