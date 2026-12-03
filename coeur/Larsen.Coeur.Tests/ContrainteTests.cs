using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Les contraintes du fichier de run : chacune a un nom et un seul effet chiffré, parmi quatre, lu avec sa valeur ;
    /// les lignes du meilleur butin donnent les poids des raretés pour chaque nombre de contraintes prises, la dernière
    /// faisant plafond. Un fichier faux est refusé avec sa raison et sa ligne. Les quatre chiffres et leurs arrondis ne
    /// se calculent qu'à un endroit (<see cref="ChiffresDesContraintes"/>).
    /// </summary>
    public class ContrainteTests
    {
        // Les quatre effets, une contrainte chacun, puis trois lignes de butin, à la suite d'un fichier valide de sept
        // lignes : les contraintes sont aux lignes 8 à 11, le butin aux lignes 12 à 14.
        private const string Contraintes =
            "contrainte dure : vie-des-ennemis 1.25\n" +
            "contrainte lourde : degats-recus 3\n" +
            "contrainte seche : soin-de-la-halte 0\n" +
            "contrainte pressee : delai-des-vagues 0.75\n";

        private const string LignesDuButin =
            "butin 1 : commun 45 rare 40 legendaire 15\n" +
            "butin 2 : legendaire 20 commun 30 rare 50\n" +
            "butin 3 : commun 15 rare 60 legendaire 25\n";

        private const string Complet = RunRefuseeTests.Valide + Contraintes + LignesDuButin;

        private static RunRefusee Refus(string texte) => Assert.Throws<RunRefusee>(() => PlanDeRun.Lire(texte))!;

        private static int[] Poids(IReadOnlyList<int> poids) => poids.ToArray();

        // ------------------------------- la lecture

        [Test]
        public void ChaqueEffetSeLitAvecSaValeurEtSaLigne()
        {
            PlanDeRun plan = PlanDeRun.Lire(Complet);

            Assert.That(plan.Contraintes.Select(c => c.Nom), Is.EqualTo(new[] { "dure", "lourde", "seche", "pressee" }));
            Assert.That(plan.Contraintes.Select(c => c.Effet), Is.EqualTo(new[]
            {
                EffetDeContrainte.VieDesEnnemis, EffetDeContrainte.DegatsRecus, EffetDeContrainte.SoinDeLaHalte, EffetDeContrainte.DelaiDesVagues,
            }));
            Assert.That(plan.Contraintes.Select(c => c.Valeur), Is.EqualTo(new[] { 1.25m, 3m, 0m, 0.75m }));
            Assert.That(plan.Contraintes.Select(c => c.Ligne), Is.EqualTo(new[] { 8, 9, 10, 11 }));
            Assert.That(plan.Trouver("seche"), Is.SameAs(plan.Contraintes[2]));
            Assert.That(plan.Trouver("inconnue"), Is.Null);

            Assert.That(plan.LignesDuButin.Select(l => l.Contraintes), Is.EqualTo(new[] { 1, 2, 3 }));
            Assert.That(plan.LignesDuButin.Select(l => l.Ligne), Is.EqualTo(new[] { 12, 13, 14 }));
            Assert.That(Poids(plan.LignesDuButin[1].Poids), Is.EqualTo(new[] { 30, 50, 20 }), "les raretés d'une ligne se lisent dans l'ordre qu'on veut");
        }

        [Test]
        public void LeFichierDEssaiDeclareSesQuatreContraintesEtSonMeilleurButin()
        {
            PlanDeRun plan = RunsDEssai.Plan();

            Assert.That(plan.Contraintes.Select(c => (c.Nom, c.Effet, c.Valeur)), Is.EqualTo(new[]
            {
                ("ennemis-endurcis", EffetDeContrainte.VieDesEnnemis, 1.5m),
                ("coups-lourds", EffetDeContrainte.DegatsRecus, 1m),
                ("halte-seche", EffetDeContrainte.SoinDeLaHalte, 2m),
                ("vagues-pressees", EffetDeContrainte.DelaiDesVagues, 0.5m),
            }));
            Assert.That(plan.LignesDuButin.Select(l => Poids(l.Poids)), Is.EqualTo(new[] { new[] { 45, 40, 15 }, new[] { 30, 50, 20 }, new[] { 15, 60, 25 } }));
            Assert.DoesNotThrow(() => plan.VerifierLeButin(RunsDEssai.Butin()), "la ligne 1 de l'essai est meilleure que les poids du fichier d'objets");
        }

        [Test]
        public void UnFichierSansContrainteSeLitCommeAvant()
        {
            PlanDeRun plan = PlanDeRun.Lire(RunRefuseeTests.Valide);
            Butin butin = RunsDEssai.Butin();

            Assert.That(plan.Contraintes, Is.Empty);
            Assert.That(plan.LignesDuButin, Is.Empty);
            for (int prises = 0; prises <= 4; prises++)
            {
                Assert.That(Poids(plan.PoidsDuButin(prises, butin)), Is.EqualTo(new[] { butin.Poids(Rarete.Commun), butin.Poids(Rarete.Rare), butin.Poids(Rarete.Legendaire) }));
            }
            Assert.DoesNotThrow(() => plan.VerifierLeButin(butin));
        }

        // ------------------------------- les poids de la run

        [Test]
        public void LesPoidsSuiventLeNombreDeContraintesPrisesEtLaDerniereLigneFaitPlafond()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();

            Assert.That(Poids(plan.PoidsDuButin(0, butin)), Is.EqualTo(new[] { butin.Poids(Rarete.Commun), butin.Poids(Rarete.Rare), butin.Poids(Rarete.Legendaire) }),
                "sans contrainte, les poids du fichier d'objets");
            Assert.That(Poids(plan.PoidsDuButin(0, butin)), Is.EqualTo(new[] { 60, 30, 10 }));
            Assert.That(Poids(plan.PoidsDuButin(1, butin)), Is.EqualTo(new[] { 45, 40, 15 }));
            Assert.That(Poids(plan.PoidsDuButin(2, butin)), Is.EqualTo(new[] { 30, 50, 20 }));
            Assert.That(Poids(plan.PoidsDuButin(3, butin)), Is.EqualTo(new[] { 15, 60, 25 }));
            Assert.That(plan.Contraintes, Has.Count.EqualTo(4), "l'essai doit déclarer une contrainte de plus que de lignes de butin");
            Assert.That(Poids(plan.PoidsDuButin(4, butin)), Is.EqualTo(Poids(plan.PoidsDuButin(3, butin))), "la quatrième contrainte ajoute au butin");
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.PoidsDuButin(-1, butin));
        }

        [Test]
        public void UneLigneUnQuiNEstPasMeilleureQueLeFichierDObjetsEstRefusee()
        {
            Butin butin = RunsDEssai.Butin();
            // Le fichier d'objets pèse 60 / 30 / 10 : une ligne 1 où le commun ne baisse pas, ou où le légendaire baisse.
            PlanDeRun communQuiMonte = PlanDeRun.Lire(RunRefuseeTests.Valide + Contraintes + "butin 1 : commun 70 rare 20 legendaire 10\n");
            PlanDeRun legendaireQuiBaisse = PlanDeRun.Lire(RunRefuseeTests.Valide + Contraintes + "\nbutin 1 : commun 50 rare 45 legendaire 5\n");

            RunRefusee commun = Assert.Throws<RunRefusee>(() => communQuiMonte.VerifierLeButin(butin))!;
            RunRefusee legendaire = Assert.Throws<RunRefusee>(() => legendaireQuiBaisse.VerifierLeButin(butin))!;

            Assert.That(commun.Ligne, Is.EqualTo(12));
            Assert.That(commun.Raison, Does.Contain("butin 1").And.Contain("fichier d'objets").And.Contain("commun"));
            Assert.That(legendaire.Ligne, Is.EqualTo(13));
            Assert.That(legendaire.Raison, Does.Contain("butin 1").And.Contain("fichier d'objets").And.Contain("légendaire"));
        }

        // ------------------------------- les chiffres et leurs arrondis

        [Test]
        public void SansContrainteLesQuatreChiffresNeChangentRien()
        {
            ChiffresDesContraintes aucune = ChiffresDesContraintes.Aucune;

            Assert.That(aucune.FacteurDeVie, Is.EqualTo(1m));
            Assert.That(aucune.DegatsEnPlus, Is.EqualTo(0));
            Assert.That(aucune.SoinDeLaHalte, Is.Null, "sans contrainte, la halte rend la vie pleine");
            Assert.That(aucune.FacteurDeDelai, Is.EqualTo(1m));
            Assert.That(aucune.VieEndurcie(250), Is.EqualTo(250));
            Assert.That(aucune.DelaiPresse(16), Is.EqualTo(16));
            Assert.That(aucune.DegatsRecus(5), Is.EqualTo(5));
        }

        [Test]
        public void LesContraintesDEssaiDonnentLeursQuatreChiffres()
        {
            ChiffresDesContraintes chiffres = new ChiffresDesContraintes(RunsDEssai.Plan().Contraintes);

            Assert.That(chiffres.FacteurDeVie, Is.EqualTo(1.5m));
            Assert.That(chiffres.DegatsEnPlus, Is.EqualTo(1));
            Assert.That(chiffres.SoinDeLaHalte, Is.EqualTo(2));
            Assert.That(chiffres.FacteurDeDelai, Is.EqualTo(0.5m));
            // Les phases du boss d'essai : 250, 300, 200 et 350 points.
            Assert.That(new[] { 250, 300, 200, 350 }.Select(chiffres.VieEndurcie), Is.EqualTo(new[] { 375, 450, 300, 525 }));
            Assert.That(chiffres.DelaiPresse(16), Is.EqualTo(8));
            Assert.That(chiffres.DegatsRecus(5), Is.EqualTo(6));
            Assert.That(chiffres.DegatsRecus(0), Is.EqualTo(0), "un coup paré, renvoyé ou traversé ne coûte toujours rien");
        }

        [Test]
        public void LaVieMonteAuPointSuperieurEtLeDelaiAuTempsSuperieurSansDescendreSousUn()
        {
            Assert.That(ChiffresDesContraintes.VieEndurcie(250, 1.5m), Is.EqualTo(375));
            Assert.That(ChiffresDesContraintes.VieEndurcie(7, 1.5m), Is.EqualTo(11), "10,5 monte à 11");
            Assert.That(ChiffresDesContraintes.VieEndurcie(3, 1.01m), Is.EqualTo(4), "3,03 monte à 4");
            Assert.That(ChiffresDesContraintes.VieEndurcie(0, 1.5m), Is.EqualTo(0));

            Assert.That(ChiffresDesContraintes.DelaiPresse(16, 0.5m), Is.EqualTo(8));
            Assert.That(ChiffresDesContraintes.DelaiPresse(5, 0.5m), Is.EqualTo(3), "2,5 monte à 3");
            Assert.That(ChiffresDesContraintes.DelaiPresse(1, 0.5m), Is.EqualTo(1), "jamais sous 1");
            Assert.That(ChiffresDesContraintes.DelaiPresse(4, 0.1m), Is.EqualTo(1), "0,4 monte à 1");
            Assert.That(ChiffresDesContraintes.DelaiPresse(0, 0.5m), Is.EqualTo(0), "une contrainte ne rallonge jamais un délai");
            Assert.That(ChiffresDesContraintes.DelaiPresse(-1, 0.5m), Is.EqualTo(-1), "une vague sans délai n'en gagne pas");

            Assert.Throws<ArgumentOutOfRangeException>(() => ChiffresDesContraintes.VieEndurcie(250, 0.5m));
            Assert.Throws<ArgumentOutOfRangeException>(() => ChiffresDesContraintes.VieEndurcie(-1, 1.5m));
            Assert.Throws<ArgumentOutOfRangeException>(() => ChiffresDesContraintes.DelaiPresse(16, 0m));
            Assert.Throws<ArgumentOutOfRangeException>(() => ChiffresDesContraintes.DelaiPresse(16, 1.5m));
            Assert.Throws<ArgumentOutOfRangeException>(() => ChiffresDesContraintes.DelaiPresse(-2, 0.5m));
        }

        [Test]
        public void DeuxContraintesDuMemeEffetNeSePrennentPasEnsemble()
        {
            PlanDeRun a = PlanDeRun.Lire(RunRefuseeTests.Valide + "contrainte a : vie-des-ennemis 1.5\n");
            PlanDeRun b = PlanDeRun.Lire(RunRefuseeTests.Valide + "contrainte b : vie-des-ennemis 2\n");

            Assert.Throws<ArgumentException>(() => new ChiffresDesContraintes(new[] { a.Contraintes[0], b.Contraintes[0] }));
        }

        // ------------------------------- les refus

        private static IEnumerable<TestCaseData> FichiersFaux()
        {
            const string V = RunRefuseeTests.Valide;

            // la forme d'une contrainte
            yield return Cas(V + "contrainte dure vie-des-ennemis 1.5\n", 8, "« : »").SetName("UneContrainteSansDeuxPointsEstRefusee");
            yield return Cas(V + "contrainte : vie-des-ennemis 1.5\n", 8, "un seul nom").SetName("UneContrainteSansNomEstRefusee");
            yield return Cas(V + "contrainte dure tres : vie-des-ennemis 1.5\n", 8, "un seul nom").SetName("UneContrainteAvecDeuxNomsEstRefusee");
            yield return Cas(V + "contrainte du+re : vie-des-ennemis 1.5\n", 8, "« du+re »", "mal écrit").SetName("UneContrainteMalEcriteEstRefusee");
            yield return Cas(V + "contrainte dure : vie-des-ennemis\n", 8, "un seul effet").SetName("UneContrainteSansValeurEstRefusee");
            yield return Cas(V + "contrainte dure : vie-des-ennemis 1.5 degats-recus 1\n", 8, "un seul effet").SetName("UneContrainteADeuxEffetsEstRefusee");
            yield return Cas(V + "contrainte dure :\n", 8, "un seul effet").SetName("UneContrainteSansEffetEstRefusee");

            // l'effet inconnu
            yield return Cas(V + "contrainte dure : vitesse-des-ennemis 1.5\n", 8, "« vitesse-des-ennemis »", "inconnu", "vie-des-ennemis", "delai-des-vagues").SetName("UnEffetInconnuEstRefuse");
            yield return Cas(V + "contrainte dure : Vie-des-ennemis 1.5\n", 8, "« Vie-des-ennemis »", "inconnu").SetName("UnEffetEnMajusculeEstRefuse");

            // une valeur illisible
            yield return Cas(V + "contrainte dure : vie-des-ennemis 1,5\n", 8, "« 1,5 »", "point").SetName("UnFacteurAVirguleEstRefuse");
            yield return Cas(V + "contrainte dure : vie-des-ennemis +1.5\n", 8, "« +1.5 »").SetName("UnFacteurAvecUnPlusEstRefuse");
            yield return Cas(V + "contrainte dure : delai-des-vagues demi\n", 8, "« demi »").SetName("UnFacteurEnLettresEstRefuse");
            yield return Cas(V + "contrainte dure : degats-recus 1.5\n", 8, "« 1.5 »", "entier").SetName("DesDegatsDecimauxSontRefuses");
            yield return Cas(V + "contrainte dure : soin-de-la-halte deux\n", 8, "« deux »", "entier").SetName("UnSoinEnLettresEstRefuse");

            // une valeur sans effet
            yield return Cas(V + "contrainte dure : vie-des-ennemis 1\n", 8, "dure", "ne change rien").SetName("UnFacteurDeVieDeUnEstRefuse");
            yield return Cas(V + "contrainte dure : vie-des-ennemis 1.00\n", 8, "dure", "ne change rien").SetName("UnFacteurDeVieDeUnVirguleZeroEstRefuse");
            yield return Cas(V + "contrainte dure : degats-recus 0\n", 8, "dure", "ne change rien").SetName("ZeroPointDePlusEstRefuse");
            yield return Cas(V + "contrainte dure : delai-des-vagues 1\n", 8, "dure", "ne change rien").SetName("UnFacteurDeDelaiDeUnEstRefuse");

            // une valeur hors de ses bornes
            yield return Cas(V + "contrainte dure : vie-des-ennemis 0.5\n", 8, "dure", "plus grand que 1").SetName("UnFacteurDeVieSousUnEstRefuse");
            yield return Cas(V + "contrainte dure : vie-des-ennemis -2\n", 8, "dure", "plus grand que 1").SetName("UnFacteurDeVieNegatifEstRefuse");
            yield return Cas(V + "contrainte dure : degats-recus -1\n", 8, "dure", "au moins 1").SetName("DesDegatsNegatifsSontRefuses");
            yield return Cas(V + "contrainte dure : soin-de-la-halte -1\n", 8, "dure", "positif ou nul").SetName("UnSoinNegatifEstRefuse");
            yield return Cas(V + "contrainte dure : delai-des-vagues 0\n", 8, "dure", "entre 0 et 1").SetName("UnFacteurDeDelaiNulEstRefuse");
            yield return Cas(V + "contrainte dure : delai-des-vagues -0.5\n", 8, "dure", "entre 0 et 1").SetName("UnFacteurDeDelaiNegatifEstRefuse");
            yield return Cas(V + "contrainte dure : delai-des-vagues 1.5\n", 8, "dure", "entre 0 et 1").SetName("UnFacteurDeDelaiAuDelaDeUnEstRefuse");

            // les doublons
            yield return Cas(V + "contrainte dure : vie-des-ennemis 1.5\ncontrainte dure : degats-recus 1\n", 9, "« dure »", "deux fois", "ligne 8").SetName("UnNomEnDoubleEstRefuse");
            yield return Cas(V + "contrainte dure : vie-des-ennemis 1.5\n\ncontrainte tres-dure : vie-des-ennemis 2\n", 10, "vie-des-ennemis", "tres-dure", "dure", "ligne 8").SetName("UnMemeEffetSurDeuxContraintesEstRefuse");

            // les lignes du butin
            yield return Cas(V + Contraintes + "butin 2 : commun 30 rare 50 legendaire 20\n", 12, "butin 2", "depuis 1").SetName("DesLignesDeButinQuiNePartentPasDeUnSontRefusees");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40 legendaire 15\nbutin 3 : commun 15 rare 60 legendaire 25\n", 13, "butin 3", "depuis 1").SetName("DesLignesDeButinQuiSautentUnNombreSontRefusees");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40 legendaire 15\nbutin 1 : commun 30 rare 50 legendaire 20\n", 13, "butin 1", "depuis 1").SetName("UneLigneDeButinEnDoubleEstRefusee");
            yield return Cas(V + Contraintes + "butin 2 : commun 30 rare 50 legendaire 20\nbutin 1 : commun 45 rare 40 legendaire 15\n", 12, "butin 2", "depuis 1").SetName("DesLignesDeButinDansLeDesordreSontRefusees");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40 legendaire 15\nbutin 2 : commun 45 rare 35 legendaire 20\n", 13, "butin 2", "commun", "baisser").SetName("UneLigneOuLaPartDuCommunNeBaissePasEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40 legendaire 15\nbutin 2 : commun 90 rare 100 legendaire 10\n", 13, "butin 2", "commun", "baisser").SetName("UneLigneOuLaPartDuCommunResteLaMemeEnProportionEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40 legendaire 15\nbutin 2 : commun 30 rare 60 legendaire 10\n", 13, "butin 2", "légendaire", "baisse").SetName("UneLigneOuLaPartDuLegendaireBaisseEstRefusee");
            yield return Cas(V + "butin 1 : commun 45 rare 40 legendaire 15\n", 8, "butin", "sans contrainte").SetName("DesLignesDeButinSansContrainteSontRefusees");
            yield return Cas(V + Contraintes + "butin 1 commun 45 rare 40 legendaire 15\n", 12, "« : »").SetName("UneLigneDeButinSansDeuxPointsEstRefusee");
            yield return Cas(V + Contraintes + "butin : commun 45 rare 40 legendaire 15\n", 12, "un seul nombre").SetName("UneLigneDeButinSansNombreEstRefusee");
            yield return Cas(V + Contraintes + "butin un : commun 45 rare 40 legendaire 15\n", 12, "« un »", "entier").SetName("UneLigneDeButinAuNombreEnLettresEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40\n", 12, "legendaire", "manque").SetName("UneLigneDeButinSansUneRareteEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40 legendaire\n", 12, "une rareté et son poids").SetName("UneLigneDeButinAuPoidsManquantEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 40 rare 15\n", 12, "rare", "deux fois").SetName("UneLigneDeButinAvecUneRareteEnDoubleEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 epique 40 legendaire 15\n", 12, "« epique »", "inconnue").SetName("UneLigneDeButinAvecUneRareteInconnueEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare -40 legendaire 15\n", 12, "rare", "négatif").SetName("UneLigneDeButinAuPoidsNegatifEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 45 rare 4.5 legendaire 15\n", 12, "« 4.5 »", "entier").SetName("UneLigneDeButinAuPoidsDecimalEstRefusee");
            yield return Cas(V + Contraintes + "butin 1 : commun 0 rare 0 legendaire 0\n", 12, "nuls").SetName("UneLigneDeButinAuxPoidsTousNulsEstRefusee");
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
