// Falling rain (LookDirector.cs): one mesh of thin strips in a box that moves with the camera. A drop that leaves the box
// at the bottom comes in at the top. Nothing falls within arm's reach, so it never rains inside the car.
Shader "DriveSim/Rain"
{
    Properties { _Color ("Colour", Color) = (0.8, 0.86, 0.92, 0.20) }
    SubShader
    {
        Tags { "Queue" = "Transparent+50" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "DriveSimLook.cginc"
            half4 _Color; float4 _DSRainMove;   // xyz how the drops move, seen from outside
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float fade : TEXCOORD2; };
            v2f vert (appdata v)
            {
                // vertex = where in the box, 0..1; w comes as 1. uv = across -1..1, along 0..1.
                const float3 box = float3(26, 13, 26);
                float3 cam = _WorldSpaceCameraPos, p = v.vertex.xyz * box + _DSRainMove.xyz * _Time.y * (0.85 + 0.3 * frac(v.vertex.x * 91.7));
                float3 corner = cam - box * float3(0.5, 0.45, 0.5);
                p = corner + frac((p - corner) / box) * box;
                float3 along = normalize(_DSRainMove.xyz), eye = p - cam, side = normalize(cross(along, eye) + 1e-5); float d = length(eye);
                float3 wp = p + along * (v.uv.y - 0.5) * 0.55 + side * v.uv.x * (0.0022 + 0.0007 * d);
                v2f o; o.pos = mul(UNITY_MATRIX_VP, float4(wp, 1)); o.uv = v.uv; o.wp = wp;
                o.fade = smoothstep(2.6, 4.0, d) * (1.0 - smoothstep(9.0, 13.0, d)) * saturate(p.y * 3.0) * _DSWeather.y;
                return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float a = (1.0 - i.uv.x * i.uv.x) * smoothstep(0.0, 0.3, i.uv.y) * (1.0 - smoothstep(0.8, 1.0, i.uv.y)) * i.fade * _Color.a;
                float3 l; float3 light = _DSWeather.z > 0 ? DSStreetLight(i.wp, float3(0, 1, 0)) + DSHeadBeam(i.wp, l) * 1.1 : 0;
                return float4(_Color.rgb * lerp(1.0, 0.45, _DSWeather.z) + light * 0.8, a * (1.0 + saturate(light.g)));
            }
            ENDCG
        }
    }
    FallBack Off
}
