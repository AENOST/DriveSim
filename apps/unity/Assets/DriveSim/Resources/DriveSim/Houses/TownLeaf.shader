// Leaves and needles (SwedishTree.cs): a picture with the background cut out, times the colour in the vertices. Seen
// from both sides and lit by the vertex normals, which point out of the crown. The alpha in the vertices is daylight,
// as in TownHouse. Built-in pipeline. The property must be called _Cutoff: the fallback's shadows look for that name.
Shader "DriveSim/TownLeaf"
{
    Properties
    {
        _MainTex ("Twigs (see-through)", 2D) = "white" {}
        _Cutoff ("Cut below", Range(0, 1)) = 0.4
        _Glossiness ("Smoothness", Range(0, 1)) = 0.1
    }
    SubShader
    {
        Tags { "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" "IgnoreProjector" = "True" }
        LOD 200
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard alphatest:_Cutoff addshadow fullforwardshadows noforwardadd nolightmap nodynlightmap nodirlightmap nometa exclude_path:deferred exclude_path:prepass
        #pragma target 3.0
        #include "../Look/DriveSimLook.cginc"
        sampler2D _MainTex;
        half _Glossiness;
        struct Input { float2 uv_MainTex; fixed4 color : COLOR; float3 worldPos; float3 worldNormal; };
        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex);
            // The inside of a crown is dark whatever the light, so daylight also dims the colour a little.
            o.Albedo = c.rgb * IN.color.rgb * lerp(0.72, 1.0, IN.color.a);
            o.Occlusion = IN.color.a;
            o.Albedo *= 1.0 - 0.18 * _DSWeather.x;
            o.Smoothness = lerp(_Glossiness, 0.16, _DSWeather.x);   // more, and a birch in the rain looks frosty
            if (_DSWeather.z > 0) o.Emission = o.Albedo * DSEvening(IN.worldPos, normalize(IN.worldNormal)) * IN.color.a;
            o.Metallic = 0;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Transparent/Cutout/VertexLit"
}
