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
        public const string HEROS_ACTUEL = ControleDesModeles.HEROS_ACTUEL;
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

        // ---- Le contrôle d'un dossier ----

        const string PROVENANCE_ENTIERE = "# un commentaire\noutil : Blender 5.2\nformule : aucune, logiciel libre\ndate : 2026-12-05\n";

        [Test]
        public void LeHerosActuelEstRefuseSansSquelette()
        {
            var verdict = ControleDesModeles.ControlerLeCorps(HEROS_ACTUEL);
            Assert.That(verdict.Accepte, Is.False, "le héros actuel, sans os, passe le contrôle : " + verdict.Ligne);
            Assert.That(verdict.Ligne, Is.EqualTo("heros-guerrier : refusé, aucun squelette"));
        }

        [Test]
        public void UnSqueletteSansUnOsExigeEstRefuseEtLOsEstNomme()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN);
            var importeur = (ModelImporter)AssetImporter.GetAtPath(CORPS_DU_TEMOIN);
            var description = importeur.humanDescription;
            Assert.That(ControleDesModeles.FautesDuSquelette(corps, description, AvatarDe(CORPS_DU_TEMOIN)), Is.Empty, "le squelette entier du témoin est refusé");

            var avant = description.human.Length;
            description.human = description.human.Where(h => h.humanName != "LeftLowerLeg").ToArray();
            Assert.That(description.human.Length, Is.EqualTo(avant - 1), "le témoin ne relie pas LeftLowerLeg : l'essai ne prouve rien");
            var fautes = ControleDesModeles.FautesDuSquelette(corps, description, AvatarDe(CORPS_DU_TEMOIN));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("LeftLowerLeg"));

            description.human = description.human.Where(h => h.humanName != "Head" && h.humanName != "RightHand").ToArray();
            fautes = ControleDesModeles.FautesDuSquelette(corps, description, AvatarDe(CORPS_DU_TEMOIN));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            foreach (var os in new[] { "LeftLowerLeg", "Head", "RightHand" })
                Assert.That(fautes[0], Does.Contain(os));
        }

        [Test]
        public void UnOsRelieQuiNExistePasDansLeModeleEstVu()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN);
            var description = ((ModelImporter)AssetImporter.GetAtPath(CORPS_DU_TEMOIN)).humanDescription;
            description.human = description.human.Select(h => h.humanName == "Hips" ? new HumanBone { humanName = h.humanName, boneName = "OsQuiNExistePas", limit = h.limit } : h).ToArray();
            var fautes = ControleDesModeles.FautesDuSquelette(corps, description, AvatarDe(CORPS_DU_TEMOIN));
            Assert.That(fautes, Has.Some.Contains("Hips"), string.Join("\n", fautes));
        }

        [Test]
        public void UnAvatarAbsentEstRefuse()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN);
            var description = ((ModelImporter)AssetImporter.GetAtPath(CORPS_DU_TEMOIN)).humanDescription;
            Assert.That(ControleDesModeles.FautesDuSquelette(corps, description, null), Has.Some.Contains("avatar"));
        }

        [Test]
        public void LaProvenanceDoitDireLOutilLaFormuleEtLaDate()
        {
            Assert.That(ControleDesModeles.FautesDeLaProvenance(PROVENANCE_ENTIERE), Is.Empty);
            Assert.That(ControleDesModeles.FautesDeLaProvenance(null), Has.Count.EqualTo(1).And.Some.Contains("provenance.txt"));
            Assert.That(ControleDesModeles.FautesDeLaProvenance(""), Has.Count.EqualTo(3));
            foreach (var cle in new[] { "outil", "formule", "date" })
            {
                string sans = string.Join("\n", PROVENANCE_ENTIERE.Split('\n').Where(l => !l.StartsWith(cle)));
                var fautes = ControleDesModeles.FautesDeLaProvenance(sans);
                Assert.That(fautes, Has.Count.EqualTo(1), cle + " : " + string.Join("\n", fautes));
                Assert.That(fautes[0], Does.Contain(cle));

                string vide = PROVENANCE_ENTIERE.Replace(cle + " : ", cle + " :   \n# ");
                Assert.That(ControleDesModeles.FautesDeLaProvenance(vide), Has.Count.EqualTo(1), cle + " écrit sans valeur passe");
            }
            Assert.That(ControleDesModeles.FautesDeLaProvenance(PROVENANCE_ENTIERE.Replace("2026-12-05", "décembre")), Has.Some.Contains("date"), "une date illisible passe");
        }

        [Test]
        public void LesFichiersDuDossierSuiventLeNomDuPersonnage()
        {
            Assert.That(ControleDesModeles.FautesDesFichiers("brandr", new[] { "brandr.fbx", "brandr@coup.fbx", "brandr@course-lente.FBX" }), Is.Empty);
            Assert.That(ControleDesModeles.FautesDesFichiers("brandr", new[] { "brandr@coup.fbx" }), Has.Count.EqualTo(1).And.Some.Contains("brandr.fbx"));
            var fautes = ControleDesModeles.FautesDesFichiers("brandr", new[] { "brandr.fbx", "coup.fbx", "brandr_course.fbx", "brandr@.fbx" });
            Assert.That(fautes, Has.Count.EqualTo(3), string.Join("\n", fautes));
            Assert.That(ControleDesModeles.FautesDesFichiers("brandr", new string[0]), Has.Count.EqualTo(1));
        }

        [Test]
        public void LeTemoinEstAccepte()
        {
            var verdict = ControleDesModeles.ControlerLeDossier(DOSSIER_DU_TEMOIN);
            Assert.That(verdict.Ligne, Is.EqualTo("temoin : accepté"));
        }

        [Test]
        public void UneCopieDuTemoinSansProvenanceEstRefusee()
        {
            const string NOM = "essai-sans-provenance";
            string dossier = ImportDesModeles.DOSSIER + "/" + NOM;
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " existe déjà : un essai précédent l'a laissé");
            try
            {
                AssetDatabase.CreateFolder(ImportDesModeles.DOSSIER, NOM);
                Assert.That(AssetDatabase.CopyAsset(CORPS_DU_TEMOIN, dossier + "/" + NOM + ".fbx"), Is.True);
                Assert.That(AssetDatabase.CopyAsset(MARCHE_DU_TEMOIN, dossier + "/" + NOM + "@marche.fbx"), Is.True);
                var verdict = ControleDesModeles.ControlerLeDossier(dossier);
                Assert.That(verdict.Accepte, Is.False, "un dossier sans provenance passe : " + verdict.Ligne);
                Assert.That(verdict.raisons, Has.Count.EqualTo(1), verdict.Ligne);
                Assert.That(verdict.raisons[0], Does.Contain("provenance.txt"));
            }
            finally
            {
                AssetDatabase.DeleteAsset(dossier);
            }
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " n'a pas été supprimé");
        }

        [Test]
        public void ToutDossierDeModelesPasseLeControle()
        {
            var dossiers = ControleDesModeles.DossiersDeModeles();
            Assert.That(dossiers, Is.Not.Empty, "aucun dossier contrôlé dans " + ImportDesModeles.DOSSIER + " : le contrôle ne prouve rien");
            Assert.That(dossiers, Does.Contain(DOSSIER_DU_TEMOIN));
            var refuses = dossiers.Select(ControleDesModeles.ControlerLeDossier).Where(v => !v.Accepte).Select(v => v.Ligne).ToList();
            Assert.That(refuses, Is.Empty, string.Join("\n", refuses));
        }

        [Test]
        public void AucuneSceneDuBuildNeDependDesModeles()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build : le contrôle ne prouve rien");
            var dependances = scenes.SelectMany(s => AssetDatabase.GetDependencies(s, true)).ToList();
            Assert.That(dependances, Is.Not.Empty);
            var versLesModeles = dependances.Where(d => d.StartsWith(ImportDesModeles.DOSSIER + "/")).Distinct().ToList();
            Assert.That(versLesModeles, Is.Empty, "une scène du build dépend du chemin des modèles :\n" + string.Join("\n", versLesModeles));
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
