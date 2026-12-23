// Lamps, light signs and road signs (LookMat.cs). A lamp glass is not lit like a wall: light from the bulb scatters
// about inside it (subsurface scattering), so it is brightest where you look straight through to the bulb, deeper in
// colour where the way out is long, and the sun shines through it from behind. A lit lamp is brighter than white; the
// bloom in Post.shader picks that up. A painted sign is the same shader with no light in it. Built-in pipeline.
Shader "DriveSim/Glow"
{
    Properties
    {
        _Color ("Colour", Color) = (1, 1, 1, 1)
        _Power ("Light, 0 = painted", Float) = 0
        _Scatter ("Light scatters in the glass", Range(0, 1)) = 0
        _Evening ("Lit in the evening only", Range(0, 1)) = 0
        _Line ("Painted on the road", Range(0, 1)) = 0
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
        _ZWrite ("Depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Cull [_Cull] ZWrite [_ZWrite]
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "DriveSimLook.cginc"
            half4 _Color; half _Power, _Scatter, _Evening, _Line;
            struct appdata { float4 vertex : POSITION; float3 normal : NORMAL; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float3 n : TEXCOORD1; float4 col : COLOR; UNITY_FOG_COORDS(2) };
            v2f vert (appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.n = UnityObjectToWorldNormal(v.normal); o.col = float4(v.color.rgb, 1); UNITY_TRANSFER_FOG(o, o.pos); return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float3 base = _Color.rgb * i.col.rgb, c, eye = normalize(_WorldSpaceCameraPos - i.wp);
                float n2 = dot(i.n, i.n); float3 n = n2 > 1e-6 ? i.n * rsqrt(n2) : eye;
                if (_Power > 0)
                {
                    float through = exp(-_Scatter * 1.1 * (1.0 / max(abs(dot(n, eye)), 0.42) - 1.0));
                    float3 lit = lerp(base * base * 0.75, base, through) * _Power * lerp(1.0, 0.45 + 0.85 * through, _Scatter);
                    float3 sun = _WorldSpaceLightPos0.xyz;
                    float3 off = base * (UNITY_LIGHTMODEL_AMBIENT.rgb * 0.9 + 0.45 * saturate(dot(n, sun) * 0.6 + 0.4) + _Scatter * 0.5 * pow(saturate(dot(-eye, sun)), 4.0));
                    c = lerp(off, lit, lerp(1.0, _DSWeather.z, _Evening));
                }
                else
                {
                    // Lines get a little more, most of all on a wet road: a learner must always be able to see them.
                    // Paint. Signs and road paint send headlights straight back, so they stay readable in the evening.
                    float3 l; float beam = DSHeadBeam(i.wp, l);
                    float3 v = i.wp - _DSHeadPos.xyz; beam = max(beam, _DSHeadPos.w * smoothstep(0.86, 0.99, dot(normalize(v + 1e-4), _DSHeadDir.xyz)) / (1.0 + dot(v, v) / 1500.0) * 0.55);
                    c = base * lerp(1.0, min(1.0, 0.30 + _Line * (0.18 + 0.17 * _DSWeather.x) + 0.9 * beam + 0.5 * DSStreetLight(i.wp, n).g), _DSWeather.z) * (1.0 - 0.10 * _DSWeather.y);
                }
                UNITY_APPLY_FOG(i.fogCoord, c);
                return float4(c, 1);
            }
            ENDCG
        }
    }
    FallBack "VertexLit"   // its ShadowCaster pass puts signs and lamps in the depth picture: the fog needs to know how far away they are
}
