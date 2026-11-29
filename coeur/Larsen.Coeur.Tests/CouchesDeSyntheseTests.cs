using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Les quatre couches de synthèse : mêmes longueur et fréquence, tambours inchangés, chaque note à sa
    /// place, mélange borné par la somme des volumes, et chaque recette fausse refusée avec sa raison. Les
    /// recettes d'ici sont des recettes d'essai : celles du jeu vivent dans ses réglages.
    /// </summary>
    public class CouchesDeSyntheseTests
    {
        // 120 battements par minute : un temps d'une demi-seconde, une mesure de deux secondes, quatre mesures
        // dans la boucle, deux fondamentales qui alternent. La somme des volumes fait 0,9.
        private static RecetteDesCouches Recette() => new RecetteDesCouches
        {
            Tambours = new RecetteDuMorceau
            {
                Tempo = 120,
                NombreDeTemps = 16,
                Graine = 12345,
                DureeDeLaGrosseCaisse = 0.25,
                FrequenceDeDepartDeLaGrosseCaisse = 150,
                FrequenceDArriveeDeLaGrosseCaisse = 50,
                VolumeDeLaGrosseCaisse = 0.3,
                DureeDeLaCaisseClaire = 0.18,
                VolumeDeLaCaisseClaire = 0.15,
                DureeDuCharleston = 0.05,
                VolumeDuCharleston = 0.05,
            },
            TempsParMesure = 4,
            Fondamentales = new[] { 55.0, 73.5 },
            RapportDuChant = 2,
            DureeDuChant = 1.0,
            VolumeDuChant = 0.1,
            RapportDeLaBasse = 1,
            DureeDeLaBasse = 0.2,
            VolumeDeLaBasse = 0.1,
            RapportDesGuitares = 4,
            RapportsDeLAccord = new[] { 1.0, 1.5, 2.0 },
            DureeDesGuitares = 0.4,
            SaturationDesGuitares = 3,
            VolumeDesGuitares = 0.1,
            RapportsDesChoeurs = new[] { 4.0, 5.0, 6.0 },
            DureeDesChoeurs = 1.8,
            VolumeDesChoeurs = 0.1,
        };

        // Une recette dont la somme des volumes fait exactement 1 (des puissances de deux : aucune erreur
        // d'arrondi), et une forte saturation des guitares.
        private static RecetteDesCouches RecettePleine()
        {
            RecetteDesCouches recette = Recette();
            recette.Tambours!.VolumeDeLaGrosseCaisse = 0.25;
            recette.Tambours.VolumeDeLaCaisseClaire = 0.125;
            recette.Tambours.VolumeDuCharleston = 0.0625;
            recette.VolumeDuChant = 0.125;
            recette.VolumeDeLaBasse = 0.125;
            recette.VolumeDesGuitares = 0.1875;
            recette.VolumeDesChoeurs = 0.125;
            recette.SaturationDesGuitares = 20;
            return recette;
        }

        private static float Crete(float[] piste) => piste.Max(Math.Abs);

        [TestCase(48000, 24000)]
        [TestCase(44100, 22050)]
        public void LesQuatrePistesOntLaMemeLongueurUnNombreEntierDeMesures(int frequence, long parTemps)
        {
            PistesDuMorceau pistes = CouchesDeSynthese.Fabriquer(Recette(), frequence);

            Assert.That(pistes.Couches.Count, Is.EqualTo(4));
            Assert.That(pistes.Frequence, Is.EqualTo(frequence));
            Assert.That(pistes.Carte.Tempo, Is.EqualTo(120.0));
            Assert.That(pistes.Longueur, Is.EqualTo(parTemps * 4 * 4), "quatre mesures de quatre temps");
            Assert.That(pistes.Longueur % (parTemps * 4), Is.EqualTo(0), "un nombre entier de mesures");
            foreach (float[] piste in pistes.Couches)
            {
                Assert.That(piste.LongLength, Is.EqualTo(pistes.Longueur));
            }
        }

        [Test]
        public void LaCarteDesPistesEstCelleDesTambours()
        {
            RecetteDesCouches recette = Recette();
            PistesDuMorceau pistes = CouchesDeSynthese.Fabriquer(recette, 48000);
            CarteDesTemps attendue = MorceauDeSynthese.Fabriquer(recette.Tambours!, 48000).Carte;

            Assert.That(pistes.Carte.Tempo, Is.EqualTo(attendue.Tempo));
            Assert.That(pistes.Carte.Decalage, Is.EqualTo(attendue.Decalage));
            Assert.That(pistes.Carte.EstConstante, Is.EqualTo(attendue.EstConstante));
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void SansChantLesPercussionsSontExactementLesTambours(int frequence)
        {
            RecetteDesCouches recette = Recette();
            recette.VolumeDuChant = 0;

            float[] percussions = CouchesDeSynthese.Fabriquer(recette, frequence).Couches[0];
            float[] tambours = MorceauDeSynthese.Fabriquer(recette.Tambours!, frequence).Echantillons;

            Assert.That(percussions, Is.EqualTo(tambours));
            Assert.That(Crete(tambours), Is.GreaterThan(0.1f), "les tambours s'entendent : la comparaison n'est pas celle de deux silences");
        }

        [Test]
        public void LeChantSAjouteAuxTamboursSurLePremierTempsDeChaqueMesure()
        {
            RecetteDesCouches recette = Recette();
            float[] avec = CouchesDeSynthese.Fabriquer(recette, 48000).Couches[0];
            float[] tambours = MorceauDeSynthese.Fabriquer(recette.Tambours!, 48000).Echantillons;
            long mesure = 24000L * 4;
            long duree = 48000;

            for (long m = 0; m < 4; m++)
            {
                float ecart = 0;
                for (long n = 0; n < mesure; n++)
                {
                    float d = Math.Abs(avec[m * mesure + n] - tambours[m * mesure + n]);
                    if (n >= duree)
                    {
                        Assert.That(d, Is.EqualTo(0f), $"le chant de la mesure {m} est éteint à l'échantillon {n}");
                    }
                    ecart = Math.Max(ecart, d);
                }
                Assert.That(ecart, Is.GreaterThan(0.1f * 0.5f), $"le chant de la mesure {m} s'entend");
                Assert.That(ecart, Is.LessThanOrEqualTo(0.1f + 1e-6f), "et ne dépasse pas son volume");
            }
        }

        [Test]
        public void LaFabricationEstDeterministe()
        {
            PistesDuMorceau un = CouchesDeSynthese.Fabriquer(Recette(), 48000);
            PistesDuMorceau deux = CouchesDeSynthese.Fabriquer(Recette(), 48000);

            for (int c = 0; c < 4; c++)
            {
                Assert.That(un.Couches[c], Is.EqualTo(deux.Couches[c]), $"la couche {PistesDuMorceau.Noms[c]} se refait à l'identique");
            }
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void AucuneCoucheNEstMuette(int frequence)
        {
            PistesDuMorceau pistes = CouchesDeSynthese.Fabriquer(Recette(), frequence);
            // Le volume de l'instrument de chaque couche : la grosse caisse, puis la basse, les guitares, les chœurs.
            double[] volumes = { 0.3, 0.1, 0.1, 0.1 };

            for (int c = 0; c < 4; c++)
            {
                Assert.That(Crete(pistes.Couches[c]), Is.GreaterThan(volumes[c] / 2), $"la couche {PistesDuMorceau.Noms[c]} s'entend");
                Assert.That(Crete(pistes.Couches[c]), Is.LessThanOrEqualTo(1f));
            }
        }

        [TestCase(48000, false)]
        [TestCase(44100, false)]
        [TestCase(48000, true)]
        [TestCase(44100, true)]
        public void LaCreteDuMelangeNeDepassePasUn(int frequence, bool pleine)
        {
            PistesDuMorceau pistes = CouchesDeSynthese.Fabriquer(pleine ? RecettePleine() : Recette(), frequence);
            double crete = 0;
            for (long i = 0; i < pistes.Longueur; i++)
            {
                double somme = 0;
                foreach (float[] piste in pistes.Couches)
                {
                    somme += piste[i];
                }
                crete = Math.Max(crete, Math.Abs(somme));
            }

            Assert.That(crete, Is.LessThanOrEqualTo(1.0));
            Assert.That(crete, Is.GreaterThan(0.3), "le mélange s'entend");
        }

        [Test]
        public void ChaqueNoteTientDansSaPlace()
        {
            PistesDuMorceau pistes = CouchesDeSynthese.Fabriquer(Recette(), 48000);
            float[] basse = pistes.Couches[1];
            float[] guitares = pistes.Couches[2];
            float[] voix = pistes.Couches[3];
            long temps = 24000;

            for (long c = 0; c < 32; c++)
            {
                long debut = c * temps / 2;
                Assert.That(basse.Skip((int)debut).Take(9600).Max(Math.Abs), Is.GreaterThan(0.05f), $"la basse sonne sur la croche {c}");
                Assert.That(basse.Skip((int)debut + 9600).Take(12000 - 9600).Max(Math.Abs), Is.EqualTo(0f), $"la basse de la croche {c} est éteinte avant la suivante");
            }
            for (long k = 0; k < 16; k++)
            {
                long debut = k * temps;
                Assert.That(guitares.Skip((int)debut).Take(19200).Max(Math.Abs), Is.GreaterThan(0.05f), $"les guitares sonnent sur le temps {k}");
                Assert.That(guitares.Skip((int)debut + 19200).Take(temps > 19200 ? (int)temps - 19200 : 0).Max(Math.Abs), Is.EqualTo(0f), $"l'accord du temps {k} est éteint avant le suivant");
            }
            for (long m = 0; m < 4; m++)
            {
                long debut = m * temps * 4;
                Assert.That(voix[debut], Is.EqualTo(0f), $"la nappe de la mesure {m} part de zéro");
                Assert.That(voix.Skip((int)debut).Take(86400).Max(Math.Abs), Is.GreaterThan(0.05f), $"la nappe de la mesure {m} s'entend");
                Assert.That(voix.Skip((int)debut + 86400).Take(96000 - 86400).Max(Math.Abs), Is.EqualTo(0f), $"la nappe de la mesure {m} est éteinte avant la mesure suivante");
            }
        }

        [Test]
        public void LesFondamentalesAlternentMesureApresMesure()
        {
            RecetteDesCouches recette = Recette();
            recette.Fondamentales = new[] { 55.0, 110.0 };
            float[] basse = CouchesDeSynthese.Fabriquer(recette, 48000).Couches[1];
            long mesure = 96000;

            // Les mesures 0 et 2 jouent la même fondamentale, donc la même basse ; la mesure 1 est une octave plus haut.
            Assert.That(basse.Skip((int)(2 * mesure)).Take((int)mesure), Is.EqualTo(basse.Take((int)mesure)));
            Assert.That(basse.Skip((int)mesure).Take((int)mesure), Is.Not.EqualTo(basse.Take((int)mesure)));
        }

        [Test]
        public void LesNomsDesPistesSuiventLOrdreDesCouches()
        {
            Assert.That(PistesDuMorceau.Noms, Is.EqualTo(new[] { "percussions", "basse", "reste", "voix" }));
        }

        private sealed class Refus
        {
            public string Nom = "";
            public int Frequence = 48000;
            public Action<RecetteDesCouches> Abime = _ => { };
            public string Mot = "";
        }

        private static Refus Cas(string nom, Action<RecetteDesCouches> abime, string mot, int frequence = 48000)
            => new Refus { Nom = nom, Abime = abime, Mot = mot, Frequence = frequence };

        private static IEnumerable<TestCaseData> LesRefus()
        {
            var cas = new List<Refus>
            {
                Cas("sans tambours", r => r.Tambours = null, "tambours"),
                Cas("mesure sans temps", r => r.TempsParMesure = 0, "au moins un temps"),
                Cas("mesure de temps négatifs", r => r.TempsParMesure = -4, "au moins un temps"),
                Cas("boucle qui n'est pas un nombre entier de mesures", r => r.TempsParMesure = 3, "nombre entier de mesures"),
                Cas("temps de 23 625 échantillons, croche impaire", r => r.Tambours!.Tempo = 112, "impair", 44100),
                Cas("fondamentales nulles", r => r.Fondamentales = null, "fondamentales"),
                Cas("fondamentales vides", r => r.Fondamentales = new double[0], "fondamentales"),
                Cas("fondamentales qui ne divisent pas les mesures", r => r.Fondamentales = new[] { 55.0, 60.0, 65.0 }, "ne divisent pas"),
                Cas("fondamentale non finie", r => r.Fondamentales = new[] { 55.0, double.NaN }, "fondamentales"),
                Cas("fondamentale infinie", r => r.Fondamentales = new[] { 55.0, double.PositiveInfinity }, "fondamentales"),
                Cas("fondamentale négative", r => r.Fondamentales = new[] { 55.0, -73.5 }, "fondamentales"),
                Cas("fondamentale nulle", r => r.Fondamentales = new[] { 0.0, 73.5 }, "fondamentales"),
                Cas("accord nul", r => r.RapportsDeLAccord = null, "accord"),
                Cas("accord vide", r => r.RapportsDeLAccord = new double[0], "accord"),
                Cas("rapport d'accord négatif", r => r.RapportsDeLAccord = new[] { 1.0, -1.5 }, "accord"),
                Cas("rapport d'accord non fini", r => r.RapportsDeLAccord = new[] { 1.0, double.NaN }, "accord"),
                Cas("chœurs nuls", r => r.RapportsDesChoeurs = null, "chœurs"),
                Cas("chœurs vides", r => r.RapportsDesChoeurs = new double[0], "chœurs"),
                Cas("rapport de chœur nul", r => r.RapportsDesChoeurs = new[] { 4.0, 0.0 }, "chœurs"),
                Cas("rapport du chant négatif", r => r.RapportDuChant = -2, "chant"),
                Cas("rapport de la basse non fini", r => r.RapportDeLaBasse = double.NaN, "basse"),
                Cas("rapport des guitares nul", r => r.RapportDesGuitares = 0, "guitares"),
                Cas("chant au-delà de la moitié de la sortie", r => r.RapportDuChant = 1000, "moitié"),
                Cas("basse au-delà de la moitié de la sortie", r => r.RapportDeLaBasse = 1000, "moitié"),
                Cas("guitares au-delà de la moitié de la sortie", r => r.RapportDesGuitares = 1000, "moitié"),
                Cas("note d'accord seule au-delà de la moitié de la sortie", r => r.RapportsDeLAccord = new[] { 1.0, 1000.0 }, "moitié"),
                Cas("chœurs au-delà de la moitié de la sortie", r => r.RapportsDesChoeurs = new[] { 4.0, 1000.0 }, "moitié"),
                Cas("fréquence jouée pile à la moitié de la sortie", r => { r.Fondamentales = new[] { 60.0, 120.0 }; r.RapportDeLaBasse = 200; }, "moitié"),
                Cas("chant sans durée", r => r.DureeDuChant = 0, "durée"),
                Cas("basse de durée non finie", r => r.DureeDeLaBasse = double.NaN, "durée"),
                Cas("guitares de durée négative", r => r.DureeDesGuitares = -0.1, "durée"),
                Cas("chœurs de durée infinie", r => r.DureeDesChoeurs = double.PositiveInfinity, "durée"),
                Cas("chant plus long qu'une mesure", r => r.DureeDuChant = 2.1, "dure plus"),
                Cas("basse plus longue qu'une croche", r => r.DureeDeLaBasse = 0.3, "dure plus"),
                Cas("guitares plus longues qu'un temps", r => r.DureeDesGuitares = 0.6, "dure plus"),
                Cas("chœurs plus longs qu'une mesure", r => r.DureeDesChoeurs = 2.1, "dure plus"),
                Cas("volume du chant négatif", r => r.VolumeDuChant = -0.1, "volume"),
                Cas("volume de la basse non fini", r => r.VolumeDeLaBasse = double.NaN, "volume"),
                Cas("volume des guitares infini", r => r.VolumeDesGuitares = double.PositiveInfinity, "volume"),
                Cas("volume des chœurs négatif", r => r.VolumeDesChoeurs = -0.5, "volume"),
                Cas("saturation inférieure à 1", r => r.SaturationDesGuitares = 0.5, "saturation"),
                Cas("saturation non définie", r => r.SaturationDesGuitares = 0, "saturation"),
                Cas("saturation non finie", r => r.SaturationDesGuitares = double.NaN, "saturation"),
                Cas("saturation infinie", r => r.SaturationDesGuitares = double.PositiveInfinity, "saturation"),
                Cas("somme des volumes au-delà de 1", r => r.VolumeDesChoeurs = 0.6, "au-delà de 1"),
                Cas("somme des volumes au-delà de 1 par le chant seul", r => r.VolumeDuChant = 0.6, "au-delà de 1"),
            };
            foreach (Refus c in cas)
            {
                yield return new TestCaseData(c).SetName("UneRecetteFausseEstRefusee(" + c.Nom + ")");
            }
        }

        [TestCaseSource(nameof(LesRefus))]
        public void UneRecetteFausseEstRefusee(object cas)
        {
            var refus = (Refus)cas;
            RecetteDesCouches recette = Recette();
            refus.Abime(recette);

            // Une recette juste passe, à la même fréquence : le refus vient bien du défaut.
            Assert.DoesNotThrow(() => CouchesDeSynthese.Fabriquer(Recette(), refus.Frequence));
            ArgumentException refusee = Assert.Catch<ArgumentException>(() => CouchesDeSynthese.Fabriquer(recette, refus.Frequence))!;
            Assert.That(refusee.Message, Does.Contain(refus.Mot), "la raison du refus est dite");
        }

        [Test]
        public void UneRecetteNulleOuSansFrequenceEstRefusee()
        {
            Assert.Throws<ArgumentNullException>(() => CouchesDeSynthese.Fabriquer(null!, 48000));
            Assert.Throws<ArgumentOutOfRangeException>(() => CouchesDeSynthese.Fabriquer(Recette(), 0));
            Assert.Catch<ArgumentException>(() => CouchesDeSynthese.Fabriquer(new RecetteDesCouches(), 48000), "une recette vide");
        }

        [Test]
        public void UneSommeDeVolumesDeUnEstAcceptee()
        {
            Assert.DoesNotThrow(() => CouchesDeSynthese.Fabriquer(RecettePleine(), 48000));
        }

        private static float[] Piste(int longueur, float valeur = 0.5f) => Enumerable.Repeat(valeur, longueur).ToArray();

        private static float[][] QuatrePistes(int longueur = 100) => new[] { Piste(longueur), Piste(longueur), Piste(longueur), Piste(longueur) };

        private static CarteDesTemps Carte() => CarteDesTemps.ATempoConstant(120, 0);

        [Test]
        public void DesPistesJustesSeRangentDansLOrdreDesNoms()
        {
            float[][] couches = QuatrePistes(100);
            var pistes = new PistesDuMorceau(Carte(), 48000, couches);

            Assert.That(pistes.Longueur, Is.EqualTo(100));
            Assert.That(pistes.Frequence, Is.EqualTo(48000));
            Assert.That(pistes.Carte.Tempo, Is.EqualTo(120.0));
            Assert.That(pistes.Couches.Count, Is.EqualTo(PistesDuMorceau.Noms.Count));
            for (int c = 0; c < 4; c++)
            {
                Assert.That(pistes.Couches[c], Is.SameAs(couches[c]));
            }
        }

        [Test]
        public void DesPistesFaussesSontRefusees()
        {
            float[][] inegales = QuatrePistes(100);
            inegales[2] = Piste(99);
            Assert.Throws<ArgumentException>(() => new PistesDuMorceau(Carte(), 48000, inegales), "des longueurs différentes");

            Assert.Throws<ArgumentException>(() => new PistesDuMorceau(Carte(), 48000, QuatrePistes().Take(3).ToArray()), "trois pistes");
            Assert.Throws<ArgumentException>(() => new PistesDuMorceau(Carte(), 48000, QuatrePistes().Concat(new[] { Piste(100) }).ToArray()), "cinq pistes");

            float[][] videe = QuatrePistes(100);
            videe[1] = new float[0];
            Assert.Throws<ArgumentException>(() => new PistesDuMorceau(Carte(), 48000, videe), "une piste vide");

            float[][] absente = QuatrePistes(100);
            absente[3] = null!;
            Assert.Throws<ArgumentException>(() => new PistesDuMorceau(Carte(), 48000, absente), "une piste nulle");

            Assert.Throws<ArgumentNullException>(() => new PistesDuMorceau(null!, 48000, QuatrePistes()), "une carte nulle");
            Assert.Throws<ArgumentNullException>(() => new PistesDuMorceau(Carte(), 48000, null!), "une liste nulle");
            Assert.Throws<ArgumentOutOfRangeException>(() => new PistesDuMorceau(Carte(), 0, QuatrePistes()), "une fréquence nulle");
        }
    }
}
