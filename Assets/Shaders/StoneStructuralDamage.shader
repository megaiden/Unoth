Shader "Unoth/Stone Structural Damage"
{
 Properties
 {
  _MainTex("Stone albedo",2D)="white"{}
  _Color("Tint",Color)=(1,1,1,1)
  _BumpMap("Normal",2D)="bump"{}
  _BumpScale("Normal strength",Float)=1
  _MetallicGlossMap("Metallic smoothness",2D)="white"{}
  _Metallic("Metallic",Range(0,1))=0
  _GlossMapScale("Smoothness",Range(0,1))=.5
  _OcclusionMap("Occlusion",2D)="white"{}
  _OcclusionStrength("Occlusion strength",Range(0,1))=1
  _DamageStage("Damage stage",Range(0,3))=0
 }
 SubShader
 {
  Tags { "RenderType"="Opaque" }
  LOD 300
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows addshadow
  #pragma target 3.0
  #include "UnityCG.cginc"
  sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap;
  fixed4 _Color;
  float _BumpScale,_Metallic,_GlossMapScale,_OcclusionStrength,_DamageStage;
  float4x4 _StoneWorldToLocal;
  float3 _StoneBoundsMin,_StoneBoundsSize;
  struct Input { float2 uv_MainTex; float3 worldPos; };
  float segment(float2 p,float2 a,float2 b){float2 d=b-a;return length(p-a-d*saturate(dot(p-a,d)/dot(d,d)));}
  void surf(Input IN,inout SurfaceOutputStandard o)
  {
   fixed4 c=tex2D(_MainTex,IN.uv_MainTex)*_Color;
   o.Albedo=c.rgb;o.Alpha=c.a;
   o.Normal=UnpackScaleNormal(tex2D(_BumpMap,IN.uv_MainTex),_BumpScale);
   fixed4 metal=tex2D(_MetallicGlossMap,IN.uv_MainTex);
   o.Metallic=metal.r*_Metallic;o.Smoothness=metal.a*_GlossMapScale;
   o.Occlusion=lerp(1,tex2D(_OcclusionMap,IN.uv_MainTex).g,_OcclusionStrength);
   float3 p=(mul(_StoneWorldToLocal,float4(IN.worldPos,1)).xyz-_StoneBoundsMin)/max(_StoneBoundsSize,.001);
   // Cylindrical projection in ROOT space: both authored LODs share the same fractures.
   float around=atan2(p.z-.5,p.x-.5)/6.2831853+.5;
   float2 q=float2(frac(around*4),p.y);
   float d=segment(q,float2(.51,.86),float2(.34,.72));
   d=min(d,segment(q,float2(.34,.72),float2(.56,.60)));
   if(_DamageStage>1.5){
    d=min(d,segment(q,float2(.56,.60),float2(.30,.43)));
    d=min(d,segment(q,float2(.30,.43),float2(.45,.22)));
    d=min(d,segment(q,float2(.49,.64),float2(.76,.74)));
    d=min(d,segment(q,float2(.76,.74),float2(.86,.67)));
   }
   if(_DamageStage>2.5){
    d=min(d,segment(q,float2(.45,.22),float2(.22,.08)));
    d=min(d,segment(q,float2(.35,.48),float2(.73,.38)));
    d=min(d,segment(q,float2(.73,.38),float2(.88,.18)));
    d=min(d,segment(q,float2(.51,.86),float2(.65,.97)));
   }
   float width=.0035+_DamageStage*.0025;
   float crack=(1-smoothstep(width,width+.004,d))*step(.5,_DamageStage);
   float rim=(1-smoothstep(width+.004,width+.016,d))*step(.5,_DamageStage);
   o.Albedo=lerp(o.Albedo,float3(.48,.43,.35),rim*.65);
   o.Albedo=lerp(o.Albedo,float3(.012,.01,.008),crack);
   o.Emission=(rim-crack)*float3(.13,.115,.085);
   o.Smoothness*=1-rim;
  }
  ENDCG
 }
 FallBack "Standard"
}
