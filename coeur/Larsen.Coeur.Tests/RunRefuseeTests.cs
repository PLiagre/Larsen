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

            // la première salle
            yield return Cas(Valide + "premiere d\n", 8, "« d »", "première série", "a, b, c").SetName("UnePremiereSalleDeLaDeuxiemeSerieEstRefusee");
            yield return Cas(Valide + "premiere z\n", 8, "« z »", "première série").SetName("UnePremiereSalleInconnueEstRefusee");
            yield return Cas("premiere d\n" + Valide, 1, "« d »", "première série").SetName("UnePremiereSalleDeclareeAvantLesSeriesSeJugeAvecSaLigne");
            yield return Cas(Valide + "premiere a\npremiere b\n", 9, "première salle", "deux fois", "« a »", "ligne 8").SetName("UnePremiereSalleDeclareeDeuxFoisEstRefusee");
            yield return Cas(Valide + "premiere\n", 8, "premiere", "un seul nom").SetName("UnePremiereSalleSansNomEstRefusee");
            yield return Cas(Valide + "premiere a b\n", 8, "premiere", "un seul nom").SetName("UnePremiereSalleAvecDeuxNomsEstRefusee");
            yield return Cas(Valide + "premiere a+b\n", 8, "« a+b »", "mal écrite").SetName("UnePremiereSalleMalEcriteEstRefusee");
            yield return Cas(Valide + "Premiere a\n", 8, "« Premiere »", "inconnue", "premiere").SetName("UneClePremiereEnMajusculeEstRefusee");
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

        // ------------------------------- les lieux

        // Un fichier valide à deux lieux : `haut`, deux séries et le boss x ; `bas`, une série et le boss y ; puis les
        // réglages communs, que suit encore le lieu `bas`.
        internal const string ValideALieux =
            "lieu haut\n" +
            "serie 2 : a b c\n" +
            "serie 1 : d\n" +
            "boss x\n" +
            "lieu bas\n" +
            "serie 1 : e f\n" +
            "boss y\n" +
            "gain salle 10\n" +
            "gain cuivre 30\n" +
            "prix commun 20\n" +
            "prix rare 45\n" +
            "prix legendaire 90\n";

        // Le fichier à deux lieux, sa ligne `numero` (à partir de 1) remplacée par `texte`.
        private static string AvecLieux(int numero, string texte)
        {
            List<string> lignes = ValideALieux.Split('\n').ToList();
            lignes[numero - 1] = texte;
            return string.Join("\n", lignes);
        }

        [Test]
        public void LeFichierALieuxSeLitAvecSesLieuxDansLOrdre()
        {
            PlanDeRun plan = PlanDeRun.Lire(ValideALieux);

            Assert.That(plan.ALieux, Is.True);
            Assert.That(plan.Lieux.Select(l => l.Nom), Is.EqualTo(new[] { "haut", "bas" }));
            LieuDeRun haut = plan.Lieux[0];
            Assert.That(haut.Ligne, Is.EqualTo(1));
            Assert.That(haut.Series.Select(s => s.Ligne), Is.EqualTo(new[] { 2, 3 }));
            Assert.That(haut.Series[0].Salles, Is.EqualTo(new[] { "a", "b", "c" }));
            Assert.That(haut.Boss, Is.EqualTo("x"));
            Assert.That(haut.NombreDeSalles, Is.EqualTo(3));
            Assert.That(haut.Haltes, Is.EqualTo(2), "une halte entre les deux séries, une avant le boss");
            LieuDeRun bas = plan.Lieux[1];
            Assert.That(bas.Ligne, Is.EqualTo(5));
            Assert.That(bas.Series, Has.Count.EqualTo(1));
            Assert.That(bas.Series[0].Salles, Is.EqualTo(new[] { "e", "f" }));
            Assert.That(bas.Series[0].SallesJouees, Is.EqualTo(1));
            Assert.That(bas.Boss, Is.EqualTo("y"));
            Assert.That(bas.NombreDeSalles, Is.EqualTo(1));
            Assert.That(bas.Haltes, Is.EqualTo(1), "aucune halte entre séries, une avant le boss");
            Assert.That(plan.GainParSalle, Is.EqualTo(10), "les réglages qui suivent un lieu restent communs");
            Assert.That(plan.Prix(Rarete.Legendaire), Is.EqualTo(90));
        }

        [Test]
        public void LePlanDitLePremierLieuEtTrouveChaqueLieuParSonNom()
        {
            PlanDeRun plan = PlanDeRun.Lire(ValideALieux);

            Assert.That(plan.Series, Is.SameAs(plan.Lieux[0].Series), "les séries du plan sont celles du premier lieu");
            Assert.That(plan.Boss, Is.EqualTo("x"));
            Assert.That(plan.Haltes, Is.EqualTo(2));
            Assert.That(plan.NombreDeSalles, Is.EqualTo(3));
            Assert.That(plan.TrouverLeLieu(null), Is.SameAs(plan.Lieux[0]), "sans nom, le premier lieu");
            Assert.That(plan.TrouverLeLieu("bas"), Is.SameAs(plan.Lieux[1]));
            Assert.That(plan.TrouverLeLieu("ailleurs"), Is.Null);
            Assert.That(plan.TrouverLeLieu("Bas"), Is.Null, "un nom se compare tel qu'il s'écrit");
        }

        [Test]
        public void UnLieuSansBossFinitApresSaDerniereSerie()
        {
            PlanDeRun plan = PlanDeRun.Lire(AvecLieux(7, ""));

            Assert.That(plan.Lieux[1].Boss, Is.Null);
            Assert.That(plan.Lieux[1].Haltes, Is.EqualTo(0));
            Assert.That(plan.Lieux[0].Boss, Is.EqualTo("x"), "le boss d'un lieu n'est pas celui d'un autre");
        }

        [Test]
        public void UnFichierSansLieuAUnSeulLieuSansNomAvecSesSeriesEtSonBoss()
        {
            PlanDeRun plan = PlanDeRun.Lire(Valide + "boss grand-ampli\n");

            Assert.That(plan.ALieux, Is.False);
            Assert.That(plan.Lieux, Has.Count.EqualTo(1));
            LieuDeRun lieu = plan.Lieux[0];
            Assert.That(lieu.Nom, Is.Null);
            Assert.That(lieu.Ligne, Is.EqualTo(-1));
            Assert.That(lieu.Series.Select(s => s.Ligne), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(lieu.Boss, Is.EqualTo("grand-ampli"));
            Assert.That(lieu.NombreDeSalles, Is.EqualTo(3));
            Assert.That(lieu.Haltes, Is.EqualTo(2));
            Assert.That(plan.TrouverLeLieu(null), Is.SameAs(lieu));
            Assert.That(plan.TrouverLeLieu("haut"), Is.Null, "un fichier sans lieu n'en déclare aucun");
        }

        [Test]
        public void LeFichierDEssaiSeLitSansLieu()
        {
            PlanDeRun plan = PlanDeRun.LireFichier(CheminDeLaRunDEssai);

            Assert.That(plan.ALieux, Is.False);
            Assert.That(plan.Lieux, Has.Count.EqualTo(1));
            Assert.That(plan.Lieux[0].Series, Has.Count.EqualTo(3));
            Assert.That(plan.Lieux[0].Boss, Is.EqualTo("hurleur-de-fonte"));
        }

        [Test]
        public void LeFichierDEssaiALieuxJoueFonderieEtOrgues()
        {
            PlanDeRun plan = PlanDeRun.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "runs", "essai-lieux.txt"));
            PlanDeRun essai = PlanDeRun.LireFichier(CheminDeLaRunDEssai);

            Assert.That(plan.ALieux, Is.True, "le fichier déclare ses lieux");
            Assert.That(plan.Lieux.Select(l => l.Nom), Is.EqualTo(new[] { "fonderie", "orgues" }), "les lieux, dans l'ordre");

            LieuDeRun fonderie = plan.Lieux[0];
            Assert.That(fonderie.Series, Has.Count.EqualTo(essai.Series.Count), "la fonderie a les séries de l'essai");
            for (int i = 0; i < essai.Series.Count; i++)
            {
                Assert.That(fonderie.Series[i].Salles, Is.EqualTo(essai.Series[i].Salles), $"les salles de la série {i + 1} de la fonderie");
                Assert.That(fonderie.Series[i].SallesJouees, Is.EqualTo(essai.Series[i].SallesJouees), $"les salles jouées de la série {i + 1} de la fonderie");
            }
            Assert.That(fonderie.Boss, Is.EqualTo("hurleur-de-fonte"), "le boss de la fonderie");

            LieuDeRun orgues = plan.Lieux[1];
            Assert.That(orgues.Series, Has.Count.EqualTo(3), "trois séries aux orgues");
            foreach (SerieDeRun serie in orgues.Series)
            {
                Assert.That(serie.SallesJouees, Is.EqualTo(4), $"les salles jouées de la série de la ligne {serie.Ligne}");
                Assert.That(serie.Salles, Has.Count.EqualTo(6), $"les salles listées de la série de la ligne {serie.Ligne}");
            }
            Assert.That(orgues.Series.SelectMany(s => s.Salles).Intersect(fonderie.Series.SelectMany(s => s.Salles)), Is.Empty,
                "les orgues n'ont aucune salle de la fonderie");
            Assert.That(orgues.Boss, Is.EqualTo("sonneur"), "le boss des orgues");
            Assert.That(orgues.NombreDeSalles, Is.EqualTo(12), "le boss n'est pas une salle");
            Assert.That(orgues.Haltes, Is.EqualTo(3), "une halte entre deux séries, une avant le boss");

            Assert.That(plan.GainParSalle, Is.EqualTo(essai.GainParSalle), "le gain par salle est celui de l'essai");
            Assert.That(plan.GainDuCuivre, Is.EqualTo(essai.GainDuCuivre), "le gain du cuivre est celui de l'essai");
            foreach (Rarete rarete in new[] { Rarete.Commun, Rarete.Rare, Rarete.Legendaire })
            {
                Assert.That(plan.Prix(rarete), Is.EqualTo(essai.Prix(rarete)), $"le prix {rarete} est celui de l'essai");
            }
            Assert.That(plan.Garde, Is.EqualTo(essai.Garde), "la garde est celle de l'essai");
            Assert.That(plan.Contraintes, Has.Count.EqualTo(essai.Contraintes.Count), "les contraintes de l'essai");
            for (int i = 0; i < essai.Contraintes.Count; i++)
            {
                Assert.That(plan.Contraintes[i].Nom, Is.EqualTo(essai.Contraintes[i].Nom), $"le nom de la contrainte {i + 1}");
                Assert.That(plan.Contraintes[i].Effet, Is.EqualTo(essai.Contraintes[i].Effet), $"l'effet de la contrainte {i + 1}");
                Assert.That(plan.Contraintes[i].Valeur, Is.EqualTo(essai.Contraintes[i].Valeur), $"la valeur de la contrainte {i + 1}");
            }
            Assert.That(plan.LignesDuButin, Has.Count.EqualTo(essai.LignesDuButin.Count), "les lignes de butin de l'essai");
            for (int i = 0; i < essai.LignesDuButin.Count; i++)
            {
                Assert.That(plan.LignesDuButin[i].Contraintes, Is.EqualTo(essai.LignesDuButin[i].Contraintes), $"les contraintes de la ligne de butin {i + 1}");
                Assert.That(plan.LignesDuButin[i].Poids, Is.EqualTo(essai.LignesDuButin[i].Poids), $"les poids de la ligne de butin {i + 1}");
            }
        }

        [Test]
        public void LesSallesConnuesSeJugentDansChaqueLieu()
        {
            Assert.That(PlanDeRun.Lire(ValideALieux, new[] { "a", "b", "c", "d", "e", "f" }).Lieux, Has.Count.EqualTo(2));
            RunRefusee refus = Refus(ValideALieux, new[] { "a", "b", "c", "d", "e" });

            Assert.That(refus.Raison, Does.Contain("« f »").And.Contain("inconnue"));
            Assert.That(refus.Ligne, Is.EqualTo(6));
        }

        [Test]
        public void LesBossConnusSeJugentDansChaqueLieu()
        {
            RunRefusee refus = Refus(ValideALieux, null, new[] { "x" });

            Assert.That(refus.Raison, Does.Contain("« y »").And.Contain("inconnu"));
            Assert.That(refus.Ligne, Is.EqualTo(7));
        }

        private static IEnumerable<TestCaseData> FichiersALieuxFaux()
        {
            // le nom du lieu
            yield return Cas(AvecLieux(5, "lieu"), 5, "lieu", "un seul nom").SetName("UnLieuSansNomEstRefuse");
            yield return Cas(AvecLieux(5, "lieu   # rien"), 5, "lieu", "un seul nom").SetName("UnLieuSansNomAvantUnCommentaireEstRefuse");
            yield return Cas(AvecLieux(5, "lieu bas profond"), 5, "lieu", "un seul nom").SetName("UnLieuAvecDeuxNomsEstRefuse");
            yield return Cas(AvecLieux(5, "lieu bas+"), 5, "« bas+ »", "mal écrit").SetName("UnLieuMalEcritEstRefuse");
            yield return Cas(AvecLieux(5, "lieu haut"), 5, "« haut »", "deux fois", "ligne 1").SetName("UnLieuNommeDeuxFoisEstRefuse");

            // un lieu sans série
            yield return Cas(AvecLieux(6, ""), 5, "« bas »", "aucune série").SetName("LeDernierLieuSansSerieEstRefuse");
            yield return Cas(AvecLieux(4, "lieu milieu"), 4, "« milieu »", "aucune série").SetName("UnLieuSansSerieEntreDeuxLieuxEstRefuse");

            // avant le premier lieu
            yield return Cas(AvecLieux(1, "serie 1 : z"), 1, "série", "avant le premier lieu", "ligne 5").SetName("UneSerieAvantLePremierLieuEstRefusee");
            yield return Cas(AvecLieux(1, "boss z"), 1, "« z »", "avant le premier lieu", "ligne 5").SetName("UnBossAvantLePremierLieuEstRefuse");

            // le boss d'un lieu
            yield return Cas(AvecLieux(3, "boss w"), 4, "« haut »", "deux boss", "« w »", "ligne 3").SetName("DeuxBossDansUnLieuSontRefuses");
            yield return Cas(AvecLieux(8, "boss w"), 8, "« bas »", "deux boss", "« y »", "ligne 7").SetName("UnBossApresLesReglagesEstToujoursDuLieu");

            // les salles, lieux confondus
            yield return Cas(AvecLieux(6, "serie 1 : e a"), 6, "« a »", "deux fois", "ligne 2").SetName("UneSalleNommeeDansDeuxLieuxEstRefusee");

            // la première salle d'un lieu
            yield return Cas(AvecLieux(7, "premiere a"), 7, "« a »", "première série", "« bas »").SetName("UnePremiereSalleDUnAutreLieuEstRefusee");
            yield return Cas("premiere a\n" + ValideALieux, 1, "« a »", "avant le premier lieu", "ligne 2").SetName("UnePremiereSalleAvantLePremierLieuEstRefusee");

            // la clé
            yield return Cas(AvecLieux(1, "Lieu haut"), 1, "« Lieu »", "inconnue", "lieu").SetName("UneCleLieuEnMajusculeEstRefuseeEtLeMessageNommeLieu");
        }

        [TestCaseSource(nameof(FichiersALieuxFaux))]
        public void UnFichierALieuxFauxEstRefuseAvecSaRaisonEtSaLigne(string texte, int ligne, string[] mots)
        {
            RunRefusee refus = Refus(texte);

            foreach (string mot in mots)
            {
                Assert.That(refus.Raison, Does.Contain(mot), $"la raison « {refus.Raison} » ne dit pas « {mot} »");
            }
            Assert.That(refus.Ligne, Is.EqualTo(ligne), refus.Raison);
        }

        // La première salle se lit dans le lieu qui la déclare, où qu'elle soit écrite dans le lieu ; sans ligne, aucune.
        [Test]
        public void LaPremiereSalleSeLitDansSonLieu()
        {
            Assert.That(PlanDeRun.Lire(Valide).PremiereSalle, Is.Null, "sans ligne premiere, la première salle se tire");
            PlanDeRun sansLieu = PlanDeRun.Lire("premiere c\n" + Valide);
            Assert.That(sansLieu.PremiereSalle, Is.EqualTo("c"));
            Assert.That(sansLieu.Lieux[0].PremiereSalle, Is.EqualTo("c"));

            PlanDeRun aLieux = PlanDeRun.Lire(ValideALieux + "premiere f\n");
            Assert.That(aLieux.Lieux[0].PremiereSalle, Is.Null, "la première salle d'un lieu n'est pas celle d'un autre");
            Assert.That(aLieux.Lieux[1].PremiereSalle, Is.EqualTo("f"), "une ligne après les réglages est toujours du lieu");
            Assert.That(PlanDeRun.Lire(AvecLieux(4, "premiere b")).PremiereSalle, Is.EqualTo("b"));
        }

        [Test]
        public void LeSecondBossDUnFichierSansLieuEstRefuseCommeAvant()
        {
            // Le refus d'un second boss attend la fin d'un fichier sans lieu ; il garde sa raison et sa ligne, même quand
            // une série le suit.
            RunRefusee refus = Refus("boss a\n" + Valide + "boss b\n");

            Assert.That(refus.Raison, Is.EqualTo("boss est donné deux fois, déjà à la ligne 1"));
            Assert.That(refus.Ligne, Is.EqualTo(9));
        }
    }
}
