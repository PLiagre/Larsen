using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Un genre d'arme faux, ou un objet qui nomme mal son genre, fait refuser le fichier d'objets à la lecture,
    /// avec sa raison et sa ligne. Rien n'est corrigé en silence.
    /// </summary>
    public class GenreRefuseTests
    {
        // Les sept lignes de réglages, la taille à la ligne 8, la masse à la ligne 9, une arme de chaque genre aux
        // lignes 10 et 11.
        private static readonly string Valide =
            ButinTests.TexteMinimal +
            GenreDArmeTests.LigneDeLaTaille + "\n" +
            GenreDArmeTests.LigneDeLaMasse + "\n" +
            "objet a : arme commun genre taille\n" +
            "objet b : arme rare genre masse\n";

        // Le fichier valide, sa ligne `numero` (à partir de 1) remplacée par `texte`.
        private static string Avec(int numero, string texte)
        {
            List<string> lignes = Valide.Split('\n').ToList();
            lignes[numero - 1] = texte;
            return string.Join("\n", lignes);
        }

        // La ligne de la taille, une donnée remplacée : `ecrit` prend la place de « <donnée> <valeur> ».
        private static string TailleAvec(string donnee, string ecrit)
        {
            string[] mots = GenreDArmeTests.LigneDeLaTaille.Split(' ');
            int i = System.Array.IndexOf(mots, donnee);
            Assert.That(i, Is.GreaterThan(0), $"la ligne de la taille n'a pas la donnée {donnee}");
            return string.Join(" ", mots.Take(i).Concat(ecrit.Length == 0 ? new string[0] : new[] { ecrit }).Concat(mots.Skip(i + 2)));
        }

        private static ButinRefuse Refus(string texte) => Assert.Throws<ButinRefuse>(() => Butin.Lire(texte))!;

        [Test]
        public void LeFichierValideSeLit()
        {
            Butin butin = Butin.Lire(Valide);

            Assert.That(butin.Genres, Has.Count.EqualTo(2), "le texte de départ des refus doit être valide");
            Assert.That(butin.Objets.Select(o => o.Genre?.Nom), Is.EqualTo(new[] { "taille", "masse" }));
        }

        [Test]
        public void UneCleInconnueCiteLaLigneGenre()
        {
            ButinRefuse refus = Refus(Valide + "tempo 120\n");

            Assert.That(refus.Raison, Does.Contain("« tempo »").And.Contain("inconnue").And.Contain(Butin.CleGenre));
            Assert.That(refus.Ligne, Is.EqualTo(12));
        }

        private static readonly string[] DonneesChiffrees = { "elan", "coup", "recuperation", "portee", "demi-angle", "degats" };

        private static IEnumerable<TestCaseData> FichiersFaux()
        {
            // la ligne du genre
            yield return Cas(Valide + GenreDArmeTests.LigneDeLaTaille + "\n", 12, "« taille »", "deux fois", "ligne 8").SetName("UnGenreDeclareDeuxFoisEstRefuse");
            yield return Cas(Avec(8, GenreDArmeTests.LigneDeLaTaille.Replace("genre taille", "genre ta!lle")), 8, "« ta!lle »", "mal écrit").SetName("UnNomDeGenreMalEcritEstRefuse");
            yield return Cas(Avec(8, GenreDArmeTests.LigneDeLaTaille.Replace("genre taille", "genre")), 8, "genre", "nom").SetName("UnGenreSansNomEstRefuse");
            yield return Cas(Avec(8, GenreDArmeTests.LigneDeLaTaille.Replace("genre taille", "genre grande taille")), 8, "« grande taille »", "un mot").SetName("UnNomDeGenreEnDeuxMotsEstRefuse");
            yield return Cas(Avec(8, GenreDArmeTests.LigneDeLaTaille.Replace(" :", "")), 8, "« : »").SetName("UnGenreSansDeuxPointsEstRefuse");

            // les données
            yield return Cas(Avec(8, GenreDArmeTests.LigneDeLaTaille + " vitesse 2"), 8, "« vitesse »", "inconnue", "elan", "enchaine").SetName("UneDonneeInconnueEstRefusee");
            yield return Cas(Avec(8, GenreDArmeTests.LigneDeLaTaille + " elan 0.1"), 8, "elan", "taille", "deux fois").SetName("UneDonneeDonneeDeuxFoisEstRefusee");
            yield return Cas(Avec(8, TailleAvec("enchaine", "enchaine")), 8, "enchaine", "taille", "sans valeur").SetName("UneDonneeSansValeurEstRefusee");
            yield return Cas(Avec(8, "genre taille :"), 8, "elan", "taille", "manque").SetName("UnGenreSansDonneeEstRefuse");
            foreach (string donnee in DonneesChiffrees.Concat(new[] { "enchaine" }))
            {
                yield return Cas(Avec(8, TailleAvec(donnee, "")), 8, donnee, "taille", "manque").SetName($"UneDonneeManquanteEstRefusee({donnee})");
            }
            foreach (string donnee in DonneesChiffrees)
            {
                yield return Cas(Avec(8, TailleAvec(donnee, donnee + " 0")), 8, donnee, "taille", "plus que 0").SetName($"UneDonneeNulleEstRefusee({donnee})");
                yield return Cas(Avec(8, TailleAvec(donnee, donnee + " -1.5")), 8, donnee, "taille", "plus que 0").SetName($"UneDonneeNegativeEstRefusee({donnee})");
                yield return Cas(Avec(8, TailleAvec(donnee, donnee + " 1,5")), 8, "« 1,5 »", "nombre").SetName($"UneDonneeAvecUneVirguleEstRefusee({donnee})");
            }
            yield return Cas(Avec(8, TailleAvec("elan", "elan +0.08")), 8, "« +0.08 »", "nombre").SetName("UneDonneeAvecUnPlusEstRefusee");
            yield return Cas(Avec(8, TailleAvec("elan", "elan .08")), 8, "« .08 »", "nombre").SetName("UneDonneeSansChiffreAvantLePointEstRefusee");
            yield return Cas(Avec(8, TailleAvec("degats", "degats beaucoup")), 8, "« beaucoup »", "nombre").SetName("UneDonneeEnLettresEstRefusee");
            yield return Cas(Avec(8, TailleAvec("elan", "elan 79228162514264337593543950336")), 8, "nombre").SetName("UneDonneeTropGrandeEstRefusee");
            yield return Cas(Avec(8, TailleAvec("demi-angle", "demi-angle 180.5")), 8, "demi-angle", "180").SetName("UnDemiAngleAuDelaDeCentQuatreVingtsEstRefuse");
            yield return Cas(Avec(8, TailleAvec("enchaine", "enchaine peut-etre")), 8, "« peut-etre »", "oui", "non").SetName("UnEnchaineNiOuiNiNonEstRefuse");
            yield return Cas(Avec(8, TailleAvec("enchaine", "enchaine Oui")), 8, "« Oui »", "oui", "non").SetName("UnEnchaineEnMajusculeEstRefuse");

            // le genre d'un objet
            yield return Cas(Avec(10, "objet a : arme commun genre epee"), 10, "« epee »", "inconnu", "taille, masse").SetName("UnObjetQuiNommeUnGenreInconnuEstRefuse");
            yield return Cas(Avec(10, "objet a : arme commun genre taille genre masse"), 10, "deux genres").SetName("UnObjetQuiNommeDeuxGenresEstRefuse");
            yield return Cas(Avec(10, "objet a : arme commun genre taille degats 1 genre taille"), 10, "deux genres").SetName("UnObjetQuiNommeDeuxFoisSonGenreEstRefuse");
            yield return Cas(Avec(10, "objet a : arme commun genre"), 10, "genre", "sans nom").SetName("UnGenreDObjetSansNomEstRefuse");
            yield return Cas(Avec(11, "objet b : armure rare genre masse"), 11, "armure", "arme", "ligne 10", "un seul emplacement").SetName("DesGenresSurDeuxEmplacementsSontRefuses");
            yield return Cas(Valide + "objet c : talisman commun genre taille\n", 12, "talisman", "arme").SetName("UnGenreSurUnTroisiemeObjetDUnAutreEmplacementEstRefuse");
        }

        private static TestCaseData Cas(string texte, int ligne, params string[] mots) => new TestCaseData(texte, ligne, mots);

        [TestCaseSource(nameof(FichiersFaux))]
        public void UnGenreFauxEstRefuseAvecSaRaisonEtSaLigne(string texte, int ligne, string[] mots)
        {
            ButinRefuse refus = Refus(texte);

            foreach (string mot in mots)
            {
                Assert.That(refus.Raison, Does.Contain(mot), $"la raison « {refus.Raison} » ne dit pas « {mot} »");
            }
            Assert.That(refus.Ligne, Is.EqualTo(ligne), refus.Raison);
        }
    }
}
