using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La jauge de vie : elle n'a aucune toile avant d'être fabriquée, porte une marque par point de vie du réglage,
    // éteint autant de marques que de dégâts reçus, et tire couleurs, taille et écart de la donnée ; elle porte le mot
    // « Vie » devant ses marques, hors d'elles ; les couleurs livrées sont froides, jamais rouges. Le héros est posé loin de l'arène, tout est détruit après chaque test.
    public class JaugeDeVieTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, -300);
        const int POINTS_EN_PLUS = 3;
        const int DEGATS_RECUS = 2;
        const float TOLERANCE = 1e-3f;

        ReglagesDuHeros reglages;
        ControleDuHeros controle;
        JaugeDeVie jauge;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            var objet = new GameObject("Héros d'essai");
            objet.AddComponent<MeshRenderer>();
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(AILLEURS + Vector3.up);

            jauge = new GameObject("Jauge d'essai").AddComponent<JaugeDeVie>();
            jauge.heros = controle;
        }

        [TearDown]
        public void Ranger()
        {
            Object.DestroyImmediate(jauge.gameObject);
            Object.DestroyImmediate(controle.gameObject);
            Object.DestroyImmediate(reglages);
        }

        [Test]
        public void AvantFabriquerLaJaugeNAAucuneToile()
        {
            Assert.That(jauge.Toile, Is.Null, "la jauge a une toile avant d'être fabriquée");
            Assert.That(jauge.GetComponentInChildren<Canvas>(true), Is.Null, "l'objet porte un Canvas avant Fabriquer()");
            Assert.That(jauge.Marques, Is.Empty, "la jauge a des marques avant d'être fabriquée");
        }

        [Test]
        public void LaToileEstUneToileDEcranPoseeEnfantDeLObjet()
        {
            jauge.Fabriquer();
            Assert.That(jauge.Toile, Is.Not.Null, "Fabriquer() ne crée pas de toile");
            Assert.That(jauge.Toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay), "la toile n'est pas posée par-dessus l'écran");
            Assert.That(jauge.Toile.transform.parent, Is.EqualTo(jauge.transform), "la toile n'est pas l'enfant de la jauge");
        }

        [Test]
        public void ILYAUneMarqueParPointDeVie()
        {
            Assert.That(reglages.pointsDeVie, Is.GreaterThan(1), "le réglage n'a pas assez de points de vie pour que le test prouve quelque chose");
            jauge.Fabriquer();
            Assert.That(jauge.Marques.Count, Is.EqualTo(reglages.pointsDeVie), "il n'y a pas une marque par point de vie");
        }

        [Test]
        public void UnReglageAvecPlusDePointsDonnePlusDeMarques()
        {
            reglages.pointsDeVie += POINTS_EN_PLUS;
            jauge.Fabriquer();
            Assert.That(jauge.Marques.Count, Is.EqualTo(reglages.pointsDeVie), "le nombre de marques ne suit pas le réglage");
        }

        [Test]
        public void FabriquerDeuxFoisNeFaitQuUneToile()
        {
            jauge.Fabriquer();
            var toile = jauge.Toile;
            int marques = jauge.Marques.Count;
            jauge.Fabriquer();
            Assert.That(jauge.Toile, Is.SameAs(toile), "la deuxième fabrication a remplacé la toile");
            Assert.That(jauge.GetComponentsInChildren<Canvas>(true).Length, Is.EqualTo(1), "il y a plus d'une toile sous la jauge");
            Assert.That(jauge.Marques.Count, Is.EqualTo(marques), "la deuxième fabrication a ajouté des marques");
        }

        [Test]
        public void ActualiserFabriqueLaToileSiCeNEstPasFait()
        {
            jauge.Actualiser();
            Assert.That(jauge.Toile, Is.Not.Null, "Actualiser() ne fabrique pas la toile");
            Assert.That(jauge.Marques.Count, Is.EqualTo(reglages.pointsDeVie), "Actualiser() ne fabrique pas une marque par point de vie");
        }

        [Test]
        public void AuDepartToutesLesMarquesSontAllumees()
        {
            jauge.Fabriquer();
            jauge.Actualiser();
            Assert.That(jauge.MarquesAllumees, Is.EqualTo(reglages.pointsDeVie), "des marques sont éteintes au départ");
        }

        [Test]
        public void UnCoupRecuEteintAutantDeMarquesQueSesDegats()
        {
            Assert.That(reglages.pointsDeVie, Is.GreaterThan(DEGATS_RECUS), "le réglage n'a pas assez de points de vie pour que le test prouve quelque chose");
            jauge.Fabriquer();
            controle.Recevoir(DEGATS_RECUS);
            jauge.Actualiser();
            int restants = reglages.pointsDeVie - DEGATS_RECUS;
            Assert.That(jauge.MarquesAllumees, Is.EqualTo(restants), "le coup n'éteint pas autant de marques que de dégâts");
            for (int i = 0; i < jauge.Marques.Count; i++)
            {
                var attendue = i < restants ? reglages.couleurDUnPointDeVie : reglages.couleurDUnPointPerdu;
                Assert.That(jauge.Marques[i].color, Is.EqualTo(attendue), "la marque " + i + " n'a pas la couleur de son état : ce sont les dernières qui s'éteignent");
            }
        }

        [Test]
        public void AZeroAucuneMarqueNEstAllumee()
        {
            jauge.Fabriquer();
            controle.Recevoir(reglages.pointsDeVie);
            jauge.Actualiser();
            Assert.That(controle.PointsDeVie, Is.EqualTo(0), "le héros garde des points de vie : le test ne prouve rien");
            Assert.That(jauge.MarquesAllumees, Is.EqualTo(0), "des marques restent allumées à zéro point de vie");
            Assert.That(jauge.Marques.Count, Is.EqualTo(reglages.pointsDeVie), "les marques éteintes disparaissent");
        }

        [Test]
        public void LesCouleursSontCellesDeLaDonnee()
        {
            jauge.Fabriquer();
            controle.Recevoir(1);
            jauge.Actualiser();
            Assert.That(jauge.Marques[0].color, Is.EqualTo(reglages.couleurDUnPointDeVie), "une marque allumée n'a pas la couleur d'un point de vie du réglage");
            Assert.That(jauge.Marques[jauge.Marques.Count - 1].color, Is.EqualTo(reglages.couleurDUnPointPerdu), "une marque éteinte n'a pas la couleur d'un point perdu du réglage");

            reglages.couleurDUnPointDeVie = new Color(0.1f, 0.9f, 0.3f, 1);
            reglages.couleurDUnPointPerdu = new Color(0.4f, 0.3f, 0.8f, 0.5f);
            jauge.Actualiser();
            Assert.That(jauge.Marques[0].color, Is.EqualTo(reglages.couleurDUnPointDeVie), "changer la couleur du réglage ne change pas la marque allumée");
            Assert.That(jauge.Marques[jauge.Marques.Count - 1].color, Is.EqualTo(reglages.couleurDUnPointPerdu), "changer la couleur du réglage ne change pas la marque éteinte");
        }

        [Test]
        public void LesCouleursDuReglageLivreSontFroidesJamaisRouges()
        {
            var couleurs = new[] { reglages.couleurDUnPointDeVie, reglages.couleurDUnPointPerdu, reglages.couleurDuMotVie };
            foreach (var couleur in couleurs)
            {
                Assert.That(couleur.a, Is.GreaterThan(0), "une couleur de la jauge est invisible : " + couleur);
                Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la couleur n'est pas froide, son rouge dépasse son bleu : " + couleur);
                Assert.That(couleur.r, Is.LessThan(Mathf.Max(couleur.g, couleur.b)), "le rouge domine la couleur, qui est celle du danger : " + couleur);
            }
        }

        [Test]
        public void LaTailleEtLEcartViennentDeLaDonnee()
        {
            reglages.tailleDUneMarque += 5;
            reglages.ecartEntreLesMarques += 3;
            reglages.margeDeLaJauge += 7;
            jauge.Fabriquer();
            var premiere = jauge.Marques[0].rectTransform;
            var deuxieme = jauge.Marques[1].rectTransform;
            Assert.That(premiere.sizeDelta.x, Is.EqualTo(reglages.tailleDUneMarque).Within(TOLERANCE), "la largeur de la marque ne vient pas du réglage");
            Assert.That(premiere.sizeDelta.y, Is.EqualTo(reglages.tailleDUneMarque).Within(TOLERANCE), "la marque n'est pas carrée");
            Assert.That(deuxieme.anchoredPosition.x - premiere.anchoredPosition.x, Is.EqualTo(reglages.tailleDUneMarque + reglages.ecartEntreLesMarques).Within(TOLERANCE),
                "le décalage de la deuxième marque n'est pas la taille plus l'écart du réglage");
            Assert.That(premiere.anchoredPosition.x, Is.EqualTo(reglages.margeDeLaJauge + reglages.largeurDuMotVie + reglages.ecartDuMotVie).Within(TOLERANCE),
                "la première marque n'est pas à la marge du bord gauche, plus la place du mot « Vie »");
            Assert.That(premiere.anchoredPosition.y, Is.EqualTo(-reglages.margeDeLaJauge).Within(TOLERANCE), "la première marque n'est pas à la marge du bord haut");
            Assert.That(deuxieme.anchoredPosition.y, Is.EqualTo(premiere.anchoredPosition.y).Within(TOLERANCE), "les marques ne sont pas alignées");
        }

        [Test]
        public void LeMotVieEstDevantLesMarquesAuCoinHautGauche()
        {
            Assert.That(jauge.MotVie, Is.Null, "le mot « Vie » existe avant Fabriquer()");
            Assert.That(reglages.tailleDuMotVie, Is.GreaterThan(0), "la taille du mot n'est pas réglée");
            Assert.That(reglages.largeurDuMotVie, Is.GreaterThan(0), "la largeur du mot n'est pas réglée");
            Assert.That(reglages.ecartDuMotVie, Is.GreaterThan(0), "l'écart du mot n'est pas réglé");
            jauge.Fabriquer();
            var mot = jauge.MotVie;
            Assert.That(mot, Is.Not.Null, "Fabriquer() ne fabrique pas le mot « Vie »");
            Assert.That(mot.text, Is.EqualTo("Vie"));
            Assert.That(mot.enabled, Is.True, "le mot « Vie » est caché");
            Assert.That(mot.transform.parent, Is.EqualTo(jauge.Toile.transform), "le mot n'est pas sur la toile de la jauge");
            Assert.That(jauge.Marques, Has.None.Matches<Image>(m => m.gameObject == mot.gameObject), "le mot « Vie » est compté parmi les marques");
            Assert.That(jauge.Toile.GetComponentsInChildren<Image>(true).Length, Is.EqualTo(reglages.pointsDeVie), "la toile porte une image de plus que les marques");

            var rect = mot.rectTransform;
            Assert.That(rect.anchorMin, Is.EqualTo(new Vector2(0, 1)), "le mot n'est pas ancré au coin haut gauche");
            Assert.That(rect.anchoredPosition.x, Is.EqualTo(reglages.margeDeLaJauge).Within(TOLERANCE), "le mot n'est pas à la marge du bord gauche");
            Assert.That(rect.anchoredPosition.y, Is.EqualTo(-reglages.margeDeLaJauge).Within(TOLERANCE), "le mot n'est pas à la marge du bord haut");
            Assert.That(rect.sizeDelta.x, Is.EqualTo(reglages.largeurDuMotVie).Within(TOLERANCE), "la largeur du mot ne vient pas du réglage");
            Assert.That(rect.sizeDelta.y, Is.EqualTo(reglages.tailleDUneMarque).Within(TOLERANCE), "le mot n'a pas la hauteur d'une marque : il ne serait pas centré sur elles");
            Assert.That(mot.alignment, Is.EqualTo(TextAnchor.MiddleLeft));
            Assert.That(mot.fontSize, Is.EqualTo(reglages.tailleDuMotVie), "la taille du mot ne vient pas du réglage");
            Assert.That(mot.color, Is.EqualTo(reglages.couleurDuMotVie), "la couleur du mot ne vient pas du réglage");
            Assert.That(mot.raycastTarget, Is.False, "le mot reçoit des clics");

            float finDuMot = rect.anchoredPosition.x + reglages.largeurDuMotVie;
            Assert.That(jauge.Marques[0].rectTransform.anchoredPosition.x - finDuMot, Is.EqualTo(reglages.ecartDuMotVie).Within(TOLERANCE),
                "l'écart entre le mot et la première marque ne vient pas du réglage");
        }

        [Test]
        public void LeMotVieTientDansSaPlace()
        {
            jauge.Fabriquer();
            Assert.That(jauge.MotVie.preferredWidth, Is.LessThanOrEqualTo(reglages.largeurDuMotVie), "le mot « Vie » déborde la largeur que le réglage lui laisse : il toucherait les marques");
            Assert.That(jauge.MotVie.preferredHeight, Is.LessThanOrEqualTo(reglages.tailleDUneMarque), "le mot « Vie » est plus haut qu'une marque");
        }

        [Test]
        public void LeMotVieNeChangePasQuandLaVieBaisseEtNeCompteQueLesMarques()
        {
            jauge.Fabriquer();
            controle.Recevoir(DEGATS_RECUS);
            jauge.Actualiser();
            Assert.That(jauge.MotVie.color, Is.EqualTo(reglages.couleurDuMotVie), "le mot change de couleur avec la vie");
            Assert.That(jauge.MotVie.text, Is.EqualTo("Vie"));
            Assert.That(jauge.MarquesAllumees, Is.EqualTo(reglages.pointsDeVie - DEGATS_RECUS), "le mot fausse le compte des marques allumées");
            Assert.That(jauge.Marques.Count, Is.EqualTo(reglages.pointsDeVie));
        }

        [Test]
        public void LesReglagesDuMotViePlacentLeMotEtLesMarques()
        {
            reglages.largeurDuMotVie += 11;
            reglages.ecartDuMotVie += 5;
            reglages.tailleDuMotVie += 4;
            jauge.Fabriquer();
            Assert.That(jauge.MotVie.rectTransform.sizeDelta.x, Is.EqualTo(reglages.largeurDuMotVie).Within(TOLERANCE));
            Assert.That(jauge.MotVie.fontSize, Is.EqualTo(reglages.tailleDuMotVie));
            Assert.That(jauge.Marques[0].rectTransform.anchoredPosition.x, Is.EqualTo(reglages.margeDeLaJauge + reglages.largeurDuMotVie + reglages.ecartDuMotVie).Within(TOLERANCE),
                "la première marque ne suit pas la largeur et l'écart du mot");
        }

        [Test]
        public void SansHerosLaJaugeSeDesactiveEtNeFaitRien()
        {
            var support = new GameObject("Jauge sans héros");
            var seule = support.AddComponent<JaugeDeVie>();
            try
            {
                // Hors du mode Jeu, Unity n'appelle pas Awake : le test l'appelle comme il le ferait au démarrage.
                LogAssert.Expect(LogType.Error, new Regex("JAUGE DE VIE"));
                typeof(JaugeDeVie).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(seule, null);
                Assert.That(seule.enabled, Is.False, "la jauge sans héros reste active");
                seule.Actualiser();
                seule.Fabriquer();
                Assert.That(seule.Toile, Is.Null, "la jauge sans héros fabrique une toile");
            }
            finally
            {
                Object.DestroyImmediate(support);
            }
        }
    }
}
