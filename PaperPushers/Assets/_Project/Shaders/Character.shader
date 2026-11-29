// Office worker / Boss body: skin texture where the mesh's vertex colour is black, flat outfit colours
// where it's R (shirt/jacket), G (trousers) or B (shoes). Regions are written at import time from
// bone weights (QuaterniusImportSettings + OutfitRegions). Per-character colours via MaterialPropertyBlock.
Shader "PaperPushers/Character"
{
    Properties
    {
        _MainTex ("Skin (Albedo)", 2D) = "white" {}
        _BumpMap ("Normal Map", 2D) = "bump" {}
        _ShirtColor ("Shirt / Jacket", Color) = (0.40, 0.60, 0.90, 1)
        _TrousersColor ("Trousers", Color) = (0.18, 0.20, 0.26, 1)
        _ShoeColor ("Shoes", Color) = (0.10, 0.07, 0.05, 1)
        _SkinSmoothness ("Skin Smoothness", Range(0, 1)) = 0.35
        _ClothSmoothness ("Cloth Smoothness", Range(0, 1)) = 0.12
        [Toggle] _ArmsOnly ("Arms Only (first-person viewmodel)", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        fixed4 _ShirtColor;
        fixed4 _TrousersColor;
        fixed4 _ShoeColor;
        half _SkinSmoothness;
        half _ClothSmoothness;
        half _ArmsOnly;

        struct Input
        {
            float2 uv_MainTex;
            float4 color : COLOR;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            // Viewmodel: keep only arm vertices (marked in vertex alpha at import).
            if (_ArmsOnly > 0.5)
                clip(IN.color.a - 0.5);

            fixed4 skin = tex2D(_MainTex, IN.uv_MainTex);
            float3 m = saturate(IN.color.rgb);
            float cloth = saturate(m.r + m.g + m.b);
            fixed3 clothColour = (_ShirtColor.rgb * m.r + _TrousersColor.rgb * m.g + _ShoeColor.rgb * m.b) / max(cloth, 0.001);
            // A hint of the skin texture's shading keeps folds/shape readable on flat cloth.
            float shade = 0.85 + 0.15 * dot(skin.rgb, float3(0.3, 0.59, 0.11));

            o.Albedo = lerp(skin.rgb, clothColour * shade, cloth);
            float3 n = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            o.Normal = normalize(lerp(n, float3(0, 0, 1), cloth * 0.7)); // cloth hides muscle detail
            o.Smoothness = lerp(_SkinSmoothness, _ClothSmoothness, cloth);
            o.Metallic = 0;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
