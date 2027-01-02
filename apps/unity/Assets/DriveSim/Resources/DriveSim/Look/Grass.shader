// Blades of grass and what grows between them (TownGrass.cs). Each vertex knows its foot, so a blade can shrink into the
// ground where the grass ends, grow wider far away instead of flickering, and sway. Takes its green from the same meadow as
// the ground under it. Casts no shadow: that would draw it all once more for every step of the shadows.
Shader "DriveSim/Grass"
{
    Properties { _Reach ("Metres from the eye it reaches", Float) = 50 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 200
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow noforwardadd nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "DriveSimLook.cginc"
        float _Reach;
        struct Input { fixed4 color : COLOR; float3 worldPos; float3 worldNormal; float raw; };

        // root: xz and height of the foot, w a number of its own (+ 2: has its own colour). side: half the width, w: sways.
        float3 Blade(float3 p, float4 side, float4 root, float3 eye, float3 move)
        {
            float3 foot = float3(root.x, root.z, root.y); float2 wp = foot.xz + move.xz; float own = frac(root.w), d = distance(wp, eye.xz);
            float ends = _Reach * (0.55 + 0.45 * own), here = 1.0 - smoothstep(ends * 0.82, ends, d);   // thins out, each at a distance of its own
            float3 v = (p - foot) * here; float h = max(v.y, 0.0), t = _Time.y, blow = 1.0 + _DSWeather.y * 1.2;
            float gust = DSNoise(wp * 0.12 - t * float2(0.55, 0.3)).x;
            float2 sway = float2(1.0, 0.55) * (gust - 0.25) * 0.55 + float2(sin(t * 2.3 + own * 40.0 + wp.x), cos(t * 1.9 + own * 31.0 + wp.y)) * 0.07;
            v.xz += sway * blow * side.w * h * saturate(h * 3.0 + 0.15);
            return foot + v + side.xyz * here * max(1.0, d / 9.0);
        }

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float3 move = float3(unity_ObjectToWorld._m03, 0, unity_ObjectToWorld._m23);
            v.vertex.xyz = Blade(v.vertex.xyz, v.tangent, v.texcoord, _WorldSpaceCameraPos, move);
            v.tangent = float4(1, 0, 0, 1); o.raw = step(1.5, v.texcoord.w);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 tint = IN.color.rgb * 2.0; float up = saturate(IN.color.a);
            float3 c = lerp(DSMeadow(float3(0.255, 0.35, 0.14), IN.worldPos.xz) * tint, tint, IN.raw);
            c *= lerp(0.74, 1.34, up);   // dark down between the blades, light at the tips
            o.Albedo = c * (1.0 - 0.18 * _DSWeather.x); o.Metallic = 0; o.Smoothness = lerp(0.12, 0.30, _DSWeather.x) * up; o.Occlusion = lerp(0.80, 1.0, up); o.Alpha = 1;
            if (_DSWeather.z > 0) o.Emission = o.Albedo * DSEvening(IN.worldPos, normalize(IN.worldNormal));
        }
        ENDCG
    }
}
