using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Un fichier d'objets faux est refusé à la lecture, avec sa raison et sa ligne (-1 quand aucune ligne
    /// n'est en cause). Il n'est jamais corrigé en silence.
    /// </summary>
    public class ButinRefuseTests
    {
        // Un fichier valide : les sept lignes de réglages, puis un objet à la ligne 8.
        private static readonly string Valide = ButinTests.TexteMinimal + "objet a : arme commun\n";

        // Le fichier valide, sa ligne `numero` (à partir de 1) remplacée par `texte`.
        private static string Avec(int numero, string texte)
        {
            List<string> lignes = Valide.Split('\n').ToList();
            lignes[numero - 1] = texte;
            return string.Join("\n", lignes);
        }

        private static ButinRefuse Refus(string texte) => Assert.Throws<ButinRefuse>(() => Butin.Lire(texte))!;

        [Test]
        public void LeFichierValideSeLit()
        {
            Assert.That(Butin.Lire(Valide).Objets, Has.Count.EqualTo(1), "le texte de départ des refus doit être valide");
        }

        [Test]
        public void UneLigneDepartAvantLesObjetsQuElleNommeEstAcceptee()
        {
            string texte = "depart b a\n" + ButinTests.TexteMinimal + "objet a : arme commun\nobjet b : armure rare\n";

            Butin butin = Butin.Lire(texte);

            Assert.That(butin.Depart.Select(o => o.Nom), Is.EqualTo(new[] { "a", "b" }), "le départ suit l'ordre des objets, pas celui de la ligne");
        }

        [Test]
        public void UnFichierAbsentEstRefuse()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "objets", "ce-fichier-n-existe-pas.txt");

            ButinRefuse refus = Assert.Throws<ButinRefuse>(() => Butin.LireFichier(chemin))!;

            Assert.That(refus.Raison, Does.Contain("introuvable"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [TestCase("")]
        [TestCase("   \n\n")]
        [TestCase("# rien que des commentaires\n# et encore\n")]
        public void UnFichierVideEstRefuse(string texte)
        {
            ButinRefuse refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("vide"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [Test]
        public void UnFichierSansObjetEstRefuse()
        {
            ButinRefuse refus = Refus(ButinTests.TexteMinimal);

            Assert.That(refus.Raison, Does.Contain("aucun objet"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [Test]
        public void LeMessageDitLaLigneEtLaRaison()
        {
            ButinRefuse refus = Refus(Avec(8, "objet a : bouclier commun"));

            Assert.That(refus.Message, Does.Contain("ligne 8").And.Contain(refus.Raison));
        }

        private static IEnumerable<TestCaseData> FichiersFaux()
        {
            // la clé
            yield return Cas(Valide + "tempo 120\n", 9, "« tempo »", "inconnue").SetName("UneCleInconnueEstRefusee");
            yield return Cas(Avec(1, "Emplacements arme armure talisman"), 1, "« Emplacements »", "inconnue").SetName("UneCleEnMajusculeEstRefusee");
            yield return Cas(Avec(8, ": arme commun"), 8, "clé").SetName("UneLigneSansCleEstRefusee");

            // la ligne depart
            yield return Cas(Valide + "depart a\ndepart a\n", 10, "depart", "deux fois", "ligne 9").SetName("UneLigneDepartDonneeDeuxFoisEstRefusee");
            yield return Cas(Valide + "depart\n", 9, "depart", "aucun objet").SetName("UneLigneDepartVideEstRefusee");
            yield return Cas(Valide + "depart a b\n", 9, "« b »", "inconnu").SetName("UnNomDepartInconnuEstRefuse");
            yield return Cas(Valide + "depart a a\n", 9, "« a »", "deux fois").SetName("UnNomDepartDonneDeuxFoisEstRefuse");

            // les réglages manquants ou donnés deux fois
            yield return Cas(Avec(1, ""), -1, "emplacements", "manque").SetName("SansEmplacementsLeFichierEstRefuse");
            yield return Cas(Avec(3, ""), -1, "poids", "rare", "manque").SetName("UnPoidsManquantEstRefuse");
            yield return Cas(Avec(6, ""), -1, "plafond", "dash", "manque").SetName("UnPlafondManquantEstRefuse");
            yield return Cas(Valide + "emplacements arme\n", 9, "emplacements", "deux fois").SetName("DesEmplacementsDonnesDeuxFoisSontRefuses");
            yield return Cas(Valide + "poids rare 5\n", 9, "poids", "rare", "deux fois").SetName("UnPoidsDonneDeuxFoisEstRefuse");
            yield return Cas(Valide + "plafond dash 1\n", 9, "plafond", "dash", "deux fois").SetName("UnPlafondDonneDeuxFoisEstRefuse");

            // les emplacements
            yield return Cas(Avec(1, "emplacements"), 1, "aucun emplacement").SetName("DesEmplacementsVidesSontRefuses");
            yield return Cas(Avec(1, "emplacements arme arme talisman"), 1, "« arme »", "deux fois").SetName("UnEmplacementEnDoubleEstRefuse");
            yield return Cas(Avec(1, "emplacements arme ar+me talisman"), 1, "« ar+me »", "mal écrit").SetName("UnEmplacementMalEcritEstRefuse");
            yield return Cas(Avec(8, "objet a : bouclier commun"), 8, "« bouclier »", "inconnu").SetName("UnEmplacementInconnuEstRefuse");

            // les raretés
            yield return Cas(Avec(8, "objet a : arme epique"), 8, "« epique »", "inconnue").SetName("UneRareteInconnueEstRefusee");
            yield return Cas(Avec(3, "poids epique 30"), 3, "« epique »", "inconnue").SetName("LePoidsDUneRareteInconnueEstRefuse");

            // le nom
            yield return Cas(Valide + "objet a : armure rare\n", 9, "« a »", "deux fois", "ligne 8").SetName("UnNomEnDoubleEstRefuse");
            yield return Cas(Avec(8, "objet a!b : arme commun"), 8, "« a!b »", "mal écrit").SetName("UnNomMalEcritEstRefuse");
            yield return Cas(Avec(8, "objet : arme commun"), 8, "nom").SetName("UnObjetSansNomEstRefuse");
            yield return Cas(Avec(8, "objet a b : arme commun"), 8, "nom").SetName("UnNomEnDeuxMotsEstRefuse");
            yield return Cas(Avec(8, "objet a arme commun"), 8, "« : »").SetName("UnObjetSansDeuxPointsEstRefuse");
            yield return Cas(Avec(8, "objet a :"), 8, "emplacement").SetName("UnObjetSansEmplacementEstRefuse");

            // la musique, que le butin ne touche plus
            yield return Cas(Valide + "couches-sans-objet 2\n", 9, "couches-sans-objet", "le butin ne touche plus la musique").SetName("UneLigneCouchesSansObjetEstRefusee");
            yield return Cas(Valide + "apercu 2\n", 9, "apercu", "le butin ne touche plus la musique").SetName("UneLigneApercuEstRefusee");
            yield return Cas(Avec(8, "objet a : arme commun couches 0"), 8, "couches", "le butin ne touche plus la musique").SetName("LeMotCouchesDUnObjetEstRefuse");

            // l'effet
            yield return Cas(Avec(8, "objet a : arme commun force 2"), 8, "« force »", "inconnu").SetName("UnEffetInconnuEstRefuse");
            yield return Cas(Avec(8, "objet a : arme commun degats 1 dash 0.5"), 8, "au plus un").SetName("DeuxEffetsSurUnObjetSontRefuses");
            yield return Cas(Avec(8, "objet a : arme commun degats 1 degats 2"), 8, "au plus un").SetName("LeMemeEffetDeuxFoisEstRefuse");
            yield return Cas(Avec(8, "objet a : arme commun degats"), 8, "degats", "sans valeur").SetName("UnEffetSansValeurEstRefuse");
            yield return Cas(Avec(8, "objet a : arme commun degats -1"), 8, "degats", "malus").SetName("UneValeurDEffetNegativeEstRefusee");
            yield return Cas(Avec(8, "objet a : arme commun dash 1,5"), 8, "« 1,5 »", "nombre").SetName("UneValeurDEffetAvecUneVirguleEstRefusee");
            yield return Cas(Avec(8, "objet a : arme commun dash .5"), 8, "« .5 »", "nombre").SetName("UneValeurDEffetSansChiffreAvantLePointEstRefusee");
            yield return Cas(Avec(8, "objet a : arme commun dash +1"), 8, "« +1 »", "nombre").SetName("UneValeurDEffetAvecUnPlusEstRefusee");
            yield return Cas(Avec(8, "objet a : arme commun degats beaucoup"), 8, "« beaucoup »", "nombre").SetName("UneValeurDEffetEnLettresEstRefusee");
            yield return Cas(Avec(8, "objet a : arme commun ultime 1.5"), 8, "ultime", "entier de crans").SetName("UnUltimeQuiNEstPasUnNombreEntierDeCransEstRefuse");

            // les poids
            yield return Cas(Avec(3, "poids rare -30"), 3, "poids", "négatif").SetName("UnPoidsNegatifEstRefuse");
            yield return Cas(Avec(3, "poids rare 3.5"), 3, "poids", "entier").SetName("UnPoidsDecimalEstRefuse");
            yield return Cas(Avec(2, "poids commun 0").Replace("poids rare 30", "poids rare 0").Replace("poids legendaire 10", "poids legendaire 0"), -1, "tous nuls").SetName("DesPoidsTousNulsSontRefuses");

            // les plafonds des effets
            yield return Cas(Avec(6, "plafond dash -1.5"), 6, "plafond", "dash", "négatif").SetName("UnPlafondDEffetNegatifEstRefuse");
            yield return Cas(Avec(6, "plafond dash 1,5"), 6, "« 1,5 »", "nombre").SetName("UnPlafondDEffetIllisibleEstRefuse");
            yield return Cas(Avec(5, "plafond force 5"), 5, "« force »", "inconnu").SetName("LePlafondDUnEffetInconnuEstRefuse");
            yield return Cas(Avec(7, "plafond ultime 2.5"), 7, "ultime", "entier de crans").SetName("UnPlafondDUltimeQuiNEstPasUnNombreEntierDeCransEstRefuse");
        }

        private static TestCaseData Cas(string texte, int ligne, params string[] mots) => new TestCaseData(texte, ligne, mots);

        [TestCaseSource(nameof(FichiersFaux))]
        public void UnFichierFauxEstRefuseAvecSaRaisonEtSaLigne(string texte, int ligne, string[] mots)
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
