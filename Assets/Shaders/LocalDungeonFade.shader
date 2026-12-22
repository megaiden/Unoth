Shader "Unoth/Local Dungeon Fade"
{
    Properties
    {
        _Color("Color", Color) = (1,1,1,1)
        _MetallicFactor("Metallic Factor", Range(0,1)) = 0
        _GlossMapScale("Smoothness", Range(0,1)) = 0
        _MainTex("Albedo", 2D) = "white" {}
        [NoScaleOffset] _MaskMap("Mask", 2D) = "white" {}
        [NoScaleOffset] _BumpMap("Normal", 2D) = "bump" {}
        _BumpScale("Normal Scale", Range(0,1)) = 1
        _AOMapScale("AO", Range(0,1)) = 0
        _VCintensity("Vertex Color Intensity", Range(0,1)) = 1
        _VCtint("Vertex Color Tint", Color) = (1,1,1,1)
        _Visibility("Visible Coverage", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        // Keep opaque depth writing and the original full wall shadow. Only
        // camera surface coverage changes, avoiding transparent sorting seams.
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        sampler2D _MainTex, _BumpMap, _MaskMap;
        half _MetallicFactor, _GlossMapScale, _AOMapScale, _BumpScale, _VCintensity, _Visibility;
        fixed4 _Color, _VCtint;
        struct Input { float2 uv_MainTex; float4 vcColor; float4 screenPos; };
        void vert(inout appdata_full v, out Input o)
        { UNITY_INITIALIZE_OUTPUT(Input, o); o.vcColor = v.color; }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            // Ordered 4x4 coverage, stable in screen pixels. The material is
            // installed for the owning camera only, never in the shared asset.
            float2 pixel = floor(IN.screenPos.xy / IN.screenPos.w * _ScreenParams.xy);
            int x = (int)pixel.x & 3, y = (int)pixel.y & 3;
            const float threshold[16] = {0,8,2,10, 12,4,14,6, 3,11,1,9, 15,7,13,5};
            clip(_Visibility - (threshold[y * 4 + x] + .5) / 16.0);
            fixed4 df = tex2D(_MainTex, IN.uv_MainTex);
            fixed4 vc = lerp(fixed4(1,1,1,1), min(IN.vcColor + _VCtint, fixed4(1,1,1,1)), _VCintensity);
            o.Albedo = (df * _Color * vc).rgb;
            o.Normal = lerp(fixed3(0,0,1), UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex)), _BumpScale);
            fixed4 mask = tex2D(_MaskMap, IN.uv_MainTex);
            o.Metallic = mask.r * _MetallicFactor;
            o.Smoothness = mask.g * _GlossMapScale;
            o.Occlusion = lerp(1, mask.b, _AOMapScale);
            o.Emission = 0;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback Off
}
