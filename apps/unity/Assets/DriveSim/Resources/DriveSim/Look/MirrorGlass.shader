// The glass of the car's mirrors (CockpitMirror.cs): the picture as it is, like Unlit/Texture, but also in the depth picture.
// Without that the fog and the occlusion of Post.shader took the glass for whatever stands behind it, and a tree
// outside showed through the mirror. Built-in pipeline.
Shader "DriveSim/MirrorGlass"
{
    Properties { _MainTex ("Picture", 2D) = "black" {} }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert (appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = v.texcoord.xy; return o; }
            half4 frag (v2f i) : SV_Target { return half4(tex2D(_MainTex, i.uv).rgb, 1); }
            ENDCG
        }
    }
    FallBack "VertexLit"
}
