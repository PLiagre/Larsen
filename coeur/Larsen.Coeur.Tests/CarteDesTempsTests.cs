using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// La carte des temps : son format texte, ses refus avec leur raison et leur ligne,
    /// l'instant de chaque temps et la recherche du dernier temps atteint.
    /// </summary>
    public class CarteDesTempsTests
    {
        [Test]
        public void LaCarteDEssaiSeLit()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "cartes", "essai-120.txt");

            CarteDesTemps carte = CarteDesTemps.LireFichier(chemin);

            Assert.That(carte.Tempo, Is.EqualTo(120.0));
            Assert.That(carte.Decalage, Is.EqualTo(0.0));
            Assert.That(carte.EstConstante, Is.True);
            Assert.That(carte.NombreDeTemps, Is.EqualTo(-1), "une carte à tempo constant est sans fin");
            Assert.That(carte.InstantDuTemps(0), Is.EqualTo(0.0));
            Assert.That(carte.InstantDuTemps(1), Is.EqualTo(0.5));
            Assert.That(carte.InstantDuTemps(599), Is.EqualTo(299.5));
        }

        [Test]
        public void UnFichierAbsentEstRefuse()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "cartes", "cette-carte-n-existe-pas.txt");

            CarteRefusee refus = Assert.Throws<CarteRefusee>(() => CarteDesTemps.LireFichier(chemin))!;

            Assert.That(refus.Raison, Does.Contain("introuvable"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [Test]
        public void ATempoConstantChaqueTempsSeCalculeDepuisSonIndice()
        {
            CarteDesTemps carte = CarteDesTemps.Lire("tempo 128\ndecalage 0.25\n");

            // La référence est calculée en décimal, sans flottant : une somme de durées
            // qui dériverait s'en écarterait au fil des temps.
            foreach (long k in new long[] { 0, 1, 7, 600, 12_345, 1_000_000 })
            {
                double attendu = (double)(0.25m + k * 60m / 128m);
                Assert.That(carte.InstantDuTemps(k), Is.EqualTo(attendu).Within(1e-9), $"temps {k}");
            }
        }

        [Test]
        public void UneCarteATempoVariableRendSesTempsDansLOrdre()
        {
            const string texte =
                "# un morceau qui accélère\n" +
                "tempo 120\n" +
                "decalage 1.5   # le premier temps\n" +
                "\n" +
                "temps 0 0.5 1.0\n" +
                "temps 1.45 1.85\n";

            CarteDesTemps carte = CarteDesTemps.Lire(texte);

            Assert.That(carte.EstConstante, Is.False);
            Assert.That(carte.Tempo, Is.EqualTo(120.0));
            Assert.That(carte.Decalage, Is.EqualTo(1.5));
            Assert.That(carte.NombreDeTemps, Is.EqualTo(5));
            var instants = new List<double>();
            for (long k = 0; k < carte.NombreDeTemps; k++)
            {
                instants.Add(carte.InstantDuTemps(k));
            }
            Assert.That(instants, Is.EqualTo(new[] { 1.5, 2.0, 2.5, 2.95, 3.35 }).Within(1e-12));
            Assert.That(instants, Is.Ordered.Ascending);
            Assert.Throws<ArgumentOutOfRangeException>(() => carte.InstantDuTemps(5), "pas de temps après le dernier de la liste");
            Assert.Throws<ArgumentOutOfRangeException>(() => carte.InstantDuTemps(-1));
        }

        [Test]
        public void LesNombresSeLisentAvecUnPointQuelleQueSoitLaLangueDeLaMachine()
        {
            CultureInfo avant = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("fr-FR");

                CarteDesTemps carte = CarteDesTemps.Lire("tempo 120.5\ndecalage 0.5\n");

                Assert.That(carte.Tempo, Is.EqualTo(120.5));
                Assert.That(carte.Decalage, Is.EqualTo(0.5));
            }
            finally
            {
                CultureInfo.CurrentCulture = avant;
            }
        }

        [Test]
        public void UnTexteCommenceParUneMarqueDOrdreSeLit()
        {
            CarteDesTemps carte = CarteDesTemps.Lire("﻿tempo 90\r\ndecalage 0\r\n");

            Assert.That(carte.Tempo, Is.EqualTo(90.0));
        }

        private static IEnumerable<TestCaseData> CartesRefusees()
        {
            yield return Refus("", -1, "vide").SetName("Refus_texte_vide");
            yield return Refus("# rien que des commentaires\n\n   \n", -1, "vide").SetName("Refus_rien_que_des_commentaires");
            yield return Refus("decalage 0\n", -1, "tempo").SetName("Refus_tempo_manquant");
            yield return Refus("tempo 120\n", -1, "decalage").SetName("Refus_decalage_manquant");
            yield return Refus("tempo 120\ndecalage 0\nvitesse 3\n", 3, "inconnue").SetName("Refus_cle_inconnue");
            yield return Refus("Tempo 120\ndecalage 0\n", 1, "inconnue").SetName("Refus_cle_en_majuscule");
            yield return Refus("tempo 120\ntempo 130\ndecalage 0\n", 2, "déjà").SetName("Refus_tempo_repete");
            yield return Refus("tempo 120\ndecalage 0\ndecalage 0\n", 3, "déjà").SetName("Refus_decalage_repete");
            yield return Refus("tempo\ndecalage 0\n", 1, "une seule valeur").SetName("Refus_tempo_sans_valeur");
            yield return Refus("tempo 120 130\ndecalage 0\n", 1, "une seule valeur").SetName("Refus_tempo_a_deux_valeurs");
            yield return Refus("tempo 12O\ndecalage 0\n", 1, "illisible").SetName("Refus_nombre_illisible");
            yield return Refus("tempo 120\ndecalage 0,5\n", 2, "illisible").SetName("Refus_virgule_decimale");
            yield return Refus("tempo Infinity\ndecalage 0\n", 1, "fini").SetName("Refus_tempo_infini");
            yield return Refus("tempo 1e400\ndecalage 0\n", 1, "fini").SetName("Refus_tempo_hors_des_doubles");
            yield return Refus("tempo NaN\ndecalage 0\n", 1, "fini").SetName("Refus_tempo_NaN");
            yield return Refus("tempo 0\ndecalage 0\n", 1, "tempo").SetName("Refus_tempo_nul");
            yield return Refus("tempo -120\ndecalage 0\n", 1, "tempo").SetName("Refus_tempo_negatif");
            yield return Refus("tempo 120\ndecalage -0.1\n", 2, "décalage").SetName("Refus_decalage_negatif");
            yield return Refus("tempo 120\ndecalage 0\ntemps\n", 3, "aucun temps").SetName("Refus_liste_vide");
            yield return Refus("tempo 120\ndecalage 0\ntemps 0 -0.5\n", 3, "négatif").SetName("Refus_temps_negatif");
            yield return Refus("tempo 120\ndecalage 0\ntemps 0 0.5 0.5\n", 3, "croissante").SetName("Refus_temps_repete");
            yield return Refus("tempo 120\ndecalage 0\ntemps 0 1\ntemps 0.5\n", 4, "croissante").SetName("Refus_temps_en_arriere_sur_une_autre_ligne");
            yield return Refus("tempo 120\ndecalage 0\ntemps 0 x\n", 3, "illisible").SetName("Refus_temps_illisible");
        }

        private static TestCaseData Refus(string texte, int ligne, string raison) => new TestCaseData(texte, ligne, raison);

        [TestCaseSource(nameof(CartesRefusees))]
        public void UneCarteIllisibleOuVideEstRefuseeAvecSaRaison(string texte, int ligne, string raison)
        {
            CarteRefusee refus = Assert.Throws<CarteRefusee>(() => CarteDesTemps.Lire(texte))!;

            Assert.That(refus.Raison, Does.Contain(raison));
            Assert.That(refus.Ligne, Is.EqualTo(ligne), refus.Message);
        }

        [Test]
        public void UneCarteConstruiteParLeCodeEstJugeeCommeUnTexte()
        {
            Assert.That(Assert.Throws<CarteRefusee>(() => CarteDesTemps.ATempoConstant(0, 0))!.Ligne, Is.EqualTo(-1));
            Assert.Throws<CarteRefusee>(() => CarteDesTemps.ATempoConstant(120, double.NaN));
            Assert.Throws<CarteRefusee>(() => CarteDesTemps.ATempoVariable(120, 0, Array.Empty<double>()));
            Assert.Throws<CarteRefusee>(() => CarteDesTemps.ATempoVariable(120, 0, new[] { 0.0, 0.5, 0.25 }));

            CarteDesTemps carte = CarteDesTemps.ATempoVariable(120, 0.1, new[] { 0.0, 0.4 });
            Assert.That(carte.InstantDuTemps(1), Is.EqualTo(0.5).Within(1e-12));
        }

        [Test]
        public void ATempoConstantLeDernierTempsAtteintSeTrouveAvantPileEtApres()
        {
            CarteDesTemps carte = CarteDesTemps.ATempoConstant(120, 0.25);

            Assert.That(carte.DernierTempsAtteint(0.0), Is.EqualTo(-1), "avant le premier temps");
            Assert.That(carte.DernierTempsAtteint(0.25), Is.EqualTo(0), "pile sur le premier temps");
            Assert.That(carte.DernierTempsAtteint(0.7499), Is.EqualTo(0));
            Assert.That(carte.DernierTempsAtteint(0.75), Is.EqualTo(1));
            Assert.That(carte.DernierTempsAtteint(300.0), Is.EqualTo(599));
        }

        [TestCase(120.0, 0.0)]
        [TestCase(128.0, 0.0)]
        [TestCase(137.3, 0.0371)]
        public void UnInstantPileSurUnTempsEstCeTempsEtLeFlottantJusteAvantEstLePrecedent(double tempo, double decalage)
        {
            CarteDesTemps carte = CarteDesTemps.ATempoConstant(tempo, decalage);

            for (long k = 0; k < 20_000; k++)
            {
                double instant = carte.InstantDuTemps(k);
                Assert.That(carte.DernierTempsAtteint(instant), Is.EqualTo(k), $"pile sur le temps {k}");
                Assert.That(carte.DernierTempsAtteint(Math.BitDecrement(instant)), Is.EqualTo(k - 1), $"juste avant le temps {k}");
            }
        }

        [Test]
        public void ATempoVariableLeDernierTempsAtteintSeChercheDansLaListe()
        {
            CarteDesTemps carte = CarteDesTemps.ATempoVariable(120, 1.0, new[] { 0.0, 0.5, 0.9, 1.2 });

            Assert.That(carte.DernierTempsAtteint(0.99), Is.EqualTo(-1), "avant le premier temps");
            Assert.That(carte.DernierTempsAtteint(1.0), Is.EqualTo(0), "pile sur le premier temps");
            Assert.That(carte.DernierTempsAtteint(1.6), Is.EqualTo(1));
            Assert.That(carte.DernierTempsAtteint(1.9), Is.EqualTo(2), "pile sur le troisième temps");
            Assert.That(carte.DernierTempsAtteint(2.19), Is.EqualTo(2));
            Assert.That(carte.DernierTempsAtteint(2.2), Is.EqualTo(3), "pile sur le dernier temps");
            Assert.That(carte.DernierTempsAtteint(50.0), Is.EqualTo(3), "après le dernier temps, il reste le dernier");
        }

        [Test]
        public void UnInstantQuiNEstPasUnNombreEstRefuse()
        {
            CarteDesTemps carte = CarteDesTemps.ATempoConstant(120, 0);

            Assert.Throws<ArgumentOutOfRangeException>(() => carte.DernierTempsAtteint(double.NaN));
            Assert.Throws<ArgumentOutOfRangeException>(() => carte.DernierTempsAtteint(double.PositiveInfinity));
        }
    }
}
