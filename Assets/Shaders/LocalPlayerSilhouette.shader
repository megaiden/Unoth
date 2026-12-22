Shader "Unoth/Local Player Silhouette"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite", 2D) = "white" {}
        _SilhouetteColor("Silhouette", Color) = (.35,.55,.58,.7)
        [HideInInspector] _RendererColor("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha("External Alpha Enabled", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "CanUseSpriteAtlas"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex SpriteVert
            #pragma fragment frag
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"
            fixed4 _SilhouetteColor;
            fixed4 frag(v2f IN) : SV_Target
            {
                fixed alpha = SampleSpriteTexture(IN.texcoord).a;
                clip(alpha - .1);
                return fixed4(_SilhouetteColor.rgb, _SilhouetteColor.a * alpha);
            }
            ENDCG
        }
    }
}
