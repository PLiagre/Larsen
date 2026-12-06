using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Larsen
{
    // L'import d'un modèle déposé dans `Assets/Larsen/Modeles/<nom>/` : son corps (`<nom>.fbx`) et ses animations
    // (`<nom>@<geste>.fbx`).
    //   - Chaque fichier est importé avec un squelette humanoïde, son avatar tiré de son propre squelette ; ni caméra ni
    //     lumière n'en sortent.
    //   - Chaque matière que le fichier décrit est bâtie sur le rendu à contours (`RenduAContours.NOM_DU_SHADER`), avec le
    //     ton et la texture de sa description : un modèle passé par ce chemin n'a jamais d'autre rendu.
    //   - Chaque animation se joue telle qu'elle est écrite : la hauteur, l'orientation et la place du corps restent dans
    //     la pose, prises de l'animation d'origine. Sans cela, Unity en tire un mouvement de la racine que le lecteur ne
    //     joue pas : une chute flotterait à hauteur d'homme, un tour sur soi-même ne tournerait pas.
    // Ce post-traitement passe après ceux du pipeline de rendu : la matière qu'il bâtit est celle qui reste.
    // Hors de ce dossier, rien ne change : les modèles du Studio gardent leur import.
    public sealed class ImportDesModeles : AssetPostprocessor
    {
        public const string DOSSIER = "Assets/Larsen/Modeles";
        // Après les post-traitements d'URP, qui bâtissent leurs propres matières.
        const int ORDRE = 1000;

        static readonly Regex FICHIER_D_UN_MODELE = new Regex(@"^" + Regex.Escape(DOSSIER) + @"/[^/]+/[^/]+\.fbx$", RegexOptions.IgnoreCase);
        static readonly int TON = Shader.PropertyToID("_BaseColor");
        static readonly int TEXTURE = Shader.PropertyToID("_BaseMap");

        public override int GetPostprocessOrder() => ORDRE;

        // Le numéro de cet import : le changer fait réimporter chaque modèle, pour qu'aucun ne garde un import plus ancien.
        public override uint GetVersion() => 2;

        // Vrai pour un fichier FBX posé directement dans le dossier d'un personnage de `Modeles/`.
        public static bool EstUnModele(string chemin) => chemin != null && FICHIER_D_UN_MODELE.IsMatch(chemin.Replace('\\', '/'));

        void OnPreprocessModel()
        {
            if (!EstUnModele(assetPath)) return;
            var importeur = (ModelImporter)assetImporter;
            importeur.animationType = ModelImporterAnimationType.Human;
            importeur.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importeur.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importeur.importCameras = false;
            importeur.importLights = false;
        }

        void OnPreprocessAnimation()
        {
            if (!EstUnModele(assetPath)) return;
            var importeur = (ModelImporter)assetImporter;
            var clips = importeur.defaultClipAnimations;
            foreach (var clip in clips)
            {
                clip.lockRootRotation = true;
                clip.lockRootHeightY = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalOrientation = true;
                clip.keepOriginalPositionY = true;
                clip.keepOriginalPositionXZ = true;
                clip.heightFromFeet = false;
            }
            importeur.clipAnimations = clips;
        }

        void OnPreprocessMaterialDescription(MaterialDescription description, Material matiere, AnimationClip[] animations)
        {
            if (!EstUnModele(assetPath)) return;
            var shader = Shader.Find(RenduAContours.NOM_DU_SHADER);
            if (shader == null)
            {
                Debug.LogError("MODELES : le shader « " + RenduAContours.NOM_DU_SHADER + " » est introuvable, " + assetPath + " garde la matière de son import.");
                return;
            }
            matiere.shader = shader;

            // Comme le fait URP : une texture porte le ton, que la matière ne teinte pas ; sans texture, le ton est la couleur
            // de la description, écrite en linéaire, que la matière attend telle qu'elle la passera elle-même en linéaire.
            if (description.TryGetProperty("DiffuseColor", out TexturePropertyDescription texture) && texture.texture != null)
            {
                matiere.SetColor(TON, Color.white);
                matiere.SetTexture(TEXTURE, texture.texture);
                matiere.SetTextureOffset(TEXTURE, texture.offset);
                matiere.SetTextureScale(TEXTURE, texture.scale);
            }
            else if (description.TryGetProperty("DiffuseColor", out Vector4 diffus))
            {
                var ton = new Color(diffus.x, diffus.y, diffus.z, 1f);
                matiere.SetColor(TON, PlayerSettings.colorSpace == ColorSpace.Linear ? ton.gamma : ton);
            }
            else
            {
                matiere.SetColor(TON, Color.white);
            }
        }
    }
}
