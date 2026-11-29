using System.IO;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Une salle fausse est refusée à la lecture, avec sa raison et sa ligne : illisible, vide, ou dont
    /// une vague ne peut jamais partir. Elle n'est jamais corrigée en silence.
    /// </summary>
    public class SalleRefuseeTests
    {
        private static SalleRefusee Refus(string texte, string[]? types = null, string[]? entrees = null) =>
            Assert.Throws<SalleRefusee>(() => Salle.Lire(texte, types, entrees))!;

        [Test]
        public void UneVagueQuiNePeutJamaisPartirEstRefuseeEtLeMessageLaNomme()
        {
            SalleRefusee refus = Refus("vague apres 4 : contact\nvague : tireur lourd\nvague restants 0 : contact\n");

            Assert.That(refus.Raison, Does.Contain("la vague 2 ne peut jamais partir"));
            Assert.That(refus.Raison, Does.Contain("apres").And.Contain("restants"), "le refus ne dit pas ce qui manque");
            Assert.That(refus.Ligne, Is.EqualTo(2));
            Assert.That(refus.Message, Does.Contain("ligne 2").And.Contain("la vague 2 ne peut jamais partir"));
        }

        // Le numéro de la vague est son rang parmi les vagues, pas le numéro de sa ligne.
        [Test]
        public void LaVagueNommeeEstCompteeParmiLesVagues()
        {
            SalleRefusee refus = Refus("# la salle\n\nvague apres 4 : contact\n\n# la suivante\nvague : tireur\n");

            Assert.That(refus.Raison, Does.Contain("la vague 2 ne peut jamais partir"));
            Assert.That(refus.Ligne, Is.EqualTo(6));
        }

        [Test]
        public void UneSalleSansVagueEstRefusee()
        {
            foreach (string texte in new[] { "", "   \n\n", "# rien que des commentaires\n# et encore\n" })
            {
                SalleRefusee refus = Refus(texte);
                Assert.That(refus.Raison, Does.Contain("vide").And.Contain("aucune vague"), $"pour « {texte} »");
                Assert.That(refus.Ligne, Is.EqualTo(-1));
            }
        }

        [Test]
        public void UnFichierAbsentEstRefuse()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "salles", "cette-salle-n-existe-pas.txt");

            SalleRefusee refus = Assert.Throws<SalleRefusee>(() => Salle.LireFichier(chemin))!;

            Assert.That(refus.Raison, Does.Contain("introuvable"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [TestCase("vagues apres 4 : contact\n", "« vagues »", 1)]
        [TestCase("Vague apres 4 : contact\n", "« Vague »", 1)]
        [TestCase("vague apres 4 : contact\ntempo 120\n", "« tempo »", 2)]
        public void UneCleInconnueEstRefusee(string texte, string attendu, int ligne)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("inconnue").And.Contain(attendu));
            Assert.That(refus.Ligne, Is.EqualTo(ligne));
        }

        [TestCase("vague apres 4 contact\n")]
        [TestCase("vague\n")]
        public void UneVagueSansDeuxPointsEstRefusee(string texte)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("« : »"));
            Assert.That(refus.Ligne, Is.EqualTo(1));
        }

        [TestCase("vague apres 4 :\n")]
        [TestCase("vague apres 4 :   # personne\n")]
        public void UneVagueSansEnnemiEstRefusee(string texte)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("la vague 1").And.Contain("aucun ennemi"));
            Assert.That(refus.Ligne, Is.EqualTo(1));
        }

        [TestCase("vague avant 4 : contact\n", "« avant »")]
        [TestCase("vague apres 4 puis 2 : contact\n", "« puis »")]
        [TestCase("vague 4 : contact\n", "« 4 »")]
        public void UnDeclencheurInconnuEstRefuse(string texte, string attendu)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("déclencheur").And.Contain(attendu));
            Assert.That(refus.Ligne, Is.EqualTo(1));
        }

        [TestCase("vague apres 4 apres 8 : contact\n", "apres")]
        [TestCase("vague restants 1 apres 4 restants 0 : contact\n", "restants")]
        public void UnDeclencheurDonneDeuxFoisEstRefuse(string texte, string declencheur)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain(declencheur).And.Contain("deux fois"));
        }

        [TestCase("vague apres : contact\n", "apres")]
        [TestCase("vague apres 4 restants : contact\n", "restants")]
        public void UnDeclencheurSansValeurEstRefuse(string texte, string declencheur)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain(declencheur).And.Contain("sans valeur"));
        }

        [TestCase("vague apres -1 : contact\n", "-1")]
        [TestCase("vague apres 2.5 : contact\n", "2.5")]
        [TestCase("vague apres quatre : contact\n", "quatre")]
        [TestCase("vague restants -2 : contact\n", "-2")]
        [TestCase("vague apres 99999999999 : contact\n", "99999999999")]
        [TestCase("vague apres +4 : contact\n", "+4")]
        public void UnNombreQuiNEstPasUnEntierPositifOuNulEstRefuse(string texte, string valeur)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("« " + valeur + " »").And.Contain("entier"));
            Assert.That(refus.Ligne, Is.EqualTo(1));
        }

        [TestCase("vague apres 0 : contact@\n", "contact@")]
        [TestCase("vague apres 0 : @nord\n", "@nord")]
        [TestCase("vague apres 0 : contact@nord@sud\n", "contact@nord@sud")]
        [TestCase("vague apres 0 : con,tact\n", "con,tact")]
        [TestCase("vague apres 0 : contact : tireur\n", ":")]
        public void UnEnnemiMalEcritEstRefuse(string texte, string fautif)
        {
            SalleRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("« " + fautif + " »"));
            Assert.That(refus.Ligne, Is.EqualTo(1));
        }

        [Test]
        public void UnTypeDEnnemiQueLeJeuNeConnaitPasEstRefuse()
        {
            SalleRefusee refus = Refus("vague apres 0 : contact\nvague restants 0 : dragon\n", new[] { "contact", "tireur", "lourd" });

            Assert.That(refus.Raison, Does.Contain("« dragon »").And.Contain("contact, tireur, lourd"));
            Assert.That(refus.Ligne, Is.EqualTo(2));
        }

        [Test]
        public void UneEntreeQueLaSalleNAPasEstRefusee()
        {
            SalleRefusee refus = Refus("vague apres 0 : contact@cave\n", new[] { "contact" }, new[] { "nord", "sud" });

            Assert.That(refus.Raison, Does.Contain("« cave »").And.Contain("nord, sud"));
            Assert.That(refus.Ligne, Is.EqualTo(1));
        }

        // Sans liste de types ni d'entrées, la lecture ne juge pas les noms : elle ne sait pas ce que le jeu connaît.
        [Test]
        public void SansListeLesNomsNeSontPasJuges()
        {
            Assert.DoesNotThrow(() => Salle.Lire("vague apres 0 : dragon@cave\n"));
        }
    }
}
