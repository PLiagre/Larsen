using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le jugement d'un geste : sur le temps quand son écart au temps le plus proche, corrigé du décalage
    /// calibré, tient dans la demi-fenêtre, bornes comprises. Les gestes sont placés à l'échantillon près
    /// autour du temps 10 de la carte d'essai (120 battements par minute, 48 kHz : 5 s, l'échantillon
    /// 240 000), et le verdict attendu se calcule depuis leur écart voulu, sans l'horloge.
    /// </summary>
    public class JugementDuTempsTests
    {
        private const int Frequence = 48000;
        private const long TempsVise = 10;

        // Un écart en millisecondes, en échantillons à 48 kHz : 48 par milliseconde.
        private const long ParMilliseconde = Frequence / 1000;

        private static readonly double[] DemiFenetres = { 40, 90, 150 };

        private static JugeDuTemps Juge() =>
            new JugeDuTemps(new Horloge(CarteDesTemps.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "cartes", "essai-120.txt")), Frequence));

        // Les 201 gestes de −200 à +200 ms, tous les 2 ms.
        private static List<GesteDEpreuve> GestesDeMoinsDeuxCentsAPlusDeuxCents(JugeDuTemps juge)
        {
            return Enumerable.Range(-100, 201)
                .Select(i => EpreuveDuJugement.Placer(juge.Horloge, TempsVise, i * 2 * ParMilliseconde))
                .ToList();
        }

        // Les gestes pile sur chaque borne de la fenêtre déplacée du décalage, et un échantillon au-delà.
        private static List<GesteDEpreuve> GestesDesBornes(JugeDuTemps juge, double demiFenetreMs, double decalageMs)
        {
            long centre = (long)(decalageMs * ParMilliseconde);
            long demi = (long)(demiFenetreMs * ParMilliseconde);
            return new[] { -demi - 1, -demi, demi, demi + 1 }
                .Select(e => EpreuveDuJugement.Placer(juge.Horloge, TempsVise, centre + e))
                .ToList();
        }

        [Test]
        public void DeuxCentUnGestesDeMoinsDeuxCentsAPlusDeuxCentsMsSontClassesCommeLaFenetreLeVeut()
        {
            JugeDuTemps juge = Juge();
            List<GesteDEpreuve> gestes = GestesDeMoinsDeuxCentsAPlusDeuxCents(juge);
            Assert.That(gestes, Has.Count.EqualTo(201));
            Assert.That(gestes.First().EcartEnEchantillons, Is.EqualTo(-200 * ParMilliseconde));
            Assert.That(gestes.Last().EcartEnEchantillons, Is.EqualTo(200 * ParMilliseconde));

            foreach (double demiFenetre in DemiFenetres)
            {
                IReadOnlyList<GesteMalClasse> fautes = EpreuveDuJugement.MalClasses(juge, gestes, demiFenetre, 0);
                Assert.That(fautes, Is.Empty, $"demi-fenêtre {demiFenetre} ms :\n" + string.Join("\n", fautes));

                // Le compte des gestes sur le temps, de −fenêtre à +fenêtre tous les 2 ms : la preuve n'est
                // pas toute d'un côté.
                int surLeTemps = gestes.Count(g => juge.Juger(g.Echantillons, demiFenetre, 0).SurLeTemps);
                Assert.That(surLeTemps, Is.EqualTo((int)demiFenetre + 1), $"demi-fenêtre {demiFenetre} ms");
            }
        }

        [Test]
        public void LesBornesSontSurLeTempsEtLEchantillonDApresNonLePlus()
        {
            JugeDuTemps juge = Juge();
            foreach (double demiFenetre in DemiFenetres)
            {
                List<GesteDEpreuve> bornes = GestesDesBornes(juge, demiFenetre, 0);
                bool[] verdicts = bornes.Select(g => juge.Juger(g.Echantillons, demiFenetre, 0).SurLeTemps).ToArray();

                Assert.That(verdicts, Is.EqualTo(new[] { false, true, true, false }), $"demi-fenêtre {demiFenetre} ms");
                Assert.That(EpreuveDuJugement.MalClasses(juge, bornes, demiFenetre, 0), Is.Empty);
            }
        }

        [TestCase(30.0)]
        [TestCase(-45.0)]
        public void LeDecalageCalibreDeplaceLaFenetreDAutant(double decalage)
        {
            JugeDuTemps juge = Juge();
            List<GesteDEpreuve> gestes = GestesDeMoinsDeuxCentsAPlusDeuxCents(juge);
            foreach (double demiFenetre in DemiFenetres)
            {
                IReadOnlyList<GesteMalClasse> fautes = EpreuveDuJugement.MalClasses(juge, gestes, demiFenetre, decalage);
                Assert.That(fautes, Is.Empty, $"demi-fenêtre {demiFenetre} ms, décalage {decalage} ms :\n" + string.Join("\n", fautes));

                List<GesteDEpreuve> bornes = GestesDesBornes(juge, demiFenetre, decalage);
                bool[] verdicts = bornes.Select(g => juge.Juger(g.Echantillons, demiFenetre, decalage).SurLeTemps).ToArray();
                Assert.That(verdicts, Is.EqualTo(new[] { false, true, true, false }), $"bornes de la fenêtre déplacée de {decalage} ms");
            }

            // Le geste pile sur le décalage est au centre de la fenêtre ; pile sur le temps, il en est à
            // tout le décalage.
            GesteDEpreuve auCentre = EpreuveDuJugement.Placer(juge.Horloge, TempsVise, (long)(decalage * ParMilliseconde));
            GesteJuge centre = juge.Juger(auCentre.Echantillons, 0, decalage);
            Assert.That(centre.SurLeTemps, Is.True, "une demi-fenêtre nulle garde le centre exact");
            Assert.That(centre.EcartCorrigeMs, Is.EqualTo(0).Within(1e-9));
            Assert.That(centre.EcartBrutMs, Is.EqualTo(decalage).Within(1e-9));
        }

        [Test]
        public void SansDecalageUnGesteDeplaceNeSeraitPasClasseCommeAvecLui()
        {
            // L'épreuve sait échouer : un geste à +100 ms est hors d'une demi-fenêtre de 90 ms, sur le
            // temps quand le décalage de 30 ms est retiré. Juger sans le décalage le classe mal.
            JugeDuTemps juge = Juge();
            var geste = new[] { EpreuveDuJugement.Placer(juge.Horloge, TempsVise, 100 * ParMilliseconde) };

            Assert.That(EpreuveDuJugement.MalClasses(juge, geste, 90, 30), Is.Empty);
            Assert.That(juge.Juger(geste[0].Echantillons, 90, 0).SurLeTemps, Is.False);
            IReadOnlyList<GesteMalClasse> fautes = EpreuveDuJugement.MalClasses(geste, Frequence, 90, 30,
                echantillons => juge.Juger(echantillons, 90, 0));
            Assert.That(fautes, Has.Count.EqualTo(1));
            Assert.That(fautes[0].Attendu, Is.True);
        }

        [Test]
        public void UnJugeQuiPrendLeTempsDApresEstVuMalClasse()
        {
            JugeDuTemps juge = Juge();
            var geste = new[] { EpreuveDuJugement.Placer(juge.Horloge, TempsVise, 0) };
            GesteJuge pileSurLeTemps = juge.Juger(geste[0].Echantillons, 90, 0);
            var autreTemps = new GesteJuge(TempsVise + 1, pileSurLeTemps.EcartBrutMs, pileSurLeTemps.EcartCorrigeMs, true);

            Assert.That(EpreuveDuJugement.MalClasses(geste, Frequence, 90, 0, _ => autreTemps), Has.Count.EqualTo(1));
        }

        [Test]
        public void UneEpreuveSansGesteEchoue()
        {
            JugeDuTemps juge = Juge();
            Assert.Throws<InvalidOperationException>(() => EpreuveDuJugement.MalClasses(juge, new GesteDEpreuve[0], 90, 0));
            Assert.Throws<InvalidOperationException>(() => EpreuveDuJugement.MalClasses(juge, null!, 90, 0));
        }

        [Test]
        public void UnTempsQuiNeTombePasSurUnEchantillonNePortePasDeGesteDEpreuve()
        {
            // À 128 battements par minute et 44 100 Hz, le temps 1 tombe à 20 671,875 échantillons.
            var horloge = new Horloge(CarteDesTemps.ATempoConstant(128, 0), 44100);
            Assert.Throws<ArgumentException>(() => EpreuveDuJugement.Placer(horloge, 1, 0));
        }

        [Test]
        public void LeTempsDuGesteEstLePlusProcheDeLInstantCorrige()
        {
            // À +200 ms du temps 10, un décalage de −100 ms porte l'instant corrigé à +300 ms : il est
            // plus près du temps 11, à −200 ms.
            JugeDuTemps juge = Juge();
            GesteDEpreuve geste = EpreuveDuJugement.Placer(juge.Horloge, TempsVise, 200 * ParMilliseconde);
            GesteJuge verdict = juge.Juger(geste.Echantillons, 150, -100);

            Assert.That(verdict.Indice, Is.EqualTo(TempsVise + 1));
            Assert.That(verdict.EcartCorrigeMs, Is.EqualTo(-200).Within(1e-9));
            Assert.That(verdict.SurLeTemps, Is.False);
        }

        [Test]
        public void UnDecalageQuiPorteAvantLeMorceauRendLePremierTemps()
        {
            JugeDuTemps juge = Juge();
            GesteJuge verdict = juge.Juger(0, 90, 50);

            Assert.That(verdict.Indice, Is.EqualTo(0));
            Assert.That(verdict.EcartCorrigeMs, Is.EqualTo(-50).Within(1e-9));
            Assert.That(verdict.SurLeTemps, Is.True);
        }

        [TestCase(-1.0, 0.0)]
        [TestCase(double.NaN, 0.0)]
        [TestCase(double.PositiveInfinity, 0.0)]
        [TestCase(90.0, double.NaN)]
        [TestCase(90.0, double.NegativeInfinity)]
        public void UneFenetreOuUnDecalageIllisibleEstRefuse(double demiFenetre, double decalage)
        {
            JugeDuTemps juge = Juge();
            Assert.Throws<ArgumentOutOfRangeException>(() => juge.Juger(240_000, demiFenetre, decalage));
        }

        [Test]
        public void HorsDuTempsLesDegatsSontLaBaseExacte()
        {
            foreach (double bonus in new[] { 0.0, 0.5, 2.0 })
            {
                Assert.That(Recompense.Degats(10, false, bonus), Is.EqualTo(10.0), $"bonus {bonus}");
                Assert.That(Recompense.Degats(7.3, false, bonus), Is.EqualTo(7.3), $"bonus {bonus}");
            }
        }

        [Test]
        public void SurLeTempsLesDegatsGagnentLeBonus()
        {
            Assert.That(Recompense.Degats(10, true, 0.5), Is.EqualTo(15.0).Within(1e-12));
            Assert.That(Recompense.Degats(10, true, 1.0), Is.EqualTo(20.0).Within(1e-12));
            Assert.That(Recompense.Degats(10, true, 0), Is.EqualTo(10.0), "un bonus nul ne retire rien");
        }

        [TestCase(-0.1)]
        [TestCase(double.NaN)]
        [TestCase(double.PositiveInfinity)]
        public void UnBonusNegatifOuSansPlafondEstRefuse(double bonus)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Recompense.Degats(10, true, bonus));
            Assert.Throws<ArgumentOutOfRangeException>(() => Recompense.Degats(10, false, bonus));
        }

        [Test]
        public void DesDegatsNegatifsSontRefuses()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Recompense.Degats(-1, false, 0.5));
        }

        [Test]
        public void LeTempsLePlusProcheDUnInstantEstCeluiDesEchantillons()
        {
            var horloge = new Horloge(CarteDesTemps.ATempoConstant(137.3, 0.0371), 44100);
            for (long e = 0; e < 44100 * 10; e += 997)
            {
                Assert.That(horloge.TempsLePlusProcheDeLInstant(horloge.Instant(e)), Is.EqualTo(horloge.TempsLePlusProche(e)), $"échantillon {e}");
            }
            Assert.That(horloge.TempsLePlusProcheDeLInstant(-3.0).Indice, Is.EqualTo(0), "avant le morceau, le premier temps");
        }
    }
}
