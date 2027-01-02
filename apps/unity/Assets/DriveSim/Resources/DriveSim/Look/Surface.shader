// Roads, pavements, grass and the cabin (LookMat.cs): a picture times a colour, with
//   _Relief    a normal map in rgb and a roughness map in alpha, both worked out from the picture in LookMat.Relief
//   _Grain     fine procedural noise on top, so a surface has detail closer than the picture's pixels
//   _Stones    asphalt: small stones that stand out of it
//   _Wettable  1 = out in the rain; _Puddles 1 = water stands on it
// Built-in pipeline, gamma colours.
Shader "DriveSim/Surface"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _MainTex ("Picture", 2D) = "white" {}
        _Relief ("Normal (rgb) and roughness (a)", 2D) = "gray" {}
        _ReliefScale ("Relief strength", Float) = 0
        _Glossiness ("Smoothness", Range(0, 1)) = 0.1
        _Metallic ("Metal", Range(0, 1)) = 0
        _Grain ("Grain strength", Float) = 0
        _GrainPerTile ("Grains per picture", Float) = 300
        _Stones ("Stones", Float) = 0
        _Plain ("No picture: what paint, steel and wood have anyway", Float) = 0
        _Meadow ("Grass: big patches and flowers", Float) = 0
        _Wettable ("Out in the rain", Float) = 0
        _Puddles ("Puddles", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard vertex:vert fullforwardshadows noforwardadd nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "DriveSimLook.cginc"
        sampler2D _MainTex, _Relief;
        half4 _Color; half _ReliefScale, _Glossiness, _Metallic, _Grain, _GrainPerTile, _Stones, _Plain, _Meadow, _Wettable, _Puddles;
        struct Input { float2 uv_MainTex; float3 worldPos; float4 screenPos; float3 worldNormal; INTERNAL_DATA };

        // These meshes carry no tangents. Their pictures lie along x and z on the ground and along the wall elsewhere.
        void vert (inout appdata_full v)
        {
            float3 n = v.normal;
            float3 t = abs(n.y) > 0.9 ? float3(1, 0, 0) : normalize(cross(n, float3(0, 1, 0)));
            v.tangent = float4(normalize(t - n * dot(t, n)), -1);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float2 uv = IN.uv_MainTex; float3 wp = IN.worldPos;
            float3 c = tex2D(_MainTex, uv).rgb * _Color.rgb;
            float4 relief = tex2D(_Relief, uv);
            float2 slope = (relief.rg * 2.0 - 1.0) * _ReliefScale; float rough = relief.a, crease = lerp(1.0, relief.b, saturate(_ReliefScale));

            // Procedural noise: grain finer than the picture, and stones in the asphalt.
            float2 gp = uv * _GrainPerTile; float seen = DSSeen(gp) * _Grain;
            float3 g = DSNoise(gp); c *= 1.0 + (g.x - 0.5) * 0.5 * seen; slope += g.yz * 0.22 * seen; rough += (g.x - 0.5) * 0.5 * seen;
            if (_Plain > 0)
            {
                // One colour and no picture: posts, benches, kerbs, signs' backs. Brushed unevenly, a little worn, darker near the ground.
                float2 q = float2(wp.x + wp.z, wp.y); float3 a = DSNoise(q * 9.0), b = DSNoise(q * 71.0); float fine = DSSeen(q * 71.0), mid = DSSeen(q * 9.0);
                c *= 1.0 + ((a.x - 0.5) * 0.10 * mid + (b.x - 0.5) * 0.10 * fine) * _Plain; rough += ((a.x - 0.5) * 0.5 * mid + (b.x - 0.5) * 0.4 * fine) * _Plain;
                slope += b.yz * 0.07 * fine * _Plain; c *= lerp(1.0, 0.86 + 0.14 * saturate(wp.y * 3.0), _Plain);
            }
            if (_Meadow > 0)
            {
                // No lawn goes on for a kilometre: fields of their own colour, dry and lush patches, tufts, and flowers close by.
                float field = DSNoise(wp.xz * 0.013 + 4.0).x, patch = DSNoise(wp.xz * 0.06).x * 0.6 + DSNoise(wp.xz * 0.19 + 9.0).x * 0.4, tuft = DSNoise(wp.xz * 1.3).x * 0.6 + DSNoise(wp.xz * 3.7).x * 0.4;
                float straw = smoothstep(0.42, 0.72, field * 0.65 + patch * 0.35);
                float3 m = c * lerp(float3(0.74, 0.70, 0.78), float3(1.10, 0.92, 1.05), saturate(patch * 1.6 - 0.3));
                m = lerp(m, dot(m, float3(0.35, 0.5, 0.15)) * float3(1.42, 1.24, 0.66), straw * 0.75);
                m *= 1.0 + (tuft - 0.5) * 0.9 * saturate(DSSeen(wp.xz * 1.3) * 1.3);
                float2 fp = wp.xz * 5.0, cell = floor(fp); float h = DSHash(cell), near = DSSeen(fp * 1.5);
                float2 at = 0.3 + 0.4 * float2(DSHash(cell + 3.0), DSHash(cell + 8.0));
                float bloom = step(0.93, h) * smoothstep(0.45, 0.62, DSNoise(wp.xz * 0.11 + 20.0).x) * smoothstep(0.17, 0.11, length(fp - cell - at)) * near;
                m = lerp(m, h > 0.972 ? float3(0.86, 0.72, 0.16) : float3(0.84, 0.85, 0.82), bloom);
                c = lerp(c, m, _Meadow);
            }
            if (_Stones > 0)
            {
                float2 sp = float2(dot(wp.xz, float2(0.89, -0.456)), dot(wp.xz, float2(0.456, 0.89))) * 105.0; float s1 = saturate(DSSeen(sp) * 1.6 - 0.6) * _Stones;   // turned: rows across the road show as bands
                float2 tp = float2(dot(wp.xz, float2(0.80, 0.60)), dot(wp.xz, float2(-0.60, 0.80))) * 223.0;   // finer: one size alone looks like worms
                float3 st = DSNoise(sp) * 0.55 + DSNoise(tp) * 0.45 * DSSeen(tp) + float3(0.225, 0, 0) * (1.0 - DSSeen(tp));
                float top = smoothstep(0.50, 0.80, st.x); c *= 1.0 + (top * 0.55 - 0.17) * s1; slope += st.yz * 0.17 * s1; rough -= top * 0.25 * s1;
                // Wear: the wheels polish it, the weather bleaches it, in big soft patches.
                float worn = DSNoise(wp.xz * 0.35).x * 0.6 + DSNoise(wp.xz * 1.7).x * 0.4; c *= 0.90 + 0.20 * worn; rough += (0.5 - worn) * 0.4;
            }

            float gloss = saturate(_Glossiness * (1.6 - 1.2 * rough)), occ = crease; float3 glow = 0;
            float wet = _DSWeather.x * _Wettable;
            if (wet > 0)
            {
                float up = saturate(WorldNormalVector(IN, float3(0, 0, 1)).y * 4.0 - 3.0);
                float close = saturate(1.3 - 6.0 * length(fwidth(wp.xz)));   // ripples too small to see would flicker
                // Puddles only where rain falls. Fog leaves a road damp; a puddle in it mirrored the white fog and looked like snow.
                float water = _Puddles > 0 && _DSWeather.y > 0 ? DSPuddle(wp.xz, _DSWeather.x) * up : 0;
                float3 dry = c;
                c *= lerp(1.0, 0.62, wet);                                      // wet stone is darker
                gloss = lerp(gloss, _Puddles > 0 ? lerp(0.55, 0.75, saturate(1.2 - rough)) : 0.30, wet * lerp(0.6, 1.0, up));   // grass does not shine
                float2 rings = close > 0 && _DSWeather.y > 0 ? DSRipples(wp.xz, _Time.y) * _DSWeather.y * close : 0;
                float2 waves = (DSNoise(wp.xz * 5.0 + _Time.y * 0.7).yz + DSNoise(wp.xz * 9.0 - _Time.y * 1.1).yz) * 0.012 * close;
                slope = lerp(slope * (1.0 - 0.5 * wet), rings * 0.30 + waves, water);
                if (water > 0.01)
                {
                    c = lerp(c, dry * 0.40, water);
                    // Light gathered by the ripples, on the bottom of the puddle.
                    glow += dry * DSCaustic(wp.xz + slope * 0.5, _Time.y * 0.9) * water * close * lerp(0.35, 1.0, _DSMirrorOn.x) * (0.24 * (1.0 - _DSWeather.z) + 0.5 * DSStreetLight(wp, float3(0, 1, 0)));
                    gloss = lerp(gloss, 0.96, water); occ = lerp(occ, 1.0, water);
                }
                float3 eye = normalize(_WorldSpaceCameraPos - wp); float f = 0.03 + 0.97 * pow(1.0 - saturate(eye.y), 5.0);
                if (_Puddles > 0 && up > 0)
                {
                    float2 suv = IN.screenPos.xy / max(IN.screenPos.w, 1e-4);
                    // Without the mirror (medium, simple, and the car's own mirrors): the haze between the houses, darker, as
                    // the houses stand in the way of most of the sky. Unity's own reflection is the open sky: it looked like snow.
                    float3 seenIn = unity_FogColor.rgb * lerp(0.44, 0.40, water) * (1.0 + (slope.x + slope.y) * 0.7 * water);
                    if (_DSMirrorOn.x > 0) seenIn = DSMirrored(suv, slope * float2(0.05, 0.09) * lerp(0.35, 1.0, water) * (0.35 + 0.65 * close), max(1.0 - water, 0.30 * _DSWeather.y));
                    float k = up * lerp(0.36 * wet * saturate(f * 1.4 + 0.05), saturate(f * 1.25 + 0.10), water);
                    glow += seenIn * k; c *= 1.0 - k;
                    // This replaces what Unity would reflect here.
                    gloss = lerp(gloss, 0.25, up);
                }
            }
            o.Normal = normalize(float3(-slope.x, -slope.y, 1.0));
            if (_DSWeather.z > 0 && _Wettable > 0) glow += c * DSEvening(wp, WorldNormalVector(IN, o.Normal));
            o.Albedo = c; o.Smoothness = gloss; o.Metallic = _Metallic; o.Occlusion = occ; o.Emission = glow; o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
