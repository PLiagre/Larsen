using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le fichier de run se lit : ses séries dans l'ordre, les salles qu'elles listent et combien elles en jouent,
    /// une halte entre deux séries, un boss facultatif derrière une dernière halte, les gains de cuivre et le prix
    /// de chaque rareté. Un fichier faux est refusé à la lecture, avec sa raison et sa ligne (-1 quand aucune ligne
    /// n'est en cause) ; il n'est jamais corrigé en silence.
    /// </summary>
    public class RunRefuseeTests
    {
        // Un fichier valide : deux séries, puis les deux gains et les trois prix, une ligne chacun.
        internal const string Valide =
            "serie 2 : a b c\n" +
            "serie 1 : d\n" +
            "gain salle 10\n" +
            "gain cuivre 30\n" +
            "prix commun 20\n" +
            "prix rare 45\n" +
            "prix legendaire 90\n";

        private static string CheminDeLaRunDEssai => Path.Combine(DossierDuCoeur.Racine(), "runs", "essai.txt");

        // Le fichier valide, sa ligne `numero` (à partir de 1) remplacée par `texte`.
        private static string Avec(int numero, string texte)
        {
            List<string> lignes = Valide.Split('\n').ToList();
            lignes[numero - 1] = texte;
            return string.Join("\n", lignes);
        }

        private static RunRefusee Refus(string texte, IReadOnlyCollection<string>? sallesConnues = null, IReadOnlyCollection<string>? bossConnus = null) =>
            Assert.Throws<RunRefusee>(() => PlanDeRun.Lire(texte, sallesConnues, bossConnus))!;

        // ------------------------------- la lecture

        [Test]
        public void LeFichierValideSeLit()
        {
            PlanDeRun plan = PlanDeRun.Lire(Valide);

            Assert.That(plan.Series, Has.Count.EqualTo(2));
            Assert.That(plan.Series[0].Salles, Is.EqualTo(new[] { "a", "b", "c" }));
            Assert.That(plan.Series[0].SallesJouees, Is.EqualTo(2));
            Assert.That(plan.Series[0].Ligne, Is.EqualTo(1));
            Assert.That(plan.Series[1].Salles, Is.EqualTo(new[] { "d" }));
            Assert.That(plan.Series[1].SallesJouees, Is.EqualTo(1));
            Assert.That(plan.Series[1].Ligne, Is.EqualTo(2));
            Assert.That(plan.Haltes, Is.EqualTo(1), "une halte entre deux séries");
            Assert.That(plan.NombreDeSalles, Is.EqualTo(3));
            Assert.That(plan.Boss, Is.Null);
            Assert.That(plan.GainParSalle, Is.EqualTo(10));
            Assert.That(plan.GainDuCuivre, Is.EqualTo(30));
            Assert.That(plan.Prix(Rarete.Commun), Is.EqualTo(20));
            Assert.That(plan.Prix(Rarete.Rare), Is.EqualTo(45));
            Assert.That(plan.Prix(Rarete.Legendaire), Is.EqualTo(90));
        }

        [Test]
        public void LeFichierDEssaiJoueTroisSeriesDeQuatreSallesTroisHaltesEtSonBoss()
        {
            PlanDeRun plan = PlanDeRun.LireFichier(CheminDeLaRunDEssai);

            Assert.That(plan.Series, Has.Count.EqualTo(3));
            foreach (SerieDeRun serie in plan.Series)
            {
                Assert.That(serie.SallesJouees, Is.EqualTo(4), $"la série de la ligne {serie.Ligne}");
                Assert.That(serie.Salles, Has.Count.EqualTo(6), $"la série de la ligne {serie.Ligne}");
            }
            List<string> toutes = plan.Series.SelectMany(s => s.Salles).ToList();
            Assert.That(toutes.Distinct().Count(), Is.EqualTo(toutes.Count), "une salle est nommée deux fois");
            Assert.That(plan.Haltes, Is.EqualTo(3), "une halte entre deux séries, une avant le boss");
            Assert.That(plan.NombreDeSalles, Is.EqualTo(12), "le boss n'est pas une salle");
            Assert.That(plan.Boss, Is.EqualTo("hurleur-de-fonte"));
            Assert.That(plan.GainParSalle, Is.EqualTo(10));
            Assert.That(plan.GainDuCuivre, Is.EqualTo(30));
            Assert.That(plan.Prix(Rarete.Commun), Is.EqualTo(20));
            Assert.That(plan.Prix(Rarete.Rare), Is.EqualTo(45));
            Assert.That(plan.Prix(Rarete.Legendaire), Is.EqualTo(90));
            Assert.That(plan.Garde, Is.EqualTo(1));
        }

        [Test]
        public void LeFormatAccepteLaMarqueDOrdreLesFinsDeLigneWindowsLesCommentairesEtNImporteQuelOrdre()
        {
            string texte = "﻿# en tête\r\n" +
                           "prix legendaire 90   # un commentaire\r\n" +
                           "gain cuivre 30\r\n\r\n" +
                           "serie 1 :b   a\r\n" +
                           "prix rare 45\r\n" +
                           "gain salle 0\r\n" +
                           "serie 2: c d\r\n" +
                           "prix commun 20\r\n";

            PlanDeRun plan = PlanDeRun.Lire(texte);

            Assert.That(plan.Series.Select(s => s.Ligne), Is.EqualTo(new[] { 5, 8 }), "les séries suivent l'ordre du fichier");
            Assert.That(plan.Series[0].Salles, Is.EqualTo(new[] { "b", "a" }));
            Assert.That(plan.Series[1].SallesJouees, Is.EqualTo(2), "une série peut jouer toutes ses salles");
            Assert.That(plan.GainParSalle, Is.EqualTo(0), "un gain nul est permis");
        }

        [Test]
        public void UneGardeNulleEstAccepteeEtSansLigneElleVautZero()
        {
            Assert.That(PlanDeRun.Lire(Valide + "garde 0\n").Garde, Is.EqualTo(0));
            Assert.That(PlanDeRun.Lire(Valide + "garde 2\n").Garde, Is.EqualTo(2));
            Assert.That(PlanDeRun.Lire(Valide).Garde, Is.EqualTo(0), "sans ligne garde, la mort vide tout");
        }

        [Test]
        public void UneSeuleSerieNAAucuneHalte()
        {
            PlanDeRun plan = PlanDeRun.Lire(Avec(2, ""));

            Assert.That(plan.Series, Has.Count.EqualTo(1));
            Assert.That(plan.Haltes, Is.EqualTo(0));
        }

        [Test]
        public void UnFichierAvecUnBossSeLit()
        {
            PlanDeRun plan = PlanDeRun.Lire(Valide + "boss grand-ampli\n");

            Assert.That(plan.Boss, Is.EqualTo("grand-ampli"));
            Assert.That(plan.Haltes, Is.EqualTo(2), "une halte entre les deux séries, une avant le boss");
            Assert.That(plan.NombreDeSalles, Is.EqualTo(3), "le boss n'est pas une salle");
            Assert.That(plan.Series, Has.Count.EqualTo(2));
        }

        [Test]
        public void UnBossQueLeJeuConnaitEstAccepte()
        {
            PlanDeRun plan = PlanDeRun.Lire(Valide + "boss x\n", null, new[] { "x", "y" });

            Assert.That(plan.Boss, Is.EqualTo("x"));
        }

        [Test]
        public void LesSallesQueLeJeuConnaitSontAcceptees()
        {
            PlanDeRun plan = PlanDeRun.Lire(Valide, new[] { "a", "b", "c", "d", "e" });

            Assert.That(plan.NombreDeSalles, Is.EqualTo(3));
        }

        // ------------------------------- les refus

        [Test]
        public void UnFichierAbsentEstRefuse()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "runs", "ce-fichier-n-existe-pas.txt");

            RunRefusee refus = Assert.Throws<RunRefusee>(() => PlanDeRun.LireFichier(chemin))!;

            Assert.That(refus.Raison, Does.Contain("introuvable"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [TestCase("")]
        [TestCase("   \n\n")]
        [TestCase("# rien que des commentaires\n# et encore\n")]
        public void UnFichierVideEstRefuse(string texte)
        {
            RunRefusee refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("vide"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [Test]
        public void UnFichierSansSerieEstRefuse()
        {
            RunRefusee refus = Refus(Avec(1, "").Replace("serie 1 : d", ""));

            Assert.That(refus.Raison, Does.Contain("aucune série"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [Test]
        public void UneSalleQueLeJeuNeConnaitPasEstRefusee()
        {
            RunRefusee refus = Refus(Valide, new[] { "a", "b", "c" });

            Assert.That(refus.Raison, Does.Contain("« d »").And.Contain("inconnue").And.Contain("a, b, c"));
            Assert.That(refus.Ligne, Is.EqualTo(2));
        }

        [Test]
        public void UnBossQueLeJeuNeConnaitPasEstRefuse()
        {
            RunRefusee refus = Refus(Valide + "boss z\n", null, new[] { "x", "y" });

            Assert.That(refus.Raison, Does.Contain("« z »").And.Contain("inconnu").And.Contain("x, y"));
            Assert.That(refus.Ligne, Is.EqualTo(8));
        }

        [Test]
        public void LeMessageDitLaLigneEtLaRaison()
        {
            RunRefusee refus = Refus(Avec(1, "serie 4 : a b c"));

            Assert.That(refus.Message, Does.Contain("ligne 1").And.Contain(refus.Raison));
        }

        private static IEnumerable<TestCaseData> FichiersFaux()
        {
            // la clé
            yield return Cas(Valide + "tresor 1\n", 8, "« tresor »", "inconnue").SetName("UneCleInconnueEstRefusee");
            yield return Cas(Avec(1, "Serie 2 : a b c"), 1, "« Serie »", "inconnue").SetName("UneCleEnMajusculeEstRefusee");
            yield return Cas(Avec(1, ": a b c"), 1, "clé").SetName("UneLigneSansCleEstRefusee");

            // la série
            yield return Cas(Avec(1, "serie 2 :"), 1, "série 1", "aucune salle").SetName("UneSerieVideEstRefusee");
            yield return Cas(Avec(2, "serie 1 :   "), 2, "série 2", "aucune salle").SetName("UneSerieSansSalleApresLesDeuxPointsEstRefusee");
            yield return Cas(Avec(1, "serie 2 a b c"), 1, "série 1", "« : »").SetName("UneSerieSansDeuxPointsEstRefusee");
            yield return Cas(Avec(1, "serie : a b c"), 1, "série 1", "combien").SetName("UneSerieQuiNeDitPasCombienElleJoueEstRefusee");
            yield return Cas(Avec(1, "serie 2 3 : a b c"), 1, "série 1", "un seul nombre").SetName("UneSerieAvecDeuxNombresEstRefusee");
            yield return Cas(Avec(1, "serie deux : a b c"), 1, "série 1", "« deux »", "entier").SetName("UneSerieAuNombreEnLettresEstRefusee");
            yield return Cas(Avec(1, "serie 1.5 : a b c"), 1, "série 1", "« 1.5 »", "entier").SetName("UneSerieAuNombreDecimalEstRefusee");
            yield return Cas(Avec(1, "serie 0 : a b c"), 1, "série 1", "au moins 1").SetName("UneSerieQuiNeJoueAucuneSalleEstRefusee");
            yield return Cas(Avec(1, "serie -2 : a b c"), 1, "série 1", "au moins 1").SetName("UneSerieAuNombreNegatifEstRefusee");
            yield return Cas(Avec(1, "serie 4 : a b c"), 1, "série 1", "4", "3").SetName("UneSerieQuiDemandePlusDeSallesQuElleNEnListeEstRefusee");
            yield return Cas(Avec(2, "serie 2 : d"), 2, "série 2", "2", "1").SetName("UneSerieDUneSalleQuiEnDemandeDeuxEstRefusee");

            // les salles
            yield return Cas(Avec(1, "serie 2 : a b a"), 1, "« a »", "deux fois").SetName("UneSalleNommeeDeuxFoisDansUneSerieEstRefusee");
            yield return Cas(Avec(2, "serie 1 : b"), 2, "« b »", "deux fois", "ligne 1").SetName("UneSalleNommeeDansDeuxSeriesEstRefusee");
            yield return Cas(Avec(1, "serie 2 : a b+ c"), 1, "« b+ »", "mal écrit").SetName("UneSalleMalEcriteEstRefusee");

            // le boss
            yield return Cas(Valide + "boss a\nboss b\n", 9, "boss", "deux fois", "ligne 8").SetName("UnBossDonneDeuxFoisEstRefuse");
            yield return Cas(Valide + "boss\n", 8, "un seul nom").SetName("UnBossSansNomEstRefuse");
            yield return Cas(Valide + "boss a b\n", 8, "un seul nom").SetName("UnBossAvecDeuxNomsEstRefuse");
            yield return Cas(Valide + "boss a+b\n", 8, "« a+b »", "mal écrit").SetName("UnBossMalEcritEstRefuse");

            // les gains
            yield return Cas(Avec(3, ""), -1, "gain salle", "manque").SetName("SansGainParSalleLeFichierEstRefuse");
            yield return Cas(Avec(4, ""), -1, "gain cuivre", "manque").SetName("SansGainDuCuivreLeFichierEstRefuse");
            yield return Cas(Avec(3, "gain salle -10"), 3, "gain salle", "négatif").SetName("UnGainNegatifEstRefuse");
            yield return Cas(Avec(4, "gain cuivre trente"), 4, "gain cuivre", "« trente »", "entier").SetName("UnGainEnLettresEstRefuse");
            yield return Cas(Avec(4, "gain cuivre 2.5"), 4, "gain cuivre", "« 2.5 »", "entier").SetName("UnGainDecimalEstRefuse");
            yield return Cas(Avec(4, "gain cuivre +30"), 4, "gain cuivre", "« +30 »", "entier").SetName("UnGainAvecUnPlusEstRefuse");
            yield return Cas(Valide + "gain salle 5\n", 8, "gain salle", "deux fois", "ligne 3").SetName("UnGainDonneDeuxFoisEstRefuse");
            yield return Cas(Avec(3, "gain or 10"), 3, "« or »", "inconnu").SetName("UnGainInconnuEstRefuse");
            yield return Cas(Avec(3, "gain salle"), 3, "gain", "un seul nombre").SetName("UnGainSansValeurEstRefuse");
            yield return Cas(Avec(3, "gain salle 10 20"), 3, "gain", "un seul nombre").SetName("UnGainAvecDeuxValeursEstRefuse");
            yield return Cas(Avec(3, "gain"), 3, "gain", "un seul nombre").SetName("UnGainSansRienEstRefuse");

            // les prix
            yield return Cas(Avec(5, ""), -1, "prix commun", "manque").SetName("SansPrixDuCommunLeFichierEstRefuse");
            yield return Cas(Avec(6, ""), -1, "prix rare", "manque").SetName("SansPrixDuRareLeFichierEstRefuse");
            yield return Cas(Avec(7, ""), -1, "prix legendaire", "manque").SetName("SansPrixDuLegendaireLeFichierEstRefuse");
            yield return Cas(Avec(7, "prix legendaire -90"), 7, "prix legendaire", "négatif").SetName("UnPrixNegatifEstRefuse");
            yield return Cas(Avec(6, "prix rare 4,5"), 6, "prix rare", "« 4,5 »", "entier").SetName("UnPrixIllisibleEstRefuse");
            yield return Cas(Valide + "prix rare 50\n", 8, "prix rare", "deux fois", "ligne 6").SetName("UnPrixDonneDeuxFoisEstRefuse");
            yield return Cas(Avec(5, "prix epique 20"), 5, "« epique »", "inconnue").SetName("LePrixDUneRareteInconnueEstRefuse");
            yield return Cas(Avec(5, "prix commun"), 5, "prix", "un seul nombre").SetName("UnPrixSansValeurEstRefuse");
            yield return Cas(Avec(5, "prix commun 20 30"), 5, "prix", "un seul nombre").SetName("UnPrixAvecDeuxValeursEstRefuse");

            // la garde
            yield return Cas(Valide + "garde\n", 8, "garde", "un seul nombre").SetName("UneGardeSansValeurEstRefusee");
            yield return Cas(Valide + "garde 1 2\n", 8, "garde", "un seul nombre").SetName("UneGardeAvecDeuxValeursEstRefusee");
            yield return Cas(Valide + "garde -1\n", 8, "garde", "négatif").SetName("UneGardeNegativeEstRefusee");
            yield return Cas(Valide + "garde un\n", 8, "garde", "« un »", "entier").SetName("UneGardeEnLettresEstRefusee");
            yield return Cas(Valide + "garde 1.5\n", 8, "garde", "« 1.5 »", "entier").SetName("UneGardeDecimaleEstRefusee");
            yield return Cas(Valide + "garde +1\n", 8, "garde", "« +1 »", "entier").SetName("UneGardeAvecUnPlusEstRefusee");
            yield return Cas(Valide + "garde 1\ngarde 2\n", 9, "garde", "deux fois", "ligne 8").SetName("UneGardeDonneeDeuxFoisEstRefusee");
        }

        private static TestCaseData Cas(string texte, int ligne, params string[] mots) => new TestCaseData(texte, ligne, mots);

        [TestCaseSource(nameof(FichiersFaux))]
        public void UnFichierFauxEstRefuseAvecSaRaisonEtSaLigne(string texte, int ligne, string[] mots)
        {
            RunRefusee refus = Refus(texte);

            foreach (string mot in mots)
            {
                Assert.That(refus.Raison, Does.Contain(mot), $"la raison « {refus.Raison} » ne dit pas « {mot} »");
            }
            Assert.That(refus.Ligne, Is.EqualTo(ligne), refus.Raison);
        }
    }
}
