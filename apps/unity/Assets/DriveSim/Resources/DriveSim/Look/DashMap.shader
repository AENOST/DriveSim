// The map on the car's centre screen (DriverCockpit.Screen.cs): the town's street picture laid out in front of the car and seen
// at a slant, the way ahead up. The planned way has a light running along it, away from the car. First the screen starts.
// Lit from behind, so the day outside does not change it. Built-in pipeline.
Shader "DriveSim/DashMap"
{
    Properties
    {
        _MainTex ("Streets", 2D) = "black" {}
        _Route ("Planned way", 2D) = "black" {}
        _Car ("Car: where on the picture, cos and sin of its heading", Vector) = (0, 0, 1, 0)
        _Scale ("Picture per metre (xy), metres up the screen, started 0..1", Vector) = (0.001, 0.001, 100, 1)
        _Finish ("Finish: where, is there one, is there a way", Vector) = (0, 0, 0, 0)
        _Aspect ("Width / height", Float) = 0.76
        _Up ("How far up the screen the car stands, 0..1", Float) = 0.40
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex, _Route; float4 _Car, _Scale, _Finish; float _Aspect, _Up;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }

            // 1 inside, 0 outside, smooth over one pixel. d is how far outside.
            float Edge (float d) { return saturate(0.5 - d / max(fwidth(d), 1e-5)); }

            float4 frag (v2f i) : SV_Target
            {
                const float Slant = 0.95;
                float2 p = float2((i.uv.x - 0.5) * _Aspect, i.uv.y - _Up);           // from the car, the screen's height = 1
                float2 ground = p / (1.0 - Slant * p.y) * _Scale.z;                    // metres right and ahead
                float2 ahead = _Car.zw, right = float2(_Car.w, -_Car.z), m = right * ground.x + ahead * ground.y;
                float2 at = _Car.xy + m * _Scale.xy; float away = length(ground), t = _Time.y;

                // The streets: the picture is coarse, so sharpen where land turns into street.
                float3 land = float3(0.075, 0.135, 0.20), street = tex2Dlod(_MainTex, float4(at, 0, 0)).rgb;
                float on = smoothstep(0.30, 0.52, street.b), rim = smoothstep(0.17, 0.30, street.b) - on;
                float2 g = abs(frac(m / 25.0 + 0.5) - 0.5) * 25.0; g = saturate(1.0 - g / max(fwidth(m) * 1.2, 0.35));   // a faint net on the land, still when the car is
                float3 c = land + float3(0.03, 0.06, 0.09) * max(g.x, g.y);
                c = lerp(c, float3(0.17, 0.26, 0.36), rim); c = lerp(c, float3(0.52, 0.61, 0.70), on);

                // The planned way, with a light running along it.
                float way = smoothstep(0.35, 0.65, tex2Dlod(_Route, float4(at, 0, 0)).a) * _Finish.w;
                float run = pow(0.5 + 0.5 * cos((away / 34.0 - t * 0.9) * 6.2831853), 6.0);
                c = lerp(c, float3(0.05, 0.52, 0.98) + float3(0.30, 0.38, 0.10) * run, way);

                // The finish: a green spot with a ring that spreads.
                float2 f = (_Finish.xy - at) / _Scale.xy; float d = length(f), wave = frac(t * 0.6);
                c = lerp(c, float3(0.22, 0.90, 0.56), _Finish.z * max(Edge(d - 5.0), (1.0 - wave) * Edge(abs(d - 5.0 - wave * 12.0) - 1.0)));

                // Far ahead it fades out, as towards a horizon.
                c = lerp(c, float3(0.13, 0.22, 0.33), smoothstep(0.46, 0.74, p.y));

                // The car: an arrow that always stands here, in a soft ring that beats slowly.
                float beat = 0.5 + 0.5 * sin(t * 2.6), r = length(p);
                c += float3(0.10, 0.35, 0.60) * saturate(1.0 - r / (0.12 + 0.02 * beat)) * 0.7;
                float2 q = float2(abs(p.x), p.y); float body = max(q.x * 0.90 + q.y * 0.42 - 0.030, -(q.y + 0.045 - max(0.0, 0.020 - q.x * 0.5)));
                c = lerp(c, float3(0.02, 0.05, 0.09), Edge(body - 0.009)); c = lerp(c, float3(0.97, 0.98, 1.0), Edge(body));

                // Starting: a ring that closes, then the map comes up.
                float s = saturate(_Scale.w), a = frac(atan2(i.uv.x * _Aspect - _Aspect * 0.5, i.uv.y - 0.5) / 6.2831853 + 1.0), rr = length(float2((i.uv.x - 0.5) * _Aspect, i.uv.y - 0.5));
                float3 boot = float3(0.01, 0.02, 0.035) + float3(0.39, 0.74, 1.0) * Edge(abs(rr - 0.17) - 0.012) * lerp(0.15, 1.0, step(a, s / 0.65)) * saturate(s * 8.0);
                return float4(lerp(boot, c, smoothstep(0.70, 1.0, s)), 1);
            }
            ENDCG
        }
    }
    FallBack "VertexLit"
}
