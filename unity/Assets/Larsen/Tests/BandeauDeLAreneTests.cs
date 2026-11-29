using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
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
    // fois, sous celle de la pause, sans entrée. Il dit l'attente de l'ennemi tant qu'il attend, la chute du héros quand
    // il est tombé, et se cache sinon et tant qu'un écran a pris la main. Son rectangle se calcule de ses réglages, son
    // texte y tient, et sa géométrie se prouve avec la caméra de la scène : à plusieurs résolutions, il ne couvre ni le
    // héros, ni le disque de sol autour de lui, ni la jauge de vie, ni l'ennemi qui attend à sa place.
    public class BandeauDeLAreneTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);
        const float TOLERANCE = 1e-3f;
        const int POINTS_DU_CERCLE = 32;

        ReglagesDuHeros reglages;
        ReglagesDeLEnnemi reglagesDeLEnnemi;
        ControleDuHeros controle;
        ControleDeLEnnemi ennemi;
        BandeauDeLArene bandeau;
        readonly List<GameObject> poses = new List<GameObject>();

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            reglagesDeLEnnemi = EnnemiTests.ReglageLivre();

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            ennemi = Poser(new GameObject("Ennemi d'essai")).AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = reglagesDeLEnnemi;
            ennemi.heros = controle;
            ennemi.Poser(controle.transform.position + Vector3.right * (reglagesDeLEnnemi.porteeDEveil * 3));
            Physics.SyncTransforms();

            bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.ennemi = ennemi;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
            Object.DestroyImmediate(reglagesDeLEnnemi);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // ------------------------------- ce qu'il dit

        [Test]
        public void LesPhrasesDisentLAttenteLeMannequinEtLaChute()
        {
            Assert.That(BandeauDeLArene.PHRASE_DE_L_ATTENTE, Does.Contain("ennemi").And.Contain("attend").And.Contain("approche"));
            Assert.That(BandeauDeLArene.PHRASE_DE_L_ATTENTE, Does.Contain("mannequin").And.Contain("sans riposter"), "le bandeau ne dit pas ce qu'est le cylindre clair");
            Assert.That(BandeauDeLArene.PHRASE_DE_LA_CHUTE, Does.Contain("tombé").And.Contain("recommence"));
        }

        [TestCase(false, false, true, BandeauDeLArene.PHRASE_DE_L_ATTENTE)]
        [TestCase(false, true, true, BandeauDeLArene.PHRASE_DE_LA_CHUTE)]
        [TestCase(false, true, false, BandeauDeLArene.PHRASE_DE_LA_CHUTE)]
        [TestCase(false, false, false, "")]
        [TestCase(true, false, true, "")]
        [TestCase(true, true, true, "")]
        public void LaChutePasseAvantLAttenteEtUnEcranOuvertCacheTout(bool ecranOuvert, bool tombe, bool attente, string attendue)
        {
            Assert.That(BandeauDeLArene.PhraseAMontrer(ecranOuvert, tombe, attente), Is.EqualTo(attendue));
        }

        [Test]
        public void TantQueLEnnemiAttendLeBandeauLeDitPuisSEfface()
        {
            bandeau.Actualiser();
            Assert.That(ennemi.Eveille, Is.False, "l'ennemi lointain n'attend pas : le test ne prouve rien");
            Assert.That(bandeau.Visible, Is.True, "le bandeau ne se montre pas alors que l'ennemi attend");
            Assert.That(bandeau.Phrase, Is.EqualTo(BandeauDeLArene.PHRASE_DE_L_ATTENTE));
            Assert.That(bandeau.Texte.text, Is.EqualTo(BandeauDeLArene.PHRASE_DE_L_ATTENTE));
            Assert.That(bandeau.Toile.enabled, Is.True);

            ennemi.Automate.Eveiller();
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "l'ennemi éveillé, le bandeau dit encore qu'il attend");
            Assert.That(bandeau.Toile.enabled, Is.False, "le bandeau sans phrase laisse son fond à l'écran");
        }

        [Test]
        public void QuandLeHerosTombeLeBandeauLeDit()
        {
            ennemi.Automate.Eveiller();
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False);
            controle.Recevoir(reglages.pointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo(BandeauDeLArene.PHRASE_DE_LA_CHUTE), "le héros tombé, le bandeau ne le dit pas");
            Assert.That(bandeau.Toile.enabled, Is.True);
        }

        [Test]
        public void LaPauseOuverteCacheLeBandeau()
        {
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.True);
            controle.CouperLesEntrees(true);
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "le bandeau reste sous la pause");
            controle.CouperLesEntrees(false);
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.True, "la pause refermée, le bandeau ne revient pas");
        }

        [Test]
        public void SansEnnemiLeBandeauNeDitQueLaChute()
        {
            bandeau.ennemi = null;
            bandeau.Actualiser();
            Assert.That(bandeau.Visible, Is.False, "sans ennemi, le bandeau annonce une attente");
            controle.Recevoir(reglages.pointsDeVie);
            bandeau.Actualiser();
            Assert.That(bandeau.Phrase, Is.EqualTo(BandeauDeLArene.PHRASE_DE_LA_CHUTE));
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
        [TestCase(BandeauDeLArene.PHRASE_DE_L_ATTENTE)]
        [TestCase(BandeauDeLArene.PHRASE_DE_LA_CHUTE)]
        public void ChaquePhraseTientDansLeBandeau(string phrase)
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

        [Test]
        public void UnBandeauTropEtroitFaitDeborderLaPhraseEtLeControleLeVoit()
        {
            bandeau.Fabriquer();
            var texte = bandeau.Texte;
            float largeur = (reglages.largeurDuBandeau - reglages.rembourrageDuBandeau * 2) / 3;
            float hauteur = reglages.rangeesDuBandeau * reglages.hauteurDUneRangeeDuBandeau;
            var reglagesDuTexte = texte.GetGenerationSettings(new Vector2(largeur, 0));
            float mesuree = texte.cachedTextGeneratorForLayout.GetPreferredHeight(BandeauDeLArene.PHRASE_DE_L_ATTENTE, reglagesDuTexte) / texte.pixelsPerUnit;
            Assert.That(mesuree, Is.GreaterThan(hauteur), "un bandeau trois fois plus étroit ne fait pas déborder la phrase : la preuve ne sait pas échouer");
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

        [TestCase(1280, 720, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLEnnemiQuiAttend_1280x720")]
        [TestCase(1600, 900, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLEnnemiQuiAttend_1600x900")]
        [TestCase(1920, 1080, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLEnnemiQuiAttend_1920x1080")]
        [TestCase(1280, 800, TestName = "LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLEnnemiQuiAttend_1280x800_SteamDeck")]
        public void LeBandeauNeCouvreNiLeHerosNiLeDisqueNiLaJaugeNiLEnnemiQuiAttend(int largeur, int hauteur)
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

                // L'ennemi qui attend à sa place se voit : ni ses pieds, ni sa tête, ni ses flancs ne passent sous le bandeau.
                var ennemiDeLaScene = Premier<ControleDeLEnnemi>(scene);
                var corps = ennemiDeLaScene.CorpsDeLEnnemi;
                var ou = ennemiDeLaScene.transform.position;
                var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized * corps.radius;
                var surLEnnemi = new List<Vector2>();
                foreach (float hauteurDuPoint in new[] { corps.center.y - corps.height / 2, corps.center.y, corps.center.y + corps.height / 2 })
                    foreach (var cote in new[] { -droite, Vector3.zero, droite })
                        surLEnnemi.Add(PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, ou + Vector3.up * hauteurDuPoint + cote));
                var caches = PanneauDesCommandes.Fautes(rect, PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, ou), surLEnnemi);
                Assert.That(caches, Is.Empty, "à " + largeur + " × " + hauteur + ", le bandeau " + rect + " cache l'ennemi qui attend :\n" + string.Join("\n", caches));
            });
        }

        // Un bandeau élargi jusqu'au milieu de l'écran passe sur l'ennemi qui attend : le contrôle le voit.
        [Test]
        public void UnBandeauElargiJusquAuMilieuCacheLEnnemiQuiAttendEtLeControleLeVoit()
        {
            DansLaScene(scene =>
            {
                var camera = Premier<Camera>(scene);
                var ennemiDeLaScene = Premier<ControleDeLEnnemi>(scene);
                var corps = ennemiDeLaScene.CorpsDeLEnnemi;
                var ou = ennemiDeLaScene.transform.position;
                var tete = PanneauDesCommandes.PointALEcran(camera, 1280, 720, ou + Vector3.up * (corps.center.y + corps.height / 2));
                var pieds = PanneauDesCommandes.PointALEcran(camera, 1280, 720, ou + Vector3.up * (corps.center.y - corps.height / 2));
                reglages.largeurDuBandeau = 1280 - reglages.margeDuBandeau * 2;
                reglages.rangeesDuBandeau *= 12;
                var fautes = PanneauDesCommandes.Fautes(BandeauDeLArene.Rectangle(reglages, 1280, 720), PanneauDesCommandes.PointALEcran(camera, 1280, 720, ou), new List<Vector2> { tete, pieds });
                Assert.That(fautes, Is.Not.Empty, "un bandeau sur toute la largeur ne cache pas l'ennemi qui attend : la preuve ne sait pas échouer");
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
    }
}
