using System;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le morceau de synthèse au tempo parfait : chaque coup tombe sur l'échantillon que la carte lui
    /// donne, la boucle fait un nombre entier de temps, et le signal reste dans la pleine échelle. Les
    /// recettes d'ici sont des recettes d'essai : celles du jeu vivent dans ses réglages.
    /// </summary>
    public class MorceauDeSyntheseTests
    {
        private static RecetteDuMorceau Recette() => new RecetteDuMorceau
        {
            Tempo = 120,
            NombreDeTemps = 8,
            Graine = 12345,
            DureeDeLaGrosseCaisse = 0.25,
            FrequenceDeDepartDeLaGrosseCaisse = 150,
            FrequenceDArriveeDeLaGrosseCaisse = 50,
            VolumeDeLaGrosseCaisse = 0.5,
            DureeDeLaCaisseClaire = 0.18,
            VolumeDeLaCaisseClaire = 0.3,
            DureeDuCharleston = 0.05,
            VolumeDuCharleston = 0.15,
        };

        // La grosse caisse seule : les autres instruments se taisent.
        private static RecetteDuMorceau GrosseCaisseSeule()
        {
            RecetteDuMorceau recette = Recette();
            recette.VolumeDeLaCaisseClaire = 0;
            recette.VolumeDuCharleston = 0;
            return recette;
        }

        private static RecetteDuSonDeReussite Reussite() => new RecetteDuSonDeReussite
        {
            Frequence = 1320,
            RapportDuPartiel = 1.5,
            Duree = 0.15,
            Volume = 0.6,
        };

        [TestCase(48000, 24000)]
        [TestCase(44100, 22050)]
        public void LaBoucleFaitUnNombreEntierDeTemps(int frequence, long parTemps)
        {
            MorceauDeSynthese morceau = MorceauDeSynthese.Fabriquer(Recette(), frequence);

            Assert.That(morceau.EchantillonsParTemps, Is.EqualTo(parTemps));
            Assert.That(morceau.Echantillons.Length, Is.EqualTo(parTemps * 8));
            Assert.That(morceau.Frequence, Is.EqualTo(frequence));
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void ChaqueGrosseCaisseTombeSurLEchantillonDeSonTemps(int frequence)
        {
            MorceauDeSynthese morceau = MorceauDeSynthese.Fabriquer(GrosseCaisseSeule(), frequence);
            var horloge = new Horloge(morceau.Carte, frequence);
            long parTemps = morceau.EchantillonsParTemps;
            long longueur = (long)Math.Round(0.25 * frequence);

            long[] grossesCaisses = morceau.Attaques.Where(a => a.Instrument == Instrument.GrosseCaisse).Select(a => a.Echantillon).ToArray();
            Assert.That(grossesCaisses, Is.EqualTo(Enumerable.Range(0, 8).Select(k => k * parTemps)));

            for (long k = 0; k < 8; k++)
            {
                long debut = k * parTemps;
                Assert.That(horloge.EcartAuTempsLePlusProche(debut), Is.EqualTo(0.0), $"le coup {k} tombe pile sur le temps {k}");
                Assert.That(horloge.TempsEnCours(debut), Is.EqualTo(k));
                // Le silence avant le coup, le son dès l'échantillon qui suit son attaque, le silence après.
                long avant = (debut - 1 + morceau.Echantillons.Length) % morceau.Echantillons.Length;
                Assert.That(morceau.Echantillons[avant], Is.EqualTo(0f), $"silence juste avant le temps {k}");
                Assert.That(morceau.Echantillons[debut + 1], Is.Not.EqualTo(0f), $"la grosse caisse sonne dès le temps {k}");
                for (long n = debut + longueur; n < debut + parTemps; n++)
                {
                    if (morceau.Echantillons[n] != 0f)
                    {
                        Assert.Fail($"la grosse caisse du temps {k} sonne encore à l'échantillon {n}, après sa durée");
                    }
                }
            }
        }

        [Test]
        public void LaCaisseClaireTombeUnTempsSurDeuxEtLeCharlestonAContretemps()
        {
            MorceauDeSynthese morceau = MorceauDeSynthese.Fabriquer(Recette(), 48000);

            Assert.That(morceau.Attaques.Where(a => a.Instrument == Instrument.CaisseClaire).Select(a => a.Echantillon),
                Is.EqualTo(new long[] { 1, 3, 5, 7 }.Select(k => k * 24000)), "les temps 2 et 4 de chaque mesure");
            Assert.That(morceau.Attaques.Where(a => a.Instrument == Instrument.Charleston).Select(a => a.Echantillon),
                Is.EqualTo(Enumerable.Range(0, 8).Select(k => k * 24000L + 12000)));
        }

        [Test]
        public void LeSignalResteDansLaPleineEchelleEtSeRefaitALIdentique()
        {
            MorceauDeSynthese un = MorceauDeSynthese.Fabriquer(Recette(), 48000);
            MorceauDeSynthese deux = MorceauDeSynthese.Fabriquer(Recette(), 48000);

            Assert.That(un.Echantillons.Max(Math.Abs), Is.LessThanOrEqualTo(1f));
            Assert.That(un.Echantillons.Max(Math.Abs), Is.GreaterThan(0.1f), "le morceau s'entend");
            Assert.That(un.Echantillons, Is.EqualTo(deux.Echantillons), "le bruit est déterministe");
        }

        [Test]
        public void UnTempsQuiNeFaitPasUnNombreEntierDEchantillonsEstRefuse()
        {
            RecetteDuMorceau recette = Recette();
            recette.Tempo = 128;

            Assert.Throws<ArgumentException>(() => MorceauDeSynthese.Fabriquer(recette, 44100), "20 671,875 échantillons par temps");
        }

        [Test]
        public void UneRecetteQuiSatureOuSeChevaucheEstRefusee()
        {
            RecetteDuMorceau sature = Recette();
            sature.VolumeDeLaGrosseCaisse = 0.8;
            Assert.Throws<ArgumentException>(() => MorceauDeSynthese.Fabriquer(sature, 48000), "des volumes au-delà de 1");

            RecetteDuMorceau longue = Recette();
            longue.DureeDeLaGrosseCaisse = 0.6;
            Assert.Throws<ArgumentException>(() => MorceauDeSynthese.Fabriquer(longue, 48000), "une grosse caisse plus longue qu'un temps");

            RecetteDuMorceau impaire = Recette();
            impaire.NombreDeTemps = 7;
            Assert.Throws<ArgumentException>(() => MorceauDeSynthese.Fabriquer(impaire, 48000), "une boucle impaire");

            RecetteDuMorceau muette = Recette();
            muette.Graine = 0;
            Assert.Throws<ArgumentException>(() => MorceauDeSynthese.Fabriquer(muette, 48000), "une graine nulle");

            RecetteDuMorceau sansDuree = Recette();
            sansDuree.DureeDuCharleston = 0;
            Assert.Throws<ArgumentException>(() => MorceauDeSynthese.Fabriquer(sansDuree, 48000), "une durée non réglée");

            RecetteDuMorceau repliee = Recette();
            repliee.FrequenceDeDepartDeLaGrosseCaisse = 30000;
            Assert.Throws<ArgumentException>(() => MorceauDeSynthese.Fabriquer(repliee, 48000), "une fréquence au-delà de la moitié de la sortie");

            Assert.Throws<CarteRefusee>(() => MorceauDeSynthese.Fabriquer(new RecetteDuMorceau(), 48000), "une recette vide n'a pas de tempo");
        }

        [Test]
        public void LeSonDeReussiteDureSaDureeEtSEteint()
        {
            float[] son = SonDeReussite.Fabriquer(Reussite(), 48000);

            Assert.That(son.Length, Is.EqualTo(7200), "0,15 s à 48 kHz");
            Assert.That(son.Max(Math.Abs), Is.LessThanOrEqualTo(0.6f));
            Assert.That(son.Take(480).Max(Math.Abs), Is.GreaterThan(0.1f), "il s'entend dès son début");
            Assert.That(son.Skip(7200 - 48).Max(Math.Abs), Is.LessThan(0.001f), "il s'éteint à sa fin, sans clic");
        }

        [Test]
        public void UnSonDeReussiteMalRegleEstRefuse()
        {
            RecetteDuSonDeReussite fort = Reussite();
            fort.Volume = 1.5;
            Assert.Throws<ArgumentException>(() => SonDeReussite.Fabriquer(fort, 48000));

            RecetteDuSonDeReussite replie = Reussite();
            replie.RapportDuPartiel = 20;
            Assert.Throws<ArgumentException>(() => SonDeReussite.Fabriquer(replie, 48000), "un partiel au-delà de la moitié de la sortie");

            Assert.Throws<ArgumentException>(() => SonDeReussite.Fabriquer(new RecetteDuSonDeReussite(), 48000), "une recette vide");
        }
    }
}
