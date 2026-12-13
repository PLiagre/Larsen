// Le masque de la mesure de la lisibilité (`LisibiliteDuLieu`) : un aplat opaque, sans lumière ni brume, du code posé
// dans `_CodeDuMasque`. Le code est un vecteur et non une couleur : il s'écrit tel quel, sans conversion d'espace de
// couleur, dans une cible linéaire, et se relit à l'octet. Les deux faces se peignent, et `_Recul` avance le dessin vers
// la caméra : une zone posée à quelques centimètres du sol passe toujours devant lui.
Shader "Hidden/Larsen/Masque"
{
    Properties
    {
        _CodeDuMasque("Code du masque", Vector) = (0, 0, 0, 1)
        _Recul("Recul vers la caméra", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "Masque"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite On
            ZTest LEqual
            Offset [_Recul], [_Recul]

            HLSLPROGRAM
            #pragma vertex Sommet
            #pragma fragment Pixel
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _CodeDuMasque;
                float _Recul;
            CBUFFER_END

            struct Entree
            {
                float4 position : POSITION;
            };

            struct Sortie
            {
                float4 position : SV_POSITION;
            };

            Sortie Sommet(Entree entree)
            {
                Sortie sortie;
                sortie.position = TransformObjectToHClip(entree.position.xyz);
                return sortie;
            }

            float4 Pixel(Sortie sortie) : SV_Target
            {
                return float4(_CodeDuMasque.rgb, 1);
            }
            ENDHLSL
        }
    }
}
