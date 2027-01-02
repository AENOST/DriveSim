// The plain houses, street things and parked cars, all surfaces in one draw call (TownDressing.Instances.cs, 2027-01-02).
// The pictures TownHouse.shader takes one at a time lie here in an array; the third texture coordinate says which. Same
// colours and light as TownHouse, without relief and grain, which nobody sees from where the plain houses are drawn.
// Built-in pipeline.
Shader "DriveSim/TownFar"
{
    Properties
    {
        [NoScaleOffset] _Pics ("The surfaces' pictures", 2DArray) = "white" {}
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard vertex:vert fullforwardshadows noforwardadd nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass
        #pragma target 3.5
        #pragma require 2darray
        #include "../Look/DriveSimLook.cginc"
        UNITY_DECLARE_TEX2DARRAY(_Pics);
        float4 _Kinds[16];   // per surface: x smoothness, y 1 = a window with a room behind it, z 1 = its picture has frames that are not lit
        struct Input { float3 pic; float4 color : COLOR; float3 worldPos; float3 worldNormal; };
        void vert (inout appdata_full v, out Input o) { UNITY_INITIALIZE_OUTPUT(Input, o); o.pic = v.texcoord.xyz; }
        // As in TownHouse.shader: 1 on the panes of window.jpg, 0 on the painted frame and its bars.
        half DSPane (float2 uv)
        {
            float2 p = frac(uv * 4.0), w = max(fwidth(uv * 4.0), 0.004);
            float2 inside = saturate((0.338 - abs(p - 0.5)) / w + 0.5), bar = saturate((abs(p - float2(0.502, 0.635)) - float2(0.026, 0.022)) / w + 0.5);
            return lerp(inside.x * inside.y * bar.x * bar.y, 1.0, step(0.502, uv.y));
        }
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float4 kind = _Kinds[(int)(IN.pic.z + 0.5)];
            float3 pic = UNITY_SAMPLE_TEX2DARRAY(_Pics, float3(IN.pic.xy, round(IN.pic.z))).rgb, c = pic * lerp(IN.color.rgb, 1.0, kind.y);
            float wet = _DSWeather.x * (0.55 + 0.45 * IN.color.a);
            c *= 1.0 - 0.22 * wet * (1.0 - kind.y);
            o.Albedo = c * 0.93;
            o.Occlusion = IN.color.a * lerp(0.62, 1.0, saturate(IN.worldPos.y / 1.6));
            o.Smoothness = saturate(max(kind.x, wet * 0.34));
            o.Metallic = 0;
            o.Alpha = 1;
            if (_DSWeather.z > 0)
            {
                float3 light = DSEvening(IN.worldPos, normalize(IN.worldNormal)) * o.Occlusion;
                float3 room = lerp(pic, (pic * 0.62 + 0.30) * DSPane(IN.pic.xy), kind.z);
                o.Emission = o.Albedo * light + room * float3(1.18, 0.90, 0.55) * kind.y * step(0.5, IN.color.b) * _DSWeather.z;
            }
        }
        ENDCG
    }
    FallBack "Diffuse"
}
