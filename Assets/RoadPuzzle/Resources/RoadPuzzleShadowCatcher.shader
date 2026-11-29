// Invisible ground far below the island that only shows the shadows falling on it, like the original's floor:
// the island and every tree throw a real shadow onto the background. _Color.rgb tints the shadow, _Color.a is
// its strength. Lives in Resources so Shader.Find also works in player builds.
Shader "RoadPuzzle/ShadowCatcher"
{
    Properties
    {
        _Color ("Shadow colour (a = strength)", Color) = (0,0,0,0.4)
    }
    SubShader
    {
        // geometry queue so it is in the camera depth texture and receives the screen-space directional shadows
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"
            fixed4 _Color;
            struct v2f { float4 pos : SV_POSITION; float2 fade : TEXCOORD0; SHADOW_COORDS(1) };
            v2f vert (appdata_base v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.fade = v.texcoord.xy;
                TRANSFER_SHADOW(o);
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                fixed shadow = 1 - SHADOW_ATTENUATION(i);
                // fade towards the plane's rim so its edge never shows
                float2 d = abs(i.fade - 0.5) * 2;
                fixed rim = 1 - smoothstep(0.7, 1.0, max(d.x, d.y));
                return fixed4(_Color.rgb, shadow * _Color.a * rim);
            }
            ENDCG
        }
    }
    // provides the ShadowCaster pass the depth texture needs
    Fallback "Legacy Shaders/VertexLit"
}
