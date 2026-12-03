Shader "MidnightTrack/PanelHighlight"
{
 Properties { _Tint("Tint", Color) = (1,0.8,0.08,1) }
 SubShader {
  Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Overlay" }
  Pass {
   Name "Fault marker"
   Tags { "LightMode"="SRPDefaultUnlit" }
   ZTest Always
   ZWrite Off
   Cull Back
   Blend SrcAlpha OneMinusSrcAlpha
   HLSLPROGRAM
   #pragma vertex Vert
   #pragma fragment Frag
   #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
   CBUFFER_START(UnityPerMaterial)
   half4 _Tint;
   CBUFFER_END
   struct Attr { float4 positionOS : POSITION; };
   struct Vary { float4 positionCS : SV_POSITION; };
   Vary Vert(Attr v) { Vary o; o.positionCS=TransformObjectToHClip(v.positionOS.xyz); return o; }
   half4 Frag(Vary v) : SV_Target { return _Tint; }
   ENDHLSL
  }
 }
}