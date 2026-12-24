// The houses (SwedishHouse.cs): the picture times the colour in the vertices, with a normal map. The
// alpha in the vertices is daylight, not transparency. Built-in pipeline. Since 2026-12-23 also a roughness map, fine procedural
// grain, rain on the walls, the street lamps' light (DriveSimLook.cginc), and rooms with the light on in the evening.
Shader "DriveSim/TownHouse"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        [Normal] _BumpMap ("Relief", 2D) = "bump" {}
        _BumpScale ("Relief strength", Float) = 1
        _RoughMap ("Roughness, grey = as Smoothness says", 2D) = "gray" {}
        _Glossiness ("Smoothness", Range(0, 1)) = 0.1
        _Grain ("Grain strength", Float) = 0
        _Lit ("Windows: light behind the glass in the evening", Float) = 0
        _Panes ("The picture is window.jpg: the frames in its lower half are not lit", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows noforwardadd nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "../Look/DriveSimLook.cginc"
        sampler2D _MainTex, _BumpMap, _RoughMap;
        half _BumpScale, _Glossiness, _Grain, _Lit, _Panes;
        struct Input { float2 uv_MainTex; fixed4 color : COLOR; float3 worldPos; float3 worldNormal; INTERNAL_DATA };
        // 1 on the panes of window.jpg, 0 on the painted frame and its bars. The upper half of the sheet is glass without a frame
        // (the detailed house builds that); in the lower half every cell has the same frame (scripts/unity/house_textures.py).
        half DSPane (float2 uv)
        {
            float2 p = frac(uv * 4.0), w = max(fwidth(uv * 4.0), 0.004);
            float2 inside = saturate((0.338 - abs(p - 0.5)) / w + 0.5), bar = saturate((abs(p - float2(0.502, 0.635)) - float2(0.026, 0.022)) / w + 0.5);
            return lerp(inside.x * inside.y * bar.x * bar.y, 1.0, step(0.502, uv.y));
        }
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // In windows the blue of the vertices is not a colour: it says whether somebody is at home.
            float3 pic = tex2D(_MainTex, IN.uv_MainTex).rgb, c = pic * lerp(IN.color.rgb, 1.0, step(0.5, _Lit));
            half3 n = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            n.xy *= _BumpScale;
            float2 gp = IN.uv_MainTex * 420.0; float seen = DSSeen(gp) * _Grain; float3 g = DSNoise(gp);
            c *= 1.0 + (g.x - 0.5) * 0.28 * seen; n.xy -= g.yz * 0.13 * seen;
            float rough = tex2D(_RoughMap, IN.uv_MainTex).r + (g.x - 0.5) * 0.4 * seen, wet = _DSWeather.x * (0.55 + 0.45 * IN.color.a);
            c *= 1.0 - 0.22 * wet * (1.0 - _Lit);
            o.Albedo = c * 0.93;   // sunlit pale walls would otherwise clip to plain white: the project lights in gamma space
            o.Normal = normalize(n);
            // Daylight that reaches the spot: less under the eaves and in the reveals (vertex alpha), less near the ground.
            o.Occlusion = IN.color.a * lerp(0.62, 1.0, saturate(IN.worldPos.y / 1.6));
            o.Smoothness = saturate(max(_Glossiness * (1.5 - rough), wet * 0.45 * (1.25 - rough)));
            o.Metallic = 0;
            o.Alpha = 1;
            if (_DSWeather.z > 0)
            {
                float3 light = DSEvening(IN.worldPos, WorldNormalVector(IN, o.Normal)) * o.Occlusion;
                // A room with the lamp on: the wall behind is lit too, so the dark of the daytime picture is lifted.
                float3 room = lerp(pic, (pic * 0.62 + 0.30) * DSPane(IN.uv_MainTex), _Panes);
                o.Emission = o.Albedo * light + room * float3(1.18, 0.90, 0.55) * step(0.5, _Lit) * step(0.5, IN.color.b) * _DSWeather.z;
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
