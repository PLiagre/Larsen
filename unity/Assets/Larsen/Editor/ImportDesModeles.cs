using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;

namespace Larsen
{
    // L'import d'un modèle déposé dans `Assets/Larsen/Modeles/<nom>/` : son corps (`<nom>.fbx`) et ses animations
    // (`<nom>@<geste>.fbx`).
    //   - Chaque fichier est importé avec un squelette humanoïde ; ni caméra ni lumière n'en sortent. Le corps tire son
    //     avatar de son propre squelette ; chaque animation reprend l'avatar du corps de son dossier. Un fichier qui n'a
    //     que le squelette en tirerait un avatar qui ne s'accorde pas à celui du corps : rejouée sur le corps, l'animation
    //     tournerait la main de travers sur son avant-bras. Sans corps dans le dossier, l'animation tire son avatar
    //     d'elle-même, et le contrôle refuse le dossier.
    //   - Chaque matière que le fichier décrit est bâtie sur le rendu à contours (`RenduAContours.NOM_DU_SHADER`), avec le
    //     ton et la texture de sa description : un modèle passé par ce chemin n'a jamais d'autre rendu. Le shader se
    //     charge par son chemin (`CHEMIN_DU_SHADER`), et chaque modèle en dépend : il se réimporte quand le shader change.
    //     Sur un projet neuf, un modèle peut passer avant son shader : il le dit au journal, et se réimporte à la fin du
    //     même import, le shader prêt. Sans le fichier du shader, l'import du modèle échoue : il ne garde pas une autre
    //     matière.
    //   - Chaque animation se joue telle qu'elle est écrite : la hauteur, l'orientation et la place du corps restent dans
    //     la pose, prises de l'animation d'origine. Sans cela, Unity en tire un mouvement de la racine que le lecteur ne
    //     joue pas : une chute flotterait à hauteur d'homme, un tour sur soi-même ne tournerait pas.
    // Ce post-traitement passe après ceux du pipeline de rendu : la matière qu'il bâtit est celle qui reste.
    // Hors de ce dossier, rien ne change : les modèles du Studio gardent leur import.
    public sealed class ImportDesModeles : AssetPostprocessor
    {
        public const string DOSSIER = "Assets/Larsen/Modeles";
        // Le fichier du rendu à contours, dont chaque modèle dépend.
        public const string CHEMIN_DU_SHADER = "Assets/Larsen/Rendu/AContours.shader";
        const string MARQUE_DU_JOURNAL = "MODELES : ";
        // Après les post-traitements d'URP, qui bâtissent leurs propres matières.
        const int ORDRE = 1000;

        // Les modèles importés avant que leur shader soit prêt : ils se réimportent à la fin de l'import en cours.
        static readonly HashSet<string> enAttenteDuShader = new HashSet<string>();

        static readonly Regex FICHIER_D_UN_MODELE = new Regex(@"^" + Regex.Escape(DOSSIER) + @"/[^/]+/[^/]+\.fbx$", RegexOptions.IgnoreCase);
        static readonly int TON = Shader.PropertyToID("_BaseColor");
        static readonly int TEXTURE = Shader.PropertyToID("_BaseMap");

        public override int GetPostprocessOrder() => ORDRE;

        // Le numéro de cet import : le changer fait réimporter chaque modèle, pour qu'aucun ne garde un import plus ancien.
        public override uint GetVersion() => 5;

        // Vrai pour un fichier FBX posé directement dans le dossier d'un personnage de `Modeles/`.
        public static bool EstUnModele(string chemin) => chemin != null && FICHIER_D_UN_MODELE.IsMatch(chemin.Replace('\\', '/'));

        // Le corps d'un fichier d'animation, `<dossier>/<nom>.fbx` pour `<dossier>/<nom>@<geste>.fbx` ; nul pour un fichier
        // sans « @ », qui est lui-même un corps.
        public static string CorpsDe(string chemin)
        {
            chemin = chemin.Replace('\\', '/');
            int dossier = chemin.LastIndexOf('/');
            int arobase = chemin.IndexOf('@', dossier + 1);
            if (arobase < 0) return null;
            return chemin.Substring(0, arobase) + chemin.Substring(chemin.LastIndexOf('.'));
        }

        // L'avatar que porte le fichier `chemin` : le sien, ou celui qu'il reprend d'un autre ; nul s'il n'en a pas.
        public static Avatar AvatarDe(string chemin)
        {
            if (AssetImporter.GetAtPath(chemin) is ModelImporter importeur && importeur.avatarSetup == ModelImporterAvatarSetup.CopyFromOther)
                return importeur.sourceAvatar;
            return AssetDatabase.LoadAllAssetsAtPath(chemin).OfType<Avatar>().FirstOrDefault();
        }

        void OnPreprocessModel()
        {
            if (!EstUnModele(assetPath)) return;
            var importeur = (ModelImporter)assetImporter;
            importeur.animationType = ModelImporterAnimationType.Human;
            // Le nœud du squelette reste sous la racine du fichier, même seul : sans lui, une animation, qui n'a que le
            // squelette, n'aurait pas la même hiérarchie que son corps, et ne pourrait pas reprendre son avatar.
            importeur.preserveHierarchy = true;
            // Le modèle se réimporte quand le shader de ses matières change, ou quand il est enfin importé.
            context.DependsOnArtifact(CHEMIN_DU_SHADER);
            string corps = CorpsDe(assetPath);
            Avatar avatarDuCorps = null;
            if (corps != null)
            {
                // L'animation se réimporte quand le corps change.
                context.DependsOnArtifact(corps);
                avatarDuCorps = AssetDatabase.LoadAllAssetsAtPath(corps).OfType<Avatar>().FirstOrDefault();
            }
            if (avatarDuCorps != null)
            {
                importeur.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                importeur.sourceAvatar = avatarDuCorps;
            }
            else
            {
                importeur.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importeur.sourceAvatar = null;
            }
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
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(CHEMIN_DU_SHADER);
            if (shader == null)
            {
                if (!File.Exists(CHEMIN_DU_SHADER))
                {
                    context.LogImportError(MARQUE_DU_JOURNAL + "le shader « " + RenduAContours.NOM_DU_SHADER + " » est introuvable à " + CHEMIN_DU_SHADER + " : l'import de " + assetPath + " échoue.");
                    return;
                }
                // Le fichier est là, pas encore importé : le modèle se réimporte à la fin de cet import.
                if (enAttenteDuShader.Add(assetPath))
                    Debug.Log(MARQUE_DU_JOURNAL + assetPath + " passe avant l'import de " + CHEMIN_DU_SHADER + " : il se réimporte après lui.");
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

        // À la fin d'un import : chaque modèle passé avant son shader, s'il n'a pas déjà été réimporté sur lui, se réimporte
        // maintenant que le shader est prêt. Tant que le shader ne se charge pas, ils restent en attente.
        static void OnPostprocessAllAssets(string[] importes, string[] supprimes, string[] deplaces, string[] deplacesDe)
        {
            if (enAttenteDuShader.Count == 0) return;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(CHEMIN_DU_SHADER);
            if (shader == null) return;
            var modeles = enAttenteDuShader.ToList();
            enAttenteDuShader.Clear();
            foreach (var modele in modeles)
                if (AssetDatabase.LoadAllAssetsAtPath(modele).OfType<Material>().Any(m => m.shader != shader))
                    AssetDatabase.ImportAsset(modele, ImportAssetOptions.ForceUpdate);
        }
    }
}
