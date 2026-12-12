using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Les niveaux du mixage, calculés sur des échantillons : le niveau d'un son est la valeur efficace de ses premières
    /// secondes, tous canaux entrelacés ; la crête est celle de la somme des pistes ; la mesure la plus forte se coupe aux
    /// débuts de mesure de la carte des temps ; la marge d'un coup sur la musique est un écart en décibels. Un
    /// échantillon vide ne passe jamais : il est muet (-inf dB) ou refusé.
    /// </summary>
    public class NiveauxDuSonTests
    {
        private const int Frequence = 48000;
        private const double Duree = 0.1;
        private const double Precision = 1e-6;

        // Un sinus d'amplitude `amplitude` à `hertz`, mono, de `secondes` secondes à `frequence`.
        private static float[] Sinus(double amplitude, double hertz, double secondes, int frequence = Frequence)
        {
            var echantillons = new float[(int)Math.Round(secondes * frequence)];
            for (int i = 0; i < echantillons.Length; i++)
            {
                echantillons[i] = (float)(amplitude * Math.Sin(2 * Math.PI * hertz * i / frequence));
            }
            return echantillons;
        }

        // Une piste mono de valeurs constantes, une par seconde de `frequence` échantillons.
        private static float[] Paliers(int frequence, params float[] valeurs) =>
            valeurs.SelectMany(v => Enumerable.Repeat(v, frequence)).ToArray();

        // ------------------------------- le niveau d'un son

        [Test]
        public void UnSinusDAmplitudeConnueAPourEfficaceSonAmplitudeSurRacineDeDeux()
        {
            double efficace = NiveauxDuSon.Efficace(Sinus(0.8, 1000, Duree), 1, Frequence, Duree);
            Assert.That(efficace, Is.EqualTo(0.8 / Math.Sqrt(2)).Within(1e-4));
        }

        [Test]
        public void SeulesLesPremieresSecondesComptent()
        {
            var debut = Sinus(0.5, 1000, Duree);
            var suivi = debut.Concat(Enumerable.Repeat(1f, Frequence)).ToArray();
            Assert.That(NiveauxDuSon.Efficace(suivi, 1, Frequence, Duree),
                Is.EqualTo(NiveauxDuSon.Efficace(debut, 1, Frequence, Duree)).Within(Precision),
                "la queue du son, après ses premières secondes, change son niveau");
        }

        [Test]
        public void UnSonPlusCourtQueLaDureeSeMesureEntier()
        {
            var court = Enumerable.Repeat(0.25f, Frequence / 100).ToArray();
            Assert.That(NiveauxDuSon.Efficace(court, 1, Frequence, Duree), Is.EqualTo(0.25).Within(Precision));
        }

        [Test]
        public void LesCanauxEntrelacesComptentTous()
        {
            // Gauche à 0,6 et droite muette : la puissance moyenne est la moitié de celle de la gauche seule.
            var stereo = new float[2 * Frequence / 10];
            for (int i = 0; i < stereo.Length; i += 2) stereo[i] = 0.6f;
            Assert.That(NiveauxDuSon.Efficace(stereo, 2, Frequence, Duree), Is.EqualTo(0.6 / Math.Sqrt(2)).Within(Precision));
            // La durée se compte en trames : à deux canaux, les 0,1 s premières sont deux fois plus d'échantillons.
            var suivi = stereo.Concat(Enumerable.Repeat(1f, 2 * Frequence)).ToArray();
            Assert.That(NiveauxDuSon.Efficace(suivi, 2, Frequence, Duree), Is.EqualTo(0.6 / Math.Sqrt(2)).Within(Precision));
        }

        [Test]
        public void UnSonVideOuMuetEstAMoinsLInfini()
        {
            Assert.That(NiveauxDuSon.Decibels(NiveauxDuSon.Efficace(new float[0], 1, Frequence, Duree)), Is.EqualTo(double.NegativeInfinity));
            Assert.That(NiveauxDuSon.Decibels(NiveauxDuSon.Efficace(new float[Frequence], 1, Frequence, Duree)), Is.EqualTo(double.NegativeInfinity));
        }

        [Test]
        public void UnNiveauMalDemandeEstRefuse()
        {
            var son = Sinus(0.5, 1000, Duree);
            Assert.Throws<ArgumentNullException>(() => NiveauxDuSon.Efficace(null!, 1, Frequence, Duree));
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.Efficace(son, 0, Frequence, Duree), "sans canal");
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.Efficace(son, 1, 0, Duree), "sans fréquence");
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.Efficace(son, 1, Frequence, 0), "sans durée");
            Assert.Throws<ArgumentException>(() => NiveauxDuSon.Efficace(new float[3], 2, Frequence, Duree), "une trame coupée");
        }

        // ------------------------------- la crête

        [Test]
        public void LaCreteEstCelleDeLaSommeDesPistesFoisLeGain()
        {
            var pistes = new List<float[]> { new[] { 0.2f, -0.3f, 0.1f }, new[] { 0.1f, -0.4f, 0.5f } };
            // La somme fait 0,3, -0,7 et 0,6 : sa crête est 0,7, quand celle de chaque piste seule ne passe pas 0,5.
            Assert.That(NiveauxDuSon.Crete(pistes, 1), Is.EqualTo(0.7).Within(Precision));
            Assert.That(NiveauxDuSon.Crete(pistes, 0.5), Is.EqualTo(0.35).Within(Precision));
        }

        [Test]
        public void UneCreteSansEchantillonEstRefusee()
        {
            Assert.Throws<ArgumentException>(() => NiveauxDuSon.Crete(new List<float[]>(), 1), "aucune piste");
            Assert.Throws<ArgumentException>(() => NiveauxDuSon.Crete(new List<float[]> { new float[0] }, 1), "une piste vide");
            Assert.Throws<ArgumentException>(() => NiveauxDuSon.Crete(new List<float[]> { new float[3], new float[4] }, 1), "des pistes de longueurs différentes");
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.Crete(new List<float[]> { new float[3] }, -1), "un gain négatif");
        }

        // ------------------------------- la mesure la plus forte

        // 120 battements par minute et deux temps par mesure : une mesure dure une seconde.
        private const int FrequenceDesMesures = 1000;
        private const int TempsParMesure = 2;

        [Test]
        public void LaMesureLaPlusForteEstTrouveeParmiTrois()
        {
            var carte = CarteDesTemps.ATempoConstant(120, 0);
            // La deuxième mesure est la plus forte une fois les pistes sommées, pas sur l'une d'elles seule.
            var pistes = new List<float[]>
            {
                Paliers(FrequenceDesMesures, 0.1f, 0.2f, 0.3f),
                Paliers(FrequenceDesMesures, 0.1f, 0.3f, 0.05f),
            };
            var mesure = NiveauxDuSon.LaMesureLaPlusForte(pistes, 1, FrequenceDesMesures, carte, TempsParMesure);
            Assert.That(mesure.Indice, Is.EqualTo(1));
            Assert.That(mesure.Efficace, Is.EqualTo(0.5).Within(Precision));
        }

        [Test]
        public void LesMesuresSeCoupentAuxTempsDeLaCarte()
        {
            // Le premier temps tombe à 0,5 s : ce qui joue avant ne compte pas, ni la mesure coupée par la fin du morceau.
            var carte = CarteDesTemps.ATempoConstant(120, 0.5);
            var avant = Enumerable.Repeat(0.9f, FrequenceDesMesures / 2);
            var mesures = Paliers(FrequenceDesMesures, 0.2f, 0.4f);
            var coupee = Enumerable.Repeat(0.9f, FrequenceDesMesures / 2);
            var piste = avant.Concat(mesures).Concat(coupee).ToArray();
            var mesure = NiveauxDuSon.LaMesureLaPlusForte(new List<float[]> { piste }, 1, FrequenceDesMesures, carte, TempsParMesure);
            Assert.That(mesure.Indice, Is.EqualTo(1));
            Assert.That(mesure.Efficace, Is.EqualTo(0.4).Within(Precision), "le début avant le premier temps ou la mesure coupée a compté");
        }

        [Test]
        public void UneMesureEnStereoSeCoupeEnTrames()
        {
            var carte = CarteDesTemps.ATempoConstant(120, 0);
            var mono = Paliers(FrequenceDesMesures, 0.2f, 0.4f);
            var stereo = mono.SelectMany(v => new[] { v, v }).ToArray();
            var mesure = NiveauxDuSon.LaMesureLaPlusForte(new List<float[]> { stereo }, 2, FrequenceDesMesures, carte, TempsParMesure);
            Assert.That(mesure.Indice, Is.EqualTo(1));
            Assert.That(mesure.Efficace, Is.EqualTo(0.4).Within(Precision));
        }

        [Test]
        public void UnMorceauSansMesureEntiereEstRefuse()
        {
            var carte = CarteDesTemps.ATempoConstant(120, 0);
            var court = new List<float[]> { Enumerable.Repeat(0.5f, FrequenceDesMesures / 2).ToArray() };
            Assert.Throws<ArgumentException>(() => NiveauxDuSon.LaMesureLaPlusForte(court, 1, FrequenceDesMesures, carte, TempsParMesure));
            Assert.Throws<ArgumentException>(() => NiveauxDuSon.LaMesureLaPlusForte(new List<float[]>(), 1, FrequenceDesMesures, carte, TempsParMesure), "aucune piste");
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.LaMesureLaPlusForte(court, 1, FrequenceDesMesures, carte, 0), "une mesure sans temps");
        }

        [Test]
        public void UnMorceauMuetEstRefuse()
        {
            var carte = CarteDesTemps.ATempoConstant(120, 0);
            var muet = new List<float[]> { new float[3 * FrequenceDesMesures] };
            Assert.Throws<ArgumentException>(() => NiveauxDuSon.LaMesureLaPlusForte(muet, 1, FrequenceDesMesures, carte, TempsParMesure),
                "un morceau muet donnerait une marge infinie à tout coup");
        }

        // ------------------------------- les décibels et la marge

        [Test]
        public void LesDecibelsEtLeRapportSontInverses()
        {
            Assert.That(NiveauxDuSon.Decibels(1), Is.EqualTo(0).Within(Precision));
            Assert.That(NiveauxDuSon.Decibels(10), Is.EqualTo(NiveauxDuSon.DecibelsParDecade).Within(Precision));
            Assert.That(NiveauxDuSon.Decibels(2), Is.EqualTo(6.0206).Within(1e-4));
            foreach (double db in new[] { -12.0, -6.0, 0.0, 3.5, 20.0 })
                Assert.That(NiveauxDuSon.Decibels(NiveauxDuSon.Rapport(db)), Is.EqualTo(db).Within(Precision));
        }

        [Test]
        public void LaMargeEstLEcartEnDecibelsDesNiveauxPortesParLeursGains()
        {
            // Un coup à 0,5 au volume 0,8, sur une musique à 0,1 au niveau 0,5 : 0,4 contre 0,05, huit fois plus fort.
            Assert.That(NiveauxDuSon.Marge(0.5, 0.8, 0.1, 0.5), Is.EqualTo(NiveauxDuSon.Decibels(8)).Within(Precision));
        }

        [Test]
        public void UnSonAffaibliDeDouzeDecibelsPerdDouzeDecibelsDeMarge()
        {
            var son = Sinus(0.7, 440, Duree);
            double rapport = NiveauxDuSon.Rapport(-12);
            var affaibli = son.Select(e => (float)(e * rapport)).ToArray();
            double musique = 0.05;
            double marge = NiveauxDuSon.Marge(NiveauxDuSon.Efficace(son, 1, Frequence, Duree), 1, musique, 1);
            double margeAffaiblie = NiveauxDuSon.Marge(NiveauxDuSon.Efficace(affaibli, 1, Frequence, Duree), 1, musique, 1);
            Assert.That(marge - margeAffaiblie, Is.EqualTo(12).Within(1e-3));
        }

        [Test]
        public void UneMusiqueMonteeAuDessusDuCoupRendUneMargeNegative()
        {
            Assert.That(NiveauxDuSon.Marge(0.2, 1, 0.05, 1), Is.GreaterThan(6));
            Assert.That(NiveauxDuSon.Marge(0.2, 1, 0.05, 8), Is.LessThan(0), "la musique montée de 18 dB passe encore sous le coup");
        }

        [Test]
        public void UnCoupMuetNAAucuneMarge()
        {
            Assert.That(NiveauxDuSon.Marge(0, 1, 0.1, 1), Is.EqualTo(double.NegativeInfinity));
            Assert.That(NiveauxDuSon.Marge(0.5, 0, 0.1, 1), Is.EqualTo(double.NegativeInfinity));
        }

        [Test]
        public void UneMargeSurUneMusiqueMuetteEstRefusee()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.Marge(0.5, 1, 0, 1), "une musique muette");
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.Marge(0.5, 1, 0.1, 0), "une musique au niveau 0");
            Assert.Throws<ArgumentOutOfRangeException>(() => NiveauxDuSon.Marge(0.5, -1, 0.1, 1), "un gain négatif");
        }
    }
}
