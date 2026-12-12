using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'aimantation de l'attaque : sans visée à la souris, le coup tourne vers la cible touchable la plus proche, à la
    // portée de l'aimantation et dans son cône autour de l'axe du stick (ou du regard), d'au plus l'angle d'aimantation.
    //   - La rotation seule (`ControleDuHeros.Tourner`) : vers la cible du cône, de l'angle maximal au plus, rien hors du
    //     cône.
    //   - En scène, sur des mannequins : le coup tourne vers la cible du cône, la plus proche quand il y en a deux ; rien ne
    //     tourne hors du cône, hors de portée ni avec la visée de la souris ; le héros ne bouge pas. Un appui gardé
    //     s'aimante quand il part. Un angle réglé au-dessus de son plafond est ramené au plafond.
    // Tous les chiffres de jeu viennent des réglages livrés ; les angles des cibles et les tolérances sont ceux du test.
    public class AimantationTests
    {
        static readonly Vector3 AILLEURS = new Vector3(600, 1, 600);
        const float TOLERANCE_DEG = 0.1f;

        ReglagesDuHeros r;
        ControleDuHeros controle;
        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer()
        {
            r = HerosTests.ReglageLivre();
            var objet = new GameObject("Héros aimanté");
            aDetruire.Add(objet);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            controle.Placer(AILLEURS);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
            Object.DestroyImmediate(r);
        }

        // La direction au sol à `angle` degrés de l'avant (+z), comptés vers la droite (+x).
        static Vector2 Direction(float angle) => new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad));

        // L'angle de `v` depuis l'avant (+z), compté vers la droite (+x).
        static float Angle(Vector2 v) => -Vector2.SignedAngle(Vector2.up, v);

        // Un mannequin à `distance` mètres du héros, à `angle` degrés de l'avant.
        Mannequin PoserUnMannequin(float distance, float angle)
        {
            var corps = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aDetruire.Add(corps);
            var mannequin = corps.AddComponent<Mannequin>();
            var d = Direction(angle);
            corps.transform.position = controle.transform.position + new Vector3(d.x, 0, d.y) * distance;
            Physics.SyncTransforms();
            return mannequin;
        }

        // Le héros libre presse l'attaque sans visée ; rend l'angle où part le coup.
        float AttaquerSansVisee()
        {
            var ici = controle.transform.position;
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.True);
            Assert.That(controle.transform.position, Is.EqualTo(ici), "l'aimantation déplace le héros");
            return Angle(controle.Automate.Regard);
        }

        // ------------------------------- la rotation seule

        [Test]
        public void LaRotationTourneVersLaCibleDuConeDeLAngleMaximalAuPlus()
        {
            Assert.That(Angle(ControleDuHeros.Tourner(Vector2.up, Direction(20), 35, 35)), Is.EqualTo(20).Within(TOLERANCE_DEG), "dans le cône, sous l'angle maximal, le coup ne va pas droit à la cible");
            Assert.That(Angle(ControleDuHeros.Tourner(Vector2.up, Direction(-30), 35, 10)), Is.EqualTo(-10).Within(TOLERANCE_DEG), "le coup tourne plus que l'angle maximal, ou du mauvais côté");
            Assert.That(ControleDuHeros.Tourner(Vector2.up, Direction(40), 35, 35), Is.EqualTo(Vector2.up), "hors du cône, le coup tourne");
            Assert.That(ControleDuHeros.Tourner(Vector2.up, Vector2.zero, 35, 35), Is.EqualTo(Vector2.up), "sans cible, le coup tourne");
        }

        // ------------------------------- en scène

        // Rouge d'abord : une cible dans le cône et à portée attire le coup, droit sur elle sous l'angle maximal. Sans
        // aimantation, le coup partirait droit devant.
        [TestCase(20f)]
        [TestCase(-20f)]
        public void LeCoupTourneVersLaCibleDuCone(float angle)
        {
            Assert.That(Mathf.Abs(angle), Is.LessThan(r.demiAngleDuConeDAimantation).And.LessThan(r.AngleDAimantation), "la cible n'est pas dans le cône sous l'angle maximal : le test ne prouve rien");
            PoserUnMannequin(r.porteeDeLAimantation * 0.6f, angle);
            Assert.That(AttaquerSansVisee(), Is.EqualTo(angle).Within(TOLERANCE_DEG), "le coup ne tourne pas vers la cible du cône");
        }

        // L'angle d'aimantation réglé plus petit que l'écart à la cible : le coup tourne de cet angle, pas plus.
        [Test]
        public void LeCoupTourneDeLAngleMaximalAuPlus()
        {
            r.angleDAimantation = 10;
            float angle = r.demiAngleDuConeDAimantation * 0.8f;
            Assert.That(angle, Is.GreaterThan(r.AngleDAimantation), "la cible est sous l'angle maximal : le test ne prouve rien");
            PoserUnMannequin(r.porteeDeLAimantation * 0.6f, angle);
            Assert.That(AttaquerSansVisee(), Is.EqualTo(r.AngleDAimantation).Within(TOLERANCE_DEG), "le coup tourne plus que l'angle maximal");
        }

        // Un angle d'aimantation réglé au-dessus de son plafond est ramené au plafond, dans la rotation comme en scène.
        [Test]
        public void UnAngleAuDessusDeSonPlafondEstRameneAuPlafond()
        {
            r.angleDAimantation = r.angleMaximalDAimantation * 2;
            r.demiAngleDuConeDAimantation = r.angleMaximalDAimantation * 1.8f;
            Assert.That(r.AngleDAimantation, Is.EqualTo(r.angleMaximalDAimantation));
            float angle = r.angleMaximalDAimantation * 1.5f;
            PoserUnMannequin(r.porteeDeLAimantation * 0.6f, angle);
            Assert.That(AttaquerSansVisee(), Is.EqualTo(r.angleMaximalDAimantation).Within(TOLERANCE_DEG), "le coup tourne au-delà du plafond de l'angle");
        }

        // Hors du cône, hors de portée, ou avec la visée de la souris, rien ne tourne.
        [Test]
        public void HorsDuConeRienNeTourne()
        {
            PoserUnMannequin(r.porteeDeLAimantation * 0.6f, r.demiAngleDuConeDAimantation + 5);
            Assert.That(AttaquerSansVisee(), Is.EqualTo(0).Within(TOLERANCE_DEG), "une cible hors du cône attire le coup");
        }

        [Test]
        public void HorsDePorteeRienNeTourne()
        {
            PoserUnMannequin(r.porteeDeLAimantation * 1.2f, 20);
            Assert.That(AttaquerSansVisee(), Is.EqualTo(0).Within(TOLERANCE_DEG), "une cible hors de portée attire le coup");
        }

        [Test]
        public void AvecLaViseeDeLaSourisRienNeTourne()
        {
            PoserUnMannequin(r.porteeDeLAimantation * 0.6f, 20);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            Assert.That(Angle(controle.Automate.Regard), Is.EqualTo(0).Within(TOLERANCE_DEG), "la visée de la souris est aimantée");
        }

        // De deux cibles dans le cône, la plus proche attire le coup.
        [Test]
        public void LaCibleLaPlusProcheAttireLeCoup()
        {
            PoserUnMannequin(r.porteeDeLAimantation * 0.4f, -15);
            PoserUnMannequin(r.porteeDeLAimantation * 0.8f, 10);
            Assert.That(AttaquerSansVisee(), Is.EqualTo(-15).Within(TOLERANCE_DEG), "le coup ne tourne pas vers la cible la plus proche");
        }

        // L'axe est celui du stick quand il pousse : la cible est jugée autour de lui.
        [Test]
        public void LeConeSuitLeStick()
        {
            controle.Automate.Diriger(Direction(90));
            PoserUnMannequin(r.porteeDeLAimantation * 0.6f, 90 - 20);
            Assert.That(AttaquerSansVisee(), Is.EqualTo(70).Within(TOLERANCE_DEG), "le cône ne suit pas le stick");
        }

        // Un appui gardé s'aimante quand il part, d'où le héros est alors : l'attaque pressée pendant un coup droit devant
        // part, à la récupération, vers la cible du cône.
        [Test]
        public void UnAppuiGardeSAimanteQuandIlPart()
        {
            var mannequin = PoserUnMannequin(r.porteeDeLAimantation * 0.85f, 20);
            Assert.That(r.porteeDeLAimantation * 0.85f, Is.GreaterThan(AttaqueDuHeros.DeLaSuite(r, 0).portee + mannequin.Rayon), "le premier coup touche la cible : le test mêle le coup et l'aimantation");
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            var a = controle.Automate.AttaqueEnCours;
            controle.Avancer(a.elan + a.coup / 2);
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            Assert.That(controle.Appui.Garde, Is.True);
            for (int i = 0; i < 1000 && controle.Appui.Garde; i++) controle.Avancer(1f / 60);
            Assert.That(controle.Automate.AttaqueEnCours.rang, Is.EqualTo(1), "l'appui gardé n'est pas parti");
            var vers = mannequin.transform.position - controle.transform.position;
            Assert.That(Angle(controle.Automate.Regard), Is.EqualTo(Angle(new Vector2(vers.x, vers.z))).Within(TOLERANCE_DEG), "l'appui gardé ne s'aimante pas vers la cible");
        }
    }
}
