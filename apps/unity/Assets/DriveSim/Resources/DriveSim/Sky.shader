// The sky (SceneLook.cs): three colours from the zenith down to the haze, and a sun. Colours are used as written: the
// project works in gamma space. Built-in pipeline.
Shader "DriveSim/Sky"
{
    Properties
    {
        _Top ("Zenith", Color) = (0.34, 0.53, 0.80, 1)
        _Middle ("Halfway", Color) = (0.55, 0.71, 0.88, 1)
        _Horizon ("Horizon", Color) = (0.72, 0.81, 0.89, 1)
        _SunColour ("Sun", Color) = (1, 0.97, 0.92, 1)
        _SunDir ("Towards the sun", Vector) = (0, 1, 0, 0)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            half4 _Top, _Middle, _Horizon, _SunColour; float4 _SunDir;
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata_base v)
            {
                v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex); o.dir = v.vertex.xyz; return o;
            }
            half4 frag (v2f i) : SV_Target
            {
                float3 d = normalize(i.dir); float up = saturate(d.y);
                half3 c = lerp(_Horizon.rgb, _Middle.rgb, smoothstep(0.0, 0.30, up)); c = lerp(c, _Top.rgb, smoothstep(0.18, 0.85, up));
                float s = saturate(dot(d, normalize(_SunDir.xyz)));
                c += _SunColour.rgb * (0.16 * pow(s, 24) + 0.35 * pow(s, 420)); c = lerp(c, _SunColour.rgb, smoothstep(0.99955, 0.99975, s));
                // Half a step of noise, or a slow gradient shows as bands.
                c += (frac(sin(dot(i.pos.xy, float2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
                return half4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
