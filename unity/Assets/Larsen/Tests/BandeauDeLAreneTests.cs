using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le bandeau de l'arène : une phrase sur un fond plein, dans le coin haut droit de l'écran, sur une toile fabriquée une seule
    // fois, sous celle de la pause, sans entrée. Il dit le rang de la salle dans la run et son état (le compte, la vague, sa
    // fin), « Halte » à la halte, sans phrase de règle ; sans run, l'état seul, et rien tant que la salle attend. Il se cache
    // sans salle, tant qu'un écran a pris la main, quand le héros est tombé (l'écran de mort le dit) et quand la run reliée est
    // finie (l'écran de fin le dit). Pendant le combat du boss, il ne dit que « Boss » ; le boss tombé, il se cache.
    // Son rectangle se calcule de ses
    // réglages, son texte y tient, et sa géométrie se prouve avec la caméra de la scène : à plusieurs résolutions, il ne
    // couvre ni le héros, ni le disque de sol autour de lui, ni la jauge de vie, ni le cercle de départ de la salle. La
    // salle du montage n'a pas de morceau : elle attend. Le bandeau qui la suit de vague en vague se prouve avec elle,
    // dans `SalleEnSceneTests`.
    public class BandeauDeLAreneTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);
        const float TOLERANCE = 1e-3f;
        const int POINTS_DU_CERCLE = 32;

        ReglagesDuHeros reglages;
        ReglagesDeLaSalle reglagesDeLaSalle;
        ControleDuHeros controle;
        ControleDeLaSalle salle;
        BandeauDeLArene bandeau;
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<Object> fichiers = new List<Object>();

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            reglagesDeLaSalle = SalleEnSceneTests.ReglagesLivres();

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);
            Physics.SyncTransforms();

            salle = Poser(new GameObject("Salle d'essai")).AddComponent<ControleDeLaSalle>();
            salle.reglages = reglagesDeLaSalle;
            salle.fichier = Fichier("vague apres 4 : contact\n");
            salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            salle.heros = controle;
            salle.entrees = new[] { Poser(new GameObject("nord")).transform };

            bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.salle = salle;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            foreach (var fichier in fichiers) Object.DestroyImmediate(fichier);
            fichiers.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(reglagesDeLaSalle);
        }

        TextAsset Fichier(string texte)
        {
            var fichier = new TextAsset(texte);
            fichiers.Add(fichier);
            return fichier;
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // ------------------------------- ce qu'il dit

        [Test]
        public void LesPhrasesDisentLaSalleLeCompteLaVagueLaFinEtLaHalte()
        {
            Assert.That(string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, 3, 12), Is.EqualTo("Salle 3 sur 12"));
            Assert.That(BandeauDeLArene.SEPARATEUR, Is.EqualTo(" \u00B7 "), "le séparateur n'est pas le point médian entre deux espaces");
            Assert.That(string.Format(BandeauDeLArene.PHRASE_DU_COMPTE, 8), Is.EqualTo("vague 1 dans 8 temps"));
            Assert.That(string.Format(BandeauDeLArene.PHRASE_DE_LA_VAGUE, 2, 3), Is.EqualTo("vague 2 sur 3"));
            Assert.That(BandeauDeLArene.PHRASE_DE_LA_FIN, Is.EqualTo("nettoyée"));
            Assert.That(BandeauDeLArene.PHRASE_DE_LA_HALTE, Is.EqualTo("Halte"));
        }

        // Une phrase de run : « Salle <numero> sur 12 », puis l'état.
        static string DansLaRun(EtatDeLaSalle etat, int numero = 3, int parties = 0, long avantLaPremiere = 8, bool halte = false) =>
            BandeauDeLArene.PhraseAMontrer(false, false, etat, parties, 3, avantLaPremiere, numero, 12, halte);

        // Une phrase de salle seule : sans run, le nombre de salles est 0.
        static string SansRun(EtatDeLaSalle? etat, int parties = 0, long avantLaPremiere = 8) =>
            BandeauDeLArene.PhraseAMontrer(false, false, etat, parties, 3, avantLaPremiere, 1, 0, false);

        [Test]
        public void DansUneRunLeBandeauDitLeRangDeLaSalleEtSonEtat()
        {
            Assert.That(DansLaRun(EtatDeLaSalle.Attente, 1), Is.EqualTo("Salle 1 sur 12"), "l'attente ne dit que le rang de la salle");
            Assert.That(DansLaRun(EtatDeLaSalle.Combat), Is.EqualTo("Salle 3 sur 12 \u00B7 vague 1 dans 8 temps"));
            Assert.That(DansLaRun(EtatDeLaSalle.Combat, 3, 0, 1), Is.EqualTo("Salle 3 sur 12 \u00B7 vague 1 dans 1 temps"));
            Assert.That(DansLaRun(EtatDeLaSalle.Combat, 3, 0, -1), Is.EqualTo("Salle 3 sur 12 \u00B7 vague 1 dans 0 temps"), "un compte non calculé se lit 0, jamais -1");
            Assert.That(DansLaRun(EtatDeLaSalle.Combat, 3, 1, 8), Is.EqualTo("Salle 3 sur 12 \u00B7 vague 1 sur 3"), "la première vague entrée, le compte s'efface");
            Assert.That(DansLaRun(EtatDeLaSalle.Combat, 3, 2), Is.EqualTo("Salle 3 sur 12 \u00B7 vague 2 sur 3"));
            Assert.That(DansLaRun(EtatDeLaSalle.Nettoyee, 3, 3), Is.EqualTo("Salle 3 sur 12 \u00B7 nettoyée"));
            Assert.That(DansLaRun(EtatDeLaSalle.Nettoyee, 12, 3), Is.EqualTo("Salle 12 sur 12 \u00B7 nettoyée"));
        }

        [Test]
        public void SansRunLeBandeauDitLEtatSeulAvecUneMajusculeEtSeTaitALAttente()
        {
            Assert.That(SansRun(EtatDeLaSalle.Attente), Is.EqualTo(""), "sans run, l'attente ne dit rien : le bandeau se cache");
            Assert.That(SansRun(EtatDeLaSalle.Combat), Is.EqualTo("Vague 1 dans 8 temps"));
            Assert.That(SansRun(EtatDeLaSalle.Combat, 0, -1), Is.EqualTo("Vague 1 dans 0 temps"), "un compte non calculé se lit 0, jamais -1");
            Assert.That(SansRun(EtatDeLaSalle.Combat, 2), Is.EqualTo("Vague 2 sur 3"));
            Assert.That(SansRun(EtatDeLaSalle.Combat, 3), Is.EqualTo("Vague 3 sur 3"));
            Assert.That(SansRun(EtatDeLaSalle.Nettoyee, 3), Is.EqualTo("Nettoyée"));
            Assert.That(SansRun(null), Is.EqualTo(""), "sans salle, le bandeau dit quelque chose");
            Assert.That(BandeauDeLArene.PhraseAMontrer(false, false, EtatDeLaSalle.Combat, 2, 3, 8, 5, 0, false), Does.Not.Contain("Salle"),
                "sans run, le rang de la salle se dit quand même");
        }

        [Test]
        public void ALaHalteLeBandeauNeDitQueHalte()
        {
            Assert.That(DansLaRun(EtatDeLaSalle.Nettoyee, 4, 0, 8, true), Is.EqualTo("Halte"));
            Assert.That(DansLaRun(EtatDeLaSalle.Nettoyee, 8, 0, 8, true), Is.EqualTo("Halte"), "la halte ne dit pas le rang de la salle qu'elle suit");
            Assert.That(BandeauDeLArene.PhraseAMontrer(false, false, EtatDeLaSalle.Nettoyee, 0, 0, 0, 1, 0, true), Is.EqualTo("Halte"));
        }

        [Test]
        public void LeHerosTombeEtUnEcranOuvertCachentTout()
        {
            foreach (EtatDeLaSalle etat in Enum.GetValues(typeof(EtatDeLaSalle)))
                foreach (bool halte in new[] { false, true })
                    foreach (int salles in new[] { 0, 12 })
                    {
                        string quand = " (salle " + etat + ", halte " + halte + ", " + salles + " salles)";
                        Assert.That(BandeauDeLArene.PhraseAMontrer(false, true, etat, 2, 3, 8, 3, salles, halte), Is.EqualTo(""), "le héros tombé, le bandeau dit encore la salle : l'écran de mort a la parole" + quand);
                        Assert.That(BandeauDeLArene.PhraseAMontrer(true, false, etat, 2, 3, 8, 3, salles, halte), Is.EqualTo(""), "un écran ouvert ne cache pas le bandeau" + quand);
                        Assert.That(BandeauDeLArene.PhraseAMontrer(true, true, etat, 2, 3, 8, 3, salles, halte), Is.EqualTo(""), "un écran ouvert ne cache pas la chute" + quand);
                    }
            Assert.That(BandeauDeLArene.PhraseAMontrer(false, true, null, 0, 0, 0, 3, 12, false), Is.EqualTo(""));
            Assert.That(BandeauDeLArene.PhraseAMontrer(false, false, null, 0, 0, 0, 3, 12, false), Is.EqualTo(""), "sans salle, le bandeau dit le rang de la run");
        }

        // Pendant le combat du boss, le bandeau ne dit que « Boss », quel que soit l'état de la salle, même sans salle ; un
        // écran ouvert ou le héros tombé le cachent toujours ; sans le paramètre, les phrases d'avant ne changent pas.
        [Test]
        public void PendantLeCombatDuBossLeBandeauNeDitQueBossEtLesPhrasesDAvantNeChangentPas()
        {
            Assert.That(BandeauDeLArene.PHRASE_DU_BOSS, Is.EqualTo("Boss"));
            foreach (EtatDeLaSalle etat in Enum.GetValues(typeof(EtatDeLaSalle)))
                foreach (bool halte in new[] { false, true })
                    foreach (int salles in new[] { 0, 12 })
                    {
                        string quand = " (salle " + etat + ", halte " + halte + ", " + salles + " salles)";
                        Assert.That(BandeauDeLArene.PhraseAMontrer(false, false, etat, 2, 3, 8, 3, salles, halte, auBoss: true), Is.EqualTo("Boss"), "le combat du boss ne se dit pas" + quand);
                        Assert.That(BandeauDeLArene.PhraseAMontrer(true, false, etat, 2, 3, 8, 3, salles, halte, auBoss: true), Is.EqualTo(""), "un écran ouvert ne cache pas le boss" + quand);
                        Assert.That(BandeauDeLArene.PhraseAMontrer(false, true, etat, 2, 3, 8, 3, salles, halte, auBoss: true), Is.EqualTo(""), "le héros tombé, le bandeau dit encore le boss" + quand);
                        Assert.That(BandeauDeLArene.PhraseAMontrer(false, false, etat, 2, 3, 8, 3, salles, halte, auBoss: false),
                            Is.EqualTo(BandeauDeLArene.PhraseAMontrer(false, false, etat, 2, 3, 8, 3, salles, halte)), "le paramètre à faux change la phrase" + quand);
                    }
            Assert.That(BandeauDeLArene.PhraseAMontrer(false, false, null, 0, 0, 0, 0, 0, false, auBoss: true), Is.EqualTo("Boss"), "sans salle, le boss ne se dit pas");
            Assert.That(BandeauDeLArene.PhraseAMontrer(false, false, null, 0, 0, 0, 0, 0, false, auBoss: false), Is.EqualTo(""));
            Assert.That(BandeauDeLArene.PhraseAMontrer(true, true, null, 0, 0, 0, 0, 0, false, auBoss: true), Is.EqualTo(""));
            Assert.That(DansLaRun(EtatDeLaSalle.Combat), Is.EqualTo("Salle 3 sur 12 · vague 1 dans 8 temps"));
            Assert.That(DansLaRun(EtatDeLaSalle.Nettoyee, 4, 0, 8, true), Is.EqualTo("Halte"));
        }

        // La salle du montage n'a pas de morceau : elle attend, et sans run le bandeau n'a rien à dire.
        [Test]
        public void TantQueLaSalleAttendSansRunLeBandeauSeCache()
        {
            bandeau.Actualiser();
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle n'attend pas : le test ne prouve rien");
            Assert.That(bandeau.Visible, Is.False, "sans run, le bandeau parle alors que la salle attend");
            Assert.That(bandeau.Phrase, Is.EqualTo(""));
            Assert.That(bandeau.Texte.text, Is.EqualTo(""));
            Assert.That(bandeau.Toile.enabled, Is.False);
        }

        // À la halte, la salle est nettoyée d'avance, sans morceau : le bandeau dit « Halte ».
        [Test]
        public void ALaHalteDeLaSalleLeBandeauDitHalte()
        {
            salle.OuvrirLaHalte(1);
            bandeau.Actualiser();
            Assert.That(salle.EnHalte, Is.True, "la salle n'est pas à la halte : le test ne prouve rien");
            Assert.That(bandeau.Visible, Is.True);
            Assert.That(bandeau.Phrase, Is.EqualTo(BandeauDeLArene.PHRASE_DE_LA_HALTE));
            Assert.That(bandeau.Texte.text, Is.EqualTo(BandeauDeLArene.PHRASE_DE_LA_HALTE));
            Assert.That(bandeau.Toile.enabled, Is.True);
        }

        [Test]
        public void QuandLeHerosTombeLeBandeauSeTait()
        {
            salle.OuvrirLaHalte(1);
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.True, "le bandeau ne dit rien avant la chute : le test ne prouve rien");
            controle.Recevoir(reglages.pointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "le héros tombé, le bandeau parle sous l'écran de mort");
            Assert.That(bandeau.Toile.enabled, Is.False, "le bandeau sans phrase laisse son fond à l'écran");
        }

        [Test]
        public void LaPauseOuverteCacheLeBandeau()
        {
            salle.OuvrirLaHalte(1);
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.True);
            controle.CouperLesEntrees(true);
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "le bandeau reste sous la pause");
            Assert.That(bandeau.Toile.enabled, Is.False, "le bandeau sans phrase laisse son fond à l'écran");
            controle.CouperLesEntrees(false);
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.True, "la pause refermée, le bandeau ne revient pas");
        }

        [Test]
        public void SansSalleOuSalleEteinteLeBandeauNeDitRien()
        {
            salle.enabled = false;
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "une salle éteinte fait parler le bandeau");
            bandeau.salle = null;
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "sans salle, le bandeau annonce une attente");
        }

        // Une salle que le cœur refuse ne se lancera jamais : le bandeau ne promet rien d'elle.
        [Test]
        public void UneSalleRefuseeNeFaitRienPromettreAuBandeau()
        {
            salle.fichier = Fichier("vague apres 4 : dragon\n");
            LogAssert.Expect(LogType.Error, new Regex("SALLE"));
            bandeau.Actualiser();
            Assert.That(salle.Refus, Is.Not.Null, "la salle fausse n'est pas refusée : le test ne prouve rien");
            Assert.That(bandeau.Visible, Is.False, "le bandeau promet une salle qui ne se lancera jamais");
        }

        // ------------------------------- la toile

        [Test]
        public void LaToileEstFabriqueeUneFoisSousCelleDeLaPauseEtNeRecoitAucuneEntree()
        {
            Assert.That(bandeau.Toile, Is.Null, "le bandeau a une toile avant d'être fabriqué");
            bandeau.Fabriquer();
            var toile = bandeau.Toile;
            Assert.That(toile, Is.Not.Null);
            bandeau.Fabriquer();
            bandeau.Actualiser();
            Assert.That(bandeau.Toile, Is.SameAs(toile), "une seconde fabrication a remplacé la toile");
            Assert.That(bandeau.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1));
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.sortingOrder, Is.LessThan(0), "la toile du bandeau n'est pas sous celle de la pause");
            Assert.That(toile.GetComponent<GraphicRaycaster>(), Is.Null, "la toile reçoit des clics");
            Assert.That(bandeau.GetComponentsInChildren<EventSystem>(true), Is.Empty);
            Assert.That(toile.GetComponentsInChildren<Graphic>(true), Has.All.Matches<Graphic>(g => !g.raycastTarget));
        }

        [Test]
        public void LeFondEtLeTexteOntLesCouleursFroidesDuPanneauEtLeFondEstOpaque()
        {
            bandeau.Fabriquer();
            Assert.That(bandeau.Fond.color, Is.EqualTo(reglages.couleurDuFondDuPanneau));
            Assert.That(bandeau.Fond.color.a, Is.EqualTo(1f), "le jeu se voit à travers le bandeau");
            Assert.That(bandeau.Texte.color, Is.EqualTo(reglages.couleurDuTexteDuPanneau));
            Assert.That(bandeau.Texte.fontSize, Is.EqualTo(reglages.tailleDuTexteDuBandeau));
        }

        [Test]
        public void LeRectangleSeCalculeDesReglages()
        {
            foreach (var champ in new[] { reglages.margeDuBandeau, reglages.largeurDuBandeau, reglages.rembourrageDuBandeau, reglages.hauteurDUneRangeeDuBandeau, reglages.rangeesDuBandeau, reglages.tailleDuTexteDuBandeau })
                Assert.That(champ, Is.GreaterThan(0), "un réglage du bandeau n'est pas réglé");
            float hauteur = reglages.rembourrageDuBandeau * 2 + reglages.rangeesDuBandeau * reglages.hauteurDUneRangeeDuBandeau;
            var rect = BandeauDeLArene.Rectangle(reglages, 1280, 720);
            Assert.That(rect.width, Is.EqualTo(reglages.largeurDuBandeau).Within(TOLERANCE));
            Assert.That(rect.height, Is.EqualTo(hauteur).Within(TOLERANCE));
            Assert.That(rect.xMax, Is.EqualTo(1280 - reglages.margeDuBandeau).Within(TOLERANCE), "le bandeau n'est pas à sa marge du bord droit");
            Assert.That(rect.yMax, Is.EqualTo(720 - reglages.margeDuBandeau).Within(TOLERANCE), "le bandeau n'est pas à sa marge du haut");

            bandeau.Fabriquer();
            var fond = bandeau.Fond.rectTransform;
            Assert.That(fond.sizeDelta, Is.EqualTo(new Vector2(reglages.largeurDuBandeau, hauteur)));
            Assert.That(fond.anchorMin, Is.EqualTo(Vector2.one));
            Assert.That(fond.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(fond.pivot, Is.EqualTo(Vector2.one));
            Assert.That(fond.anchoredPosition, Is.EqualTo(new Vector2(-reglages.margeDuBandeau, -reglages.margeDuBandeau)));

            reglages.rangeesDuBandeau += 1;
            Assert.That(BandeauDeLArene.Rectangle(reglages, 1280, 720).height, Is.EqualTo(hauteur + reglages.hauteurDUneRangeeDuBandeau).Within(TOLERANCE),
                "une rangée de plus dans la donnée ne grandit pas le bandeau");
        }

        // Chaque phrase tient dans les rangées réservées, sans en laisser une vide. Le fond a la taille du réglage : le texte
        // se mesure dans sa largeur moins le rembourrage.
        void VerifierQuePhraseTient(string phrase)
        {
            bandeau.Fabriquer();
            var texte = bandeau.Texte;
            texte.text = phrase;
            float largeur = reglages.largeurDuBandeau - reglages.rembourrageDuBandeau * 2;
            float hauteur = reglages.rangeesDuBandeau * reglages.hauteurDUneRangeeDuBandeau;
            var reglagesDuTexte = texte.GetGenerationSettings(new Vector2(largeur, 0));
            float mesuree = texte.cachedTextGeneratorForLayout.GetPreferredHeight(phrase, reglagesDuTexte) / texte.pixelsPerUnit;
            Assert.That(mesuree, Is.GreaterThan(0), "le texte ne se mesure pas : le contrôle ne prouve rien");
            Assert.That(mesuree, Is.LessThanOrEqualTo(hauteur + TOLERANCE), "la phrase « " + phrase + " » déborde le bandeau");
        }

        [TestCase("Salle 1 sur 12")]
        [TestCase("Salle 12 sur 12 \u00B7 vague 3 sur 4")]
        [TestCase("Salle 12 sur 12 \u00B7 nettoyée")]
        [TestCase("Halte")]
        [TestCase("Vague 3 sur 4")]
        [TestCase("Nettoyée")]
        [TestCase("Boss")]
        public void ChaquePhraseTientDansLeBandeau(string phrase) => VerifierQuePhraseTient(phrase);

        // Le compte, le plus long : la dernière salle et deux chiffres de temps, pour chaque nombre de temps de 0 à 99.
        [Test]
        public void LeCompteTientDansLeBandeauPourChaqueNombreDeTemps()
        {
            for (int temps = 0; temps <= 99; temps++)
                VerifierQuePhraseTient(BandeauDeLArene.PhraseAMontrer(false, false, EtatDeLaSalle.Combat, 0, 3, temps, 12, 12, false));
            VerifierQuePhraseTient("Salle 12 sur 12 \u00B7 vague 1 dans 64 temps");
        }

        [Test]
        public void UnBandeauSixFoisPlusEtroitFaitDeborderLaPhraseEtLeControleLeVoit()
        {
            bandeau.Fabriquer();
            var texte = bandeau.Texte;
            const string PLUS_LONGUE = "Salle 12 sur 12 \u00B7 vague 1 dans 64 temps";
            float largeur = (reglages.largeurDuBandeau - reglages.rembourrageDuBandeau * 2) / 6;
            float hauteur = reglages.rangeesDuBandeau * reglages.hauteurDUneRangeeDuBandeau;
            var reglagesDuTexte = texte.GetGenerationSettings(new Vector2(largeur, 0));
            float mesuree = texte.cachedTextGeneratorForLayout.GetPreferredHeight(PLUS_LONGUE, reglagesDuTexte) / texte.pixelsPerUnit;
            Assert.That(mesuree, Is.GreaterThan(hauteur), "un bandeau six fois plus étroit ne fait pas déborder la phrase : la preuve ne sait pas échouer");
        }

        [Test]
        public void SansHerosOuSansReglageLeBandeauSeDesactiveEtNeFaitRien()
        {
            var seul = Poser(new GameObject("Bandeau sans héros")).AddComponent<BandeauDeLArene>();
            LogAssert.Expect(LogType.Error, new Regex("BANDEAU"));
            typeof(BandeauDeLArene).GetMethod("Awake", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(seul, null);
            Assert.That(seul.enabled, Is.False);
            seul.Fabriquer();
            seul.Actualiser();
            Assert.That(seul.Toile, Is.Null);
            Assert.That(seul.Visible, Is.False);
        }

        // ------------------------------- la géométrie, avec la caméra de la scène

        static void DansLaScene(Action<Scene> verifier)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            bool dejaOuverte = SceneManager.GetSceneByPath(scenes[0]).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(scenes[0]) : EditorSceneManager.OpenScene(scenes[0], OpenSceneMode.Additive);
            try
            {
                verifier(scene);
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static T Premier<T>(Scene scene) where T : Component
        {
            var trouves = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(trouves, Is.Not.Empty, "la scène n'a pas de " + typeof(T).Name);
            return trouves[0];
        }

        static (Vector2 pivot, List<Vector2> autour) PointsAutourDuHeros(Camera camera, ControleDuHeros heros, float rayon, int largeur, int hauteur)
        {
            var corps = heros.Corps;
            var pivot = heros.transform.position;
            var pieds = pivot + Vector3.up * (corps.center.y - corps.height / 2);
            var tete = pivot + Vector3.up * (corps.center.y + corps.height / 2);
            var autour = new List<Vector2>
            {
                PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pieds),
                PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, tete),
            };
            for (int i = 0; i < POINTS_DU_CERCLE; i++)
            {
                float angle = i * 2 * Mathf.PI / POINTS_DU_CERCLE;
                autour.Add(PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pieds + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * rayon));
            }
            return (PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, pivot), autour);
        }

        // Les points d'écran du cercle de départ de la salle de la scène, et son centre.
        static (Vector2 centre, List<Vector2> autour) PointsDuCercleDeDepart(Camera camera, ControleDeLaSalle salle, int largeur, int hauteur)
        {
            var centre = salle.depart.position;
            var autour = new List<Vector2>();
            for (int i = 0; i < POINTS_DU_CERCLE; i++)
            {
                float angle = i * 2 * Mathf.PI / POINTS_DU_CERCLE;
                autour.Add(PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * salle.reglages.rayonDuDepart));
            }
            return (PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, centre), autour);
        }

        [TestCase(1280, 720, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLeCercleDeDepart_1280x720")]
        [TestCase(1600, 900, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLeCercleDeDepart_1600x900")]
        [TestCase(1920, 1080, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLeCercleDeDepart_1920x1080")]
        [TestCase(1280, 800, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLeCercleDeDepart_1280x800_SteamDeck")]
        public void LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLeCercleDeDepart(int largeur, int hauteur)
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            var ennemiLivre = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var heros = Premier<ControleDuHeros>(scene);
                float borne = PanneauDesCommandes.BorneDuSol(ennemiLivre, heros.Corps.radius);
                var (pivot, autour) = PointsAutourDuHeros(camera, heros, borne, largeur, hauteur);
                var rect = BandeauDeLArene.Rectangle(livre, largeur, hauteur);
                Assert.That(rect.width, Is.GreaterThan(0));
                Assert.That(rect.xMin, Is.GreaterThanOrEqualTo(0), "le bandeau sort de l'écran à gauche");
                Assert.That(rect.yMin, Is.GreaterThanOrEqualTo(0), "le bandeau sort de l'écran en bas");
                var fautes = PanneauDesCommandes.Fautes(rect, pivot, autour);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + ", le bandeau " + rect + " couvre :\n" + string.Join("\n", fautes));

                // La jauge de vie finit à droite de sa dernière marque, dans le coin haut gauche.
                float finDeLaJauge = livre.margeDeLaJauge + livre.largeurDuMotVie + livre.ecartDuMotVie
                    + livre.pointsDeVie * livre.tailleDUneMarque + (livre.pointsDeVie - 1) * livre.ecartEntreLesMarques;
                Assert.That(rect.xMin, Is.GreaterThan(finDeLaJauge), "à " + largeur + " × " + hauteur + ", le bandeau passe sur la jauge de vie");

                // Le cercle de départ, dont le bandeau parle, se voit en entier depuis la place de départ du héros : il
                // tient à l'écran, et aucun de ses points ne passe sous le bandeau.
                var (centre, surLeCercle) = PointsDuCercleDeDepart(camera, Premier<ControleDeLaSalle>(scene), largeur, hauteur);
                var ecran = new Rect(0, 0, largeur, hauteur);
                Assert.That(surLeCercle.Where(p => !ecran.Contains(p)), Is.Empty, "à " + largeur + " × " + hauteur + ", le cercle de départ sort de l'écran");
                var caches = PanneauDesCommandes.Fautes(rect, centre, surLeCercle);
                Assert.That(caches, Is.Empty, "à " + largeur + " × " + hauteur + ", le bandeau " + rect + " cache le cercle de départ :\n" + string.Join("\n", caches));
            });
        }

        // Un bandeau étendu à tout l'écran passe sur le cercle de départ : le contrôle le voit.
        [Test]
        public void UnBandeauSurToutLEcranCacheLeCercleDeDepartEtLeControleLeVoit()
        {
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var (centre, surLeCercle) = PointsDuCercleDeDepart(camera, Premier<ControleDeLaSalle>(scene), 1280, 720);
                reglages.largeurDuBandeau = 1280 - reglages.margeDuBandeau * 2;
                reglages.rangeesDuBandeau *= 40;
                var fautes = PanneauDesCommandes.Fautes(BandeauDeLArene.Rectangle(reglages, 1280, 720), centre, surLeCercle);
                Assert.That(fautes, Is.Not.Empty, "un bandeau sur tout l'écran ne cache pas le cercle de départ : la preuve ne sait pas échouer");
            });
        }

        // Un bandeau douze fois plus haut descend jusqu'au héros : le contrôle du disque le voit.
        [Test]
        public void UnBandeauDescenduJusquAuHerosEstVuFautif()
        {
            var ennemiLivre = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var heros = Premier<ControleDuHeros>(scene);
                var (pivot, autour) = PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemiLivre, heros.Corps.radius), 1280, 720);
                reglages.rangeesDuBandeau *= 12;
                var fautes = PanneauDesCommandes.Fautes(BandeauDeLArene.Rectangle(reglages, 1280, 720), pivot, autour);
                Assert.That(fautes, Is.Not.Empty, "un bandeau douze fois plus haut ne couvre rien : la preuve ne sait pas échouer");
            });
        }

        // ------------------------------- la run finie

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        // Rouge d'abord : relié à une run partie, le bandeau dit le rang de la salle ; une fois la run finie (la dernière porte
        // prise), il se tait, la toile éteinte : l'écran de fin a la parole.
        [Test]
        public void UneRunFinieCacheLeBandeauQuiLaDisaitPartie()
        {
            const double TEMPS_DE_L_ENTREE = 8;
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            fichiers.Add(temps);
            var horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            var source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            var depart = Poser(new GameObject("Départ"));
            depart.transform.SetParent(salle.transform, false);
            salle.depart = depart.transform;
            var entree = Poser(new GameObject("nord-est"));
            entree.transform.SetParent(salle.transform, false);
            entree.transform.localPosition = new Vector3(7, 0, 7);
            salle.entrees = new[] { entree.transform };
            salle.horloge = horloge;
            var equipement = Poser(new GameObject("Équipement d'essai")).AddComponent<EquipementDuHeros>();
            equipement.fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);

            const string SALLE_DE_LA_RUN = "vague apres 2 : contact@nord-est\n";
            var run = Poser(new GameObject("Run d'essai")).AddComponent<ControleDeLaRun>();
            run.fichier = Fichier("serie 2 : premiere seconde\ngain salle 10\ngain cuivre 30\nprix commun 20\nprix rare 45\nprix legendaire 90\n");
            run.salles = new[] { Nommer(Fichier(SALLE_DE_LA_RUN), "premiere"), Nommer(Fichier(SALLE_DE_LA_RUN), "seconde") };
            run.salle = salle;
            run.heros = controle;
            run.horloge = horloge;
            run.equipement = equipement;
            run.Brancher();
            bandeau.run = run;

            double dureeDUnTemps = 60.0 / temps.tempo;
            void Image(double t)
            {
                source.TempsDsp = horloge.Depart + t * dureeDUnTemps;
                salle.Actualiser();
                run.Actualiser();
                bandeau.Actualiser();
            }
            Image(TEMPS_DE_L_ENTREE - 1);
            Assert.That(run.Partie, Is.False, "la run est partie avant le cercle : le test ne prouve rien");
            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            Image(TEMPS_DE_L_ENTREE + 0.5);
            Assert.That(run.Partie, Is.True, "le héros dans le cercle ne fait pas partir la run : le test ne prouve rien");
            Assert.That(bandeau.Visible, Is.True, "le bandeau se tait pendant la run : le test ne prouve rien");
            Assert.That(bandeau.Phrase, Does.StartWith("Salle 1 sur 2"));

            while (run.Run.Etat != EtatDeRun.Finie)
            {
                if (run.Run.Etat == EtatDeRun.EnSalle) run.Run.Nettoyer();
                run.Run.Prendre(run.Run.Portes.Count - 1);
            }
            Assert.That(run.Finie, Is.True, "la run n'est pas finie : le test ne prouve rien");
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "le bandeau parle une fois la run finie : l'écran de fin a la parole");
            Assert.That(bandeau.Phrase, Is.EqualTo(""));
            Assert.That(bandeau.Toile.enabled, Is.False, "le bandeau sans phrase laisse son fond à l'écran");
        }

        static TextAsset Nommer(TextAsset fichier, string nom)
        {
            fichier.name = nom;
            return fichier;
        }

        // ------------------------------- le combat du boss

        // Le bandeau relié au héros, à la salle, à la run et au boss d'essai, dans l'arène du boss montée loin de l'arène :
        // « Boss » pendant le combat, caché sous la pause et le boss tombé, et redit ce qu'il disait une fois le boss remis.
        public class FaceAuBoss : BossEnSceneEnEssai
        {
            BandeauDeLArene bandeauDuBoss;

            // Monte l'arène et pose le bandeau : son `Awake` le désactive sans héros ni réglages, donc l'objet est éteint le temps
            // de remplir ses champs.
            void Preparer()
            {
                Monter();
                var objet = Poser(new GameObject("Bandeau d'essai"));
                objet.SetActive(false);
                bandeauDuBoss = objet.AddComponent<BandeauDeLArene>();
                bandeauDuBoss.heros = controle;
                bandeauDuBoss.salle = salle;
                bandeauDuBoss.run = run;
                bandeauDuBoss.boss = boss;
                objet.SetActive(true);
                bandeauDuBoss.Actualiser();
            }

            // Une image du jeu, puis celle du bandeau.
            void ImageEtBandeau()
            {
                Image(ProchaineImage);
                bandeauDuBoss.Actualiser();
            }

            void VerifierCache(string quand)
            {
                Assert.That(bandeauDuBoss.Visible, Is.False, "le bandeau se voit " + quand);
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo(""), "le bandeau parle " + quand);
                Assert.That(bandeauDuBoss.Toile.enabled, Is.False, "le fond du bandeau reste à l'écran " + quand);
            }

            // Vide la part en cours ; joue jusqu'à la phase suivante, ou jusqu'à la chute si c'était le final.
            void PasserALaPhaseSuivanteOuTomber()
            {
                int phase = Combat.Phase;
                ViderLaPart();
                JouerJusqua(() => boss.Vaincu || Combat.Phase > phase, 10, "la phase " + (phase + 1) + " n'arrive pas, et le boss ne tombe pas");
            }

            [Test]
            public void AvantLEntreeLeBandeauNeDitPasBoss()
            {
                Preparer();
                Assert.That(boss.Engage, Is.False, "le boss est engagé avant l'entrée : le test ne prouve rien");
                Assert.That(bandeauDuBoss.Phrase, Is.Not.EqualTo(BandeauDeLArene.PHRASE_DU_BOSS), "le bandeau dit « Boss » avant le combat");
            }

            [Test]
            public void PendantLeCombatLeBandeauDitBossEtSeVoit()
            {
                Preparer();
                Entrer();
                ImageEtBandeau();
                Assert.That(boss.Engage, Is.True, "le boss n'est pas engagé : le test ne prouve rien");
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo("Boss"));
                Assert.That(bandeauDuBoss.Texte.text, Is.EqualTo("Boss"));
                Assert.That(bandeauDuBoss.Visible, Is.True);
                Assert.That(bandeauDuBoss.Toile.enabled, Is.True);
                AttendreLaPremierePhase();
                bandeauDuBoss.Actualiser();
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo("Boss"), "le bandeau ne dit plus « Boss » en pleine phase");
            }

            [Test]
            public void LaPauseOuverteCacheLeBandeauDuBossEtLeRend()
            {
                Preparer();
                Entrer();
                ImageEtBandeau();
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo("Boss"), "le bandeau ne dit pas « Boss » avant la pause : le test ne prouve rien");
                controle.CouperLesEntrees(true);
                bandeauDuBoss.Actualiser();
                VerifierCache("sous la pause");
                controle.CouperLesEntrees(false);
                bandeauDuBoss.Actualiser();
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo("Boss"), "la pause refermée, le bandeau ne dit plus « Boss »");
            }

            [Test]
            public void LeBossTombeLeBandeauSeCache()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                bandeauDuBoss.Actualiser();
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo("Boss"), "le bandeau ne dit pas « Boss » avant la chute : le test ne prouve rien");
                while (!boss.Vaincu)
                {
                    PasserALaPhaseSuivanteOuTomber();
                    bandeauDuBoss.Actualiser();
                }
                VerifierCache("le boss tombé : l'écran de sa défaite a la parole");
            }

            [Test]
            public void ApresLaRemiseLeBandeauRedisCeQuIlDisaitAvantLEntree()
            {
                Preparer();
                string avant = bandeauDuBoss.Phrase;
                Entrer();
                AttendreLaPremierePhase();
                bandeauDuBoss.Actualiser();
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo("Boss"), "le bandeau ne dit pas « Boss » pendant le combat : le test ne prouve rien");
                boss.Remettre();
                salle.Remettre();
                ImageEtBandeau();
                Assert.That(boss.Engage, Is.False);
                Assert.That(bandeauDuBoss.Phrase, Is.EqualTo(avant), "après la remise, le bandeau ne dit pas ce qu'il disait avant l'entrée");
                Assert.That(bandeauDuBoss.Visible, Is.EqualTo(avant.Length > 0));
            }
        }
    }
}
