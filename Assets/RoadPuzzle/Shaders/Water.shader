Shader "RoadPuzzle/Water"
{
    Properties
    {
        _Color ("Water", Color) = (0.55,0.8,0.94,1)
        _LineTex ("Wave Lines (alpha)", 2D) = "black" {}
        _LineColor ("Line Color", Color) = (1,1,1,0.8)
        _Scale ("Scale", Float) = 0.45
        _Speed ("Speed", Float) = 0.04
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _LineTex;
        fixed4 _Color, _LineColor;
        float _Scale, _Speed;
        struct Input { float3 worldPos; float3 worldNormal; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.worldPos.xz * _Scale;
            float a = tex2D(_LineTex, uv + float2(_Time.y * _Speed, _Time.y * _Speed * 0.6)).a;
            float b = tex2D(_LineTex, uv * 1.37 - float2(_Time.y * _Speed * 0.7, 0)).a;
            float l = saturate(max(a, b * 0.6)) * _LineColor.a * step(0.5, IN.worldNormal.y);
            float3 c = lerp(_Color.rgb, _LineColor.rgb, l);
            o.Albedo = c * 0.8;
            o.Emission = c * 0.25;
            o.Smoothness = 0.55;
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
