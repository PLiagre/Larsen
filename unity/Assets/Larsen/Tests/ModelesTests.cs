using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Garde le chemin des modèles (`Assets/Larsen/Modeles/<nom>/`) : chaque fichier du dossier d'un personnage est importé
    // avec un squelette humanoïde, son avatar valide, et chaque rendu de son corps porte la matière à contours. Le témoin,
    // fabriqué par Blender (`Modeles/temoin/recette.py`), en est la preuve : son corps et sa marche d'une seconde.
    public class ModelesTests
    {
        public const string DOSSIER_DU_TEMOIN = ImportDesModeles.DOSSIER + "/temoin";
        public const string CORPS_DU_TEMOIN = DOSSIER_DU_TEMOIN + "/temoin.fbx";
        public const string MARCHE_DU_TEMOIN = DOSSIER_DU_TEMOIN + "/temoin@marche.fbx";
        public const string HEROS_ACTUEL = "Assets/Larsen/Assets/3d/heros/heros-guerrier.fbx";
        // La marche dure une seconde, à une image près de la cadence de la recette.
        const float DUREE_DE_LA_MARCHE_S = 1f;
        const float TOLERANCE_DE_DUREE_S = 1f / 30f;

        static Avatar AvatarDe(string chemin)
        {
            Assert.That(File.Exists(Path.Combine(Application.dataPath, "..", chemin)), Is.True, chemin + " est introuvable");
            var avatar = AssetDatabase.LoadAllAssetsAtPath(chemin).OfType<Avatar>().FirstOrDefault();
            Assert.That(avatar, Is.Not.Null, chemin + " n'a pas d'avatar : il n'est pas importé avec un squelette");
            return avatar;
        }

        [TestCase(CORPS_DU_TEMOIN)]
        [TestCase(MARCHE_DU_TEMOIN)]
        public void ChaqueFichierDuTemoinEstImporteEnHumanoideValide(string chemin)
        {
            var importeur = (ModelImporter)AssetImporter.GetAtPath(chemin);
            Assert.That(importeur.animationType, Is.EqualTo(ModelImporterAnimationType.Human), chemin);
            Assert.That(importeur.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel), chemin);
            Assert.That(importeur.importCameras || importeur.importLights, Is.False, chemin + " importe une caméra ou une lumière");
            var avatar = AvatarDe(chemin);
            Assert.That(avatar.isValid, Is.True, chemin + " : l'avatar n'est pas valide");
            Assert.That(avatar.isHuman, Is.True, chemin + " : l'avatar n'est pas humanoïde");
        }

        [Test]
        public void LeCorpsDuTemoinSePeintAContours()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN);
            Assert.That(corps, Is.Not.Null, CORPS_DU_TEMOIN + " ne se charge pas");
            var rendus = corps.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            Assert.That(rendus, Is.Not.Empty, "le corps du témoin n'a aucun rendu pesé sur son squelette");
            foreach (var rendu in rendus)
            {
                Assert.That(rendu.bones, Is.Not.Empty, rendu.name + " n'est pesé sur aucun os");
                foreach (var matiere in rendu.sharedMaterials)
                {
                    Assert.That(matiere, Is.Not.Null, rendu.name + " a une case de matière vide");
                    Assert.That(matiere.shader.name, Is.EqualTo(RenduAContours.NOM_DU_SHADER), rendu.name + " : la matière « " + matiere.name + " »");
                }
            }
        }

        [Test]
        public void LeTonDuTemoinVientDeSaRecette()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN);
            var matiere = corps.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterial;
            Assert.That(matiere.name, Is.EqualTo("Temoin"));
            var ton = matiere.GetColor("_BaseColor").linear;
            // La recette écrit le ton (0,25 ; 0,38 ; 0,6) en linéaire.
            Assert.That(new[] { ton.r, ton.g, ton.b }, Is.EqualTo(new[] { 0.25f, 0.38f, 0.6f }).Within(0.01f), "le ton importé n'est pas celui de la recette");
        }

        [Test]
        public void LaMarcheDuTemoinEstUnMouvementHumanoideDUneSeconde()
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(MARCHE_DU_TEMOIN).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__")).ToList();
            Assert.That(clips, Has.Count.EqualTo(1), "la marche du témoin doit porter une seule animation : " + string.Join(", ", clips.Select(c => c.name)));
            Assert.That(clips[0].humanMotion, Is.True, "la marche ne joue pas sur un squelette humanoïde");
            Assert.That(clips[0].length, Is.EqualTo(DUREE_DE_LA_MARCHE_S).Within(TOLERANCE_DE_DUREE_S), "la marche ne dure pas une seconde");
        }

        [TestCase(CORPS_DU_TEMOIN, true)]
        [TestCase(MARCHE_DU_TEMOIN, true)]
        [TestCase("Assets/Larsen/Modeles/brandr/brandr@coup.FBX", true)]
        [TestCase(HEROS_ACTUEL, false)]
        [TestCase("Assets/Larsen/Modeles/temoin.fbx", false)]
        [TestCase("Assets/Larsen/Modeles/temoin/vieux/temoin.fbx", false)]
        [TestCase("Assets/Larsen/Modeles/temoin/provenance.txt", false)]
        public void LeCheminNePrendQueLesFichiersDuDossierDUnPersonnage(string chemin, bool pris)
        {
            Assert.That(ImportDesModeles.EstUnModele(chemin), Is.EqualTo(pris), chemin);
        }

        [Test]
        public void LeHerosActuelGardeSonImport()
        {
            var importeur = (ModelImporter)AssetImporter.GetAtPath(HEROS_ACTUEL);
            Assert.That(importeur, Is.Not.Null, HEROS_ACTUEL + " est introuvable");
            Assert.That(importeur.animationType, Is.Not.EqualTo(ModelImporterAnimationType.Human), "le héros actuel a pris l'import des modèles : le build changerait");
        }
    }
}
