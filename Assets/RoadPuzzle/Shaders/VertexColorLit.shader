Shader "RoadPuzzle/VertexColorLit"
{
    Properties
    {
        _Glossiness ("Smoothness", Range(0,1)) = 0.08
        _PatternTex ("Ground Pattern (alpha)", 2D) = "black" {}
        _PatternColor ("Pattern Color", Color) = (1,1,1,0)
        _PatternScale ("Pattern Scale", Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        sampler2D _PatternTex;
        fixed4 _PatternColor;
        float _PatternScale;
        half _Glossiness;
        struct Input { float4 color : COLOR; float3 worldPos; float3 worldNormal; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 c = IN.color.rgb;
            float up = saturate((IN.worldNormal.y - 0.7) * 10.0);
            float p = tex2D(_PatternTex, IN.worldPos.xz * _PatternScale).a;
            c = lerp(c, _PatternColor.rgb, p * _PatternColor.a * up * IN.color.a);
            o.Albedo = c;
            o.Smoothness = _Glossiness;
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
