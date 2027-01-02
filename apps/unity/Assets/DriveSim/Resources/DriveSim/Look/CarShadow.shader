// The dark under a car (CarBody.GroundShadow): what keeps it on the road. The sun's shadow is there too, but the light of the
// whole sky does not reach under a car either, least of all where the tyres stand, and without that cars seem to hover.
// Worked out from the car's own measures, so it is sharp at any resolution and costs a phone next to nothing.
//   uv metres from the middle of the car; uv2 half the width and length; uv3 half the track, front axle; uv4 rear axle, tyre width
Shader "DriveSim/CarShadow"
{
    Properties { _Strength ("Strength", Range(0, 1)) = 0.8 }
    SubShader
    {
        // After the road paint (queue 3000), before the windows of the cars, which are drawn back to front.
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent-10" "IgnoreProjector" = "True" }
        Pass
        {
            Blend Zero SrcColor ZWrite Off Cull Off Offset -2, -2
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            #include "DriveSimLook.cginc"
            half _Strength;
            struct appdata { float4 vertex : POSITION; float2 at : TEXCOORD0; float2 half_ : TEXCOORD1; float2 front : TEXCOORD2; float2 rear : TEXCOORD3; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 at : TEXCOORD0; float4 size : TEXCOORD1; float2 rear : TEXCOORD2; float fade : TEXCOORD3; UNITY_FOG_COORDS(4) };
            v2f vert (appdata v)
            {
                UNITY_SETUP_INSTANCE_ID(v); v2f o; float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz; o.pos = UnityObjectToClipPos(v.vertex);
                o.at = v.at; o.size = float4(v.half_, v.front); o.rear = v.rear; o.fade = saturate(2.0 - distance(wp, _WorldSpaceCameraPos) / 60.0); UNITY_TRANSFER_FOG(o, o.pos); return o;
            }
            float Box(float2 p, float2 b, float r) { float2 d = abs(p) - b + r; return length(max(d, 0.0)) + min(max(d.x, d.y), 0.0) - r; }
            float4 frag (v2f i) : SV_Target
            {
                float under = 1.0 - smoothstep(-0.50, 0.22, Box(i.at, i.size.xy, 0.35));
                float2 p = float2(abs(i.at.x) - i.size.z, i.at.y); float2 tyre = float2(i.rear.y * 0.5, 0.11);
                float d = min(Box(p - float2(0, i.size.w), tyre, 0.04), Box(p - float2(0, i.rear.x), tyre, 0.04));
                float touch = 1.0 - smoothstep(-0.02, 0.20, d); touch *= touch;
                float dark = 1.0 - (1.0 - 0.72 * under) * (1.0 - 0.75 * touch);
                float4 c = float4((1.0 - _Strength * dark * i.fade * (1.0 - 0.25 * _DSWeather.x)).xxx, 1); UNITY_APPLY_FOG_COLOR(i.fogCoord, c, float4(1, 1, 1, 1)); return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
