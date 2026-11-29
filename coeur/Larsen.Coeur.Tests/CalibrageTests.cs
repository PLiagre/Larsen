using System;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le calibrage du décalage : la médiane des écarts des tapes au temps le plus proche. Les tapes sont
    /// placées à l'échantillon près sur une carte à 120 battements par minute et 48 kHz, où chaque temps
    /// tombe sur un échantillon (24 000 par temps, 48 par milliseconde).
    /// </summary>
    public class CalibrageTests
    {
        private const int Frequence = 48000;
        private const long ParTemps = 24000;
        private const long ParMilliseconde = 48;
        private const int Tapes = 8;

        private static Horloge HorlogeDEssai() => new Horloge(CarteDesTemps.ATempoConstant(120, 0), Frequence);

        // Une tape à `ecartMs` du temps `k`, en échantillons joués.
        private static long Tape(long k, long ecartMs) => k * ParTemps + ecartMs * ParMilliseconde;

        [Test]
        public void DesTapesA37MsDeRetardMesurent37Ms()
        {
            long[] tapes = Enumerable.Range(4, Tapes).Select(k => Tape(k, 37)).ToArray();

            Assert.That(Calibrage.Mesurer(HorlogeDEssai(), tapes, Tapes), Is.EqualTo(37.0).Within(1e-9));
        }

        [Test]
        public void DesTapesEnAvanceMesurentUnDecalageNegatif()
        {
            long[] tapes = Enumerable.Range(4, Tapes).Select(k => Tape(k, -22)).ToArray();

            Assert.That(Calibrage.Mesurer(HorlogeDEssai(), tapes, Tapes), Is.EqualTo(-22.0).Within(1e-9));
        }

        [Test]
        public void UneTapeRateeNeDeplacePasLeDecalage()
        {
            // Sept tapes à +37 ms et une à +180 ms : la moyenne dirait 54,875 ms, la médiane 37.
            long[] tapes = Enumerable.Range(4, Tapes).Select(k => Tape(k, k == 6 ? 180 : 37)).ToArray();

            Assert.That(Calibrage.Mesurer(HorlogeDEssai(), tapes, Tapes), Is.EqualTo(37.0).Within(1e-9));
        }

        [Test]
        public void DesTapesDispersesRendentLeurMediane()
        {
            // Huit écarts : la médiane d'un nombre pair d'écarts est la moyenne des deux du milieu.
            long[] ecarts = { 20, 50, 30, 45, 35, 40, 25, 60 };
            long[] tapes = ecarts.Select((e, i) => Tape(i + 4, e)).ToArray();

            Assert.That(Calibrage.Mesurer(HorlogeDEssai(), tapes, Tapes), Is.EqualTo(37.5).Within(1e-9));
            Assert.That(Calibrage.Mesurer(HorlogeDEssai(), tapes.Take(7).ToArray(), 7), Is.EqualTo(35.0).Within(1e-9));
        }

        [Test]
        public void SansTapeLeCalibrageEstRefuse()
        {
            Assert.Throws<ArgumentException>(() => Calibrage.Mesurer(HorlogeDEssai(), new long[0], Tapes));
        }

        [Test]
        public void UnCalibragePasFiniEstRefuse()
        {
            long[] tapes = Enumerable.Range(4, Tapes - 1).Select(k => Tape(k, 37)).ToArray();

            Assert.Throws<ArgumentException>(() => Calibrage.Mesurer(HorlogeDEssai(), tapes, Tapes));
        }

        [Test]
        public void UnCalibrageQuiNeDemandeAucuneTapeEstRefuse()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Calibrage.Mesurer(HorlogeDEssai(), new[] { Tape(4, 37) }, 0));
        }

        [Test]
        public void DesTapesRegulieresNeSontPasDispersees()
        {
            long[] tapes = Enumerable.Range(4, Tapes).Select(k => Tape(k, 37)).ToArray();

            Assert.That(Calibrage.Dispersion(HorlogeDEssai(), tapes), Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void LaDispersionEstLEcartMedianALaMediane()
        {
            // Médiane 37,5 ; écarts à elle : 17,5 12,5 7,5 7,5 2,5 2,5 12,5 22,5 ; leur médiane : 10.
            long[] ecarts = { 20, 50, 30, 45, 35, 40, 25, 60 };
            long[] tapes = ecarts.Select((e, i) => Tape(i + 4, e)).ToArray();

            Assert.That(Calibrage.Dispersion(HorlogeDEssai(), tapes), Is.EqualTo(10.0).Within(1e-9));
        }

        [Test]
        public void UneTapeRateeNeDispersePasLeCalibrage()
        {
            long[] tapes = Enumerable.Range(4, Tapes).Select(k => Tape(k, k == 6 ? 180 : 37)).ToArray();

            Assert.That(Calibrage.Dispersion(HorlogeDEssai(), tapes), Is.EqualTo(0.0).Within(1e-9));
        }

        [Test]
        public void DesTapesAuHasardSontDispersees()
        {
            long[] ecarts = { -210, 140, -60, 230, 10, -180, 95, -120 };
            long[] tapes = ecarts.Select((e, i) => Tape(i + 4, e)).ToArray();

            Assert.That(Calibrage.Dispersion(HorlogeDEssai(), tapes), Is.GreaterThan(100));
        }

        [Test]
        public void UnRetardProcheDUnDemiTempsSeReplieEtSeDisperse()
        {
            // 240 ms de retard, à ±20 ms près : à 120 battements par minute, un demi-temps vaut 250 ms, et les tapes
            // les plus tardives se rapportent au temps suivant, à −250 ms environ.
            long[] retards = { 230, 260, 245, 270, 225, 255, 235, 265 };
            long[] tapes = retards.Select((e, i) => Tape(i + 4, e)).ToArray();

            Assert.That(Calibrage.Dispersion(HorlogeDEssai(), tapes), Is.GreaterThan(100));
        }

        [Test]
        public void SansTapeLaDispersionEstRefusee()
        {
            Assert.Throws<ArgumentException>(() => Calibrage.Dispersion(HorlogeDEssai(), new long[0]));
        }

        [Test]
        public void LeDecalageMesureRemetLesTapesAuCentreDeLaFenetre()
        {
            // Juger les tapes avec le décalage qu'elles ont mesuré les remet sur le temps, même dans une
            // demi-fenêtre plus étroite que leur retard.
            var horloge = HorlogeDEssai();
            long[] tapes = Enumerable.Range(4, Tapes).Select(k => Tape(k, 60)).ToArray();
            double decalage = Calibrage.Mesurer(horloge, tapes, Tapes);
            var juge = new JugeDuTemps(horloge);

            Assert.That(tapes.All(t => !juge.Juger(t, 40, 0).SurLeTemps), "sans décalage, 60 ms de retard sont hors de ±40 ms");
            Assert.That(tapes.All(t => juge.Juger(t, 40, decalage).SurLeTemps), "avec le décalage mesuré, elles sont sur le temps");
        }
    }
}
