using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le compteur du combo : il dit la valeur du combo et se cache tant qu'elle est nulle, se pose au point d'écran de
    // l'épaule du héros plus son décalage, suit le héros quand il bouge, et ne fabrique sa toile qu'une fois ; son mot
    // « combo » suit le nombre à l'écart du réglage et se cache avec lui. Le héros,
    // le combo et une caméra d'essai sont posés loin de l'arène et détruits après chaque test. Tous les chiffres viennent
    // des réglages livrés.
    public class CompteurDuComboTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);

        ReglagesDuHeros reglagesDuHeros;
        ReglagesDesCouches couches;
        ControleDuHeros controle;
        ComboDuHeros combo;
        CompteurDuCombo compteur;
        Camera vue;
        readonly List<GameObject> poses = new List<GameObject>();

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            couches = CouchesEnSceneTests.CouchesLivrees();

            controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglagesDuHeros;
            controle.Placer(AILLEURS + Vector3.up);

            vue = Poser(new GameObject("Caméra d'essai")).AddComponent<Camera>();
            vue.transform.position = controle.transform.position + new Vector3(0, 12, -12);
            vue.transform.LookAt(controle.transform);

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.reglages = couches;

            compteur = Poser(new GameObject("Compteur d'essai")).AddComponent<CompteurDuCombo>();
            compteur.combo = combo;
            compteur.heros = controle;
            compteur.vue = vue;
            compteur.Fabriquer();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglagesDuHeros);
            Object.DestroyImmediate(couches);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        void Monter(int gestes)
        {
            for (int i = 0; i < gestes; i++) combo.Combo.GesteJuste(i, i);
        }

        // Le point d'écran où le nombre doit se poser : l'épaule du héros, vue par la caméra, plus le décalage.
        Vector2 Attendu()
        {
            var point = vue.WorldToScreenPoint(controle.transform.position + Vector3.up * couches.hauteurDuCompteur);
            return new Vector2(point.x, point.y) + couches.decalageDuCompteur;
        }

        [Test]
        public void AComboNulLeCompteurEstCache()
        {
            compteur.Actualiser();

            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(compteur.Visible, Is.False);
            Assert.That(compteur.Texte, Is.Empty);
        }

        [Test]
        public void LeNombreAfficheSuitLeCombo()
        {
            Monter(7);
            compteur.Actualiser();
            Assert.That(compteur.Visible, Is.True);
            Assert.That(compteur.Texte, Is.EqualTo("7"));

            Monter(5);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("12"));

            combo.RecevoirUnCoup();
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo((12 - couches.chuteSurUnCoup).ToString()), "un coup reçu ne fait pas retomber le compteur");
        }

        [Test]
        public void LeCompteurSePoseAuDessusDeLEpauleDuHeros()
        {
            Monter(3);
            compteur.Actualiser();

            Assert.That(compteur.PositionALEcran.x, Is.EqualTo(Attendu().x).Within(1e-3));
            Assert.That(compteur.PositionALEcran.y, Is.EqualTo(Attendu().y).Within(1e-3));
            var pose = compteur.Affichage.rectTransform.anchoredPosition * compteur.Toile.scaleFactor;
            Assert.That(pose.x, Is.EqualTo(Attendu().x).Within(1e-3), "le nombre n'est pas posé à son point d'écran");
            Assert.That(pose.y, Is.EqualTo(Attendu().y).Within(1e-3));
            var pieds = vue.WorldToScreenPoint(controle.transform.position);
            Assert.That(compteur.PositionALEcran.y, Is.GreaterThan(pieds.y), "le compteur n'est pas au-dessus du héros");
        }

        [Test]
        public void LeCompteurSuitLeHerosALEcran()
        {
            Monter(3);
            compteur.Actualiser();
            var avant = compteur.PositionALEcran;

            controle.Placer(controle.transform.position + Vector3.right * 2);
            compteur.Actualiser();
            var droite = compteur.PositionALEcran;
            Assert.That(droite.x, Is.GreaterThan(avant.x), "le héros va à droite, le compteur ne le suit pas");
            Assert.That(droite.x, Is.EqualTo(Attendu().x).Within(1e-3));

            controle.Placer(controle.transform.position + Vector3.forward * 2);
            compteur.Actualiser();
            Assert.That(compteur.PositionALEcran.y, Is.GreaterThan(droite.y), "le héros monte à l'écran, le compteur ne le suit pas");
            Assert.That(compteur.PositionALEcran.y, Is.EqualTo(Attendu().y).Within(1e-3));
        }

        [Test]
        public void DerriereLaCameraLeCompteurSeCache()
        {
            Monter(3);
            vue.transform.position = controle.transform.position + new Vector3(0, 0, 5);
            vue.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            compteur.Actualiser();

            Assert.That(compteur.Visible, Is.False);
        }

        [Test]
        public void LeTexteNeSeReecritQueQuandLeComboChange()
        {
            Monter(5);
            compteur.Actualiser();
            string avant = compteur.Affichage.text;
            for (int i = 0; i < 10; i++) compteur.Actualiser();
            Assert.That(compteur.Affichage.text, Is.SameAs(avant), "le texte est refait aux images où le combo ne bouge pas");

            Monter(1);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("6"));
        }

        [Test]
        public void LaToileNEstFabriqueeQuUneFois()
        {
            var toile = compteur.Toile;
            compteur.Fabriquer();
            compteur.Actualiser();

            Assert.That(toile, Is.Not.Null);
            Assert.That(compteur.Toile, Is.SameAs(toile));
            Assert.That(compteur.GetComponentsInChildren<Canvas>(true), Has.Length.EqualTo(1));
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
        }

        [Test]
        public void LeNombreALaCouleurEtLaTailleDuReglage()
        {
            Assert.That(compteur.Couleur, Is.EqualTo(couches.couleurDuCompteur));
            Assert.That(compteur.Affichage.fontSize, Is.EqualTo(couches.tailleDuCompteur));
        }

        // Le point où le mot doit se poser : à la fin du nombre, plus l'écart du réglage, sur la même ligne.
        Vector2 MotAttendu()
        {
            var nombre = compteur.Affichage.rectTransform.anchoredPosition;
            return new Vector2(nombre.x + compteur.Affichage.preferredWidth + couches.ecartDuMotCombo, nombre.y);
        }

        [Test]
        public void LeMotComboEstFabriqueAvecLeNombreEtPorteLeReglage()
        {
            Assert.That(couches.tailleDuMotCombo, Is.GreaterThan(0), "la taille du mot n'est pas réglée");
            Assert.That(couches.ecartDuMotCombo, Is.GreaterThan(0), "l'écart du mot n'est pas réglé");
            var mot = compteur.Mot;
            Assert.That(mot, Is.Not.Null, "Fabriquer() ne fabrique pas le mot « combo »");
            Assert.That(mot.text, Is.EqualTo("combo"));
            Assert.That(mot.transform.parent, Is.EqualTo(compteur.Toile.transform), "le mot n'est pas sur la toile du compteur");
            Assert.That(mot, Is.Not.SameAs(compteur.Affichage), "le mot est le nombre lui-même");
            Assert.That(mot.fontSize, Is.EqualTo(couches.tailleDuMotCombo), "la taille du mot ne vient pas du réglage");
            Assert.That(mot.color, Is.EqualTo(couches.couleurDuMotCombo), "la couleur du mot ne vient pas du réglage");
            Assert.That(mot.raycastTarget, Is.False, "le mot reçoit des clics");
            Assert.That(compteur.Affichage.text, Is.Not.EqualTo("combo"), "le nombre porte le mot : il ne se lirait plus comme un nombre");
        }

        [Test]
        public void LeMotComboSuitLeNombreAvecLEcartDuReglage()
        {
            Monter(7);
            compteur.Actualiser();
            var attendu = MotAttendu();
            var pose = compteur.Mot.rectTransform.anchoredPosition;
            Assert.That(pose.x, Is.EqualTo(attendu.x).Within(1e-3), "le mot n'est pas à la fin du nombre plus l'écart du réglage");
            Assert.That(pose.y, Is.EqualTo(attendu.y).Within(1e-3), "le mot n'est pas sur la ligne du nombre");
            Assert.That(compteur.Mot.alignment, Is.EqualTo(compteur.Affichage.alignment), "le mot et le nombre ne s'alignent pas pareil");

            couches.ecartDuMotCombo += 9;
            compteur.Actualiser();
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.EqualTo(MotAttendu().x).Within(1e-3), "l'écart du réglage ne déplace pas le mot");

            controle.Placer(controle.transform.position + Vector3.right * 2);
            compteur.Actualiser();
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.EqualTo(MotAttendu().x).Within(1e-3), "le mot ne suit pas le nombre quand le héros bouge");
        }

        [Test]
        public void LeMotComboSeDecaleQuandLeNombreSAllonge()
        {
            Monter(7);
            compteur.Actualiser();
            float unChiffre = compteur.Mot.rectTransform.anchoredPosition.x;
            Monter(5);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("12"));
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.GreaterThan(unChiffre), "le mot ne s'écarte pas quand le nombre prend un chiffre de plus");
            Assert.That(compteur.Mot.rectTransform.anchoredPosition.x, Is.EqualTo(MotAttendu().x).Within(1e-3));
        }

        [Test]
        public void LeMotComboSeCacheAvecLeNombreAZero()
        {
            compteur.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(compteur.Visible, Is.False);
            Assert.That(compteur.MotVisible, Is.False, "le mot « combo » reste affiché à combo nul");

            Monter(3);
            compteur.Actualiser();
            Assert.That(compteur.Visible, Is.True);
            Assert.That(compteur.MotVisible, Is.True, "le mot « combo » ne se montre pas avec le nombre");

            combo.RecevoirUnCoup();
            compteur.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(0), "un coup reçu ne ramène pas le combo à zéro : le test ne prouve rien");
            Assert.That(compteur.MotVisible, Is.False, "le mot reste après la chute du combo à zéro");
        }

        [Test]
        public void DerriereLaCameraLeMotComboSeCacheAvecLeNombre()
        {
            Monter(3);
            vue.transform.position = controle.transform.position + new Vector3(0, 0, 5);
            vue.transform.rotation = Quaternion.LookRotation(Vector3.forward);
            compteur.Actualiser();
            Assert.That(compteur.Visible, Is.False);
            Assert.That(compteur.MotVisible, Is.False, "le mot « combo » reste affiché quand le héros est derrière la caméra");
        }

        [Test]
        public void LeMotComboALaCouleurFroideDuReglageLivre()
        {
            var couleur = couches.couleurDuMotCombo;
            Assert.That(couleur.a, Is.GreaterThan(0), "la couleur du mot est invisible");
            Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la couleur du mot n'est pas froide : " + couleur);
            Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine la couleur du mot, qui est celle du danger : " + couleur);
        }

        [Test]
        public void LeNombreGardeSonTexteSaPositionEtSaCouleurAvecLeMot()
        {
            Monter(4);
            compteur.Actualiser();
            Assert.That(compteur.Texte, Is.EqualTo("4"), "le nombre ne dit plus que la valeur du combo");
            Assert.That(compteur.PositionALEcran.x, Is.EqualTo(Attendu().x).Within(1e-3), "le mot déplace le nombre");
            Assert.That(compteur.Couleur, Is.EqualTo(couches.couleurDuCompteur));
        }
    }
}
