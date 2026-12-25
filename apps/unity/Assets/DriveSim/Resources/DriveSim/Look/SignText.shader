// The words on a shop sign (TownDressing.Label): paint in the shape of a font's letters. The font's own shader draws
// over everything, fog too, so the words showed through the houses in front of them. Built-in pipeline.
Shader "DriveSim/SignText"
{
    Properties { _MainTex ("Letters", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "ForwardBase" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZTest LEqual ZWrite Off Cull Off
            Offset -1, -1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "DriveSimLook.cginc"
            sampler2D _MainTex;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 wp : TEXCOORD1; float3 n : TEXCOORD2; float4 col : COLOR; UNITY_FOG_COORDS(3) };
            v2f vert (appdata v)
            {
                v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.uv; o.wp = mul(unity_ObjectToWorld, v.vertex).xyz; o.col = v.color;
                o.n = UnityObjectToWorldDir(float3(0, 0, -1));   // a TextMesh is read from its -z side and has no normals
                UNITY_TRANSFER_FOG(o, o.pos); return o;
            }
            float4 frag (v2f i) : SV_Target
            {
                // The font's picture holds the shape in alpha only. In the evening the words need a lamp, like the paint in Glow.shader.
                float3 l; float beam = DSHeadBeam(i.wp, l);
                float3 c = i.col.rgb * lerp(1.0, min(1.0, 0.30 + 0.9 * beam + 0.5 * DSStreetLight(i.wp, i.n).g), _DSWeather.z);
                UNITY_APPLY_FOG(i.fogCoord, c);
                return float4(c, i.col.a * tex2D(_MainTex, i.uv).a);
            }
            ENDCG
        }
    }
    FallBack Off
}
