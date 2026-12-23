// The houses (SwedishHouse.cs): the picture times the colour in the vertices, with a normal map. The
// alpha in the vertices is daylight, not transparency. Built-in pipeline.
Shader "DriveSim/TownHouse"
{
    Properties
    {
        _MainTex ("Picture", 2D) = "white" {}
        [Normal] _BumpMap ("Relief", 2D) = "bump" {}
        _BumpScale ("Relief strength", Float) = 1
        _Glossiness ("Smoothness", Range(0, 1)) = 0.1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap;
        half _BumpScale, _Glossiness;
        struct Input { float2 uv_MainTex; fixed4 color : COLOR; float3 worldPos; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 c = tex2D(_MainTex, IN.uv_MainTex).rgb * IN.color.rgb;
            o.Albedo = c * 0.93;   // sunlit pale walls would otherwise clip to plain white: the project lights in gamma space
            half3 n = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            n.xy *= _BumpScale;
            o.Normal = normalize(n);
            // Daylight that reaches the spot: less under the eaves and in the reveals (vertex alpha), less near the ground.
            o.Occlusion = IN.color.a * lerp(0.62, 1.0, saturate(IN.worldPos.y / 1.6));
            o.Smoothness = _Glossiness;
            o.Metallic = 0;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
