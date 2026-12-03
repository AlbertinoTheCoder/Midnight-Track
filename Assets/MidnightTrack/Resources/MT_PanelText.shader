Shader "MidnightTrack/PhysicalPanelText"
{
    Properties { _MainTex ("Glyph alpha", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            struct V { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 tint : COLOR; };
            struct F { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; fixed4 tint : COLOR; };
            F vert(V v) { F o; o.pos=UnityObjectToClipPos(v.vertex); o.uv=v.uv; o.tint=v.tint; return o; }
            fixed4 frag(F i) : SV_Target { fixed a=tex2D(_MainTex,i.uv).a;return fixed4(i.tint.rgb,i.tint.a*a); }
            ENDCG
        }
    }
    FallBack Off
}
