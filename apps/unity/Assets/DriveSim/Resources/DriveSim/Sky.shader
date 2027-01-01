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
        _Dusk ("Glow at the horizon under the sun", Color) = (0, 0, 0, 1)
        _Cloud ("Clouds", Range(0, 1)) = 0
        _Fair ("White fair-weather clouds", Range(0, 1)) = 0
        _Woods ("Forest along the horizon", Range(0, 1)) = 0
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
            #include "Look/DriveSimLook.cginc"
            half4 _Dusk; half _Cloud, _Fair, _Woods;
            // How much cloud there is here, 0..1. fine = also the small curls at the edges.
            float Puffs (float2 p, bool fine)
            {
                float n = DSNoise(p).x * 0.52 + DSNoise(p * 2.1 + 7.3).x * 0.26 + DSNoise(p * 4.3 + 1.7).x * 0.13;
                n += fine ? DSNoise(p * 9.1 + 3.1).x * 0.06 + DSNoise(p * 19.0 + 8.0).x * 0.03 : 0.045;
                return n;
            }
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
                float2 flat2 = normalize(d.xz + 1e-5), sun2 = normalize(_SunDir.xz + 1e-5);
                c += _Dusk.rgb * pow(saturate(dot(flat2, sun2) * 0.5 + 0.5), 3.0) * exp(-up * 7.0);
                if (_Cloud > 0)   // a low grey ceiling, seen flatter towards the horizon
                {
                    float2 p = d.xz / (up + 0.18) * 1.7 + _Time.y * 0.006;
                    float n = DSNoise(p).x * 0.55 + DSNoise(p * 2.3 + 5.0).x * 0.30 + DSNoise(p * 5.1 + 9.0).x * 0.15;
                    c *= 1.0 + (n - 0.5) * 0.55 * _Cloud * smoothstep(0.0, 0.25, up);
                }
                float cover = 0;
                if (_Fair > 0 && up > 0.015)   // heaps of white cloud on a flat ceiling, lit from the sun's side, drifting slowly
                {
                    float2 p = d.xz / (up + 0.22) * 1.9 + _Time.y * float2(0.0016, 0.0009) + 3.7;
                    float n = Puffs(p, _DSWeather.w > 0.5), least = 0.655 - 0.17 * DSNoise(p * 0.37 + 11.0).x;
                    cover = smoothstep(least, least + 0.09, n);
                    float lit = saturate(0.62 + (n - Puffs(p + sun2 * 0.22, false)) * 3.2), thick = smoothstep(least + 0.05, least + 0.30, n);
                    float3 white = lerp(_Horizon.rgb * 0.86, 0.35 * _Horizon.rgb + 0.68 * max(_SunColour.rgb, _Dusk.rgb), saturate(lit - 0.25 * thick));
                    cover *= _Fair * smoothstep(0.015, 0.16, up); c = lerp(c, white, cover * 0.92);
                }
                float s = saturate(dot(d, normalize(_SunDir.xyz)));
                c += _SunColour.rgb * (0.16 * pow(s, 24) + 0.35 * pow(s, 420)); c = lerp(c, _SunColour.rgb * 1.9, smoothstep(0.99955, 0.99975, s) * step(0.01, dot(_SunColour.rgb, 1)) * (1.0 - 0.9 * cover));
                if (_Woods > 0 && d.y < 0.03)   // the edge of the forest, kilometres away, so the plain does not end in a ruled line
                {
                    float2 r = flat2 * 9.0;
                    float top = 0.0045 + 0.011 * DSNoise(r).x + 0.0035 * DSNoise(r * 7.0).x + 0.0022 * DSNoise(r * 41.0).x;
                    c = lerp(c, _Horizon.rgb * float3(0.66, 0.76, 0.74), _Woods * smoothstep(0.0012, 0.0, d.y - top));
                }
                // Half a step of noise, or a slow gradient shows as bands.
                c += (frac(sin(dot(i.pos.xy, float2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
                return half4(c, 1);
            }
            ENDCG
        }
    }
    FallBack Off
}
