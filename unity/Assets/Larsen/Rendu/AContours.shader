// Le rendu à contours d'un modèle : deux tons en aplat, une ombre franche, un contour.
//   - Le ton est `_BaseColor` × `_BaseMap`. Là où la lumière principale arrive (N·L en demi-Lambert, multiplié par son
//     ombre portée) au-dessus du seuil de l'ombre, le ton se peint tel quel ; en dessous, il se peint multiplié par la part
//     de l'ombre. Rien d'autre ne le nuance : ni la couleur de la lumière, ni l'éclairage ambiant, ni un reflet.
//   - Le contour est la coque du modèle, retournée et poussée le long des normales d'une épaisseur en mètres, peinte
//     de la couleur du contour.
//   - L'éclaircissement d'un corps tire le ton, texture comprise, vers `_TonDEclaircissement` pour la part
//     `_Eclaircissement` (de 0 à 1), avant l'éclair et l'ombre : un corps à la texture sombre se détache du sol sans
//     changer de matière. Les deux sont posés sur l'instance par un bloc de propriétés (`EclairDuCoup.Eclaircir`, que mène
//     `EclaircissementDuCorps`) ; à 0, le ton est celui de la matière.
//   - L'éclair d'un coup reçu se mêle au ton, après la texture et l'éclaircissement, et avant l'ombre : `_Eclair` à 1 (posé
//     par un bloc de propriétés, `EclairDuCoup`) remplace la part de l'éclair du ton par la couleur de l'éclair. Il ne passe
//     pas par `_BaseColor` : sur un modèle texturé, dont la matière est blanche, il se voit comme sur un modèle uni, et sur
//     un corps éclairci il reste au-dessus.
//   - Le seuil, la part de l'ombre, l'épaisseur et la couleur du contour, la couleur et la part de l'éclair sont des
//     variables globales, posées par `RenduAContours` d'après `ReglagesDuRendu.asset` : aucun chiffre de réglage ne vit ici.
//     La part et le ton de l'éclaircissement viennent des réglages des modèles, par le bloc de l'instance.
//   - `_BaseColor`, `_Eclair`, `_Eclaircissement` et `_TonDEclaircissement` vivent dans le tampon de la matière (compatible
//     avec le SRP Batcher) : un bloc de propriétés qui les change se peint.
Shader "Larsen/AContours"
{
    Properties
    {
        [MainTexture] _BaseMap("Ton (texture)", 2D) = "white" {}
        [MainColor] _BaseColor("Ton", Color) = (1, 1, 1, 1)
        [HideInInspector] _Eclair("Éclair du coup reçu", Range(0, 1)) = 0
        [HideInInspector] _Eclaircissement("Part de l'éclaircissement du corps", Range(0, 1)) = 0
        [HideInInspector] _TonDEclaircissement("Ton de l'éclaircissement du corps", Color) = (1, 1, 1, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Eclair;
            half _Eclaircissement;
            half4 _TonDEclaircissement;
        CBUFFER_END

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        // Les réglages du rendu, communs à tout modèle.
        float _LarsenSeuilDeLOmbre;
        float _LarsenPartDeLOmbre;
        float _LarsenEpaisseurDuContour;
        half4 _LarsenCouleurDuContour;
        half4 _LarsenCouleurDeLEclair;
        float _LarsenPartDeLEclair;
        ENDHLSL

        Pass
        {
            Name "AContours"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Sommet
            #pragma fragment Pixel
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Entree
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Sortie
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Sortie Sommet(Entree entree)
            {
                Sortie sortie;
                UNITY_SETUP_INSTANCE_ID(entree);
                UNITY_TRANSFER_INSTANCE_ID(entree, sortie);
                sortie.positionWS = TransformObjectToWorld(entree.positionOS.xyz);
                sortie.positionCS = TransformWorldToHClip(sortie.positionWS);
                sortie.normalWS = TransformObjectToWorldNormal(entree.normalOS);
                sortie.uv = TRANSFORM_TEX(entree.uv, _BaseMap);
                return sortie;
            }

            half4 Pixel(Sortie entree) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(entree);
                half3 ton = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, entree.uv).rgb * _BaseColor.rgb;
                ton = lerp(ton, _TonDEclaircissement.rgb, saturate(_Eclaircissement));
                ton = lerp(ton, _LarsenCouleurDeLEclair.rgb, saturate(_Eclair) * _LarsenPartDeLEclair);
                Light lumiere = GetMainLight(TransformWorldToShadowCoord(entree.positionWS));
                float demiLambert = dot(normalize(entree.normalWS), lumiere.direction) * 0.5 + 0.5;
                float eclairage = demiLambert * lumiere.shadowAttenuation;
                half part = eclairage >= _LarsenSeuilDeLOmbre ? 1.0 : _LarsenPartDeLOmbre;
                return half4(ton * part, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Contour"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Front
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Sommet
            #pragma fragment Pixel
            #pragma multi_compile_instancing

            struct Entree
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Sortie
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Sortie Sommet(Entree entree)
            {
                Sortie sortie;
                UNITY_SETUP_INSTANCE_ID(entree);
                UNITY_TRANSFER_INSTANCE_ID(entree, sortie);
                float3 positionWS = TransformObjectToWorld(entree.positionOS.xyz);
                float3 normalWS = normalize(TransformObjectToWorldNormal(entree.normalOS));
                sortie.positionCS = TransformWorldToHClip(positionWS + normalWS * _LarsenEpaisseurDuContour);
                return sortie;
            }

            half4 Pixel(Sortie entree) : SV_Target
            {
                return half4(_LarsenCouleurDuContour.rgb, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Sommet
            #pragma fragment Pixel
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Entree
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Sortie
            {
                float4 positionCS : SV_POSITION;
            };

            Sortie Sommet(Entree entree)
            {
                Sortie sortie;
                UNITY_SETUP_INSTANCE_ID(entree);
                float3 positionWS = TransformObjectToWorld(entree.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(entree.normalOS);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 versLaLumiere = normalize(_LightPosition - positionWS);
            #else
                float3 versLaLumiere = _LightDirection;
            #endif
                sortie.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, versLaLumiere)));
                return sortie;
            }

            half4 Pixel(Sortie entree) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Sommet
            #pragma fragment Pixel
            #pragma multi_compile_instancing

            struct Entree
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Sortie
            {
                float4 positionCS : SV_POSITION;
            };

            Sortie Sommet(Entree entree)
            {
                Sortie sortie;
                UNITY_SETUP_INSTANCE_ID(entree);
                sortie.positionCS = TransformObjectToHClip(entree.positionOS.xyz);
                return sortie;
            }

            half Pixel(Sortie entree) : SV_Target
            {
                return entree.positionCS.z;
            }
            ENDHLSL
        }
    }
}
