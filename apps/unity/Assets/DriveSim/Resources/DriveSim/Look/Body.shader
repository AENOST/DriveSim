// Cars and people (LookMat.Body): the model's own picture times a colour, with what the plain Standard shader lacks:
//   - relief worked out from the picture itself, so folds, seams and door gaps catch the light (_Bump)
//   - cloth: a fine weave (_Weave). Car paint: metal flakes and road dust that dulls it low down (_Flake, _Dust)
//   - rain makes it shine, and the street lamps and the learner's headlights light it in the evening, as they do the houses
// Close by only; further off it costs about what Standard does. Built-in pipeline, gamma colours.
Shader "DriveSim/Body"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _MainTex ("Picture", 2D) = "white" {}
        _Glossiness ("Smoothness", Range(0, 1)) = 0.2
        _Metallic ("Metal", Range(0, 1)) = 0
        _Bump ("Relief from the picture", Float) = 0
        _Weave ("Cloth", Float) = 0
        _Flake ("Flakes in the paint", Float) = 0
        _Dust ("Road dust low down", Float) = 0
        _Outside ("Out in the rain and the street light", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "DisableBatching" = "True" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard vertex:vert fullforwardshadows noforwardadd nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "DriveSimLook.cginc"
        sampler2D _MainTex; float4 _MainTex_TexelSize;
        half4 _Color; half _Glossiness, _Metallic, _Bump, _Weave, _Flake, _Dust, _Outside;
        struct Input { float2 uv_MainTex; float3 worldPos; float3 own; float3 worldNormal; INTERNAL_DATA };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            // The place on the body in metres: a pattern laid by it stays on the car as it drives.
            o.own = v.vertex.xyz * float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
            // Some of these models have no tangents, and some no picture to lay them along.
            float3 n = v.normal, t = abs(n.y) > 0.9 ? float3(1, 0, 0) : normalize(cross(n, float3(0, 1, 0)));
            v.tangent = float4(normalize(t - n * dot(t, n) + 1e-5), -1);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex; float3 c = tex2D(_MainTex, uv).rgb * _Color.rgb; float gloss = _Glossiness; float3 wn = WorldNormalVector(IN, float3(0, 0, 1)), n = wn;
            float away = distance(_WorldSpaceCameraPos, IN.worldPos), near = saturate(1.6 - away / 18.0);
            if (near > 0)
            {
                if (_Bump > 0)
                {
                    // Height is how light the picture is. Its slope across the screen turns the normal (Mikkelsen's method), so it
                    // does not matter how the picture is laid out. A fine seam thinner than a pixel is left out by the mipmaps.
                    float3 dx = ddx(IN.worldPos), dy = ddy(IN.worldPos), r1 = cross(dy, n), r2 = cross(n, dx); float det = dot(dx, r1);
                    float2 ux = ddx(uv), uy = ddy(uv); float3 grey = float3(0.3, 0.59, 0.11);
                    float h = dot(tex2D(_MainTex, uv).rgb, grey), hx = dot(tex2D(_MainTex, uv + ux).rgb, grey) - h, hy = dot(tex2D(_MainTex, uv + uy).rgb, grey) - h;
                    float3 g = sign(det) * (clamp(hx, -0.15, 0.15) * r1 + clamp(hy, -0.15, 0.15) * r2) * _Bump * near;
                    n = normalize(abs(det) * n - g + n * 1e-9);
                }
                if (_Weave > 0)
                {
                    float2 w = float2(IN.own.x + IN.own.z, IN.own.y) * 900.0; float seen = DSSeen(w * 0.5) * _Weave * near;
                    float thread = sin(w.x) * sin(w.y); c *= 1.0 + 0.10 * thread * seen; gloss *= 1.0 - 0.3 * thread * seen;
                    float2 f = float2(IN.own.x - IN.own.z, IN.own.y) * 26.0; float fold = DSNoise(f).x - 0.5; c *= 1.0 + 0.08 * fold * _Weave * near;
                }
                if (_Flake > 0)
                {
                    float2 q = float2(IN.own.x + IN.own.y * 0.37, IN.own.z + IN.own.y * 0.71) * 700.0; float seen = DSSeen(q) * _Flake * near;
                    float3 f = float3(DSHash(floor(q)), DSHash(floor(q) + 17.0), DSHash(floor(q) + 41.0)) - 0.5; c *= 1.0 + f.x * 0.16 * seen;
                    n = normalize(n + f * 0.035 * seen);
                }
            }
            if (_Dust > 0)
            {
                // By height over the road. Thrown up by the wheels, so patchy.
                float low = saturate(1.0 - (IN.worldPos.y - 0.10) / 0.75), patch = DSNoise(IN.own.zy * 3.1).x * 0.6 + DSNoise(IN.own.zy * 11.0 + 5.0).x * 0.4;
                float dust = _Dust * low * low * saturate(patch * 1.5 - 0.15) * (1.0 - 0.7 * _DSWeather.x);
                c = lerp(c, float3(0.42, 0.39, 0.35), dust * 0.45); gloss *= 1.0 - 0.6 * dust;
            }
            float wet = _DSWeather.x * _Outside; c *= 1.0 - 0.22 * wet * (1.0 - _Glossiness); gloss = max(gloss, 0.42 * wet);
            o.Normal = normalize(float3(dot(n, WorldNormalVector(IN, float3(1, 0, 0))), dot(n, WorldNormalVector(IN, float3(0, 1, 0))), max(dot(n, wn), 0.05)));
            if (_DSWeather.z > 0 && _Outside > 0) o.Emission = c * (1.0 - 0.6 * _Metallic) * DSEvening(IN.worldPos, n) * _Outside * 0.5;   // half: paint and cloth under a lamp would seem to glow by themselves
            o.Albedo = c; o.Smoothness = gloss; o.Metallic = _Metallic; o.Occlusion = 1; o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
