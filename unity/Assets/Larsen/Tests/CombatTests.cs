using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Le retour d'un coup porté, sans scène : où un coup touche, l'arrêt sur image, le tremblement de la caméra.
    // Les chiffres viennent du réglage livré du héros.
    public class CombatTests
    {
        ReglagesDuHeros r;

        [SetUp]
        public void Preparer() => r = HerosTests.ReglageLivre();

        [TearDown]
        public void Ranger() => Object.DestroyImmediate(r);

        // Une cible dans le plan du sol, à `distance` du héros et à `angle` degrés de son regard (vers +z).
        static Vector3 A(float distance, float angle) =>
            new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad)) * distance;

        bool Touche(Vector3 cible, float rayon) =>
            Frappe.Touche(Vector3.zero, Vector2.up, cible, rayon, r.porteeDuCoup, r.demiAngleDuCoup);

        [Test]
        public void UnCoupToucheCeQuiEstDevantAPortee()
        {
            Assert.That(Touche(A(r.porteeDuCoup / 2, 0), 0), Is.True);
            Assert.That(Touche(A(r.porteeDuCoup * 0.99f, r.demiAngleDuCoup * 0.99f), 0), Is.True);
        }

        [Test]
        public void UnCoupNeTouchePasAuDelaDeSaPortee()
        {
            Assert.That(Touche(A(r.porteeDuCoup * 1.01f, 0), 0), Is.False);
        }

        [Test]
        public void UnCoupNeTouchePasHorsDeSonAngle()
        {
            Assert.That(Touche(A(r.porteeDuCoup / 2, r.demiAngleDuCoup * 1.1f), 0), Is.False);
            Assert.That(Touche(A(r.porteeDuCoup / 2, 180), 0), Is.False, "derrière le héros");
        }

        [Test]
        public void LeCorpsDeLaCibleCompteDansLaPorteeEtLAngle()
        {
            float rayon = r.porteeDuCoup / 4;
            Assert.That(Touche(A(r.porteeDuCoup + rayon / 2, 0), rayon), Is.True, "le bord de la cible est à portée");
            Assert.That(Touche(A(r.porteeDuCoup + rayon * 2, 0), rayon), Is.False);
            Assert.That(Touche(A(r.porteeDuCoup / 2, r.demiAngleDuCoup + 5), rayon), Is.True, "son bord entre dans l'angle");
        }

        [Test]
        public void UneCibleColleeAuHerosEstToucheeMemeDerriere()
        {
            Assert.That(Touche(A(r.porteeDuCoup / 10, 180), r.porteeDuCoup / 4), Is.True);
        }

        [Test]
        public void LaHauteurNeComptePas()
        {
            Assert.That(Touche(A(r.porteeDuCoup / 2, 0) + Vector3.up * r.porteeDuCoup * 3, 0), Is.True);
        }

        [Test]
        public void LArretSurImageRetientLeTempsPuisRendLeReste()
        {
            var arret = new ArretSurImage();
            Assert.That(arret.Filtrer(r.dureeDuCoup), Is.EqualTo(r.dureeDuCoup), "sans arrêt, le temps passe");
            arret.Declencher(r.dureeDeLArretSurImage);
            Assert.That(arret.EnCours, Is.True);
            Assert.That(arret.Filtrer(r.dureeDeLArretSurImage / 2), Is.EqualTo(0));
            float reste = arret.Filtrer(r.dureeDeLArretSurImage);
            Assert.That(reste, Is.EqualTo(r.dureeDeLArretSurImage / 2).Within(1e-6), "ce qui dépasse l'arrêt passe");
            Assert.That(arret.EnCours, Is.False);
        }

        [Test]
        public void DeuxArretsDeSuiteNeSEmpilentPas()
        {
            var arret = new ArretSurImage();
            arret.Declencher(r.dureeDeLArretSurImage);
            arret.Filtrer(r.dureeDeLArretSurImage / 2);
            arret.Declencher(r.dureeDeLArretSurImage);
            arret.Declencher(r.dureeDeLArretSurImage);
            float retenu = 0, pas = r.dureeDeLArretSurImage / 8;
            for (int i = 0; i < 24; i++) retenu += pas - arret.Filtrer(pas);
            Assert.That(retenu, Is.EqualTo(r.dureeDeLArretSurImage).Within(1e-5), "relancé, il dure une fois sa durée");
        }

        [Test]
        public void UnArretLeveRendLeTempsAussitot()
        {
            var arret = new ArretSurImage();
            arret.Declencher(r.dureeDeLArretSurImage);
            arret.Lever();
            Assert.That(arret.EnCours, Is.False);
            Assert.That(arret.Filtrer(r.dureeDuCoup), Is.EqualTo(r.dureeDuCoup));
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
            Assert.That(t.Avancer(r.dureeDuTremblement), Is.EqualTo(Vector2.zero));
            Assert.That(t.EnCours, Is.False);
        }

        [Test]
        public void LeTremblementResteSousSonAmplitudeEtSEteintASaFin()
        {
            var t = new Tremblement();
            t.Declencher(r.amplitudeDuTremblement, r.dureeDuTremblement, r.frequenceDuTremblement);
            var decalages = Echantillon(t, r.dureeDuTremblement, 60);
            Assert.That(decalages, Is.Not.Empty);
            float plusGrand = 0;
            foreach (var d in decalages) plusGrand = Mathf.Max(plusGrand, d.magnitude);
            Assert.That(plusGrand, Is.GreaterThan(0), "un tremblement qui ne bouge pas ne se sent pas");
            Assert.That(plusGrand, Is.LessThanOrEqualTo(r.amplitudeDuTremblement + 1e-6f));
            Assert.That(t.Avancer(r.dureeDuTremblement / 60), Is.EqualTo(Vector2.zero), "fini, il est éteint");
            Assert.That(t.EnCours, Is.False);
        }

        [Test]
        public void LeTremblementDecroit()
        {
            var t = new Tremblement();
            t.Declencher(r.amplitudeDuTremblement, r.dureeDuTremblement, r.frequenceDuTremblement);
            float debut = t.Avancer(r.dureeDuTremblement / 10).magnitude;
            t.Avancer(r.dureeDuTremblement * 0.7f);
            float fin = t.Avancer(r.dureeDuTremblement / 10).magnitude;
            Assert.That(fin, Is.LessThan(debut));
        }

        [Test]
        public void LeTremblementEstLeMemeACoupEgal()
        {
            var a = new Tremblement();
            var b = new Tremblement();
            a.Declencher(r.amplitudeDuTremblement, r.dureeDuTremblement, r.frequenceDuTremblement);
            b.Declencher(r.amplitudeDuTremblement, r.dureeDuTremblement, r.frequenceDuTremblement);
            Assert.That(Echantillon(a, r.dureeDuTremblement, 20), Is.EqualTo(Echantillon(b, r.dureeDuTremblement, 20)));
        }

        [Test]
        public void UnTremblementRelanceRepartDeSonAmplitude()
        {
            var t = new Tremblement();
            t.Declencher(r.amplitudeDuTremblement, r.dureeDuTremblement, r.frequenceDuTremblement);
            t.Avancer(r.dureeDuTremblement * 0.9f);
            t.Declencher(r.amplitudeDuTremblement, r.dureeDuTremblement, r.frequenceDuTremblement);
            float apres = t.Avancer(r.dureeDuTremblement / 100).magnitude;
            Assert.That(apres, Is.GreaterThan(r.amplitudeDuTremblement / 2));
            Assert.That(apres, Is.LessThanOrEqualTo(r.amplitudeDuTremblement + 1e-6f), "deux coups ne doublent pas l'amplitude");
        }
    }
}
