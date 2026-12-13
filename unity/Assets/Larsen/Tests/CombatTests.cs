using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Le retour d'un coup porté, sans scène : où un coup touche, l'arrêt sur image, le tremblement de la caméra.
    // Les chiffres viennent du réglage livré du héros : l'arrêt et le tremblement sont ceux de la ligne d'impact de
    // du premier coup de la suite de l'attaque, la fréquence celle de toutes les secousses.
    public class CombatTests
    {
        ReglagesDuHeros r;

        float Arret => Premier.impact.arret;
        float Amplitude => Premier.impact.amplitudeDeLaSecousse;
        float DureeDuTremblement => Premier.impact.dureeDeLaSecousse;

        [SetUp]
        public void Preparer() => r = HerosTests.ReglageLivre();

        [TearDown]
        public void Ranger() => Object.DestroyImmediate(r);

        // Le premier coup de la suite : celui que lance chaque pression d'attaque fraîche.
        AttaqueDuHeros Premier => AttaqueDuHeros.DeLaSuite(r, 0);

        // Une cible dans le plan du sol, à `distance` du héros et à `angle` degrés de son regard (vers +z).
        static Vector3 A(float distance, float angle) =>
            new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad)) * distance;

        bool Touche(Vector3 cible, float rayon) =>
            Frappe.Touche(Vector3.zero, Vector2.up, cible, rayon, Premier.portee, Premier.demiAngle);

        [Test]
        public void UnCoupToucheCeQuiEstDevantAPortee()
        {
            Assert.That(Touche(A(Premier.portee / 2, 0), 0), Is.True);
            Assert.That(Touche(A(Premier.portee * 0.99f, Premier.demiAngle * 0.99f), 0), Is.True);
        }

        [Test]
        public void UnCoupNeTouchePasAuDelaDeSaPortee()
        {
            Assert.That(Touche(A(Premier.portee * 1.01f, 0), 0), Is.False);
        }

        [Test]
        public void UnCoupNeTouchePasHorsDeSonAngle()
        {
            Assert.That(Touche(A(Premier.portee / 2, Premier.demiAngle * 1.1f), 0), Is.False);
            Assert.That(Touche(A(Premier.portee / 2, 180), 0), Is.False, "derrière le héros");
        }

        [Test]
        public void LeCorpsDeLaCibleCompteDansLaPorteeEtLAngle()
        {
            float rayon = Premier.portee / 4;
            Assert.That(Touche(A(Premier.portee + rayon / 2, 0), rayon), Is.True, "le bord de la cible est à portée");
            Assert.That(Touche(A(Premier.portee + rayon * 2, 0), rayon), Is.False);
            Assert.That(Touche(A(Premier.portee / 2, Premier.demiAngle + 5), rayon), Is.True, "son bord entre dans l'angle");
        }

        [Test]
        public void UneCibleColleeAuHerosEstToucheeMemeDerriere()
        {
            Assert.That(Touche(A(Premier.portee / 10, 180), Premier.portee / 4), Is.True);
        }

        [Test]
        public void LaHauteurNeComptePas()
        {
            Assert.That(Touche(A(Premier.portee / 2, 0) + Vector3.up * Premier.portee * 3, 0), Is.True);
        }

        [Test]
        public void LArretSurImageRetientLeTempsPuisRendLeReste()
        {
            var arret = new ArretSurImage();
            Assert.That(arret.Filtrer(Premier.coup), Is.EqualTo(Premier.coup), "sans arrêt, le temps passe");
            arret.Declencher(Arret);
            Assert.That(arret.EnCours, Is.True);
            Assert.That(arret.Filtrer(Arret / 2), Is.EqualTo(0));
            float reste = arret.Filtrer(Arret);
            Assert.That(reste, Is.EqualTo(Arret / 2).Within(1e-6), "ce qui dépasse l'arrêt passe");
            Assert.That(arret.EnCours, Is.False);
        }

        [Test]
        public void DeuxArretsDeSuiteNeSEmpilentPas()
        {
            var arret = new ArretSurImage();
            arret.Declencher(Arret);
            arret.Filtrer(Arret / 2);
            arret.Declencher(Arret);
            arret.Declencher(Arret);
            float retenu = 0, pas = Arret / 8;
            for (int i = 0; i < 24; i++) retenu += pas - arret.Filtrer(pas);
            Assert.That(retenu, Is.EqualTo(Arret).Within(1e-5), "relancé, il dure une fois sa durée");
        }

        [Test]
        public void UnArretLeveRendLeTempsAussitot()
        {
            var arret = new ArretSurImage();
            arret.Declencher(Arret);
            arret.Lever();
            Assert.That(arret.EnCours, Is.False);
            Assert.That(arret.Filtrer(Premier.coup), Is.EqualTo(Premier.coup));
        }

        static List<Vector2> Echantillon(Tremblement t, float duree, int pas)
        {
            var decalages = new List<Vector2>();
            for (int i = 0; i < pas; i++) decalages.Add(t.Avancer(duree / pas));
            return decalages;
        }

        [Test]
        public void SansCoupLaCameraNeTremblePas()
        {
            var t = new Tremblement();
            Assert.That(t.Avancer(DureeDuTremblement), Is.EqualTo(Vector2.zero));
            Assert.That(t.EnCours, Is.False);
        }

        [Test]
        public void LeTremblementResteSousSonAmplitudeEtSEteintASaFin()
        {
            var t = new Tremblement();
            t.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement);
            var decalages = Echantillon(t, DureeDuTremblement, 60);
            Assert.That(decalages, Is.Not.Empty);
            float plusGrand = 0;
            foreach (var d in decalages) plusGrand = Mathf.Max(plusGrand, d.magnitude);
            Assert.That(plusGrand, Is.GreaterThan(0), "un tremblement qui ne bouge pas ne se sent pas");
            Assert.That(plusGrand, Is.LessThanOrEqualTo(Amplitude + 1e-6f));
            // Chaque pas rend l'écart du début de son temps : le pas qui passe la durée rend encore le sien, à peine, et le
            // suivant est éteint.
            t.Avancer(DureeDuTremblement / 60);
            Assert.That(t.Avancer(DureeDuTremblement / 60), Is.EqualTo(Vector2.zero), "fini, il est éteint");
            Assert.That(t.EnCours, Is.False);
        }

        // L'image du coup cogne : le premier pas après un déclenchement rend toute l'amplitude, quelle que soit la cadence ;
        // dirigé, dans son sens, et sur son seul axe ensuite.
        [TestCase(1f / 30)]
        [TestCase(1f / 60)]
        [TestCase(1f / 144)]
        public void LePremierPasRendToutelAmplitudeEtUnTremblementDirigeResteSurSonAxe(float dt)
        {
            var t = new Tremblement();
            t.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement);
            Assert.That(t.Avancer(dt).magnitude, Is.EqualTo(Amplitude).Within(1e-6f), "le premier pas d'un tremblement sans sens ne rend pas son amplitude");

            var sens = new Vector2(1, -2).normalized;
            var dirige = new Tremblement();
            dirige.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement, sens * 3);
            // Deux normalisations d'un même sens peuvent différer d'un arrondi : la comparaison tolère l'écart d'un flottant.
            Assert.That(Vector2.Distance(dirige.Sens, sens), Is.LessThan(1e-6f), "le sens n'est pas ramené à la longueur 1, dans son axe");
            var premier = dirige.Avancer(dt);
            Assert.That(premier.magnitude, Is.EqualTo(Amplitude).Within(1e-6f), "le premier pas d'un tremblement dirigé ne rend pas son amplitude");
            Assert.That(Vector2.Dot(premier.normalized, sens), Is.GreaterThan(0.9999f), "le premier écart ne va pas dans le sens du coup");
            for (int i = 0; i < 400 && dirige.EnCours; i++)
            {
                var d = dirige.Avancer(dt);
                Assert.That(Mathf.Abs(d.x * sens.y - d.y * sens.x), Is.LessThan(1e-5f), "le tremblement dirigé quitte son axe");
                Assert.That(d.magnitude, Is.LessThanOrEqualTo(Amplitude + 1e-6f), "le tremblement dirigé passe son amplitude");
            }
            Assert.That(dirige.Avancer(dt), Is.EqualTo(Vector2.zero), "le tremblement dirigé ne s'éteint pas");
        }

        [Test]
        public void LeTremblementDecroit()
        {
            var t = new Tremblement();
            t.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement);
            float debut = t.Avancer(DureeDuTremblement / 10).magnitude;
            t.Avancer(DureeDuTremblement * 0.7f);
            float fin = t.Avancer(DureeDuTremblement / 10).magnitude;
            Assert.That(fin, Is.LessThan(debut));
        }

        [Test]
        public void LeTremblementEstLeMemeACoupEgal()
        {
            var a = new Tremblement();
            var b = new Tremblement();
            a.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement);
            b.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement);
            Assert.That(Echantillon(a, DureeDuTremblement, 20), Is.EqualTo(Echantillon(b, DureeDuTremblement, 20)));
        }

        [Test]
        public void UnTremblementRelanceRepartDeSonAmplitude()
        {
            var t = new Tremblement();
            t.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement);
            t.Avancer(DureeDuTremblement * 0.9f);
            t.Declencher(Amplitude, DureeDuTremblement, r.frequenceDuTremblement);
            float apres = t.Avancer(DureeDuTremblement / 100).magnitude;
            Assert.That(apres, Is.GreaterThan(Amplitude / 2));
            Assert.That(apres, Is.LessThanOrEqualTo(Amplitude + 1e-6f), "deux coups ne doublent pas l'amplitude");
        }
    }
}
