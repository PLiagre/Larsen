using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Garde le chemin des modèles (`Assets/Larsen/Modeles/<nom>/`) : chaque fichier du dossier d'un personnage est importé
    // avec un squelette humanoïde, son avatar valide, et chaque rendu de son corps porte la matière à contours. Le témoin,
    // fabriqué par Blender (`Modeles/temoin/recette.py`), en est la preuve : son corps et sa marche d'une seconde. Le
    // corps d'essai (`Modeles/heros-essai/`) en est le banc : l'import, la copie d'un dossier privé d'un geste ou de son
    // calage (refusée), la lecture du calage, un calage faux (vu) et la lame d'essai pesée se jugent sur lui, quel que
    // soit le héros livré. Le dossier que `ReglagesDesModeles.heros` nomme est jugé sous son nom : il porte les neuf
    // gestes d'un héros et leur calage, il est accepté, l'arme est devant son corps au début de chaque coup, et le
    // corps du héros (`Modeles/CorpsDuHeros.asset`) porte ce dossier, chacun de ses fichiers et, si le corps ne tient
    // rien dans sa main droite, la pièce qu'il tient ; le remplir quand il est à jour ne réécrit rien. Le build emporte
    // ce dossier, ceux des ennemis et de la veilleuse, et cette pièce, et rien d'autre de `Modeles/` ; le témoin, qui
    // n'est pas nommé, n'a pas à porter les gestes.
    public class ModelesTests
    {
        public const string DOSSIER_DU_TEMOIN = ImportDesModeles.DOSSIER + "/temoin";
        public const string CORPS_DU_TEMOIN = DOSSIER_DU_TEMOIN + "/temoin.fbx";
        public const string MARCHE_DU_TEMOIN = DOSSIER_DU_TEMOIN + "/temoin@marche.fbx";
        public const string HEROS_ACTUEL = ControleDesModeles.HEROS_ACTUEL;

        // Le corps d'essai : le chemin, jugé sur lui-même.
        public const string NOM_D_ESSAI = "heros-essai";
        public const string DOSSIER_D_ESSAI = ImportDesModeles.DOSSIER + "/" + NOM_D_ESSAI;
        public const string CORPS_D_ESSAI = DOSSIER_D_ESSAI + "/" + NOM_D_ESSAI + ".fbx";
        public const string CALAGE_D_ESSAI = DOSSIER_D_ESSAI + "/" + CalageDesGestes.FICHIER_DE_CALAGE;

        // Le dossier que les réglages livrés nomment pour le héros : seul `LesReglagesNommentLeHerosLivre` l'épingle.
        public const string HEROS_LIVRE = "brandr";

        public static string GesteDEssai(string geste) => DOSSIER_D_ESSAI + "/" + NOM_D_ESSAI + "@" + geste + ".fbx";

        // Le héros livré : le dossier que les réglages des modèles nomment, lu à chaque appel.
        public static string NomDuHeros => ControleDesModeles.NomDuHeros();
        public static string DossierDuHeros => ImportDesModeles.DOSSIER + "/" + NomDuHeros;
        public static string CorpsDuHeros => DossierDuHeros + "/" + NomDuHeros + ".fbx";
        public static string CalageDuHeros => DossierDuHeros + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
        public static string GesteDuHeros(string geste) => DossierDuHeros + "/" + NomDuHeros + "@" + geste + ".fbx";

        // Le texte du calage livré du corps d'essai.
        public static string TexteDuCalage() => TexteDe(CALAGE_D_ESSAI);

        // Le texte du calage livré du héros nommé.
        public static string TexteDuCalageDuHeros() => TexteDe(CalageDuHeros);

        static string TexteDe(string calage)
        {
            string chemin = Path.Combine(Application.dataPath, "..", calage);
            Assert.That(File.Exists(chemin), Is.True, calage + " est introuvable");
            return File.ReadAllText(chemin);
        }

        // La durée de chaque geste livré du corps d'essai, en secondes.
        public static Dictionary<string, float> DureesDEssai()
        {
            var durees = new Dictionary<string, float>();
            foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
            {
                var clip = ControleDesModeles.AnimationDe(GesteDEssai(geste));
                Assert.That(clip, Is.Not.Null, GesteDEssai(geste) + " n'a pas d'animation");
                durees[geste] = clip.length;
            }
            return durees;
        }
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

        // Le corps tire son avatar de son propre squelette ; une animation reprend celui du corps de son dossier : tirée
        // d'un fichier sans maillage, l'avatar ne s'accorde pas à celui du corps, et la main rejouée sur le corps tourne de
        // travers.
        [TestCase(CORPS_DU_TEMOIN, null)]
        [TestCase(MARCHE_DU_TEMOIN, CORPS_DU_TEMOIN)]
        [TestCase(CORPS_D_ESSAI, null)]
        [TestCase(DOSSIER_D_ESSAI + "/" + NOM_D_ESSAI + "@parade.fbx", CORPS_D_ESSAI)]
        [TestCase(DOSSIER_D_ESSAI + "/" + NOM_D_ESSAI + "@coup-recu.fbx", CORPS_D_ESSAI)]
        public void ChaqueFichierEstImporteEnHumanoideValideEtUneAnimationPorteLAvatarDeSonCorps(string chemin, string corps)
        {
            var importeur = (ModelImporter)AssetImporter.GetAtPath(chemin);
            Assert.That(importeur, Is.Not.Null, chemin + " est introuvable");
            Assert.That(importeur.animationType, Is.EqualTo(ModelImporterAnimationType.Human), chemin);
            Assert.That(importeur.importCameras || importeur.importLights, Is.False, chemin + " importe une caméra ou une lumière");
            Assert.That(ImportDesModeles.CorpsDe(chemin), Is.EqualTo(corps), chemin);
            Avatar avatar;
            if (corps == null)
            {
                Assert.That(importeur.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CreateFromThisModel), chemin);
                avatar = AvatarDe(chemin);
            }
            else
            {
                Assert.That(importeur.avatarSetup, Is.EqualTo(ModelImporterAvatarSetup.CopyFromOther), chemin);
                avatar = importeur.sourceAvatar;
                Assert.That(avatar, Is.SameAs(AvatarDe(corps)), chemin + " ne porte pas l'avatar de " + corps);
            }
            Assert.That(avatar.isValid, Is.True, chemin + " : l'avatar n'est pas valide");
            Assert.That(avatar.isHuman, Is.True, chemin + " : l'avatar n'est pas humanoïde");
        }

        [Test]
        public void UneAnimationQuiNePortePasLAvatarDeSonCorpsEstRefusee()
        {
            var duTemoin = AvatarDe(CORPS_DU_TEMOIN);
            var duHeros = AvatarDe(CORPS_D_ESSAI);
            Assert.That(duTemoin, Is.Not.SameAs(duHeros), "les deux corps ont le même avatar : l'essai ne prouve rien");
            Assert.That(ControleDesModeles.FautesDeLAvatarDUneAnimation(duHeros, duHeros, NOM_D_ESSAI), Is.Empty);
            var fautes = ControleDesModeles.FautesDeLAvatarDUneAnimation(duTemoin, duHeros, NOM_D_ESSAI);
            Assert.That(fautes, Is.EqualTo(new[] { "son avatar n'est pas celui du corps (" + NOM_D_ESSAI + ".fbx)" }));
            Assert.That(ControleDesModeles.FautesDeLAvatarDUneAnimation(null, duHeros, NOM_D_ESSAI), Has.Count.EqualTo(1), "une animation sans avatar passe");
        }

        [TestCase("Assets/Larsen/Modeles/brandr/brandr@coup.fbx", "Assets/Larsen/Modeles/brandr/brandr.fbx")]
        [TestCase("Assets/Larsen/Modeles/brandr/brandr.fbx", null)]
        [TestCase("Assets/Larsen/Modeles/heros-essai/heros-essai@coup-recu.FBX", "Assets/Larsen/Modeles/heros-essai/heros-essai.FBX")]
        public void LeCorpsDUneAnimationEstCeluiDeSonNom(string chemin, string corps)
        {
            Assert.That(ImportDesModeles.CorpsDe(chemin), Is.EqualTo(corps));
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
            Assert.That(dossiers, Does.Contain(DossierDuHeros));
            var refuses = dossiers.Select(ControleDesModeles.ControlerLeDossier).Where(v => !v.Accepte).Select(v => v.Ligne).ToList();
            Assert.That(refuses, Is.Empty, string.Join("\n", refuses));
        }

        // Ce que le build emporte de `Modeles/`, d'après `dependances` (les dépendances des scènes du build et de chaque
        // asset rangé sous un dossier `Resources`) : le dossier du héros `nom`, chaque dossier d'ennemi de `ennemis` et celui
        // de la veilleuse `veilleuse`, chacun entier (son corps, ses gestes et son calage), et les quatre assets qui les
        // nomment (`CorpsDuHeros.asset`, `CorpsDesEnnemis.asset`, `CorpsDeLaVeilleuse.asset`, `ReglagesDesModeles.asset`) ;
        // le code n'est pas un modèle. Avec `arme` (le chemin de l'arme que le corps du héros tient comme une pièce à part,
        // nul s'il tient la sienne), cette pièce et ses dépendances sont permises sous `Modeles/`, et la pièce est exigée ;
        // sans, une pièce de `Modeles/` qui entre (la lame d'essai) est hors d'un dossier nommé. Une faute par fichier de
        // `Modeles/` qui entre sans être d'un dossier nommé (le témoin), par fichier exigé qui manque, par dossier dont des
        // gestes manquent, et pour le modèle du Studio sans squelette (`heros-guerrier.fbx`) s'il entre.
        public static List<string> FautesDesDependances(IEnumerable<string> dependances, string nom, IReadOnlyList<string> ennemis, string veilleuse, string arme)
        {
            var liste = dependances.Distinct().ToList();
            var fautes = new List<string>();
            var nommes = new[] { nom }.Concat(ennemis).Concat(new[] { veilleuse }).ToList();
            var dossiers = nommes.Select(d => ImportDesModeles.DOSSIER + "/" + d + "/").ToList();
            var permis = new HashSet<string> { CorpsDuHerosAuBuild.CHEMIN, CorpsDesEnnemisAuBuild.CHEMIN, CorpsDeLaVeilleuseAuBuild.CHEMIN, ControleDesModeles.CHEMIN_DES_REGLAGES };
            if (arme != null) permis.UnionWith(DependancesDeLArme(arme));
            foreach (var d in liste.Where(d => d.StartsWith(ImportDesModeles.DOSSIER + "/") && !d.EndsWith(".cs")).OrderBy(d => d, System.StringComparer.Ordinal))
                if (!permis.Contains(d) && !dossiers.Any(d.StartsWith))
                    fautes.Add("« " + d + " » entre dans le build sans être d'un dossier nommé (" + string.Join(", ", nommes) + ")");
            var exiges = new List<string> { CorpsDuHerosAuBuild.CHEMIN, CorpsDesEnnemisAuBuild.CHEMIN, CorpsDeLaVeilleuseAuBuild.CHEMIN, ControleDesModeles.CHEMIN_DES_REGLAGES };
            if (arme != null) exiges.Add(arme);
            foreach (var d in nommes)
            {
                exiges.Add(CorpsDuHerosAuBuild.CheminDuCorps(d));
                exiges.Add(CorpsDuHerosAuBuild.CheminDuCalage(d));
            }
            exiges.Add(CorpsDuHerosAuBuild.CheminDuGeste(veilleuse, CalageDesGestes.REPOS));
            foreach (var d in exiges)
                if (!liste.Contains(d)) fautes.Add("« " + d + " » n'entre pas dans le build");
            var manquants = CalageDesGestes.GESTES_DU_HEROS.Where(g => !liste.Contains(CorpsDuHerosAuBuild.CheminDuGeste(nom, g))).ToList();
            if (manquants.Count > 0) fautes.Add("les gestes du héros n'entrent pas tous dans le build, il manque : " + string.Join(", ", manquants));
            foreach (var d in ennemis)
            {
                var manquantsDeLEnnemi = CalageDesGestes.GESTES_D_UN_ENNEMI.Where(g => !liste.Contains(CorpsDuHerosAuBuild.CheminDuGeste(d, g))).ToList();
                if (manquantsDeLEnnemi.Count > 0) fautes.Add("les gestes de « " + d + " » n'entrent pas tous dans le build, il manque : " + string.Join(", ", manquantsDeLEnnemi));
            }
            if (liste.Contains(HEROS_ACTUEL)) fautes.Add("« " + HEROS_ACTUEL + " », le modèle du Studio sans squelette, entre dans le build");
            return fautes;
        }

        // Les dossiers d'ennemis que nomment les réglages des modèles livrés, dans leur ordre.
        public static List<string> DossiersDesEnnemis() =>
            ControleDesModeles.Reglages().ennemis.Where(e => e != null && !string.IsNullOrWhiteSpace(e.dossier)).Select(e => e.dossier).ToList();

        // Les dépendances du build : celles des scènes du build et de chaque asset rangé sous un dossier `Resources`.
        static List<string> DependancesDuBuild()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToList();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build : le contrôle ne prouve rien");
            var ressources = AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/") && p.Contains("/Resources/") && !AssetDatabase.IsValidFolder(p));
            return AssetDatabase.GetDependencies(scenes.Concat(ressources).ToArray(), true).ToList();
        }

        // Le chemin de l'arme que le corps du héros du build tient comme une pièce à part ; nul s'il tient la sienne.
        static string ArmeTenueDuBuild()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDuHeros>(CorpsDuHerosAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDuHerosAuBuild.CHEMIN + " ne se charge pas");
            return corps.arme != null ? AssetDatabase.GetAssetPath(corps.arme) : null;
        }

        // L'arme `arme` et ses dépendances, hors code.
        static List<string> DependancesDeLArme(string arme) =>
            AssetDatabase.GetDependencies(arme, true).Where(d => !d.EndsWith(".cs")).Append(arme).Distinct().ToList();

        // Le build emporte le dossier que nomme `heros`, ceux que nomme `ennemis` et celui que nomme `veilleuse`, entiers, et
        // rien d'autre de `Modeles/` : ni le témoin, ni le modèle du Studio sans squelette. Un héros, un ennemi ou une
        // veilleuse nommés sans un de leurs gestes, ou un build qui emporterait le témoin, est vu. Le corps du héros qui
        // ne tient rien dans sa main droite fait entrer la pièce qu'il tient, et seulement elle ; un corps qui tient sa
        // lame fait entrer la lame d'essai pour rien : c'est vu aussi.
        [Test]
        public void LeBuildEmporteLesDossiersNommesEtRienDAutre()
        {
            string nom = ControleDesModeles.NomDuHeros();
            var ennemis = DossiersDesEnnemis();
            Assert.That(ennemis, Is.EquivalentTo(new[] { NOM_DU_PILLARD_DE_MESHY, ARCHER, PORTE_BOUCLIER }), "les réglages des modèles ne nomment pas le pillard de Meshy, l'archer et le porte-bouclier d'essai");
            string veilleuse = ControleDesModeles.Reglages().veilleuse;
            string arme = ArmeTenueDuBuild();
            var dependances = DependancesDuBuild();
            Assert.That(dependances, Is.Not.Empty);
            var fautes = FautesDesDependances(dependances, nom, ennemis, veilleuse, arme);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            // Un héros qui n'est pas le corps d'essai n'emporte rien du dossier du corps d'essai.
            if (nom != NOM_D_ESSAI)
                Assert.That(dependances.Where(d => d.StartsWith(DOSSIER_D_ESSAI + "/")), Is.Empty, "le build emporte le corps d'essai, que les réglages ne nomment pas");

            // L'arme tenue entre dans le build, exigée : retirée, elle est nommée.
            if (arme != null)
                Assert.That(FautesDesDependances(dependances.Where(d => d != arme), nom, ennemis, veilleuse, arme), Is.EqualTo(new[] { "« " + arme + " » n'entre pas dans le build" }));
            // Sans l'arme tenue du build, la lame d'essai donnée comme arme manque, nommée (retirée du build si elle y entre).
            var sansArme = arme == null ? dependances : dependances.Except(DependancesDeLArme(arme)).ToList();
            string lame = ControleDesModeles.CHEMIN_DE_LA_LAME_D_ESSAI;
            Assert.That(FautesDesDependances(sansArme, nom, ennemis, veilleuse, lame), Is.EqualTo(new[] { "« " + lame + " » n'entre pas dans le build" }));
            // Sans arme tenue, la lame d'essai qui entre dans le build est refusée.
            var avecLaLame = FautesDesDependances(sansArme.Append(lame), nom, ennemis, veilleuse, null);
            Assert.That(avecLaLame, Has.Count.EqualTo(1).And.Some.Contains(lame).And.Some.Contains("entre dans le build sans être d'un dossier nommé"), string.Join("\n", avecLaLame));

            var sansParade = dependances.Where(d => d != CorpsDuHerosAuBuild.CheminDuGeste(nom, "parade")).ToList();
            Assert.That(sansParade.Count, Is.LessThan(dependances.Count), "la parade n'est pas dans le build : l'essai ne prouve rien");
            Assert.That(FautesDesDependances(sansParade, nom, ennemis, veilleuse, arme), Is.EqualTo(new[] { "les gestes du héros n'entrent pas tous dans le build, il manque : parade" }));

            var avecLeTemoin = dependances.Append(CORPS_DU_TEMOIN).ToList();
            Assert.That(FautesDesDependances(avecLeTemoin, nom, ennemis, veilleuse, arme), Has.Count.EqualTo(1).And.Some.Contains(CORPS_DU_TEMOIN));
            Assert.That(FautesDesDependances(dependances.Append(HEROS_ACTUEL), nom, ennemis, veilleuse, arme), Has.Count.EqualTo(1).And.Some.Contains("sans squelette"));
            Assert.That(FautesDesDependances(dependances, nom, new string[0], veilleuse, arme), Has.Some.Contains(DOSSIER_DU_PILLARD_DE_MESHY + "/"), "un dossier d'ennemi qui entre sans être nommé passe");

            // Le build emporte la veilleuse de la halte entière : son corps, son repos et son calage, et l'asset qui la porte.
            string repos = CorpsDuHerosAuBuild.CheminDuGeste(veilleuse, CalageDesGestes.REPOS);
            foreach (var fichier in new[] { CorpsDuHerosAuBuild.CheminDuCorps(veilleuse), repos, CorpsDuHerosAuBuild.CheminDuCalage(veilleuse), CorpsDeLaVeilleuseAuBuild.CHEMIN })
                Assert.That(dependances, Does.Contain(fichier), fichier + " n'entre pas dans le build");
            Assert.That(FautesDesDependances(dependances.Where(d => d != repos), nom, ennemis, veilleuse, arme), Is.EqualTo(new[] { "« " + repos + " » n'entre pas dans le build" }));
            Assert.That(FautesDesDependances(dependances, nom, ennemis, "autre-veilleuse", arme), Has.Some.Contains(CorpsDuHerosAuBuild.CheminDuCorps(veilleuse)), "la veilleuse qui entre sans être nommée passe");
        }

        // ---- Les gestes d'un héros ----

        [Test]
        public void LesReglagesNommentLeHerosLivre()
        {
            Assert.That(ControleDesModeles.NomDuHeros(), Is.EqualTo(HEROS_LIVRE));
        }

        [Test]
        public void LeHerosNommeEstAccepte()
        {
            var verdict = ControleDesModeles.ControlerLeDossier(DossierDuHeros);
            Assert.That(verdict.Ligne, Is.EqualTo(NomDuHeros + " : accepté"));
        }

        // Le corps que le build porte vient du dossier que les réglages nomment : son nom, son corps, ses neuf gestes et son
        // calage, chacun de son fichier, et il est sans faute. Un corps resté sur un autre dossier, privé d'un geste ou de
        // son calage, est vu.
        [Test]
        public void LeCorpsDuHerosSuitLeDossierNomme()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDuHeros>(CorpsDuHerosAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDuHerosAuBuild.CHEMIN + " ne se charge pas");
            string nom = NomDuHeros;
            var ecarts = CorpsDuHerosAuBuild.Ecarts(corps, nom);
            Assert.That(ecarts, Is.Empty, "le corps du héros ne porte pas le dossier nommé :\n" + string.Join("\n", ecarts));
            Assert.That(corps.nom, Is.EqualTo(nom));
            Assert.That(corps.gestes.Select(g => g.geste), Is.EqualTo(CalageDesGestes.GESTES_DU_HEROS), "le corps du héros ne porte pas ses neuf gestes dans l'ordre de la règle");
            Assert.That(AssetDatabase.GetAssetPath(corps.corps), Is.EqualTo(CorpsDuHeros));
            Assert.That(AssetDatabase.GetAssetPath(corps.calage), Is.EqualTo(CalageDuHeros));
            Assert.That(corps.Fautes(), Is.Empty, string.Join("\n", corps.Fautes()));

            // L'arme tenue : celle que le jeu pose au corps nommé, nulle s'il tient la sienne.
            var attendue = ControleDesModeles.ArmeAPoser(AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuHeros));
            Assert.That(corps.arme == attendue, Is.True, "le corps du héros ne porte pas l'arme que le jeu pose au corps nommé");

            var resteSurLeTemoin = CorpsDuHerosAuBuild.Ecarts(corps, "temoin");
            Assert.That(resteSurLeTemoin, Has.Some.Contains("« temoin »"), "un corps resté sur un autre dossier passe :\n" + string.Join("\n", resteSurLeTemoin));
            // Le nom, le corps, chaque geste, le calage, et l'arme quand elle diffère : le témoin ne tient rien, il lui faut la
            // pièce du héros, que le corps nommé porte ou non.
            var duTemoin = ControleDesModeles.ArmeAPoser(AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN));
            Assert.That(duTemoin, Is.Not.Null, "le témoin ne reçoit aucune pièce : l'essai ne prouve rien");
            bool armeEnEcart = corps.arme != duTemoin;
            Assert.That(resteSurLeTemoin, Has.Count.EqualTo(CalageDesGestes.GESTES_DU_HEROS.Length + 3 + (armeEnEcart ? 1 : 0)), string.Join("\n", resteSurLeTemoin));
            Assert.That(resteSurLeTemoin.Any(e => e.StartsWith("l'arme tenue vient de")), Is.EqualTo(armeEnEcart), string.Join("\n", resteSurLeTemoin));
            Assert.That(CorpsDuHerosAuBuild.Ecarts(null, nom), Has.Count.EqualTo(1));

            var copie = Object.Instantiate(corps);
            try
            {
                copie.gestes = copie.gestes.Where(g => g.geste != "parade").ToList();
                Assert.That(copie.Fautes(), Has.Some.EqualTo("il manque les gestes du héros : parade"), string.Join("\n", copie.Fautes()));
                var sansParade = CorpsDuHerosAuBuild.Ecarts(copie, nom);
                Assert.That(sansParade, Has.Count.EqualTo(1).And.Some.StartsWith("« parade »"), string.Join("\n", sansParade));
                // Une arme à l'envers de ce que le corps doit porter est vue, seule : la lame d'essai s'il ne doit rien
                // porter, rien s'il doit porter la pièce.
                copie.gestes = corps.gestes.ToList();
                copie.arme = attendue == null ? LameDEssaiLivree() : null;
                var armeFausse = CorpsDuHerosAuBuild.Ecarts(copie, nom);
                Assert.That(armeFausse, Has.Count.EqualTo(1).And.Some.StartsWith("l'arme tenue vient de"), "une arme à l'envers de celle du corps nommé passe :\n" + string.Join("\n", armeFausse));
                copie.arme = attendue;
                copie.calage = null;
                Assert.That(copie.Fautes(), Has.Some.StartsWith("aucun calage (" + CalageDesGestes.FICHIER_DE_CALAGE + ")"), string.Join("\n", copie.Fautes()));
                copie.nom = " ";
                Assert.That(copie.Fautes(), Has.Some.StartsWith("nom :"), string.Join("\n", copie.Fautes()));
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // Remplir le corps quand il porte déjà le dossier nommé ne réécrit rien : l'asset livré est celui que l'outil
        // rend, et il ne change pas à chaque passage.
        [Test]
        public void RemplirLeCorpsDuHerosNeChangeRienQuandIlSuitLeDossier()
        {
            string fichier = Path.Combine(Application.dataPath, "..", CorpsDuHerosAuBuild.CHEMIN);
            Assert.That(File.Exists(fichier), Is.True, CorpsDuHerosAuBuild.CHEMIN + " est introuvable");
            string avant = File.ReadAllText(fichier);
            var fautes = CorpsDuHerosAuBuild.Remplir();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(File.ReadAllText(fichier), Is.EqualTo(avant), "remplir le corps du héros a réécrit l'asset livré : il n'était pas à jour");
        }

        // Le témoin n'est pas nommé par les réglages : il est accepté sans les gestes ; jugé comme un héros, il serait refusé.
        [Test]
        public void LeTemoinNAPasAPorterLesGestesDUnHeros()
        {
            Assert.That(ControleDesModeles.NomDuHeros(), Is.Not.EqualTo("temoin"));
            Assert.That(ControleDesModeles.ControlerLeDossier(DOSSIER_DU_TEMOIN).Ligne, Is.EqualTo("temoin : accepté"));
            var commeUnHeros = ControleDesModeles.ControlerLeDossier(DOSSIER_DU_TEMOIN, true);
            Assert.That(commeUnHeros.Accepte, Is.False, "le témoin jugé comme un héros passe : le contrôle des gestes ne prouve rien");
            Assert.That(commeUnHeros.raisons, Has.Some.EqualTo("il manque les gestes du héros : " + string.Join(", ", CalageDesGestes.GESTES_DU_HEROS)), commeUnHeros.Ligne);
            Assert.That(commeUnHeros.raisons, Has.Some.Contains(CalageDesGestes.FICHIER_DE_CALAGE), commeUnHeros.Ligne);
        }

        [Test]
        public void ChaqueGesteManquantEstNomme()
        {
            var tous = CalageDesGestes.GESTES_DU_HEROS.Select(g => "brandr@" + g + ".fbx").ToList();
            Assert.That(ControleDesModeles.FautesDesGestes("brandr", tous.Prepend("brandr.fbx")), Is.Empty);
            Assert.That(ControleDesModeles.FautesDesGestes("brandr", tous.Select(f => f.ToUpperInvariant().Replace("BRANDR", "brandr"))), Is.Empty, "un nom en capitales n'est pas reconnu");
            var fautes = ControleDesModeles.FautesDesGestes("brandr", tous.Where(f => f != "brandr@parade.fbx" && f != "brandr@chute.fbx"));
            Assert.That(fautes, Is.EqualTo(new[] { "il manque les gestes du héros : parade, chute" }));
        }

        // Une copie du corps d'essai sous le nom `nom`, sans le geste `sansGeste` (nul : tous) et avec ou sans calage,
        // contrôlée comme un héros puis supprimée.
        static ControleDesModeles.Verdict ControlerUneCopieDuCorpsDEssai(string nom, string sansGeste, bool avecCalage)
        {
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " existe déjà : un essai précédent l'a laissé");
            try
            {
                AssetDatabase.CreateFolder(ImportDesModeles.DOSSIER, nom);
                Assert.That(AssetDatabase.CopyAsset(CORPS_D_ESSAI, dossier + "/" + nom + ".fbx"), Is.True);
                foreach (var geste in CalageDesGestes.GESTES_DU_HEROS.Where(g => g != sansGeste))
                    Assert.That(AssetDatabase.CopyAsset(GesteDEssai(geste), dossier + "/" + nom + "@" + geste + ".fbx"), Is.True, geste);
                Assert.That(AssetDatabase.CopyAsset(DOSSIER_D_ESSAI + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE, dossier + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE), Is.True);
                if (avecCalage)
                    Assert.That(AssetDatabase.CopyAsset(CALAGE_D_ESSAI, dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE), Is.True);
                return ControleDesModeles.ControlerLeDossier(dossier, true);
            }
            finally
            {
                AssetDatabase.DeleteAsset(dossier);
                Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " n'a pas été supprimé");
            }
        }

        [Test]
        public void UneCopieDuCorpsDEssaiSansSaParadeEstRefuseeEtLaParadeEstNommee()
        {
            var verdict = ControlerUneCopieDuCorpsDEssai("essai-sans-parade", "parade", true);
            Assert.That(verdict.Accepte, Is.False, "un héros sans parade passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Is.EqualTo(new[] { "il manque les gestes du héros : parade" }), verdict.Ligne);
        }

        [Test]
        public void UneCopieDuCorpsDEssaiSansCalageEstRefusee()
        {
            var verdict = ControlerUneCopieDuCorpsDEssai("essai-sans-calage", null, false);
            Assert.That(verdict.Accepte, Is.False, "un héros sans calage passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Has.Count.EqualTo(1), verdict.Ligne);
            Assert.That(verdict.raisons[0], Does.StartWith("aucun calage (" + CalageDesGestes.FICHIER_DE_CALAGE + ")"));
        }

        [Test]
        public void LeCalageLivreSeLitEtTient()
        {
            var calage = CalageDesGestes.LireLeCalage(TexteDuCalage());
            Assert.That(calage.fautes, Is.Empty, string.Join("\n", calage.fautes));
            // Le corps d'essai porte les neuf gestes d'un héros et les trois facultatifs : il est le banc du chemin.
            Assert.That(calage.gestes.Keys, Is.EquivalentTo(CalageDesGestes.GESTES_DU_HEROS.Concat(CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS)));
            Assert.That(calage.gestes["repos"].boucle && calage.gestes["course"].boucle, Is.True);
            Assert.That(calage.gestes["course"].cycle, Is.EqualTo(3.5f).Within(1e-5f));
            var attaque = calage.gestes["attaque"];
            Assert.That((attaque.repere, attaque.debut, attaque.fin), Is.EqualTo((CalageDesGestes.COUP, 0.08f, 0.18f)));
            var parade = calage.gestes["parade"];
            Assert.That((parade.repere, parade.debut, parade.fin), Is.EqualTo((CalageDesGestes.GARDE, 0.06f, 0.4f)));
            // Chaque geste facultatif dit le coup de sa fenêtre des réglages du héros, sans « depuis ».
            foreach (var (geste, debut, fin) in new[] { ("attaque-2", 0.06f, 0.14f), ("attaque-3", 0.12f, 0.22f), ("coup-de-dash", 0.04f, 0.12f) })
            {
                var g = calage.gestes[geste];
                Assert.That((g.boucle, g.repere, g.instant, g.debut, g.fin, g.depart), Is.EqualTo((false, CalageDesGestes.COUP, false, debut, fin, false)), geste);
            }
            var fautes = CalageDesGestes.FautesDuCalage(calage, DureesDEssai());
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            // Avec les trois animations facultatives, leurs lignes sont jugées, et tiennent ; le corps les joue toutes.
            var toutes = DureesDEssai();
            foreach (var geste in CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS)
            {
                var clip = ControleDesModeles.AnimationDe(GesteDEssai(geste));
                Assert.That(clip, Is.Not.Null, GesteDEssai(geste) + " n'a pas d'animation");
                toutes[geste] = clip.length;
            }
            var avecLesFacultatifs = CalageDesGestes.FautesDuCalage(calage, toutes);
            Assert.That(avecLesFacultatifs, Is.Empty, string.Join("\n", avecLesFacultatifs));
            Assert.That(CalageDesGestes.GestesJouables(calage, toutes), Is.EquivalentTo(CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS));
        }

        // Une ligne du calage livré remplacée par une autre : la faute attendue est vue, seule.
        [TestCase("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,08 0,5", "le coup de « attaque » (0,08 s à 0,5 s) sort de son animation (0 à 0,4 s)")]
        [TestCase("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,18 0,08", "le coup de « attaque » (0,18 s à 0,08 s) : la fin ne vient pas après le début")]
        [TestCase("parade : une fois ; garde 0,06 0,40", "parade : une fois ; garde -0,1 0,40", "la garde de « parade » (-0,1 s à 0,4 s) sort de son animation (0 à 0,65 s)")]
        [TestCase("parade : une fois ; garde 0,06 0,40", "parade : une fois", "le calage ne dit pas la garde de « parade »")]
        [TestCase("ultime : une fois ; coup 0,20 0,32", "ultime : une fois ; garde 0,20 0,32", "le calage ne dit pas le coup de « ultime »")]
        [TestCase("dash : une fois", "dash : une fois ; coup 0,02 0,1", "« dash » n'a pas de repère, le calage lui donne « coup »")]
        [TestCase("repos : boucle", "repos : une fois", "« repos » doit boucler, le calage dit « une fois »")]
        [TestCase("chute : une fois", "chute : boucle", "« chute » ne boucle pas, le calage dit « boucle »")]
        [TestCase("course : boucle ; cycle 3,5 m", "course : boucle", "le calage ne dit pas les mètres que « course » parcourt en un cycle")]
        [TestCase("coup-recu : une fois", "", "le calage ne dit rien de « coup-recu »")]
        [TestCase("coup-recu : une fois", "coup-recu : de temps en temps", "le calage de « coup-recu » ne dit ni « boucle » ni « une fois » : « de temps en temps »")]
        [TestCase("dash : une fois", "dash : une fois ; vite", "le calage de « dash » a une partie illisible : « vite »")]
        [TestCase("dash : une fois", "dash : une fois\ndash : une fois", "le calage dit deux fois « dash »")]
        [TestCase("dash : une fois", "dash : une fois ; depuis 0,02", "« dash » n'a pas d'élan à caler, le calage lui donne « depuis »")]
        [TestCase("dash : une fois", "dash : une fois ; portion 0,2 0,1", "la portion de « dash » (0,2 s à 0,1 s) : la fin ne vient pas après le début")]
        [TestCase("coup-recu : une fois", "coup-recu : une fois ; portion -0,1 0,1", "la portion de « coup-recu » (-0,1 s à 0,1 s) sort de son animation (0 à 0,2 s)")]
        [TestCase("dash : une fois", "dash : une fois ; portion 0 0,1 ; portion 0 0,2", "le calage de « dash » a une partie illisible : « portion 0 0,2 »")]
        [TestCase("chute : une fois", "chute : une fois ; portion 0 0,1", "« chute » ne se joue pas d'un seul tenant, le calage lui donne « portion »")]
        [TestCase("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,08 0,18 ; portion 0 0,3", "« attaque » ne se joue pas d'un seul tenant, le calage lui donne « portion »")]
        [TestCase("parade : une fois ; garde 0,06 0,40", "parade : une fois ; garde 0,06 0,40 ; depuis 0,02", "« parade » n'a pas d'élan à caler, le calage lui donne « depuis »")]
        [TestCase("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,08 0,18 ; depuis 0,1", "l'élan de « attaque » part de 0,1 s : il faut entre 0 et le début de son coup (0,08 s)")]
        [TestCase("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,08 0,18 ; depuis -0,1", "l'élan de « attaque » part de -0,1 s : il faut entre 0 et le début de son coup (0,08 s)")]
        [TestCase("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,08 0,18 ; depuis 0,02 ; depuis 0,03", "le calage de « attaque » a une partie illisible : « depuis 0,03 »")]
        public void UnCalageFauxEstVu(string ligne, string remplacee, string faute)
        {
            string texte = TexteDuCalage();
            Assert.That(texte.Split('\n').Select(l => l.TrimEnd('\r')), Does.Contain(ligne), "le calage livré n'a pas la ligne « " + ligne + " » : l'essai ne prouve rien");
            string faux = string.Join("\n", texte.Split('\n').Select(l => l.TrimEnd('\r') == ligne ? remplacee : l));
            var fautes = CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(faux), DureesDEssai());
            Assert.That(fautes, Is.EqualTo(new[] { faute }), string.Join("\n", fautes));
        }

        // Un coup qui dit d'où part son élan : le départ se lit, le calage tient, et la mesure l'écrit comme elle l'a lu.
        [Test]
        public void UnDepartDitSeLitTientEtSEcrit()
        {
            string texte = TexteDuCalage();
            const string LIGNE = "attaque : une fois ; coup 0,08 0,18";
            Assert.That(texte.Split('\n').Select(l => l.TrimEnd('\r')), Does.Contain(LIGNE), "le calage livré n'a pas la ligne de l'attaque : l'essai ne prouve rien");
            var sans = CalageDesGestes.LireLeCalage(texte).gestes["attaque"];
            Assert.That((sans.depart, sans.DepartDeLElan), Is.EqualTo((false, 0f)), "un coup qui ne dit pas son départ part d'ailleurs que du début de l'animation");

            string avec = string.Join("\n", texte.Split('\n').Select(l => l.TrimEnd('\r') == LIGNE ? LIGNE + " ; depuis 0,02" : l));
            var calage = CalageDesGestes.LireLeCalage(avec);
            var attaque = calage.gestes["attaque"];
            Assert.That((attaque.depart, attaque.depuis, attaque.DepartDeLElan), Is.EqualTo((true, 0.02f, 0.02f)));
            var fautes = CalageDesGestes.FautesDuCalage(calage, DureesDEssai());
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            string ecrit = MesureDuCalage.Texte(CalageDesGestes.HEROS, calage.gestes);
            Assert.That(ecrit.Split('\n'), Does.Contain(LIGNE + " ; depuis 0,02"), ecrit);
            Assert.That(CalageDesGestes.LireLeCalage(ecrit).gestes["attaque"].DepartDeLElan, Is.EqualTo(0.02f), "le départ écrit ne se relit pas");
        }

        // ---- Les gestes facultatifs ----

        // Le geste qui joue chaque coup : le geste facultatif de son rang, ou du coup de dash, quand le corps le joue ;
        // `attaque` sinon, et toujours pour le premier coup.
        [Test]
        public void ChaqueCoupJoueSonGesteQuandLeCorpsLeJoue()
        {
            var tous = CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS;
            Assert.That(tous, Is.EqualTo(new[] { "attaque-2", "attaque-3", "coup-de-dash" }));
            Assert.That(CalageDesGestes.GesteDuCoup(0, false, tous), Is.EqualTo("attaque"));
            Assert.That(CalageDesGestes.GesteDuCoup(1, false, tous), Is.EqualTo("attaque-2"));
            Assert.That(CalageDesGestes.GesteDuCoup(2, false, tous), Is.EqualTo("attaque-3"));
            Assert.That(CalageDesGestes.GesteDuCoup(0, true, tous), Is.EqualTo("coup-de-dash"));
            Assert.That(CalageDesGestes.GesteDuCoup(3, false, tous), Is.EqualTo("attaque"), "un rang au-delà de la suite joue un geste facultatif");
            foreach (var (rang, duDash) in new[] { (0, false), (1, false), (2, false), (0, true) })
            {
                Assert.That(CalageDesGestes.GesteDuCoup(rang, duDash, new string[0]), Is.EqualTo("attaque"), "un corps sans geste facultatif ne joue pas « attaque »");
                Assert.That(CalageDesGestes.GesteDuCoup(rang, duDash, null), Is.EqualTo("attaque"));
            }
            Assert.That(CalageDesGestes.GesteDuCoup(2, false, new[] { "attaque-2" }), Is.EqualTo("attaque"), "un geste que le corps ne joue pas est joué");
        }

        // Le calage livré du corps d'essai, sans aucune ligne de geste facultatif.
        static string CalageSansFacultatifs() =>
            string.Join("\n", TexteDuCalage().Split('\n').Where(l => !CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS.Any(g => l.TrimStart().StartsWith(g + " :"))));

        // Un geste facultatif absent n'est pas une faute, et sa ligne de calage n'est pas lue ; présent, il se cale comme
        // l'attaque, et chaque faute le nomme ; il n'est jouable que si son animation est là et que son coup est dit.
        [Test]
        public void UnGesteFacultatifSeJugeSeulementQuandIlEstLa()
        {
            string neuf = CalageSansFacultatifs();
            var durees = DureesDEssai();
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(neuf), durees), Is.Empty, "un héros sans geste facultatif est refusé");
            Assert.That(CalageDesGestes.FacultatifsPresents(CalageDesGestes.HEROS, durees), Is.Empty);

            // Une ligne fausse d'un geste absent n'est pas lue.
            string ligneSeule = neuf + "\nattaque-3 : boucle\n";
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(ligneSeule), durees), Is.Empty, "la ligne d'un geste facultatif absent est jugée");

            // Présent, sans ligne, puis avec des lignes fausses : chaque faute le nomme.
            var avec = new Dictionary<string, float>(durees) { ["attaque-3"] = 0.5f };
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(neuf), avec), Is.EqualTo(new[] { "le calage ne dit rien de « attaque-3 »" }));
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(ligneSeule), avec),
                Is.EqualTo(new[] { "« attaque-3 » ne boucle pas, le calage dit « boucle »", "le calage ne dit pas le coup de « attaque-3 »" }));
            string horsDeLAnimation = neuf + "\nattaque-3 : une fois ; coup 0,1 0,6\n";
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(horsDeLAnimation), avec),
                Is.EqualTo(new[] { "le coup de « attaque-3 » (0,1 s à 0,6 s) sort de son animation (0 à 0,5 s)" }));
            string depuisTard = neuf + "\nattaque-3 : une fois ; coup 0,1 0,2 ; depuis 0,15\n";
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(depuisTard), avec),
                Is.EqualTo(new[] { "l'élan de « attaque-3 » part de 0,15 s : il faut entre 0 et le début de son coup (0,1 s)" }));

            // Bien calé, il tient, et il est jouable ; sans son animation, il ne l'est pas.
            string bon = neuf + "\nattaque-3 : une fois ; coup 0,1 0,2 ; depuis 0,05\n";
            var calage = CalageDesGestes.LireLeCalage(bon);
            Assert.That(CalageDesGestes.FautesDuCalage(calage, avec), Is.Empty);
            Assert.That(CalageDesGestes.GestesJouables(calage, avec), Is.EquivalentTo(new[] { "attaque-3" }));
            Assert.That(CalageDesGestes.GestesJouables(calage, durees), Is.Empty, "un geste sans animation est jouable");
            Assert.That(CalageDesGestes.GestesJouables(CalageDesGestes.LireLeCalage(ligneSeule), avec), Is.Empty, "un geste dont le coup n'est pas dit est jouable");
        }

        // L'élan de chaque coup est jugé sur le geste qui le joue : un troisième coup armé par `attaque-3` trop vite est
        // refusé et nommé, et sans ce geste, le même coup est jugé sur `attaque`.
        [Test]
        public void LElanDUnGesteFacultatifSeJugeSurSonCoup()
        {
            var r = ReglagesDuHerosLivres();
            float plafond = ControleDesModeles.Reglages().vitesseMaximaleDeLElan;
            var jouables = new[] { "attaque-3" };
            Assert.That(CalageDesGestes.ElansDuHeros(r, jouables).Select(e => e.geste), Is.EqualTo(new[] { "attaque", "attaque", "attaque-3", "attaque", "speciale", "ultime" }));
            float elan = AttaqueDuHeros.DeLaSuite(r, 2).elan;
            Assert.That(CalageDesGestes.CoupDuGeste(r, "attaque-3")?.elan, Is.EqualTo(elan));
            Assert.That(CalageDesGestes.CoupDuGeste(r, "coup-de-dash")?.duDash, Is.True);
            Assert.That(CalageDesGestes.CoupDuGeste(r, "attaque"), Is.Null, "le premier coup est un geste facultatif");

            // Un début de coup à quatre fois ce que le plafond permet depuis 0.
            string debut = Nombre(4 * plafond * elan);
            string trop = CalageSansFacultatifs() + "\nattaque-3 : une fois ; coup " + debut + " " + Nombre(4 * plafond * elan + 0.1f) + "\n";
            var calage = CalageDesGestes.LireLeCalage(trop);
            var fautes = CalageDesGestes.FautesDeLElan(calage, r, plafond, jouables);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("« attaque-3 », le coup 3 de la suite : "));
            Assert.That(CalageDesGestes.FautesDeLElan(calage, r, plafond), Is.Empty, "sans le geste, le troisième coup n'est pas jugé sur « attaque »");
        }

        // ---- L'élan sous son plafond ----

        // L'élan de chaque coup du corps d'essai, avec les durées livrées, tient sous la vitesse maximale livrée. Le plafond
        // tient au bord : à la vitesse du plus rapide des élans, rien n'est refusé ; juste en dessous, seul ce coup l'est,
        // nommé. Un élan raccourci sans départ est refusé et nommé ; un départ plus tard le ramène sous le plafond. Un calage
        // absent ou qui ne dit aucun coup, ou des réglages absents, ne prouvent rien.
        [Test]
        public void LElanDeChaqueCoupTientSousSonPlafond()
        {
            var calage = CalageDesGestes.LireLeCalage(TexteDuCalage());
            var r = ReglagesDuHerosLivres();
            float plafond = ControleDesModeles.Reglages().vitesseMaximaleDeLElan;
            Assert.That(plafond, Is.EqualTo(2.5f));
            var elans = CalageDesGestes.ElansDuHeros(r);
            Assert.That(elans.Select(e => e.coup), Is.EqualTo(new[] { "le coup 1 de la suite", "le coup 2 de la suite", "le coup 3 de la suite", "le coup de dash", "la spéciale", "l'ultime" }));
            var livrees = CalageDesGestes.FautesDeLElan(calage, r, plafond);
            Assert.That(livrees, Is.Empty, string.Join("\n", livrees));

            // Le plus rapide des élans livrés : le coup de dash du corps d'essai (0,08 s d'animation en 0,04 s, deux fois).
            var vitesses = elans.Select(e => (e.coup, v: CalageDesGestes.VitesseDeLElan(calage.gestes[e.geste].DepartDeLElan, calage.gestes[e.geste].debut, e.duree))).ToList();
            var plusRapide = vitesses.OrderByDescending(x => x.v).First();
            TestContext.WriteLine(string.Join("\n", vitesses.Select(x => x.coup + " : " + x.v + " fois")));
            Assert.That(plusRapide.coup, Is.EqualTo("le coup de dash"));
            Assert.That(CalageDesGestes.FautesDeLElan(calage, r, plusRapide.v), Is.Empty, "au bord du plafond, un élan est refusé");
            var sousLeBord = CalageDesGestes.FautesDeLElan(calage, r, plusRapide.v * 0.95f);
            Assert.That(sousLeBord, Has.Count.EqualTo(1), string.Join("\n", sousLeBord));
            Assert.That(sousLeBord[0], Does.StartWith("« attaque », le coup de dash : "));

            var court = Object.Instantiate(r);
            try
            {
                court.coupDeDash.elan = 0.01f;
                var fautes = CalageDesGestes.FautesDeLElan(calage, court, plafond);
                Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
                Assert.That(fautes[0], Does.StartWith("« attaque », le coup de dash : l'élan joue l'animation de 0 s à 0,08 s en 0,01 s, à 8 fois sa vitesse"));
                string texte = TexteDuCalage().Replace("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,08 0,18 ; depuis 0,06");
                Assert.That(CalageDesGestes.FautesDeLElan(CalageDesGestes.LireLeCalage(texte), court, plafond), Is.Empty, "un départ plus tard ne ramène pas l'élan sous le plafond");
                court.coupDeDash.elan = 0;
                Assert.That(CalageDesGestes.FautesDeLElan(calage, court, plafond), Has.Count.EqualTo(1).And.Some.Contains("une infinité de fois"), "un élan nul qui a de l'animation à jouer passe");
            }
            finally
            {
                Object.DestroyImmediate(court);
            }

            Assert.That(CalageDesGestes.FautesDeLElan(null, r, plafond), Has.Count.EqualTo(1));
            Assert.That(CalageDesGestes.FautesDeLElan(calage, null, plafond), Has.Count.EqualTo(1));
            Assert.That(CalageDesGestes.FautesDeLElan(CalageDesGestes.LireLeCalage(""), r, plafond), Has.Count.EqualTo(1).And.Some.Contains("aucun geste"), "un calage qui ne dit aucun coup passe");
        }

        [Test]
        public void SansCalageLeHerosEstRefuse()
        {
            var fautes = CalageDesGestes.FautesDuCalage(null, DureesDEssai());
            Assert.That(fautes, Has.Count.EqualTo(1).And.Some.Contains(CalageDesGestes.FICHIER_DE_CALAGE));
            var vide = CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(""), DureesDEssai());
            Assert.That(vide, Has.Count.EqualTo(CalageDesGestes.GESTES_DU_HEROS.Length), "un calage vide ne nomme pas chaque geste :\n" + string.Join("\n", vide));
        }

        // ---- Les gestes joués d'un seul tenant ----

        // Une portion dite au dash se lit, tient, s'écrit comme elle a été lue et borne ce que le geste joue ; sans elle, le
        // geste joue son animation entière. Le coup reçu d'un ennemi peut dire la sienne, son annonce non.
        [Test]
        public void UnePortionSeLitTientEtSEcrit()
        {
            string texte = TexteDuCalage();
            const string LIGNE = "dash : une fois";
            Assert.That(texte.Split('\n').Select(l => l.TrimEnd('\r')), Does.Contain(LIGNE), "le calage livré n'a pas la ligne du dash : l'essai ne prouve rien");
            var durees = DureesDEssai();
            var sans = CalageDesGestes.LireLeCalage(texte);
            Assert.That(sans.gestes["dash"].portion, Is.False, "un geste qui ne dit pas de portion en a une");
            Assert.That(CalageDesGestes.PortionDe(sans, "dash", durees["dash"]), Is.EqualTo((0d, (double)durees["dash"])), "sans portion, le dash ne joue pas son animation entière");

            string avec = string.Join("\n", texte.Split('\n').Select(l => l.TrimEnd('\r') == LIGNE ? LIGNE + " ; portion 0,05 0,15" : l));
            var calage = CalageDesGestes.LireLeCalage(avec);
            var dash = calage.gestes["dash"];
            Assert.That((dash.portion, dash.debutDeLaPortion, dash.finDeLaPortion), Is.EqualTo((true, 0.05f, 0.15f)));
            var fautes = CalageDesGestes.FautesDuCalage(calage, durees);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            var (debut, fin) = CalageDesGestes.PortionDe(calage, "dash", durees["dash"]);
            Assert.That(debut, Is.EqualTo(0.05).Within(1e-6));
            Assert.That(fin, Is.EqualTo(0.15).Within(1e-6));
            Assert.That(CalageDesGestes.PortionDe(calage, "dash", 0.1).fin, Is.EqualTo(0.1).Within(1e-6), "une portion n'est pas bornée à son animation");
            string ecrit = MesureDuCalage.Texte(CalageDesGestes.HEROS, calage.gestes);
            Assert.That(ecrit.Split('\n'), Does.Contain(LIGNE + " ; portion 0,05 0,15"), ecrit);
            Assert.That(CalageDesGestes.LireLeCalage(ecrit).gestes["dash"].finDeLaPortion, Is.EqualTo(0.15f), "la portion écrite ne se relit pas");

            string ennemi = CALAGE_D_UN_ENNEMI.Replace("coup-recu : une fois", "coup-recu : une fois ; portion 0,05 0,15");
            Assert.That(ennemi, Is.Not.EqualTo(CALAGE_D_UN_ENNEMI), "le calage d'un ennemi n'a pas changé : l'essai ne prouve rien");
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(ennemi), DUREES_D_UN_ENNEMI, CalageDesGestes.ENNEMI), Is.Empty, "le coup reçu d'un ennemi ne peut pas dire sa portion");
            string annonce = CALAGE_D_UN_ENNEMI.Replace("annonce : une fois ; coup 0,9", "annonce : une fois ; coup 0,9 ; portion 0 0,5");
            Assert.That(CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(annonce), DUREES_D_UN_ENNEMI, CalageDesGestes.ENNEMI),
                Is.EqualTo(new[] { "« annonce » ne se joue pas d'un seul tenant, le calage lui donne « portion »" }));
        }

        // Le calage du héros nommé privé de ses portions : le dash joue tout son clip en `dureeDuDash` et le coup reçu tout le
        // sien en `dureeDuCoupRecu`, au-delà de `vitesseMaximaleDUnGeste`, et chacun est refusé, nommé, sa vitesse dite. Une
        // portion de la longueur que le plafond permet ramène chacun dessous. Les durées viennent des clips et des réglages.
        [Test]
        public void UnGesteDuHerosNommeJoueEntierEnSaDureeDeJeuEstTropVif()
        {
            var r = ReglagesDuHerosLivres();
            var modeles = ControleDesModeles.Reglages();
            float plafond = modeles.vitesseMaximaleDUnGeste;
            var durees = ClipsDuHeros().Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value.length);
            var dureesDeJeu = CalageDesGestes.DureesDeJeuDuHeros(r, modeles);
            Assert.That(dureesDeJeu.Keys, Is.EquivalentTo(new[] { "dash", "coup-recu" }));
            Assert.That(durees.ContainsKey("dash") && durees.ContainsKey("coup-recu"), Is.True, "le héros nommé n'a pas l'animation du dash ou du coup reçu");

            string sans = string.Join("\n", TexteDuCalageDuHeros().Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.TrimEnd('\r'), @"\s*;\s*portion\s+\S+\s+\S+", "")));
            var calage = CalageDesGestes.LireLeCalage(sans);
            Assert.That(calage.gestes.Values.Any(g => g.portion), Is.False, "une « portion » reste : l'essai ne prouve rien");
            var fautes = CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, durees, dureesDeJeu, plafond);
            TestContext.Out.WriteLine(string.Join("\n", fautes));
            foreach (var paire in dureesDeJeu)
            {
                float vitesse = durees[paire.Key] / paire.Value;
                Assert.That(vitesse, Is.GreaterThan(plafond), "« " + paire.Key + " » entier tient sous le plafond : l'essai ne prouve rien");
                string attendu = paire.Key + " : " + CalageDesGestes.Secondes(durees[paire.Key]) + " joués en " + CalageDesGestes.Secondes(paire.Value) + ", "
                    + vitesse.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " fois sa vitesse";
                Assert.That(fautes, Has.Some.StartsWith(attendu), string.Join("\n", fautes));
            }
            Assert.That(fautes, Has.Count.EqualTo(dureesDeJeu.Count), string.Join("\n", fautes));

            // Chaque geste reçoit la plus longue portion que le plafond permet, au millième inférieur : plus rien n'est refusé.
            foreach (var paire in dureesDeJeu)
            {
                var g = calage.gestes[paire.Key];
                g.portion = true;
                g.debutDeLaPortion = 0;
                g.finDeLaPortion = Mathf.Min(durees[paire.Key], Mathf.Floor(plafond * paire.Value * 1000 - 1e-3f) / 1000);
            }
            var avec = CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, durees, dureesDeJeu, plafond);
            Assert.That(avec, Is.Empty, string.Join("\n", avec));
            Assert.That(CalageDesGestes.FautesDuCalage(calage, durees), Is.Empty, "une portion sous le plafond fait refuser le calage");
        }

        // Rien à juger est une faute : un calage absent, aucune animation, aucune durée de jeu. Le coup reçu d'un ennemi se
        // juge sur `dureeDuCoupRecuDUnEnnemi`.
        [Test]
        public void UneVitesseDUnGesteSansRienAJugerEchoue()
        {
            var modeles = ControleDesModeles.Reglages();
            float plafond = modeles.vitesseMaximaleDUnGeste;
            var calage = CalageDesGestes.LireLeCalage(CALAGE_D_UN_ENNEMI);
            var deJeu = CalageDesGestes.DureesDeJeuDUnEnnemi(modeles);
            Assert.That(deJeu, Is.EqualTo(new Dictionary<string, float> { ["coup-recu"] = modeles.dureeDuCoupRecuDUnEnnemi }));
            Assert.That(CalageDesGestes.FautesDeLaVitesseDUnGeste(null, DUREES_D_UN_ENNEMI, deJeu, plafond), Has.Count.EqualTo(1));
            Assert.That(CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, new Dictionary<string, float>(), deJeu, plafond), Has.Count.EqualTo(1).And.Some.Contains("aucun geste"));
            Assert.That(CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, DUREES_D_UN_ENNEMI, new Dictionary<string, float>(), plafond), Has.Count.EqualTo(1).And.Some.Contains("aucun geste"));
            Assert.That(CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, DUREES_D_UN_ENNEMI, deJeu, plafond), Is.Empty, "un coup reçu sous le plafond est refusé");
            var vif = new Dictionary<string, float>(DUREES_D_UN_ENNEMI) { ["coup-recu"] = plafond * deJeu["coup-recu"] * 1.1f };
            Assert.That(CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, vif, deJeu, plafond), Has.Count.EqualTo(1).And.Some.StartsWith("coup-recu : "));
        }

        // La fenêtre d'une portion se mesure sur des suites fabriquées : le dash prend celle où le bassin parcourt le plus de
        // chemin, le coup reçu celle centrée sur son recul le plus vif, bornée à la suite ; écrite au millième, elle ne dure
        // jamais plus que ce que le plafond permet ; une animation qui tient entière sous le plafond n'en reçoit pas.
        [Test]
        public void LaPortionSeMesureSurLaFenetreVoulue()
        {
            const int IPS = 60;
            Assert.That(MesureDuCalage.ImagesDeLaPortion(0.14, 2.5f, IPS), Is.EqualTo(21));
            Assert.That(MesureDuCalage.ImagesDeLaPortion(0, 2.5f, IPS), Is.EqualTo(0));

            // Un bassin immobile qui bondit de 1 m par image entre les images 40 et 50.
            var bond = Enumerable.Range(0, 101).Select(i => new Vector3(0, 0, Mathf.Clamp(i - 40, 0, 10))).ToList();
            Assert.That(MesureDuCalage.FenetreLaPlusVive(bond, 10), Is.EqualTo(40));
            Assert.That(MesureDuCalage.FenetreLaPlusVive(bond, 100), Is.EqualTo(-1), "une fenêtre aussi longue que la suite est mesurée");

            // Un bassin qui recule (contre le regard +z) le plus vite à l'image 30, puis avance plus vite encore : le recul
            // compte, pas la vitesse.
            var pas = Enumerable.Range(0, 101).Select(i => i == 30 ? -0.5f : i == 70 ? 2f : i < 30 ? -0.01f : 0f).ToList();
            var recul = new List<Vector3> { Vector3.zero };
            for (int i = 1; i <= 100; i++) recul.Add(recul[i - 1] + new Vector3(0, 0, pas[i]));
            Assert.That(MesureDuCalage.FenetreDuRecul(recul, Vector3.forward, 20), Is.EqualTo(20), "la fenêtre n'est pas centrée sur le recul");
            Assert.That(MesureDuCalage.FenetreDuRecul(recul, Vector3.forward, 80), Is.EqualTo(0), "la fenêtre n'est pas bornée au début de la suite");
            Assert.That(MesureDuCalage.FenetreDuRecul(recul.AsEnumerable().Reverse().ToList(), Vector3.back, 80), Is.EqualTo(20), "la fenêtre n'est pas bornée à la fin de la suite");
            // Sans recul, sur l'image la plus vive.
            Assert.That(MesureDuCalage.FenetreDuRecul(bond, Vector3.back * -1, 10), Is.EqualTo(36));

            // Écrite au millième, dans le plafond : 21 images à 60 par seconde, jouées en 0,14 s.
            var lecture = new MesureDuCalage.Lecture { duree = 100f / IPS, ips = IPS, bassin = bond };
            var dash = new CalageDesGestes.CalageDUnGeste { geste = "dash" };
            Assert.That(MesureDuCalage.MesurerLaPortion(dash, lecture, 0.14, 2.5f), Is.True);
            Assert.That(dash.portion, Is.True);
            Assert.That(dash.finDeLaPortion - dash.debutDeLaPortion, Is.LessThanOrEqualTo(2.5f * 0.14f + 1e-6f));
            Assert.That(dash.debutDeLaPortion, Is.LessThanOrEqualTo(40f / IPS + 1e-3f), "la portion du dash manque le début du bond");
            Assert.That(dash.finDeLaPortion, Is.GreaterThanOrEqualTo(50f / IPS - 1e-3f), "la portion du dash manque la fin du bond");
            Assert.That(CalageDesGestes.FautesDeLaVitesseDUnGeste(new CalageDesGestes.Calage { gestes = { ["dash"] = dash } },
                new Dictionary<string, float> { ["dash"] = lecture.duree }, new Dictionary<string, float> { ["dash"] = 0.14f }, 2.5f), Is.Empty);

            // Tenue entière sous le plafond : aucune portion.
            var court = new CalageDesGestes.CalageDUnGeste { geste = "dash" };
            Assert.That(MesureDuCalage.MesurerLaPortion(court, lecture, 1, 2.5f), Is.False);
            Assert.That(court.portion, Is.False);
        }

        // Le contrôle juge la vitesse des gestes d'un seul tenant : une copie de Brandr dont le calage a perdu la portion du
        // dash est refusée, et chaque raison nomme le dash.
        [Test]
        public void UneCopieDuHerosSansLaPortionDuDashEstRefuseeEtLeDashEstNomme()
        {
            string nom = "brandr-sans-portion";
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            string texte = TexteDuCalageDuHeros();
            Assert.That(CalageDesGestes.LireLeCalage(texte).gestes["dash"].portion, Is.True, "le calage livré du héros ne dit pas la portion du dash : l'essai ne prouve rien");
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " existe déjà : un essai précédent l'a laissé");
            try
            {
                AssetDatabase.CreateFolder(ImportDesModeles.DOSSIER, nom);
                Assert.That(AssetDatabase.CopyAsset(CorpsDuHeros, dossier + "/" + nom + ".fbx"), Is.True);
                foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
                    Assert.That(AssetDatabase.CopyAsset(GesteDuHeros(geste), dossier + "/" + nom + "@" + geste + ".fbx"), Is.True, geste);
                Assert.That(AssetDatabase.CopyAsset(DossierDuHeros + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE, dossier + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE), Is.True);
                string sans = string.Join("\n", texte.Split('\n').Select(l => l.TrimStart().StartsWith("dash :")
                    ? System.Text.RegularExpressions.Regex.Replace(l.TrimEnd('\r'), @"\s*;\s*portion\s+\S+\s+\S+", "") : l.TrimEnd('\r')));
                Assert.That(sans, Is.Not.EqualTo(texte.Replace("\r", "")), "la portion du dash n'a pas été retirée : l'essai ne prouve rien");
                string calage = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
                File.WriteAllText(CheminSurLeDisque(calage), sans);
                AssetDatabase.ImportAsset(calage);
                var verdict = ControleDesModeles.ControlerLeDossier(dossier, CalageDesGestes.HEROS);
                TestContext.Out.WriteLine(verdict.Ligne + "\n" + string.Join("\n", verdict.raisons));
                Assert.That(verdict.Accepte, Is.False, "un héros dont le dash joue son clip entier en 0,14 s passe : " + verdict.Ligne);
                Assert.That(verdict.raisons, Has.All.StartsWith("dash : "), string.Join("\n", verdict.raisons));
            }
            finally
            {
                AssetDatabase.DeleteAsset(dossier);
                Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " n'a pas été supprimé");
            }
        }

        // ---- L'arme au repère du coup ----

        // Les animations livrées du corps d'essai, par geste.
        static Dictionary<string, AnimationClip> ClipsDEssai() =>
            CalageDesGestes.GESTES_DU_HEROS.ToDictionary(g => g, g => ControleDesModeles.AnimationDe(GesteDEssai(g)));

        // Les animations livrées du héros nommé, par geste.
        static Dictionary<string, AnimationClip> ClipsDuHeros() =>
            CalageDesGestes.GESTES_DU_HEROS.ToDictionary(g => g, g => ControleDesModeles.AnimationDe(GesteDuHeros(g)));

        static ReglagesDuHeros ReglagesDuHerosLivres()
        {
            var r = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(ControleDesModeles.CHEMIN_DES_REGLAGES_DU_HEROS);
            Assert.That(r, Is.Not.Null, ControleDesModeles.CHEMIN_DES_REGLAGES_DU_HEROS + " ne se charge pas");
            return r;
        }

        // Au début du coup de chacun des trois coups du héros nommé, avec la pièce que le jeu lui pose s'il ne tient rien,
        // l'arme est devant le corps, et la lame de l'attaque et de la spéciale pointe dans la part de disque du coup ;
        // l'ultime touche tout autour, et la note le dit.
        [Test]
        public void AuDebutDeChaqueCoupDuHerosNommeLArmeEstDevantLeCorps()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuHeros);
            Assert.That(corps, Is.Not.Null, CorpsDuHeros + " ne se charge pas");
            var notes = new List<string>();
            var fautes = ControleDesModeles.FautesDeLArme(corps, ClipsDuHeros(), CalageDesGestes.LireLeCalage(TexteDuCalageDuHeros()), CalageDesGestes.HEROS,
                ReglagesDuHerosLivres(), notes, ControleDesModeles.ArmeAPoser(corps), ControleDesModeles.Reglages());
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(notes, Is.EqualTo(new[] { "« ultime » touche tout autour du héros : la direction de la lame au début de son coup est sans objet" }));
            var verdict = ControleDesModeles.ControlerLeDossier(DossierDuHeros);
            Assert.That(verdict.notes, Is.EqualTo(notes), "le verdict du héros nommé ne dit pas la règle sans objet");
        }

        // Le coup de l'attaque calé sur son élan, quand la lame est encore armée derrière lui : l'arme derrière le corps et
        // la lame hors de la part de disque sont vues, chacune nommée.
        [Test]
        public void UnCoupCaleQuandLaLameEstArmeeDerriereEstRefuse()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_D_ESSAI);
            string faux = TexteDuCalage().Replace("attaque : une fois ; coup 0,08 0,18", "attaque : une fois ; coup 0,05 0,18");
            Assert.That(faux, Is.Not.EqualTo(TexteDuCalage()), "le calage livré n'a pas la ligne de l'attaque : l'essai ne prouve rien");
            var fautes = ControleDesModeles.FautesDeLArme(corps, ClipsDEssai(), CalageDesGestes.LireLeCalage(faux), CalageDesGestes.HEROS, ReglagesDuHerosLivres());
            Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
            Assert.That(fautes, Has.Some.StartsWith("« attaque » : au repère du coup (0,05 s), l'arme est derrière le corps"));
            Assert.That(fautes.Any(f => f.StartsWith("« attaque » : au repère du coup (0,05 s), la lame pointe à") && f.EndsWith("le coup touche à 60° de part et d'autre")), Is.True, string.Join("\n", fautes));
        }

        // Une ligne du calage du héros nommé, pour le geste `geste`, et son calage lu.
        static (string ligne, CalageDesGestes.CalageDUnGeste cale) LigneDuHeros(string geste)
        {
            string texte = TexteDuCalageDuHeros();
            string ligne = texte.Split('\n').Select(l => l.TrimEnd('\r')).FirstOrDefault(l => l.StartsWith(geste + " :"));
            Assert.That(ligne, Is.Not.Null, "le calage du héros nommé n'a pas de ligne pour « " + geste + " »");
            return (ligne, CalageDesGestes.LireLeCalage(texte).gestes[geste]);
        }

        static string Nombre(float x) => x.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',');

        // Le calage du héros nommé privé de ses « depuis » : les élans des coups partiraient du début de leur animation, et
        // ceux qui iraient alors au-delà de la vitesse maximale sont refusés, chacun nommé.
        [Test]
        public void LeCalageDuHerosPriveDeSesDepuisEstRefuseEtNomme()
        {
            var (ligne, attaque) = LigneDuHeros("attaque");
            Assert.That(attaque.depart, Is.True, "l'attaque du héros nommé ne dit pas d'où part son élan : l'essai ne prouve rien");
            var heros = ReglagesDuHerosLivres();
            float plafond = ControleDesModeles.Reglages().vitesseMaximaleDeLElan;
            var livre = CalageDesGestes.LireLeCalage(TexteDuCalageDuHeros());
            Assert.That(CalageDesGestes.FautesDeLElan(livre, heros, plafond), Is.Empty);

            string sans = string.Join("\n", TexteDuCalageDuHeros().Split('\n').Select(l => System.Text.RegularExpressions.Regex.Replace(l.TrimEnd('\r'), @"\s*;\s*depuis\s+\S+", "")));
            Assert.That(CalageDesGestes.LireLeCalage(sans).gestes.Values.Any(g => g.depart), Is.False, "un « depuis » reste : l'essai ne prouve rien");
            var fautes = CalageDesGestes.FautesDeLElan(CalageDesGestes.LireLeCalage(sans), heros, plafond);
            Assert.That(fautes, Has.Some.StartsWith("« attaque », le coup de dash : "), string.Join("\n", fautes));
            Assert.That(fautes.All(f => f.StartsWith("« attaque »") || f.StartsWith("« speciale »") || f.StartsWith("« ultime »")), Is.True, string.Join("\n", fautes));
        }

        // Le coup de l'attaque du héros nommé calé au départ de son élan, quand la lame est encore armée : l'arme derrière le
        // corps ou la lame hors de la part de disque est vue.
        [Test]
        public void UnCoupDuHerosCaleSurSonElanEstVu()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuHeros);
            var (ligne, attaque) = LigneDuHeros("attaque");
            Assert.That(attaque.DepartDeLElan, Is.LessThan(attaque.debut));
            string faux = TexteDuCalageDuHeros().Replace(ligne, "attaque : une fois ; coup " + Nombre(attaque.DepartDeLElan) + " " + Nombre(attaque.fin));
            Assert.That(faux, Is.Not.EqualTo(TexteDuCalageDuHeros()));
            var fautes = ControleDesModeles.FautesDeLArme(corps, ClipsDuHeros(), CalageDesGestes.LireLeCalage(faux), CalageDesGestes.HEROS, ReglagesDuHerosLivres(),
                null, ControleDesModeles.ArmeAPoser(corps), ControleDesModeles.Reglages());
            Assert.That(fautes, Has.Some.StartsWith("« attaque » : au repère du coup (" + CalageDesGestes.Secondes(attaque.DepartDeLElan) + "), "), string.Join("\n", fautes));
        }

        // ---- Les gestes facultatifs du contrôle et du corps au build ----

        // Les trois gestes facultatifs du corps d'essai sont sans faute : le corps que son dossier donne les porte tous, et
        // les joue. Brandr n'en porte aucun : son corps est celui des neuf gestes.
        [Test]
        public void LeCorpsDEssaiPorteSesTroisGestesFacultatifsEtBrandrAucun()
        {
            var fautes = ControleDesModeles.FautesDesGestesFacultatifs(DOSSIER_D_ESSAI);
            Assert.That(fautes.Keys, Is.EqualTo(CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS));
            foreach (var paire in fautes) Assert.That(paire.Value, Is.Empty, paire.Key + " :\n" + string.Join("\n", paire.Value));
            Assert.That(ControleDesModeles.ControlerLeDossier(DOSSIER_D_ESSAI, true).Ligne, Is.EqualTo(NOM_D_ESSAI + " : accepté"));

            var ecartes = new List<string>();
            var essai = CorpsDuHerosAuBuild.CorpsDuDossier(NOM_D_ESSAI, ecartes);
            try
            {
                Assert.That(ecartes, Is.Empty, string.Join("\n", ecartes));
                Assert.That(essai.gestes.Select(g => g.geste), Is.EqualTo(CalageDesGestes.GESTES_DU_HEROS.Concat(CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS)));
                Assert.That(essai.Fautes(), Is.Empty, string.Join("\n", essai.Fautes()));
                Assert.That(essai.GestesJouables(), Is.EquivalentTo(CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS));
                Assert.That(CorpsDuHerosAuBuild.FautesDuJeu(essai, ControleDesModeles.Reglages()), Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(essai);
            }

            Assert.That(ControleDesModeles.FautesDesGestesFacultatifs(DossierDuHeros), Is.Empty, "le héros livré porte un geste facultatif");
            var brandr = CorpsDuHerosAuBuild.CorpsDuDossier(NomDuHeros);
            try
            {
                Assert.That(brandr.gestes.Select(g => g.geste), Is.EqualTo(CalageDesGestes.GESTES_DU_HEROS));
            }
            finally
            {
                Object.DestroyImmediate(brandr);
            }
        }

        // Une copie du corps d'essai sous le nom `nom`, avec ses neuf gestes, ses trois gestes facultatifs si `avecLesFacultatifs`,
        // sa provenance et son calage passé par `calage` ; `essai` reçoit le chemin du dossier, puis la copie est supprimée.
        static void AvecUneCopieDuCorpsDEssai(string nom, bool avecLesFacultatifs, System.Func<string, string> calage, System.Action<string> essai)
        {
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " existe déjà : un essai précédent l'a laissé");
            try
            {
                AssetDatabase.CreateFolder(ImportDesModeles.DOSSIER, nom);
                Assert.That(AssetDatabase.CopyAsset(CORPS_D_ESSAI, dossier + "/" + nom + ".fbx"), Is.True);
                var gestes = avecLesFacultatifs ? CalageDesGestes.GESTES_DU_HEROS.Concat(CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS) : CalageDesGestes.GESTES_DU_HEROS;
                foreach (var geste in gestes)
                    Assert.That(AssetDatabase.CopyAsset(GesteDEssai(geste), dossier + "/" + nom + "@" + geste + ".fbx"), Is.True, geste);
                Assert.That(AssetDatabase.CopyAsset(DOSSIER_D_ESSAI + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE, dossier + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE), Is.True);
                string chemin = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
                File.WriteAllText(Path.Combine(Application.dataPath, "..", chemin), calage(TexteDuCalage()), new System.Text.UTF8Encoding(false));
                AssetDatabase.ImportAsset(chemin, ImportAssetOptions.ForceSynchronousImport);
                essai(dossier);
            }
            finally
            {
                AssetDatabase.DeleteAsset(dossier);
                Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " n'a pas été supprimé");
            }
        }

        // Un héros sans ses trois gestes facultatifs est accepté : leur absence n'est pas une faute, même quand son calage
        // en dit les lignes.
        [Test]
        public void UneCopieDuCorpsDEssaiSansSesGestesFacultatifsEstAcceptee()
        {
            AvecUneCopieDuCorpsDEssai("essai-sans-facultatifs", false, t => t, dossier =>
            {
                Assert.That(ControleDesModeles.ControlerLeDossier(dossier, true).Ligne, Is.EqualTo("essai-sans-facultatifs : accepté"));
                Assert.That(ControleDesModeles.FautesDesGestesFacultatifs(dossier), Is.Empty);
            });
        }

        // La ligne du troisième coup, telle que le corps d'essai la livre.
        const string LIGNE_DU_COUP_LOURD = "attaque-3 : une fois ; coup 0,12 0,22";

        // Une copie du corps d'essai dont `attaque-3` est fautif (`ligne` remplace la sienne) : le dossier jugé comme un héros
        // est refusé, chaque faute nommant `attaque-3`, et `faute` est parmi elles ; le corps que le build composerait de
        // ce dossier écarte `attaque-3`, le dit, reste sans faute, et le troisième coup y joue `attaque` quand le deuxième
        // joue `attaque-2`.
        static void UnCoupLourdFautifEstRefuseEtLeBuildGardeLAttaque(string nom, string ligne, string faute)
        {
            AvecUneCopieDuCorpsDEssai(nom, true, t =>
            {
                Assert.That(t.Split('\n').Select(l => l.TrimEnd('\r')), Does.Contain(LIGNE_DU_COUP_LOURD), "le calage livré n'a pas la ligne du coup lourd : l'essai ne prouve rien");
                return string.Join("\n", t.Split('\n').Select(l => l.TrimEnd('\r') == LIGNE_DU_COUP_LOURD ? ligne : l));
            }, dossier =>
            {
                var verdict = ControleDesModeles.ControlerLeDossier(dossier, true);
                Assert.That(verdict.Accepte, Is.False, "un coup lourd fautif passe : " + verdict.Ligne);
                Assert.That(verdict.raisons.All(r => r.Contains("« attaque-3 »")), Is.True, verdict.Ligne);
                Assert.That(verdict.raisons, Has.Some.StartsWith(faute), verdict.Ligne);

                var ecartes = new List<string>();
                var corps = CorpsDuHerosAuBuild.CorpsDuDossier(nom, ecartes);
                try
                {
                    Assert.That(ecartes, Has.Count.EqualTo(1).And.Some.StartsWith("« attaque-3 » est écarté, le coup qu'il joue garde « attaque » : "), string.Join("\n", ecartes));
                    Assert.That(corps.Animation("attaque-3"), Is.Null, "le corps du build porte le geste fautif");
                    Assert.That(corps.Fautes(), Is.Empty, string.Join("\n", corps.Fautes()));
                    Assert.That(CorpsDuHerosAuBuild.FautesDuJeu(corps, ControleDesModeles.Reglages()), Is.Empty);
                    Assert.That(corps.GestesJouables(), Is.EquivalentTo(new[] { "attaque-2", "coup-de-dash" }));
                    using (var banc = new BancDuHeros(false, null, null, corps))
                    {
                        const float DT = 1f / 60;
                        var joues = new Dictionary<int, string>();
                        Assert.That(banc.Image(DT, ActionDuHeros.Attaque), Is.True);
                        for (int i = 0; i < 5000 && joues.Count < 3; i++)
                        {
                            var a = banc.Automate;
                            if (a.Etat == EtatDuHeros.Coup && !joues.ContainsKey(a.AttaqueEnCours.rang)) joues[a.AttaqueEnCours.rang] = banc.Animation.Geste;
                            bool enchaine = a.Etat == EtatDuHeros.Recuperation && a.AttaqueEnCours.rang < 2;
                            Assert.That(banc.Image(DT, enchaine ? ActionDuHeros.Attaque : (ActionDuHeros?)null), Is.True);
                        }
                        Assert.That(joues, Is.EquivalentTo(new Dictionary<int, string> { [0] = "attaque", [1] = "attaque-2", [2] = "attaque" }));
                    }
                }
                finally
                {
                    Object.DestroyImmediate(corps);
                }
            });
        }

        // Le coup lourd calé si tard que son élan joue l'animation au-delà de la vitesse maximale : refusé, nommé.
        [Test]
        public void UnCoupLourdDontLElanVaTropViteEstRefuseEtLeBuildGardeLAttaque()
        {
            UnCoupLourdFautifEstRefuseEtLeBuildGardeLAttaque("essai-elan-trop-vif", "attaque-3 : une fois ; coup 0,4 0,45",
                "« attaque-3 », le coup 3 de la suite : l'élan joue l'animation de 0 s à 0,4 s");
        }

        // Le coup lourd calé pendant son élan, la lame encore levée derrière lui : la lame hors de la part de disque, nommée.
        [Test]
        public void UnCoupLourdDontLaLameEstHorsDuCoupEstRefuseEtLeBuildGardeLAttaque()
        {
            UnCoupLourdFautifEstRefuseEtLeBuildGardeLAttaque("essai-lame-hors-du-coup", "attaque-3 : une fois ; coup 0,08 0,22",
                "« attaque-3 » : au repère du coup (0,08 s), la lame pointe à");
        }

        // L'intégration d'une copie du héros livré à laquelle on ajoute un geste facultatif (son attaque recopiée en
        // `attaque-2`) écrit la ligne de ce geste en fin de calage, mesurée sur la lame tenue, et ne change aucune ligne déjà
        // là ; la copie, jugée comme un héros, est acceptée ; rejouée, l'intégration ne réécrit rien.
        [Test]
        public void LIntegrationAjouteLaLigneDUnGesteFacultatifSansToucherAuxAutres()
        {
            const string NOM = "heros-plus-revers";
            string dossier = ImportDesModeles.DOSSIER + "/" + NOM;
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " existe déjà : un essai précédent l'a laissé");
            try
            {
                AssetDatabase.CreateFolder(ImportDesModeles.DOSSIER, NOM);
                Assert.That(AssetDatabase.CopyAsset(CorpsDuHeros, dossier + "/" + NOM + ".fbx"), Is.True);
                foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
                    Assert.That(AssetDatabase.CopyAsset(GesteDuHeros(geste), dossier + "/" + NOM + "@" + geste + ".fbx"), Is.True, geste);
                Assert.That(AssetDatabase.CopyAsset(GesteDuHeros("attaque"), dossier + "/" + NOM + "@attaque-2.fbx"), Is.True);
                Assert.That(AssetDatabase.CopyAsset(DossierDuHeros + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE, dossier + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE), Is.True);
                Assert.That(AssetDatabase.CopyAsset(CalageDuHeros, dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE), Is.True);

                string fichier = Path.Combine(Application.dataPath, "..", dossier, CalageDesGestes.FICHIER_DE_CALAGE);
                string avant = File.ReadAllText(fichier);
                string fait = MesureDuCalage.EcrireLeCalage(dossier);
                Assert.That(fait, Is.EqualTo("calage déjà là, gardé ; mesuré et ajouté : attaque-2"));
                string apres = File.ReadAllText(fichier);
                Assert.That(apres.StartsWith(avant.TrimEnd('\n')), Is.True, "une ligne déjà là a changé :\n" + apres);
                var ajoutees = apres.Substring(avant.TrimEnd('\n').Length).Split('\n').Where(l => l.Trim().Length > 0).ToList();
                TestContext.WriteLine(string.Join("\n", ajoutees));
                Assert.That(ajoutees, Has.Count.EqualTo(1).And.Some.StartsWith("attaque-2 : une fois ; coup "), string.Join("\n", ajoutees));
                var avantLu = CalageDesGestes.LireLeCalage(avant);
                var apresLu = CalageDesGestes.LireLeCalage(apres);
                Assert.That(apresLu.fautes, Is.Empty, string.Join("\n", apresLu.fautes));
                foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
                    Assert.That(MesureDuCalage.Ligne(apresLu.gestes[geste]), Is.EqualTo(MesureDuCalage.Ligne(avantLu.gestes[geste])), geste);

                var verdict = ControleDesModeles.ControlerLeDossier(dossier, true);
                Assert.That(verdict.Accepte, Is.True, verdict.Ligne);

                Assert.That(MesureDuCalage.EcrireLeCalage(dossier), Is.EqualTo("calage déjà là, gardé"));
                Assert.That(File.ReadAllText(fichier), Is.EqualTo(apres), "l'intégration rejouée a réécrit le calage");
            }
            finally
            {
                AssetDatabase.DeleteAsset(dossier);
                Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " n'a pas été supprimé");
            }
        }

        // La pointe de l'arme du corps d'essai est le bout de sa lame, à environ un mètre de la main.
        [Test]
        public void LaPointeDeLArmeEstLeBoutDeLaLame()
        {
            var corps = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_D_ESSAI));
            try
            {
                var main = corps.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.RightHand);
                Assert.That(ControleDesModeles.PointeDeLArme(corps, main, out var pointe), Is.True, "le corps d'essai ne tient rien dans sa main droite");
                float distance = Vector3.Distance(main.TransformPoint(pointe), main.position);
                Assert.That(distance, Is.InRange(0.9f, 1.15f), "la pointe est à " + distance + " m de la main : ce n'est pas le bout de la lame");
                Assert.That(ControleDesModeles.PointeDeLArme(corps, corps.transform, out _), Is.False, "un os sans sommet pesé tient une arme");
            }
            finally
            {
                Object.DestroyImmediate(corps);
            }
        }

        // ---- L'arme tenue comme une pièce à part ----

        static GameObject LameDEssaiLivree()
        {
            var piece = AssetDatabase.LoadAssetAtPath<GameObject>(ControleDesModeles.CHEMIN_DE_LA_LAME_D_ESSAI);
            Assert.That(piece, Is.Not.Null, ControleDesModeles.CHEMIN_DE_LA_LAME_D_ESSAI + " ne se charge pas");
            return piece;
        }

        // Le témoin ne tient rien dans sa main droite : il reçoit la pièce que le jeu pose à un héros (la lame d'essai, tant
        // que le catalogue du Studio n'a pas `arme:lame-de-brandr`), sous l'os de sa main, sans aucune collision, sa pointe
        // à `longueurDeLArme` de sa poignée, quelle que soit l'échelle du corps ; la pointe de l'arme se lit alors sur la
        // pièce. Le corps d'essai, qui tient sa lame, n'en reçoit pas. Une main vide sans pièce est une faute.
        [Test]
        public void LeTemoinQuiNeTientRienPorteLaPieceSansCollisionASaLongueur()
        {
            var piece = LameDEssaiLivree();
            var reglages = ControleDesModeles.Reglages();
            var temoin = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN);
            var essai = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_D_ESSAI);
            Assert.That(ControleDesModeles.TientUneArme(temoin), Is.False, "le témoin tient une arme : l'essai ne prouve rien");
            Assert.That(ControleDesModeles.TientUneArme(essai), Is.True, "le corps d'essai ne tient pas sa lame");
            var brandr = AssetDatabase.LoadAssetAtPath<GameObject>(ImportDesModeles.DOSSIER + "/brandr/brandr.fbx");
            Assert.That(brandr, Is.Not.Null, "le corps de Brandr ne se charge pas");
            Assert.That(ControleDesModeles.TientUneArme(brandr), Is.False, "le corps de Brandr, un seul maillage, tient une arme : sa main serait prise pour une lame");
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            var duStudio = catalogue != null ? catalogue.ModeleObjet(ControleDesModeles.SLOT_DE_LA_LAME) : null;
            Assert.That(ControleDesModeles.ArmeAPoser(temoin), Is.SameAs(duStudio != null ? duStudio : piece));
            Assert.That(ControleDesModeles.ArmeAPoser(essai), Is.Null, "le corps d'essai, qui tient sa lame, reçoit une pièce");

            Assert.That(ControleDesModeles.FautesDeLaMain(temoin, null), Has.Count.EqualTo(1).And.Some.Contains("ne tient aucune arme dans sa main droite"));
            Assert.That(ControleDesModeles.FautesDeLaMain(temoin, piece), Is.Empty);
            Assert.That(ControleDesModeles.FautesDeLaMain(essai, null), Is.Empty);

            foreach (float echelle in new[] { 1f, 1.6f })
            {
                var corps = Object.Instantiate(temoin);
                try
                {
                    corps.transform.localScale = Vector3.one * echelle;
                    var main = ArmeTenue.MainDroite(corps);
                    Assert.That(main, Is.Not.Null, "le témoin n'a pas de main droite");
                    Assert.That(ArmeTenue.PieceDe(main), Is.Null, "le témoin tient une pièce avant qu'on la lui pose");
                    var arme = ArmeTenue.Tenir(corps, piece, reglages);
                    Assert.That(arme, Is.Not.Null);
                    Assert.That(arme.transform.parent, Is.SameAs(main), "la pièce n'est pas sous l'os de la main droite");
                    Assert.That(arme.name, Is.EqualTo(ArmeTenue.NOM));
                    Assert.That(arme.GetComponentsInChildren<Collider>(true), Is.Empty, "la pièce a une collision");
                    Assert.That(ControleDesModeles.FautesDuRendu(arme), Is.Empty, string.Join("\n", ControleDesModeles.FautesDuRendu(arme)));
                    Assert.That(ControleDesModeles.PointeDeLArme(corps, main, out var pointe), Is.True, "la pointe ne se lit pas sur la pièce");
                    float longueur = Vector3.Distance(main.TransformPoint(pointe), arme.transform.position);
                    Assert.That(longueur, Is.EqualTo(reglages.longueurDeLArme).Within(0.01f), "à l'échelle " + echelle + ", la pointe est à " + longueur + " m de la poignée");
                    Assert.That(Vector3.Distance(arme.transform.position, main.position + main.rotation * reglages.priseDeLArme), Is.LessThan(1e-4f), "la poignée n'est pas à sa prise");

                    ArmeTenue.Tenir(corps, piece, reglages);
                    Assert.That(main.Cast<Transform>().Count(t => t.name == ArmeTenue.NOM), Is.EqualTo(1), "la pièce posée deux fois est tenue deux fois");
                }
                finally
                {
                    Object.DestroyImmediate(corps);
                }
            }
        }

        // La lame d'essai posée dans la main du corps d'essai, à l'angle qui la remet où sa propre lame était : l'arme est
        // devant le corps au début de chaque coup, et la lame dans la part de disque. Retournée de 180°, elle est vue
        // derrière le corps.
        [Test]
        public void UnePriseRetourneeEstVueDerriereLeCorps()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_D_ESSAI);
            var calage = CalageDesGestes.LireLeCalage(TexteDuCalage());
            var copie = Object.Instantiate(ControleDesModeles.Reglages());
            try
            {
                var angle = LameDEssai.Extraire().angleDansLaMain;
                copie.angleDeLArme = angle;
                var notes = new List<string>();
                var fautes = ControleDesModeles.FautesDeLArme(corps, ClipsDEssai(), calage, CalageDesGestes.HEROS, ReglagesDuHerosLivres(), notes, LameDEssaiLivree(), copie);
                Assert.That(fautes, Is.Empty, "la lame d'essai remise où était celle du corps d'essai est refusée :\n" + string.Join("\n", fautes));

                copie.angleDeLArme = (Quaternion.Euler(angle) * Quaternion.Euler(0, 180, 0)).eulerAngles;
                var retournee = ControleDesModeles.FautesDeLArme(corps, ClipsDEssai(), calage, CalageDesGestes.HEROS, ReglagesDuHerosLivres(), null, LameDEssaiLivree(), copie);
                Assert.That(retournee, Has.Some.Contains("l'arme est derrière le corps"), "une prise retournée passe :\n" + string.Join("\n", retournee));
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // La lame d'essai livrée est celle que l'outil sort du corps d'essai : le même maillage, la matière du rendu à
        // contours au ton de la lame du corps d'essai, une pièce sans collision.
        [Test]
        public void LaLameDEssaiRejoueeRendLeMemeMaillage()
        {
            var lame = LameDEssai.Extraire();
            try
            {
                var livre = AssetDatabase.LoadAssetAtPath<Mesh>(LameDEssai.CHEMIN_DU_MAILLAGE);
                Assert.That(livre, Is.Not.Null, LameDEssai.CHEMIN_DU_MAILLAGE + " ne se charge pas");
                Assert.That(livre.vertexCount, Is.GreaterThan(0), "la lame livrée n'a aucun sommet");
                Assert.That(livre.vertexCount, Is.EqualTo(lame.maillage.vertexCount));
                Assert.That(livre.triangles, Is.EqualTo(lame.maillage.triangles));
                var a = livre.vertices;
                var b = lame.maillage.vertices;
                for (int i = 0; i < a.Length; i++)
                    Assert.That(Vector3.Distance(a[i], b[i]), Is.LessThan(1e-5f), "le sommet " + i + " a bougé");
                Assert.That(livre.bounds.max.z, Is.GreaterThan(0.8f), "la lame ne suit pas l'axe avant");

                var matiere = AssetDatabase.LoadAssetAtPath<Material>(LameDEssai.CHEMIN_DE_LA_MATIERE);
                Assert.That(matiere, Is.Not.Null);
                Assert.That(matiere.shader.name, Is.EqualTo(RenduAContours.NOM_DU_SHADER));
                var ton = matiere.GetColor("_BaseColor");
                Assert.That(Mathf.Abs(ton.r - lame.ton.r) + Mathf.Abs(ton.g - lame.ton.g) + Mathf.Abs(ton.b - lame.ton.b), Is.LessThan(1e-4f), "la matière n'a pas le ton de la lame du corps d'essai");

                var piece = LameDEssaiLivree();
                Assert.That(piece.GetComponent<MeshFilter>().sharedMesh, Is.SameAs(livre));
                Assert.That(piece.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(matiere));
                Assert.That(piece.GetComponentsInChildren<Collider>(true), Is.Empty, "la lame d'essai a une collision");
            }
            finally
            {
                Object.DestroyImmediate(lame.maillage);
            }
        }

        // Le plafond de la longueur de l'arme tenue ne dépasse pas la portée du premier coup de la suite : la lame ne passe
        // jamais où le coup ne touche pas.
        [Test]
        public void LaLongueurDeLArmeNeDepassePasLaPorteeDuPremierCoup()
        {
            var heros = ReglagesDuHerosLivres();
            Assert.That(ControleDesModeles.FautesDeLaLongueurDeLArme(ControleDesModeles.Reglages(), heros), Is.Empty);
            var copie = Object.Instantiate(ControleDesModeles.Reglages());
            try
            {
                copie.longueurMaximaleDeLArme = AttaqueDuHeros.DeLaSuite(heros, 0).portee + 0.2f;
                var fautes = ControleDesModeles.FautesDeLaLongueurDeLArme(copie, heros);
                Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
                Assert.That(fautes[0], Does.StartWith("longueurMaximaleDeLArme :").And.Contains("portée du premier coup"));
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // Le corps du héros porté par un corps qui ne tient rien : sans pièce, sa main vide est une faute du remplissage, et
        // la commande sortirait 1 en la nommant ; avec la pièce, elle n'en est plus une.
        [Test]
        public void UnCorpsDuHerosSansLameEnMainEstUneFaute()
        {
            var copie = Object.Instantiate(BancDuHeros.CorpsLivre());
            try
            {
                Assert.That(CorpsDuHerosAuBuild.FautesDuJeu(copie, ControleDesModeles.Reglages()), Is.Empty, string.Join("\n", CorpsDuHerosAuBuild.FautesDuJeu(copie, ControleDesModeles.Reglages())));
                copie.corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DU_TEMOIN);
                copie.arme = null;
                var fautes = CorpsDuHerosAuBuild.FautesDuJeu(copie, ControleDesModeles.Reglages());
                Assert.That(fautes, Has.Count.EqualTo(1).And.Some.Contains("ne tient aucune arme dans sa main droite"), string.Join("\n", fautes));
                copie.arme = LameDEssaiLivree();
                Assert.That(CorpsDuHerosAuBuild.FautesDuJeu(copie, ControleDesModeles.Reglages()), Is.Empty);
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // Le texte d'un calage dont la ligne du geste `geste` a perdu sa portion ; `portionPresente` dit si elle y était.
        static string CalageSansLaPortionDe(string texte, string geste, out bool portionPresente)
        {
            var lignes = texte.Split('\n');
            portionPresente = false;
            for (int i = 0; i < lignes.Length; i++)
            {
                if (!lignes[i].StartsWith(geste + " :")) continue;
                var sans = System.Text.RegularExpressions.Regex.Replace(lignes[i], @"\s*;\s*portion\s+\S+\s+\S+", "");
                portionPresente = sans != lignes[i];
                lignes[i] = sans;
            }
            return string.Join("\n", lignes);
        }

        // Le dash du héros sans sa portion joue le clip entier en sa durée de jeu, plus vite que la vitesse maximale d'un
        // geste : le contrôle d'avant le build le dit, le corps livré n'a aucune faute.
        [Test]
        public void UnDashSansPortionEstUneFauteDuCorpsDuHeros()
        {
            var livre = BancDuHeros.CorpsLivre();
            Assert.That(CorpsDuHerosAuBuild.FautesDuJeu(livre, ControleDesModeles.Reglages()), Is.Empty, string.Join("\n", CorpsDuHerosAuBuild.FautesDuJeu(livre, ControleDesModeles.Reglages())));
            var copie = Object.Instantiate(livre);
            TextAsset calage = null;
            try
            {
                string texte = CalageSansLaPortionDe(livre.calage.text, "dash", out bool portionPresente);
                Assert.That(portionPresente, Is.True, "le calage livré n'a pas de portion au dash : l'essai ne prouve rien");
                calage = new TextAsset(texte);
                copie.calage = calage;
                var fautes = CorpsDuHerosAuBuild.FautesDuJeu(copie, ControleDesModeles.Reglages());
                Assert.That(fautes, Has.Some.StartsWith("dash : "), string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(copie);
                if (calage != null) Object.DestroyImmediate(calage);
            }
        }

        // ---- Les gestes d'un ennemi ----

        const string CALAGE_D_UN_ENNEMI = "repos : boucle\nmarche : boucle ; cycle 1,6 m\nannonce : une fois ; coup 0,9\ncoup-recu : une fois\nprojection : une fois\nchute : une fois\netourdi : boucle\n";

        static readonly Dictionary<string, float> DUREES_D_UN_ENNEMI = new Dictionary<string, float>
        {
            { "repos", 2 }, { "marche", 1 }, { "annonce", 1 }, { "coup-recu", 0.2f }, { "projection", 0.8f }, { "chute", 0.6f }, { "etourdi", 1 },
        };

        [Test]
        public void LeCalageDUnEnnemiSeLitEtTient()
        {
            var calage = CalageDesGestes.LireLeCalage(CALAGE_D_UN_ENNEMI);
            Assert.That(calage.fautes, Is.Empty, string.Join("\n", calage.fautes));
            Assert.That(CalageDesGestes.FautesDuCalage(calage, DUREES_D_UN_ENNEMI, CalageDesGestes.ENNEMI), Is.Empty);
            var annonce = calage.gestes["annonce"];
            Assert.That((annonce.repere, annonce.debut, annonce.instant), Is.EqualTo((CalageDesGestes.COUP, 0.9f, true)));
            // Le calage d'un ennemi n'est pas celui d'un héros : jugé comme tel, il est refusé.
            Assert.That(CalageDesGestes.FautesDuCalage(calage, DUREES_D_UN_ENNEMI, CalageDesGestes.HEROS), Is.Not.Empty);
        }

        [TestCase("annonce : une fois ; coup 0,9", "annonce : une fois ; coup 1,2", "le coup de « annonce » (1,2 s) sort de son animation (0 à 1 s)")]
        [TestCase("annonce : une fois ; coup 0,9", "annonce : une fois ; coup 0,2 0,9", "le coup de « annonce » se dit d'un seul instant, le calage lui donne un début et une fin")]
        [TestCase("annonce : une fois ; coup 0,9", "annonce : une fois", "le calage ne dit pas le coup de « annonce »")]
        [TestCase("etourdi : boucle", "etourdi : une fois", "« etourdi » doit boucler, le calage dit « une fois »")]
        [TestCase("projection : une fois", "projection : boucle", "« projection » ne boucle pas, le calage dit « boucle »")]
        [TestCase("marche : boucle ; cycle 1,6 m", "marche : boucle", "le calage ne dit pas les mètres que « marche » parcourt en un cycle")]
        [TestCase("chute : une fois", "chute : une fois ; coup 0,1", "« chute » n'a pas de repère, le calage lui donne « coup »")]
        [TestCase("coup-recu : une fois", "", "le calage ne dit rien de « coup-recu »")]
        [TestCase("annonce : une fois ; coup 0,9", "annonce : une fois ; coup 0,9 ; depuis 0,95", "l'annonce de « annonce » part de 0,95 s : il faut entre 0 et l'instant de son coup (0,9 s)")]
        [TestCase("annonce : une fois ; coup 0,9", "annonce : une fois ; coup 0,9 ; depuis 0,9", "l'annonce de « annonce » part de 0,9 s : il faut entre 0 et l'instant de son coup (0,9 s)")]
        [TestCase("annonce : une fois ; coup 0,9", "annonce : une fois ; coup 0,9 ; depuis -0,1", "l'annonce de « annonce » part de -0,1 s : il faut entre 0 et l'instant de son coup (0,9 s)")]
        [TestCase("marche : boucle ; cycle 1,6 m", "marche : boucle ; cycle 1,6 m ; depuis 0,2", "« marche » n'a pas d'élan à caler, le calage lui donne « depuis »")]
        [TestCase("chute : une fois", "chute : une fois ; depuis 0,1", "« chute » n'a pas d'élan à caler, le calage lui donne « depuis »")]
        public void UnCalageDEnnemiFauxEstVu(string ligne, string remplacee, string faute)
        {
            string faux = string.Join("\n", CALAGE_D_UN_ENNEMI.Split('\n').Select(l => l == ligne ? remplacee : l));
            Assert.That(faux, Is.Not.EqualTo(CALAGE_D_UN_ENNEMI), "la ligne « " + ligne + " » n'est pas dans le calage : l'essai ne prouve rien");
            var fautes = CalageDesGestes.FautesDuCalage(CalageDesGestes.LireLeCalage(faux), DUREES_D_UN_ENNEMI, CalageDesGestes.ENNEMI);
            Assert.That(fautes, Is.EqualTo(new[] { faute }), string.Join("\n", fautes));
        }

        // L'annonce d'un ennemi peut dire d'où elle part : le calage se lit, tient, et rend son départ.
        [Test]
        public void LAnnonceDUnEnnemiPeutDireDOuEllePart()
        {
            string texte = CALAGE_D_UN_ENNEMI.Replace("annonce : une fois ; coup 0,9", "annonce : une fois ; coup 1,517 ; depuis 0,9");
            Assert.That(texte, Is.Not.EqualTo(CALAGE_D_UN_ENNEMI), "la ligne de l'annonce n'est pas dans le calage : l'essai ne prouve rien");
            var calage = CalageDesGestes.LireLeCalage(texte);
            Assert.That(calage.fautes, Is.Empty, string.Join("\n", calage.fautes));
            var durees = new Dictionary<string, float>(DUREES_D_UN_ENNEMI) { ["annonce"] = 1.833f };
            var fautes = CalageDesGestes.FautesDuCalage(calage, durees, CalageDesGestes.ENNEMI);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            var annonce = calage.gestes["annonce"];
            Assert.That((annonce.repere, annonce.instant, annonce.depart), Is.EqualTo((CalageDesGestes.COUP, true, true)));
            Assert.That(annonce.debut, Is.EqualTo(1.517f).Within(1e-6));
            Assert.That(annonce.DepartDeLElan, Is.EqualTo(0.9f).Within(1e-6));
            // Écrit par la mesure, il se relit pareil.
            var relu = CalageDesGestes.LireLeCalage(MesureDuCalage.Ligne(annonce)).gestes["annonce"];
            Assert.That((relu.depart, relu.DepartDeLElan, relu.debut), Is.EqualTo((annonce.depart, annonce.DepartDeLElan, annonce.debut)));
        }

        // La montée de l'annonce, de son départ à l'instant de son coup, en la durée de l'annonce, ne va jamais au-delà du
        // plafond : 1,517 s d'animation en un temps à 120 (0,5 s) va à 3,03 fois sa vitesse, et c'est refusé, l'annonce
        // nommée et sa vitesse dite ; un départ plus tard la ramène sous le plafond, jusqu'au plafond lui-même.
        [Test]
        public void LaMonteeDeLAnnonceTientSousSonPlafond()
        {
            const float plafond = 2.5f;
            var sansDepart = CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,517");
            var fautes = CalageDesGestes.FautesDeLAnnonce(sansDepart, 1, 120, plafond);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("« annonce » : l'annonce joue l'animation de 0 s à 1,517 s en 0,5 s"));
            Assert.That(fautes[0], Does.Contain("à 3,03 fois sa vitesse, au-delà de 2,5 fois"));
            Assert.That(fautes[0], Does.Contain("un « depuis » plus tard"));

            Assert.That(CalageDesGestes.FautesDeLAnnonce(CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,517 ; depuis 0,9"), 1, 120, plafond), Is.Empty);
            // Au plafond, la montée passe ; un centième plus tôt, elle le dépasse.
            Assert.That(CalageDesGestes.FautesDeLAnnonce(CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,517 ; depuis 0,267"), 1, 120, plafond), Is.Empty);
            Assert.That(CalageDesGestes.FautesDeLAnnonce(CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,517 ; depuis 0,257"), 1, 120, plafond), Has.Count.EqualTo(1));
            // La même annonce, plus longue ou plus lente, tient sans départ : la durée vient des temps et du tempo.
            Assert.That(CalageDesGestes.FautesDeLAnnonce(sansDepart, 2, 120, plafond), Is.Empty);
            Assert.That(CalageDesGestes.FautesDeLAnnonce(sansDepart, 1, 50, plafond), Is.Empty);

            // Un tir part avant la frappe : sa montée est plus courte d'autant.
            Assert.That(CalageDesGestes.DureeDeLaMontee(2, 120, 0.5f), Is.EqualTo(0.75).Within(1e-9));
            Assert.That(CalageDesGestes.DureeDeLaMontee(2, 120), Is.EqualTo(1).Within(1e-9));
            var tir = CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,9");
            Assert.That(CalageDesGestes.FautesDeLAnnonce(tir, 2, 120, plafond, 0.5f), Has.Count.EqualTo(1), "un tir qui part un demi-temps avant la frappe n'est pas jugé sur sa montée");
            Assert.That(CalageDesGestes.FautesDeLAnnonce(tir, 2, 120, plafond), Is.Empty);

            // Rien à juger est une faute.
            Assert.That(CalageDesGestes.FautesDeLAnnonce(null, 1, 120, plafond), Is.EqualTo(new[] { "aucun calage : l'annonce ne se juge pas" }));
            Assert.That(CalageDesGestes.FautesDeLAnnonce(CalageDesGestes.LireLeCalage(""), 1, 120, plafond), Has.Count.EqualTo(1).And.Some.Contains("ne dit pas l'instant du coup de « annonce »"));
            Assert.That(CalageDesGestes.FautesDeLAnnonce(sansDepart, 1, 0, plafond), Has.Count.EqualTo(1).And.Some.Contains("n'a ni tempo ni temps d'annonce"));
            Assert.That(CalageDesGestes.FautesDeLAnnonce(sansDepart, 0, 120, plafond), Has.Count.EqualTo(1).And.Some.Contains("n'a ni tempo ni temps d'annonce"));
        }

        // Le contrôle juge l'annonce de chaque dossier d'ennemi nommé avec le catalogue livré et le tempo des combats : chaque
        // dossier livré tient ; le dossier du type contact, calé sans départ sur 1,517 s, est refusé, la faute nommant son
        // type, l'annonce et sa vitesse ; un type que le catalogue ne connaît pas est dit. Le dossier que les réglages
        // nomment pour le contact se juge pour lui sans qu'on le dise ; un dossier qu'ils ne nomment pas (le pillard
        // d'essai) se juge pour le type qu'on lui donne, et pour aucun sans lui.
        [Test]
        public void LeControleJugeLAnnonceDeChaqueDossierDEnnemi()
        {
            var reglages = ControleDesModeles.Reglages();
            var catalogue = ControleDesModeles.CatalogueDesEnnemisLivre();
            double tempo = ControleDesModeles.TempoDesCombats();
            Assert.That(catalogue, Is.Not.Null, "le catalogue des ennemis n'est pas à " + ControleDesModeles.CHEMIN_DU_CATALOGUE_DES_ENNEMIS);
            Assert.That(tempo, Is.GreaterThan(0), "le tempo des combats ne se lit pas");
            Assert.That(reglages.vitesseMaximaleDeLAnnonce, Is.GreaterThanOrEqualTo(1));

            var nommes = reglages.ennemis.Where(e => e != null && !string.IsNullOrWhiteSpace(e.dossier)).Select(e => e.dossier).Distinct().ToList();
            Assert.That(nommes, Is.Not.Empty, "les réglages ne nomment aucun dossier d'ennemi : le contrôle ne prouve rien");
            foreach (var nom in nommes)
            {
                string chemin = Path.Combine(ImportDesModeles.DOSSIER, nom, CalageDesGestes.FICHIER_DE_CALAGE);
                Assert.That(File.Exists(chemin), Is.True, nom + " n'a pas de calage");
                var fautes = ControleDesModeles.FautesDeLAnnonceDuDossier(nom, CalageDesGestes.LireLeCalage(File.ReadAllText(chemin)), reglages, catalogue, tempo);
                Assert.That(fautes, Is.Empty, nom + " :\n" + string.Join("\n", fautes));
            }

            string contact = reglages.DossierDuType(TYPE_DU_PILLARD);
            Assert.That(contact, Is.Not.Null, "les réglages ne nomment pas de dossier pour le type contact");
            var r = catalogue.Trouver(TYPE_DU_PILLARD);
            double montee = CalageDesGestes.DureeDeLaMontee(r.tempsDAnnonce, tempo, r.avanceDuDepart);
            Assert.That(1.517 / montee, Is.GreaterThan(reglages.vitesseMaximaleDeLAnnonce), "1,517 s d'annonce tient dans l'annonce du contact : l'essai ne prouve rien");
            var sansDepart = CalageDesGestes.LireLeCalage("annonce : une fois ; coup 1,517");
            var refuse = ControleDesModeles.FautesDeLAnnonceDuDossier(contact, sansDepart, reglages, catalogue, tempo);
            Assert.That(refuse, Has.Count.EqualTo(1), string.Join("\n", refuse));
            Assert.That(refuse[0], Does.StartWith("contact : « annonce » : l'annonce joue l'animation de 0 s à 1,517 s"));
            Assert.That(refuse[0], Does.Contain(" fois sa vitesse, au-delà de "));

            // Le pillard de Meshy, que les réglages nomment pour le contact, est jugé pour ce type sans qu'on le lui donne.
            Assert.That(contact, Is.EqualTo(NOM_DU_PILLARD_DE_MESHY), "le contact ne mène pas le pillard de Meshy : l'essai ne prouve rien");
            Assert.That(ControleDesModeles.TypesDuDossier(NOM_DU_PILLARD_DE_MESHY, reglages), Is.EqualTo(new[] { TYPE_DU_PILLARD }));

            // Le pillard d'essai, que les réglages ne nomment plus : jugé pour le type donné, rien sans lui.
            Assert.That(reglages.EstLeDossierDUnEnnemi(NOM_DU_PILLARD_D_ESSAI), Is.False, "les réglages nomment le pillard d'essai : cet essai ne prouve plus rien");
            Assert.That(ControleDesModeles.TypesDuDossier(NOM_DU_PILLARD_D_ESSAI, reglages), Is.Empty);
            Assert.That(ControleDesModeles.TypesDuDossier(NOM_DU_PILLARD_D_ESSAI, reglages, TYPE_DU_PILLARD), Is.EqualTo(new[] { TYPE_DU_PILLARD }));
            Assert.That(ControleDesModeles.FautesDeLAnnonceDuDossier(NOM_DU_PILLARD_D_ESSAI, sansDepart, reglages, catalogue, tempo), Is.Empty);
            var donne = ControleDesModeles.FautesDeLAnnonceDuDossier(NOM_DU_PILLARD_D_ESSAI, sansDepart, reglages, catalogue, tempo, TYPE_DU_PILLARD);
            Assert.That(donne, Has.Count.EqualTo(1).And.Some.StartsWith("contact : « annonce » : l'annonce joue l'animation de 0 s à 1,517 s"), string.Join("\n", donne));

            var vide = ScriptableObject.CreateInstance<CatalogueDesEnnemis>();
            try
            {
                var inconnu = ControleDesModeles.FautesDeLAnnonceDuDossier(contact, CalageDesGestes.LireLeCalage("annonce : une fois ; coup 0,1"), reglages, vide, tempo);
                Assert.That(inconnu, Has.Some.StartsWith("contact : le catalogue des ennemis").And.Some.Contains("ne connaît pas ce type"), string.Join("\n", inconnu));
            }
            finally
            {
                Object.DestroyImmediate(vide);
            }
        }

        // ---- Le pillard de Meshy et le départ de son annonce ----

        // Le pillard de Meshy : son nom, son dossier, et le type d'ennemi qui le porte, celui des ennemis de contact, que les
        // réglages lui donnent ; ceux de ses contrôles qui lui donnent son type le jugent comme le contrôle livré.
        const string NOM_DU_PILLARD_DE_MESHY = "pillard";
        const string DOSSIER_DU_PILLARD_DE_MESHY = ImportDesModeles.DOSSIER + "/" + NOM_DU_PILLARD_DE_MESHY;
        const string TYPE_DU_PILLARD = "contact";

        static CalageDesGestes.Calage CalageLivreDuPillard()
        {
            string chemin = DOSSIER_DU_PILLARD_DE_MESHY + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
            Assert.That(File.Exists(chemin), Is.True, "le pillard n'a pas de calage à " + chemin);
            return CalageDesGestes.LireLeCalage(File.ReadAllText(chemin));
        }

        // La montée de l'annonce du type que porte le pillard, au tempo des combats, lue dans les données livrées.
        static (ReglagesDeLEnnemi type, double tempo) AnnonceDuPillard()
        {
            var catalogue = ControleDesModeles.CatalogueDesEnnemisLivre();
            Assert.That(catalogue, Is.Not.Null);
            var r = catalogue.Trouver(TYPE_DU_PILLARD);
            Assert.That(r, Is.Not.Null, "le catalogue ne connaît pas le type « " + TYPE_DU_PILLARD + " »");
            double tempo = ControleDesModeles.TempoDesCombats();
            Assert.That(tempo, Is.GreaterThan(0));
            return (r, tempo);
        }

        // Le calage livré du pillard tient sa montée grâce à son départ ; privé de lui, il est refusé au plafond, l'annonce
        // nommée et sa vitesse dite.
        [Test]
        public void LeCalageDuPillardPriveDeSonDepartEstRefuse()
        {
            var calage = CalageLivreDuPillard();
            var plafond = ControleDesModeles.Reglages().vitesseMaximaleDeLAnnonce;
            var (r, tempo) = AnnonceDuPillard();
            var annonce = calage.gestes["annonce"];
            Assert.That(annonce.depart, Is.True, "le calage livré du pillard ne dit pas d'où part son annonce");
            Assert.That(CalageDesGestes.FautesDeLAnnonce(calage, r.tempsDAnnonce, tempo, plafond, r.avanceDuDepart), Is.Empty);
            double montee = CalageDesGestes.DureeDeLaMontee(r.tempsDAnnonce, tempo, r.avanceDuDepart);
            TestContext.Out.WriteLine("le pillard monte de " + annonce.depuis + " s à " + annonce.debut + " s en " + montee + " s, à " + (annonce.debut - annonce.depuis) / montee + " fois sa vitesse");

            annonce.depart = false;
            annonce.depuis = -1;
            var fautes = CalageDesGestes.FautesDeLAnnonce(calage, r.tempsDAnnonce, tempo, plafond, r.avanceDuDepart);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("« annonce » : l'annonce joue l'animation de 0 s à " + CalageDesGestes.Secondes(annonce.debut)));
            double vitesse = annonce.debut / montee;
            Assert.That(fautes[0], Does.Contain("à " + vitesse.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',') + " fois sa vitesse"));
        }

        // Le pillard de Meshy, contrôlé comme un ennemi pour le type contact, est accepté : ses sept gestes, son calage avec
        // le départ de son annonce jugé sous son plafond, leur mouvement, l'arme de sa main droite devant le corps au repère
        // du coup. Les réglages le nomment pour le contact : sans type donné, il est jugé pour lui, et sa montée est jugée
        // aussi. Le pillard d'essai, que les réglages ne nomment plus, est jugé pour le type qu'on lui donne ; sans type,
        // sa montée n'est pas jugée, et le verdict le dit.
        [Test]
        public void LePillardDeMeshyEstAccepteCommeUnEnnemi()
        {
            var verdict = ControleDesModeles.ControlerLeDossier(DOSSIER_DU_PILLARD_DE_MESHY, CalageDesGestes.ENNEMI, TYPE_DU_PILLARD);
            Assert.That(verdict.raisons, Is.Empty, verdict.Ligne + "\n" + string.Join("\n", verdict.raisons));
            Assert.That(verdict.notes, Has.None.Contains("aucun type d'ennemi ne porte ce dossier"), string.Join("\n", verdict.notes));

            var sansType = ControleDesModeles.ControlerLeDossier(DOSSIER_DU_PILLARD_DE_MESHY, CalageDesGestes.ENNEMI);
            Assert.That(sansType.raisons, Is.Empty, sansType.Ligne + "\n" + string.Join("\n", sansType.raisons));
            Assert.That(sansType.notes, Has.None.Contains("aucun type d'ennemi ne porte ce dossier"), "les réglages nomment le pillard de Meshy : sa montée se juge sans type donné");

            var essai = ControleDesModeles.ControlerLeDossier(DOSSIER_DU_PILLARD_D_ESSAI, CalageDesGestes.ENNEMI, TYPE_DU_PILLARD);
            Assert.That(essai.raisons, Is.Empty, essai.Ligne + "\n" + string.Join("\n", essai.raisons));
            Assert.That(essai.notes, Has.None.Contains("aucun type d'ennemi ne porte ce dossier"), string.Join("\n", essai.notes));
            var essaiSansType = ControleDesModeles.ControlerLeDossier(DOSSIER_DU_PILLARD_D_ESSAI, CalageDesGestes.ENNEMI);
            Assert.That(essaiSansType.notes, Has.Some.Contains("aucun type d'ennemi ne porte ce dossier"), "sans type, la montée de l'annonce est sautée sans être dite");
        }

        // Le type contact nomme sa lame, et le corps que les réglages lui donnent est le pillard de Meshy : les mains vides,
        // il la reçoit (la lame d'essai tant que le Studio n'a pas livré `arme:lame-du-pillard`) ; le pillard d'essai,
        // que les réglages ne nomment plus et qui tient la sienne, n'en reçoit pas ; un type qui ne nomme pas d'arme n'en
        // reçoit pas. Une arme nommée sans longueur est une faute.
        [Test]
        public void LeContactTientLaLameQueSesReglagesNomment()
        {
            var reglages = ControleDesModeles.Reglages();
            var contact = reglages.DuType(TYPE_DU_PILLARD);
            Assert.That(contact, Is.Not.Null);
            Assert.That(contact.NommeUneArme, Is.True, "le type contact ne nomme pas d'arme");
            Assert.That(contact.longueurDeLArme, Is.GreaterThan(0));

            var piece = ControleDesModeles.PieceDUnEnnemi(contact);
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            var duStudio = catalogue != null ? catalogue.ModeleObjet(contact.arme) : null;
            Assert.That(piece, Is.SameAs(duStudio != null ? duStudio : AssetDatabase.LoadAssetAtPath<GameObject>(ControleDesModeles.CHEMIN_DE_LA_LAME_D_ESSAI)));
            Assert.That(piece, Is.Not.Null, "ni la lame du Studio ni la lame d'essai ne se chargent");

            Assert.That(reglages.DossierDuType(TYPE_DU_PILLARD), Is.EqualTo(NOM_DU_PILLARD_DE_MESHY), "le contact ne mène pas le pillard de Meshy : l'essai ne prouve rien");
            Assert.That(CorpsDesEnnemisAuBuild.Lire(TYPE_DU_PILLARD, NOM_DU_PILLARD_DE_MESHY).arme, Is.SameAs(piece), "le pillard de Meshy, les mains vides, ne reçoit pas la lame de son type");
            Assert.That(CorpsDesEnnemisAuBuild.Lire(TYPE_DU_PILLARD, NOM_DU_PILLARD_D_ESSAI).arme, Is.Null, "le pillard d'essai, qui tient sa lame, en reçoit une autre");
            var sansArme = reglages.ennemis.First(e => e != null && !e.NommeUneArme);
            Assert.That(ControleDesModeles.ArmeAPoserDUnEnnemi(AssetDatabase.LoadAssetAtPath<GameObject>(DOSSIER_DU_PILLARD_DE_MESHY + "/" + NOM_DU_PILLARD_DE_MESHY + ".fbx"), sansArme), Is.Null,
                "un type qui ne nomme pas d'arme en reçoit une");

            var faux = Object.Instantiate(reglages);
            try
            {
                faux.DuType(TYPE_DU_PILLARD).longueurDeLArme = 0;
                Assert.That(faux.Fautes(), Has.Count.EqualTo(1).And.Some.Contains("longueurDeLArme"), string.Join("\n", faux.Fautes()));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // Tenue sur le corps du pillard de Meshy comme les réglages du contact le disent, la lame suit l'os de sa main droite,
        // sa pointe à sa longueur de la main ; contrôlé sans elle, son dossier jugerait la main nue, plus courte qu'elle.
        [Test]
        public void LePillardDeMeshyTientSaLameASaLongueur()
        {
            var contact = ControleDesModeles.Reglages().DuType(TYPE_DU_PILLARD);
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(DOSSIER_DU_PILLARD_DE_MESHY + "/" + NOM_DU_PILLARD_DE_MESHY + ".fbx");
            Assert.That(ControleDesModeles.TientUneArme(modele), Is.False, "le pillard de Meshy tient déjà une arme : la pièce ne prouve rien");
            var corps = Object.Instantiate(modele);
            try
            {
                corps.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var main = ArmeTenue.MainDroite(corps);
                Assert.That(ControleDesModeles.PointeDeLArme(corps, main, out var nue), Is.True);
                float mainNue = Vector3.Distance(main.TransformPoint(nue), main.position);
                Assert.That(ArmeTenue.Tenir(corps, ControleDesModeles.PieceDUnEnnemi(contact), contact.Tenue), Is.Not.Null);
                Assert.That(ArmeTenue.PieceDe(main), Is.Not.Null, "la main droite du pillard ne tient pas la pièce");
                Assert.That(ArmeTenue.Pointe(main, out var pointe), Is.True);
                float lame = Vector3.Distance(main.TransformPoint(pointe), main.position);
                TestContext.Out.WriteLine("pointe de la lame à " + lame + " m de la main, main nue à " + mainNue + " m");
                Assert.That(lame, Is.GreaterThan(mainNue), "la lame ne dépasse pas la main nue");
                Assert.That(lame, Is.EqualTo(contact.longueurDeLArme).Within(contact.longueurDeLArme * 0.25f), "la lame n'est pas à sa longueur");
            }
            finally
            {
                Object.DestroyImmediate(corps);
            }
        }

        // La mesure, rejouée sur le corps et l'annonce du pillard, rend le départ écrit dans son calage, à une image près ; et
        // à ce départ, la pointe de son arme est plus haute qu'au début de l'animation et qu'au repère du coup.
        [Test]
        public void LeDepartDeLAnnonceDuPillardEstMesureSurSonCorps()
        {
            var calage = CalageLivreDuPillard();
            var ecrit = calage.gestes["annonce"];
            Assert.That(ecrit.depart, Is.True, "le calage livré du pillard ne dit pas d'où part son annonce");
            int ips = ControleDesModeles.Reglages().imagesParSecondeDeLaMesure;

            var mesure = MesureDuCalage.MesurerLeDepartDeLAnnonce(DOSSIER_DU_PILLARD_DE_MESHY, calage, TYPE_DU_PILLARD, out string faute);
            Assert.That(mesure, Is.Not.Null, faute);
            Assert.That(mesure.depart, Is.True, "la mesure ne pose pas de départ à l'annonce du pillard");
            Assert.That(mesure.depuis, Is.EqualTo(ecrit.depuis).Within(1.0 / ips + 1e-3), "le départ mesuré n'est pas celui du calage, à une image près");

            var lecture = MesureDuCalage.LireLeGeste(DOSSIER_DU_PILLARD_DE_MESHY, "annonce", out faute);
            Assert.That(lecture, Is.Not.Null, faute);
            float Hauteur(double t) => lecture.pointe[Mathf.Clamp(Mathf.RoundToInt((float)(t * lecture.ips)), 0, lecture.pointe.Count - 1)].y;
            float auDepart = Hauteur(ecrit.depuis);
            Assert.That(auDepart, Is.GreaterThan(Hauteur(0)), "au départ, l'arme n'est pas plus haute qu'au début de l'animation");
            Assert.That(auDepart, Is.GreaterThan(Hauteur(ecrit.debut)), "au départ, l'arme n'est pas plus haute qu'au repère du coup");

            // Une annonce qui tient sous son plafond depuis son début ne reçoit pas de départ.
            var longue = new CalageDesGestes.CalageDUnGeste { geste = "annonce", repere = CalageDesGestes.COUP, instant = true, debut = ecrit.debut };
            Assert.That(MesureDuCalage.PoserLeDepartDeLAnnonce(longue, lecture, ecrit.debut, ControleDesModeles.Reglages().vitesseMaximaleDeLAnnonce), Is.False);
            Assert.That(longue.depart, Is.False);
        }

        [Test]
        public void SansCalageUnEnnemiEstRefuseEtChaqueGesteManquantEstNomme()
        {
            Assert.That(CalageDesGestes.FautesDuCalage(null, DUREES_D_UN_ENNEMI, CalageDesGestes.ENNEMI),
                Is.EqualTo(new[] { "aucun calage (calage.txt) : les boucles, la marche et l'instant du coup de l'annonce ne sont pas dits" }));
            var tous = CalageDesGestes.GESTES_D_UN_ENNEMI.Select(g => "pillard@" + g + ".fbx").ToList();
            Assert.That(ControleDesModeles.FautesDesGestes("pillard", tous, CalageDesGestes.ENNEMI), Is.Empty);
            Assert.That(ControleDesModeles.FautesDesGestes("pillard", tous.Where(f => f != "pillard@annonce.fbx"), CalageDesGestes.ENNEMI),
                Is.EqualTo(new[] { "il manque les gestes de l'ennemi : annonce" }));
        }

        // Les réglages nomment le dossier d'un type d'ennemi ; un type sans dossier n'en exige pas ; un type vide, un dossier
        // vide ou un type nommé deux fois est dit.
        [Test]
        public void LesDossiersDesEnnemisSeLisentDansLesReglages()
        {
            var faux = Object.Instantiate(ControleDesModeles.Reglages());
            try
            {
                faux.ennemis = new List<ReglagesDesModeles.DossierDUnType> { new ReglagesDesModeles.DossierDUnType { type = "contact", dossier = "pillard-essai" } };
                Assert.That(faux.Fautes(), Is.Empty, string.Join("\n", faux.Fautes()));
                Assert.That(faux.DossierDuType("contact"), Is.EqualTo("pillard-essai"));
                Assert.That(faux.DossierDuType("rodeur"), Is.Null);
                Assert.That(ControleDesModeles.JeuExige(faux, "pillard-essai"), Is.SameAs(CalageDesGestes.ENNEMI));
                Assert.That(ControleDesModeles.JeuExige(faux, NomDuHeros), Is.SameAs(CalageDesGestes.HEROS));
                Assert.That(ControleDesModeles.JeuExige(faux, "temoin"), Is.Null);

                Assert.That(ControleDesModeles.RefusDesDossiersNommes(faux, new[] { NomDuHeros, "pillard-essai", NOM_DE_LA_VEILLEUSE }), Is.Empty);
                Assert.That(ControleDesModeles.RefusDesDossiersNommes(faux, new[] { NomDuHeros, NOM_DE_LA_VEILLEUSE }), Is.EqualTo(new[] { "pillard-essai : refusé, aucun dossier" }));
                Assert.That(ControleDesModeles.RefusDesDossiersNommes(faux, new[] { "pillard-essai", NOM_DE_LA_VEILLEUSE }), Is.EqualTo(new[] { NomDuHeros + " : refusé, aucun dossier" }));

                faux.ennemis.Add(new ReglagesDesModeles.DossierDUnType { type = "contact", dossier = "autre" });
                faux.ennemis.Add(new ReglagesDesModeles.DossierDUnType { type = " ", dossier = "x" });
                faux.ennemis.Add(new ReglagesDesModeles.DossierDUnType { type = "lourd", dossier = "" });
                var fautes = faux.Fautes();
                Assert.That(fautes, Has.Count.EqualTo(3), string.Join("\n", fautes));
                Assert.That(fautes, Has.Some.Contains("« contact » est nommé deux fois"));
                Assert.That(fautes, Has.Some.Contains("sans type"));
                Assert.That(fautes, Has.Some.Contains("« lourd » ne nomme pas de dossier"));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // ---- Les gestes d'un ennemi : le pillard d'essai, l'archer et le porte-bouclier d'essai ----
        // Le pillard d'essai n'est plus nommé par les réglages : il sert de source aux copies qui éprouvent le contrôle.

        const string NOM_DU_PILLARD_D_ESSAI = "pillard-essai";
        const string DOSSIER_DU_PILLARD_D_ESSAI = ImportDesModeles.DOSSIER + "/" + NOM_DU_PILLARD_D_ESSAI;
        const string ANNONCE_LIVREE = "annonce : une fois ; coup 1,00";

        const string ARCHER = "archer-essai";
        const string PORTE_BOUCLIER = "porte-bouclier-essai";

        static string CheminSurLeDisque(string chemin) => Path.Combine(Application.dataPath, "..", chemin);

        // Une copie du pillard sous le nom `nom`, sans le geste `sansGeste` (nul : tous), avec ou sans provenance, et avec
        // le calage livré dont `ligne` est remplacée par `remplacee` (nul : tel quel), contrôlée comme un ennemi puis
        // supprimée.
        static ControleDesModeles.Verdict ControlerUneCopieDuPillard(string nom, string sansGeste, bool avecProvenance, string ligne = null, string remplacee = null)
        {
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " existe déjà : un essai précédent l'a laissé");
            try
            {
                AssetDatabase.CreateFolder(ImportDesModeles.DOSSIER, nom);
                Assert.That(AssetDatabase.CopyAsset(DOSSIER_DU_PILLARD_D_ESSAI + "/" + NOM_DU_PILLARD_D_ESSAI + ".fbx", dossier + "/" + nom + ".fbx"), Is.True);
                foreach (var geste in CalageDesGestes.GESTES_D_UN_ENNEMI.Where(g => g != sansGeste))
                    Assert.That(AssetDatabase.CopyAsset(DOSSIER_DU_PILLARD_D_ESSAI + "/" + NOM_DU_PILLARD_D_ESSAI + "@" + geste + ".fbx", dossier + "/" + nom + "@" + geste + ".fbx"), Is.True, geste);
                if (avecProvenance)
                    Assert.That(AssetDatabase.CopyAsset(DOSSIER_DU_PILLARD_D_ESSAI + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE, dossier + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE), Is.True);
                string calage = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
                Assert.That(AssetDatabase.CopyAsset(DOSSIER_DU_PILLARD_D_ESSAI + "/" + CalageDesGestes.FICHIER_DE_CALAGE, calage), Is.True);
                if (ligne != null)
                {
                    string texte = File.ReadAllText(CheminSurLeDisque(calage));
                    Assert.That(texte.Split('\n').Select(l => l.TrimEnd('\r')), Does.Contain(ligne), "le calage livré du pillard n'a pas la ligne « " + ligne + " » : l'essai ne prouve rien");
                    string faux = string.Join("\n", texte.Split('\n').Select(l => l.TrimEnd('\r') == ligne ? remplacee : l.TrimEnd('\r')));
                    File.WriteAllText(CheminSurLeDisque(calage), faux);
                    AssetDatabase.ImportAsset(calage);
                }
                return ControleDesModeles.ControlerLeDossier(dossier, CalageDesGestes.ENNEMI);
            }
            finally
            {
                AssetDatabase.DeleteAsset(dossier);
                Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " n'a pas été supprimé");
            }
        }

        [Test]
        public void UneCopieDuPillardSansSonAnnonceEstRefuseeEtLAnnonceEstNommee()
        {
            var verdict = ControlerUneCopieDuPillard("essai-sans-annonce", "annonce", true);
            Assert.That(verdict.Accepte, Is.False, "un ennemi sans annonce passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Is.EqualTo(new[] { "il manque les gestes de l'ennemi : annonce" }), verdict.Ligne);
        }

        // Le coup de l'annonce calé quand le bras est encore levé derrière le corps : l'arme derrière le corps est vue, seule.
        [Test]
        public void UnCoupDEnnemiCaleQuandLeBrasEstEncoreLeveDerriereEstRefuse()
        {
            var verdict = ControlerUneCopieDuPillard("essai-coup-trop-tot", null, true, ANNONCE_LIVREE, "annonce : une fois ; coup 0,60");
            Assert.That(verdict.Accepte, Is.False, "un coup calé sur le bras levé derrière passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Has.Count.EqualTo(1), verdict.Ligne);
            Assert.That(verdict.raisons[0], Does.StartWith("« annonce » : au repère du coup (0,6 s), l'arme est derrière le corps"));
        }

        [Test]
        public void UneCopieDuPillardSansProvenanceEstRefusee()
        {
            var verdict = ControlerUneCopieDuPillard("essai-pillard-sans-provenance", null, false);
            Assert.That(verdict.Accepte, Is.False, "un ennemi sans provenance passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Has.Count.EqualTo(1), verdict.Ligne);
            Assert.That(verdict.raisons[0], Does.Contain("provenance.txt"));
        }

        // La marche entière boucle ; la même marche coupée à mi-cycle saute en repartant : la mesure du saut voit une
        // marche tronquée.
        [Test]
        public void UneMarcheDEnnemiTronqueeSauteEtEstVue()
        {
            var reglages = ControleDesModeles.Reglages();
            var clip = ControleDesModeles.AnimationDe(DOSSIER_DU_PILLARD_D_ESSAI + "/" + NOM_DU_PILLARD_D_ESSAI + "@marche.fbx");
            Assert.That(clip, Is.Not.Null, "la marche du pillard n'a pas d'animation");
            var corps = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(DOSSIER_DU_PILLARD_D_ESSAI + "/" + NOM_DU_PILLARD_D_ESSAI + ".fbx"));
            try
            {
                var animateur = corps.GetComponent<Animator>();
                var poses = ControleDesModeles.PosesDe(animateur, clip, true, reglages.imagesParSecondeDeLaMesure);
                Assert.That(poses.Count, Is.GreaterThan(4), "la marche a trop peu de poses pour être coupée");
                var entiere = SautDePose.Mesurer(poses, reglages.margeDuSautDePose);
                Assert.That(entiere.fautes, Is.Empty, string.Join("\n", entiere.fautes));
                var tronquee = SautDePose.Mesurer(poses.Take(poses.Count / 2).ToList(), reglages.margeDuSautDePose);
                Assert.That(tronquee.fautes, Has.Count.EqualTo(1).And.Some.Contains("saut"), "une marche coupée à mi-cycle passe : saut " + tronquee.saut + ", référence " + tronquee.reference);
            }
            finally
            {
                Object.DestroyImmediate(corps);
            }
        }

        // Le pillard de Meshy, l'archer et le porte-bouclier d'essai, que les réglages nomment, sont jugés comme des
        // ennemis, sans qu'on dise leur type, et acceptés.
        [TestCase(NOM_DU_PILLARD_DE_MESHY)]
        [TestCase(ARCHER)]
        [TestCase(PORTE_BOUCLIER)]
        public void LesCorpsNommesDEnnemiSontAcceptes(string nom)
        {
            Assert.That(ControleDesModeles.JeuExige(ControleDesModeles.Reglages(), nom), Is.SameAs(CalageDesGestes.ENNEMI), nom + " n'est pas jugé comme un ennemi");
            var verdict = ControleDesModeles.ControlerLeDossier(ImportDesModeles.DOSSIER + "/" + nom);
            Assert.That(verdict.Ligne, Is.EqualTo(nom + " : accepté"));
        }

        // Le pillard d'essai, que les réglages ne nomment plus, n'est pas jugé comme un ennemi de lui-même ; contrôlé comme
        // un ennemi pour le type contact, il est accepté.
        [Test]
        public void LePillardDEssaiNonNommeEstAccepteQuandOnLeControleCommeUnEnnemiDuContact()
        {
            Assert.That(ControleDesModeles.JeuExige(ControleDesModeles.Reglages(), NOM_DU_PILLARD_D_ESSAI), Is.Null, "les réglages nomment le pillard d'essai : l'essai ne prouve rien");
            var verdict = ControleDesModeles.ControlerLeDossier(DOSSIER_DU_PILLARD_D_ESSAI, CalageDesGestes.ENNEMI, TYPE_DU_PILLARD);
            Assert.That(verdict.Ligne, Is.EqualTo(NOM_DU_PILLARD_D_ESSAI + " : accepté"), string.Join("\n", verdict.raisons));
        }

        [Test]
        public void LesReglagesNommentLePillardDeMeshyEtLesDeuxCorpsDEssaiEtPasLesAutres()
        {
            var reglages = ControleDesModeles.Reglages();
            Assert.That(reglages.DossierDuType("contact"), Is.EqualTo(NOM_DU_PILLARD_DE_MESHY));
            Assert.That(reglages.DossierDuType("tireur"), Is.EqualTo(ARCHER));
            Assert.That(reglages.DossierDuType("lourd"), Is.EqualTo(PORTE_BOUCLIER));
            Assert.That(reglages.DossierDuType("rodeur"), Is.Null);
            Assert.That(reglages.DossierDuType("mortier"), Is.Null);
            Assert.That(reglages.EstLeDossierDUnEnnemi(NOM_DU_PILLARD_D_ESSAI), Is.False, "les réglages nomment encore le pillard d'essai");
        }

        [Test]
        public void UnDossierNommeAbsentSortEnRefus()
        {
            var reglages = ControleDesModeles.Reglages();
            var noms = ControleDesModeles.DossiersDeModeles().Select(d => Path.GetFileName(d)).ToList();
            Assert.That(noms, Does.Contain(NOM_DU_PILLARD_DE_MESHY));
            Assert.That(ControleDesModeles.RefusDesDossiersNommes(reglages, noms), Is.Empty);
            var sansPillard = noms.Where(n => n != NOM_DU_PILLARD_DE_MESHY).ToList();
            Assert.That(ControleDesModeles.RefusDesDossiersNommes(reglages, sansPillard), Is.EqualTo(new[] { NOM_DU_PILLARD_DE_MESHY + " : refusé, aucun dossier" }));
            // Le pillard d'essai n'est plus nommé : son absence ne refuse rien.
            var sansEssai = noms.Where(n => n != NOM_DU_PILLARD_D_ESSAI).ToList();
            Assert.That(sansEssai.Count, Is.LessThan(noms.Count), "le dossier du pillard d'essai n'est pas là : l'essai ne prouve rien");
            Assert.That(ControleDesModeles.RefusDesDossiersNommes(reglages, sansEssai), Is.Empty);
        }

        // Le build emporte entiers le pillard de Meshy, l'archer et le porte-bouclier d'essai : leur corps, leurs sept gestes
        // et leur calage. Un geste qui manque, ou le corps, est vu, et nommé. Le pillard d'essai, que les réglages ne nomment
        // plus, n'y entre pas.
        [Test]
        public void LeBuildEmporteLePillardDeMeshyEtLesDeuxCorpsDEssaiEntiers()
        {
            string nom = ControleDesModeles.NomDuHeros();
            var ennemis = DossiersDesEnnemis();
            string veilleuse = ControleDesModeles.Reglages().veilleuse;
            string arme = ArmeTenueDuBuild();
            var dependances = DependancesDuBuild();
            Assert.That(FautesDesDependances(dependances, nom, ennemis, veilleuse, arme), Is.Empty);
            Assert.That(dependances.Where(d => d.StartsWith(DOSSIER_DU_PILLARD_D_ESSAI + "/")), Is.Empty, "le build emporte le pillard d'essai, que les réglages ne nomment plus");
            var avecLEssai = dependances.Append(CorpsDuHerosAuBuild.CheminDuCorps(NOM_DU_PILLARD_D_ESSAI)).ToList();
            Assert.That(FautesDesDependances(avecLEssai, nom, ennemis, veilleuse, arme), Has.Count.EqualTo(1).And.Some.Contains(NOM_DU_PILLARD_D_ESSAI), "le pillard d'essai qui entre sans être nommé passe");
            foreach (var dossier in new[] { NOM_DU_PILLARD_DE_MESHY, ARCHER, PORTE_BOUCLIER })
            {
                var fichiers = new[] { CorpsDuHerosAuBuild.CheminDuCorps(dossier), CorpsDuHerosAuBuild.CheminDuCalage(dossier) }
                    .Concat(CalageDesGestes.GESTES_D_UN_ENNEMI.Select(g => CorpsDuHerosAuBuild.CheminDuGeste(dossier, g))).ToList();
                foreach (var fichier in fichiers) Assert.That(dependances, Does.Contain(fichier), fichier + " n'entre pas dans le build");

                var sansEtourdi = dependances.Where(d => d != CorpsDuHerosAuBuild.CheminDuGeste(dossier, "etourdi")).ToList();
                Assert.That(FautesDesDependances(sansEtourdi, nom, ennemis, veilleuse, arme), Is.EqualTo(new[] { "les gestes de « " + dossier + " » n'entrent pas tous dans le build, il manque : etourdi" }));
                string corps = CorpsDuHerosAuBuild.CheminDuCorps(dossier);
                var sansCorps = dependances.Where(d => d != corps).ToList();
                Assert.That(FautesDesDependances(sansCorps, nom, ennemis, veilleuse, arme), Is.EqualTo(new[] { "« " + corps + " » n'entre pas dans le build" }));
            }
        }

        // Les corps des ennemis que le build porte viennent des dossiers que les réglages nomment, chacun de ses fichiers,
        // et ils sont sans faute. Un type nommé privé d'un de ses gestes est vu, par ses fautes et par ses écarts au dossier ;
        // la commande qui les remplit sort 1 sur un corps fautif, 0 sur les corps livrés.
        [Test]
        public void LesCorpsDesEnnemisSuiventLesDossiersNommes()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDesEnnemis>(CorpsDesEnnemisAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDesEnnemisAuBuild.CHEMIN + " ne se charge pas");
            var reglages = ControleDesModeles.Reglages();
            Assert.That(CorpsDesEnnemisAuBuild.Ecarts(corps, reglages), Is.Empty, string.Join("\n", CorpsDesEnnemisAuBuild.Ecarts(corps, reglages)));
            Assert.That(corps.Fautes(), Is.Empty, string.Join("\n", corps.Fautes()));
            Assert.That(corps.types.Select(t => t.type), Is.EqualTo(reglages.ennemis.Select(e => e.type)), "les corps des ennemis ne suivent pas l'ordre des réglages");
            foreach (var t in corps.types)
                Assert.That(t.gestes.Select(g => g.geste), Is.EqualTo(CalageDesGestes.GESTES_D_UN_ENNEMI), t.type + " ne porte pas ses sept gestes dans l'ordre de la règle");
            Assert.That(CorpsDesEnnemisAuBuild.CodeDeSortie(CorpsDesEnnemisAuBuild.Fautes(corps, reglages)), Is.EqualTo(0));
            Assert.That(CorpsDesEnnemisAuBuild.Ecarts(null, reglages), Has.Count.EqualTo(1));

            var copie = Object.Instantiate(corps);
            try
            {
                copie.types = corps.types.Select(t => new CorpsDesEnnemis.CorpsDUnType { type = t.type, nom = t.nom, corps = t.corps, calage = t.calage, arme = t.arme, gestes = t.gestes.ToList() }).ToList();
                var contact = copie.Trouver("contact");
                Assert.That(contact, Is.Not.Null, "les corps des ennemis n'ont pas de corps pour le contact : l'essai ne prouve rien");
                contact.gestes = contact.gestes.Where(g => g.geste != "etourdi").ToList();
                Assert.That(copie.Fautes(), Has.Some.EqualTo("contact : il manque les gestes de l'ennemi : etourdi"), string.Join("\n", copie.Fautes()));
                Assert.That(CorpsDesEnnemisAuBuild.Ecarts(copie, reglages), Has.Count.EqualTo(1).And.Some.StartsWith("contact : « etourdi »"), string.Join("\n", CorpsDesEnnemisAuBuild.Ecarts(copie, reglages)));
                Assert.That(CorpsDesEnnemisAuBuild.CodeDeSortie(CorpsDesEnnemisAuBuild.Fautes(copie, reglages)), Is.EqualTo(1), "la commande sort 0 sur un corps fautif");
                copie.types.Add(new CorpsDesEnnemis.CorpsDUnType { type = "contact", nom = NOM_DU_PILLARD_DE_MESHY });
                Assert.That(copie.Fautes(), Has.Some.EqualTo("contact : le type a deux corps"), string.Join("\n", copie.Fautes()));
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
            Assert.That(CorpsDesEnnemisAuBuild.Fautes(corps, null), Has.Count.EqualTo(1));
        }

        // Le coup reçu du pillard sans sa portion joue le clip entier en sa durée de jeu, plus vite que la vitesse maximale d'un
        // geste : les fautes des corps des ennemis le disent, en nommant le type ; les corps livrés n'en ont aucune.
        [Test]
        public void UnCoupRecuSansPortionEstUneFauteDUnCorpsDEnnemi()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDesEnnemis>(CorpsDesEnnemisAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDesEnnemisAuBuild.CHEMIN + " ne se charge pas");
            var reglages = ControleDesModeles.Reglages();
            Assert.That(CorpsDesEnnemisAuBuild.Fautes(corps, reglages), Is.Empty, string.Join("\n", CorpsDesEnnemisAuBuild.Fautes(corps, reglages)));
            var copie = Object.Instantiate(corps);
            TextAsset calage = null;
            try
            {
                copie.types = corps.types.Select(t => new CorpsDesEnnemis.CorpsDUnType { type = t.type, nom = t.nom, corps = t.corps, calage = t.calage, arme = t.arme, gestes = t.gestes.ToList() }).ToList();
                var contact = copie.Trouver("contact");
                Assert.That(contact, Is.Not.Null, "les corps des ennemis n'ont pas de corps pour le contact : l'essai ne prouve rien");
                string texte = CalageSansLaPortionDe(contact.calage.text, "coup-recu", out bool portionPresente);
                Assert.That(portionPresente, Is.True, "le calage livré du contact n'a pas de portion au coup reçu : l'essai ne prouve rien");
                calage = new TextAsset(texte);
                contact.calage = calage;
                var fautes = CorpsDesEnnemisAuBuild.Fautes(copie, reglages);
                Assert.That(fautes, Has.Some.StartsWith("contact : coup-recu : "), string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(copie);
                if (calage != null) Object.DestroyImmediate(calage);
            }
        }

        // Des réglages des modèles dont un type a un ton d'éclaircissement de la famille du danger, ou une part au-dessus de son
        // plafond, font échouer les fautes des corps des ennemis, donc le build, la faute nommant le type ; les livrés passent.
        [Test]
        public void UnEclaircissementFautifFaitEchouerLesCorpsDesEnnemis()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDesEnnemis>(CorpsDesEnnemisAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDesEnnemisAuBuild.CHEMIN + " ne se charge pas");
            var livres = ControleDesModeles.Reglages();
            Assert.That(CorpsDesEnnemisAuBuild.CodeDeSortie(CorpsDesEnnemisAuBuild.Fautes(corps, livres)), Is.EqualTo(0), string.Join("\n", CorpsDesEnnemisAuBuild.Fautes(corps, livres)));
            Assert.That(ControleDesModeles.CouleurDuDanger(out var danger), Is.True, "la matière du danger ne se lit pas");
            var faux = Object.Instantiate(livres);
            try
            {
                var lourd = faux.DuType("lourd");
                Assert.That(lourd, Is.Not.Null, "les réglages n'ont pas de type lourd");
                lourd.tonDEclaircissement = danger;
                var fautes = CorpsDesEnnemisAuBuild.Fautes(corps, faux);
                Assert.That(fautes, Has.Count.EqualTo(1).And.Some.Contains("« lourd » : tonDEclaircissement"), string.Join("\n", fautes));
                Assert.That(CorpsDesEnnemisAuBuild.CodeDeSortie(fautes), Is.EqualTo(1), "le build passe avec un ton du danger");

                lourd.tonDEclaircissement = livres.DuType("lourd").tonDEclaircissement;
                lourd.partDEclaircissement = faux.partMaximaleDEclaircissement + 0.1f;
                fautes = CorpsDesEnnemisAuBuild.Fautes(corps, faux);
                Assert.That(fautes, Has.Count.EqualTo(1).And.Some.Contains("« lourd » : partDEclaircissement"), string.Join("\n", fautes));
                Assert.That(CorpsDesEnnemisAuBuild.CodeDeSortie(fautes), Is.EqualTo(1), "le build passe avec une part au-delà du plafond");
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // Remplir les corps des ennemis quand ils portent déjà les dossiers nommés ne réécrit rien : l'asset livré est celui
        // que l'outil rend.
        [Test]
        public void RemplirLesCorpsDesEnnemisNeChangeRienQuandIlsSuiventLesDossiers()
        {
            string fichier = Path.Combine(Application.dataPath, "..", CorpsDesEnnemisAuBuild.CHEMIN);
            Assert.That(File.Exists(fichier), Is.True, CorpsDesEnnemisAuBuild.CHEMIN + " est introuvable");
            string avant = File.ReadAllText(fichier);
            var fautes = CorpsDesEnnemisAuBuild.Remplir();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(File.ReadAllText(fichier), Is.EqualTo(avant), "remplir les corps des ennemis a réécrit l'asset livré : il n'était pas à jour");
        }

        [Test]
        public void LesMatieresDuCorpsDEssaiNeSontPasDeLaFamilleDuDanger()
        {
            var corps = AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_D_ESSAI);
            Assert.That(corps, Is.Not.Null, CORPS_D_ESSAI + " ne se charge pas");
            var matieres = corps.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Distinct().ToList();
            Assert.That(matieres.Select(m => m.name), Is.EquivalentTo(new[] { "HerosEssai", "Lame" }));
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            foreach (var matiere in matieres)
            {
                var ton = matiere.GetColor("_BaseColor");
                Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(ton, danger), Is.False, "la matière « " + matiere.name + " » " + ton + " est de la famille du danger " + danger);
            }
            // Le contrôle voit une matière de la couleur du danger : sans quoi il ne prouverait rien.
            Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(danger, danger), Is.True);
        }

        [Test]
        public void LeHerosActuelGardeSonImport()
        {
            var importeur = (ModelImporter)AssetImporter.GetAtPath(HEROS_ACTUEL);
            Assert.That(importeur, Is.Not.Null, HEROS_ACTUEL + " est introuvable");
            Assert.That(importeur.animationType, Is.Not.EqualTo(ModelImporterAnimationType.Human), "le héros actuel a pris l'import des modèles : le build changerait");
        }

        // ---- La veilleuse de la halte : son corps d'essai, son seul geste, son corps au build ----

        const string NOM_DE_LA_VEILLEUSE = "veilleuse-essai";
        const string DOSSIER_DE_LA_VEILLEUSE = ImportDesModeles.DOSSIER + "/" + NOM_DE_LA_VEILLEUSE;
        const string CORPS_DE_LA_VEILLEUSE = DOSSIER_DE_LA_VEILLEUSE + "/" + NOM_DE_LA_VEILLEUSE + ".fbx";
        const string REPOS_DE_LA_VEILLEUSE = DOSSIER_DE_LA_VEILLEUSE + "/" + NOM_DE_LA_VEILLEUSE + "@repos.fbx";

        // Un dossier `nom` monté de pièces de la veilleuse livrée : le corps copié de `corps`, son repos copié sous chaque
        // geste de `gestes`, sa provenance, et son calage livré ou, s'il n'est pas nul, `calage` ; contrôlé comme les
        // réglages le demandent pour la veilleuse, puis supprimé.
        static ControleDesModeles.Verdict ControlerUneVeilleuseMontee(string nom, string corps, string[] gestes, string calage = null)
        {
            string dossier = ImportDesModeles.DOSSIER + "/" + nom;
            Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " existe déjà : un essai précédent l'a laissé");
            try
            {
                AssetDatabase.CreateFolder(ImportDesModeles.DOSSIER, nom);
                Assert.That(AssetDatabase.CopyAsset(corps, dossier + "/" + nom + ".fbx"), Is.True, corps);
                foreach (var geste in gestes)
                    Assert.That(AssetDatabase.CopyAsset(REPOS_DE_LA_VEILLEUSE, dossier + "/" + nom + "@" + geste + ".fbx"), Is.True, geste);
                Assert.That(AssetDatabase.CopyAsset(DOSSIER_DE_LA_VEILLEUSE + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE, dossier + "/" + ControleDesModeles.FICHIER_DE_PROVENANCE), Is.True);
                string cheminDuCalage = dossier + "/" + CalageDesGestes.FICHIER_DE_CALAGE;
                Assert.That(AssetDatabase.CopyAsset(DOSSIER_DE_LA_VEILLEUSE + "/" + CalageDesGestes.FICHIER_DE_CALAGE, cheminDuCalage), Is.True);
                if (calage != null)
                {
                    File.WriteAllText(CheminSurLeDisque(cheminDuCalage), calage);
                    AssetDatabase.ImportAsset(cheminDuCalage);
                }
                return ControleDesModeles.ControlerLeDossier(dossier, CalageDesGestes.VEILLEUSE);
            }
            finally
            {
                AssetDatabase.DeleteAsset(dossier);
                Assert.That(AssetDatabase.IsValidFolder(dossier), Is.False, dossier + " n'a pas été supprimé");
            }
        }

        [Test]
        public void LaVeilleuseDEssaiEstNommeeEtAccepteeCommeLaVeilleuse()
        {
            var reglages = ControleDesModeles.Reglages();
            Assert.That(reglages.veilleuse, Is.EqualTo(NOM_DE_LA_VEILLEUSE));
            Assert.That(ControleDesModeles.JeuExige(reglages, NOM_DE_LA_VEILLEUSE), Is.SameAs(CalageDesGestes.VEILLEUSE), "la veilleuse n'est pas jugée sur son jeu");
            Assert.That(CalageDesGestes.VEILLEUSE.gestes, Is.EqualTo(new[] { "repos" }));
            Assert.That(CalageDesGestes.VEILLEUSE.Boucle("repos"), Is.True);
            var verdict = ControleDesModeles.ControlerLeDossier(DOSSIER_DE_LA_VEILLEUSE);
            Assert.That(verdict.Ligne, Is.EqualTo(NOM_DE_LA_VEILLEUSE + " : accepté"));
            Assert.That(ControleDesModeles.LigneDeLaVeilleuse(NOM_DE_LA_VEILLEUSE, verdict),
                Is.EqualTo("veilleuse : « " + NOM_DE_LA_VEILLEUSE + " », squelette humanoïde, un seul geste, « repos », qui boucle sans saut de pose"));
        }

        // Rouge d'abord : la même veilleuse montée avec un geste de plus (son repos copié en marche) est refusée, le geste
        // nommé, et rien d'autre.
        [Test]
        public void UneVeilleuseAvecUnGesteEnTropEstRefuseeEtLeGesteEstNomme()
        {
            var verdict = ControlerUneVeilleuseMontee("essai-veilleuse-geste-en-trop", CORPS_DE_LA_VEILLEUSE, new[] { "repos", "marche" });
            Assert.That(verdict.Accepte, Is.False, "une veilleuse qui porte une marche passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Is.EqualTo(new[] { "des gestes ne sont pas de la veilleuse, qui n'a que repos : marche" }), verdict.Ligne);
            Assert.That(ControleDesModeles.LigneDeLaVeilleuse("essai-veilleuse-geste-en-trop", verdict), Does.Contain("refusée"));
        }

        [Test]
        public void UneVeilleuseSansReposEstRefuseeEtLeReposEstNomme()
        {
            var verdict = ControlerUneVeilleuseMontee("essai-veilleuse-sans-repos", CORPS_DE_LA_VEILLEUSE, new string[0]);
            Assert.That(verdict.Accepte, Is.False, "une veilleuse sans repos passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Is.EqualTo(new[] { "il manque les gestes de la veilleuse : repos" }), verdict.Ligne);
        }

        [Test]
        public void UnReposDeVeilleuseQuiNeBouclePasEstRefuse()
        {
            var verdict = ControlerUneVeilleuseMontee("essai-veilleuse-repos-une-fois", CORPS_DE_LA_VEILLEUSE, new[] { "repos" }, "repos : une fois\n");
            Assert.That(verdict.Accepte, Is.False, "un repos de veilleuse calé « une fois » passe : " + verdict.Ligne);
            Assert.That(verdict.raisons, Is.EqualTo(new[] { "« repos » doit boucler, le calage dit « une fois »" }), verdict.Ligne);
        }

        // Le modèle du Studio sans squelette posé en corps de veilleuse : le dossier est refusé sur son squelette. L'import
        // humanoïde d'un modèle sans os dit son échec au journal : ce message est attendu.
        [Test]
        public void UneVeilleuseSansSqueletteEstRefusee()
        {
            UnityEngine.TestTools.LogAssert.ignoreFailingMessages = true;
            var verdict = ControlerUneVeilleuseMontee("essai-veilleuse-sans-squelette", HEROS_ACTUEL, new string[0]);
            Assert.That(verdict.Accepte, Is.False, "une veilleuse sans squelette passe : " + verdict.Ligne);
            string corps = "essai-veilleuse-sans-squelette.fbx : ";
            Assert.That(verdict.raisons.Any(r => r.StartsWith(corps) && (r.Contains(ControleDesModeles.AUCUN_SQUELETTE) || r.Contains("os exigés d'un humanoïde"))), Is.True,
                "le squelette absent du corps n'est pas nommé : " + verdict.Ligne);
        }

        // Le repos entier boucle ; le même repos coupé à mi-souffle saute en repartant : la mesure du saut le voit.
        [Test]
        public void UnReposDeVeilleuseTronqueSauteEtEstVu()
        {
            var reglages = ControleDesModeles.Reglages();
            var clip = ControleDesModeles.AnimationDe(REPOS_DE_LA_VEILLEUSE);
            Assert.That(clip, Is.Not.Null, "le repos de la veilleuse n'a pas d'animation");
            var corps = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CORPS_DE_LA_VEILLEUSE));
            try
            {
                var poses = ControleDesModeles.PosesDe(corps.GetComponent<Animator>(), clip, true, reglages.imagesParSecondeDeLaMesure);
                Assert.That(poses.Count, Is.GreaterThan(4), "le repos a trop peu de poses pour être coupé");
                var entier = SautDePose.Mesurer(poses, reglages.margeDuSautDePose);
                Assert.That(entier.fautes, Is.Empty, string.Join("\n", entier.fautes));
                var tronque = SautDePose.Mesurer(poses.Take(poses.Count / 2).ToList(), reglages.margeDuSautDePose);
                Assert.That(tronque.fautes, Has.Some.Contains("saut"), "un repos coupé à mi-souffle passe : saut " + tronque.saut + ", référence " + tronque.reference);
            }
            finally
            {
                Object.DestroyImmediate(corps);
            }
        }

        // Le dossier de la veilleuse doit être là, et les réglages doivent le nommer, à part du héros et des ennemis.
        [Test]
        public void UnDossierDeVeilleuseAbsentOuNonNommeSortEnRefus()
        {
            var reglages = ControleDesModeles.Reglages();
            var noms = ControleDesModeles.DossiersDeModeles().Select(d => Path.GetFileName(d)).ToList();
            Assert.That(noms, Does.Contain(NOM_DE_LA_VEILLEUSE));
            Assert.That(ControleDesModeles.RefusDesDossiersNommes(reglages, noms), Is.Empty);
            Assert.That(ControleDesModeles.RefusDesDossiersNommes(reglages, noms.Where(n => n != NOM_DE_LA_VEILLEUSE).ToList()),
                Is.EqualTo(new[] { NOM_DE_LA_VEILLEUSE + " : refusé, aucun dossier" }));
            Assert.That(ControleDesModeles.LigneDeLaVeilleuse(NOM_DE_LA_VEILLEUSE, null), Is.Null, "un dossier absent a une ligne de veilleuse en plus de son refus");

            var faux = Object.Instantiate(reglages);
            try
            {
                faux.veilleuse = "";
                Assert.That(faux.Fautes(), Has.Some.StartsWith("veilleuse :"), string.Join("\n", faux.Fautes()));
                Assert.That(ControleDesModeles.RefusDesDossiersNommes(faux, noms), Has.Some.StartsWith("veilleuse : refusé, les réglages des modèles"));
                Assert.That(ControleDesModeles.JeuExige(faux, NOM_DE_LA_VEILLEUSE), Is.Null);
                faux.veilleuse = NomDuHeros;
                Assert.That(faux.Fautes(), Has.Some.Contains("est déjà le dossier du héros ou d'un ennemi"), string.Join("\n", faux.Fautes()));
                faux.veilleuse = NOM_DU_PILLARD_DE_MESHY;
                Assert.That(faux.Fautes(), Has.Some.Contains("est déjà le dossier du héros ou d'un ennemi"), string.Join("\n", faux.Fautes()));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }

        // Le corps de la veilleuse que le build porte vient du dossier nommé, chacun de ses fichiers, et il est sans faute.
        // Privé de son repos, ou porté par un corps sans avatar humanoïde, il est vu ; la commande sort 1 sur un corps
        // fautif, 0 sur le corps livré.
        [Test]
        public void LeCorpsDeLaVeilleuseSuitLeDossierNomme()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDeLaVeilleuse>(CorpsDeLaVeilleuseAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDeLaVeilleuseAuBuild.CHEMIN + " ne se charge pas");
            var reglages = ControleDesModeles.Reglages();
            var fautes = CorpsDeLaVeilleuseAuBuild.Fautes(corps, reglages);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(corps.nom, Is.EqualTo(NOM_DE_LA_VEILLEUSE));
            Assert.That(corps.Animations().Keys, Is.EqualTo(new[] { "repos" }));
            Assert.That(CorpsDeLaVeilleuseAuBuild.CodeDeSortie(fautes), Is.EqualTo(0));
            Assert.That(CorpsDeLaVeilleuseAuBuild.Ecarts(null, NOM_DE_LA_VEILLEUSE), Has.Count.EqualTo(1));
            Assert.That(CorpsDeLaVeilleuseAuBuild.Fautes(corps, null), Has.Count.EqualTo(1));

            var copie = Object.Instantiate(corps);
            try
            {
                copie.repos = null;
                Assert.That(copie.Fautes(), Has.Some.EqualTo("il manque les gestes de la veilleuse : repos"), string.Join("\n", copie.Fautes()));
                var ecarts = CorpsDeLaVeilleuseAuBuild.Ecarts(copie, NOM_DE_LA_VEILLEUSE);
                Assert.That(ecarts, Has.Count.EqualTo(1).And.Some.StartsWith("« repos »"), string.Join("\n", ecarts));
                Assert.That(CorpsDeLaVeilleuseAuBuild.CodeDeSortie(CorpsDeLaVeilleuseAuBuild.Fautes(copie, reglages)), Is.EqualTo(1), "la commande sort 0 sur un corps fautif");

                copie.repos = corps.repos;
                copie.corps = AssetDatabase.LoadAssetAtPath<GameObject>(HEROS_ACTUEL);
                Assert.That(copie.Fautes(), Has.Some.Contains("n'a pas d'avatar humanoïde valide"), string.Join("\n", copie.Fautes()));
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // Remplir le corps de la veilleuse quand il porte déjà le dossier nommé ne réécrit rien : l'asset livré est celui que
        // l'outil rend.
        [Test]
        public void RemplirLeCorpsDeLaVeilleuseNeChangeRienQuandIlSuitLeDossier()
        {
            string fichier = Path.Combine(Application.dataPath, "..", CorpsDeLaVeilleuseAuBuild.CHEMIN);
            Assert.That(File.Exists(fichier), Is.True, CorpsDeLaVeilleuseAuBuild.CHEMIN + " est introuvable");
            string avant = File.ReadAllText(fichier);
            var fautes = CorpsDeLaVeilleuseAuBuild.Remplir();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(File.ReadAllText(fichier), Is.EqualTo(avant), "remplir le corps de la veilleuse a réécrit l'asset livré : il n'était pas à jour");
        }
    }
}
