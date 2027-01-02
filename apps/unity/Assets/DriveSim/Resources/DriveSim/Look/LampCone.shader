// The light in the air under a street lamp (LookDirector.Cones): damp and dust that the lamp lights up on its way down. One
// mesh holds all the cones; _DSCone says where the lamps nearest to the camera are. For every pixel the way through the
// cone is worked out, and the light along it added up in a few steps. Needs no depth picture, so phones have it too.
Shader "DriveSim/LampCone"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+20" "IgnoreProjector" = "True" "DisableBatching" = "True" }
        Pass
        {
            Blend One One ZWrite Off Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "DriveSimLook.cginc"
            float4 _DSCone[48];      // xyz the lamp, w how strong (0 = not used)
            float4 _DSConeLook;      // x strength, y the cone's radius per metre down
            struct appdata { float4 vertex : POSITION; float2 which : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float3 wp : TEXCOORD0; float4 lamp : TEXCOORD1; UNITY_FOG_COORDS(2) };
            v2f vert (appdata v)
            {
                // vertex: x and z round a circle of radius 1, y 0 at the lamp, 1 at the road
                v2f o; float4 lamp = _DSCone[(int)(v.which.x + 0.5)]; float tall = max(lamp.y - 0.05, 0.1);
                float3 wp = lamp.xyz + float3(v.vertex.x * _DSConeLook.y * v.vertex.y, -v.vertex.y, v.vertex.z * _DSConeLook.y * v.vertex.y) * tall;
                // From inside only the back of the cone is there, and that is not drawn. So it fades as the camera comes up to it.
                float3 e = _WorldSpaceCameraPos - lamp.xyz; float out_ = length(e.xz) - max(-e.y, 0.0) * _DSConeLook.y;
                lamp.w *= saturate(out_ / 3.0); o.lamp = lamp; o.wp = wp;
                o.pos = lamp.w > 0.001 ? mul(UNITY_MATRIX_VP, float4(wp, 1)) : float4(2, 2, 2, 1);
                UNITY_TRANSFER_FOG(o, o.pos); return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                float3 o = i.wp - i.lamp.xyz, d = normalize(i.wp - _WorldSpaceCameraPos); float k = _DSConeLook.y, k2 = k * k;
                // Where the ray leaves: the other wall of the cone, or the road.
                float a = dot(d.xz, d.xz) - k2 * d.y * d.y, b = dot(o.xz, d.xz) - k2 * o.y * d.y;
                float end = a > 1e-4 ? max(-2.0 * b / a, 0.0) : 30.0;
                if (d.y < -1e-4) end = min(end, (i.wp.y - 0.03) / -d.y);
                end = min(end, 2.0 * k * i.lamp.y + 2.0);
                const int N = 6; float sum = 0;
                [unroll] for (int s = 0; s < N; s++)
                {
                    float3 p = o + d * end * ((s + 0.5) / N); float down = max(-p.y, 0.02), r = length(p.xz) / (down * k), soft = saturate(1.0 - r * r);
                    sum += soft * soft * (1.0 - 0.85 * saturate(down / i.lamp.y)) / (0.35 + 0.28 * dot(p, p));   // thins out towards the road
                }
                float light = sum / N * end * i.lamp.w * _DSConeLook.x;
                light *= lerp(0.45, 1.0, saturate((length(i.lamp.xyz - _WorldSpaceCameraPos) - 8.0) / 30.0)); light /= 1.0 + 1.6 * light;   // thin air also close by: what is behind must show through
                light *= saturate(2.0 - length(i.wp - _WorldSpaceCameraPos) / 110.0);
                float4 c = float4(_DSLampColour.rgb * light, 0); UNITY_APPLY_FOG_COLOR(i.fogCoord, c, float4(0, 0, 0, 0)); return c;   // the fog hides it: added light goes to nothing
            }
            ENDCG
        }
    }
    FallBack Off
}
