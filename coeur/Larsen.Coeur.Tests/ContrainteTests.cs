using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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

        // ------------------------------- la run sous contrainte

        // L'état d'un joueur qui a vaincu le boss une fois de plus que ses contraintes, et prend les `prises` premières du
        // fichier ; sans contrainte, l'état de départ.
        private static EtatDuJoueur Etat(PlanDeRun plan, Butin butin, int prises) =>
            new EtatDuJoueur(butin, butin.Depart, new Objet[0], prises, plan.Contraintes.Take(prises).Select(c => c.Nom));

        private static readonly int[][] PoidsAttendus = { new[] { 60, 30, 10 }, new[] { 45, 40, 15 }, new[] { 30, 50, 20 }, new[] { 15, 60, 25 }, new[] { 15, 60, 25 } };

        [Test]
        public void UneRunPrendSesContraintesEtTireAvecLesPoidsDeLeurNombre()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();

            for (int prises = 0; prises <= 4; prises++)
            {
                var run = new Run(plan, butin, 1, Etat(plan, butin, prises));
                string ou = $"{prises} contrainte(s)";
                Assert.That(run.Contraintes.Select(c => c.Nom), Is.EqualTo(plan.Contraintes.Take(prises).Select(c => c.Nom)), ou);
                Assert.That(new[] { run.Poids(Rarete.Commun), run.Poids(Rarete.Rare), run.Poids(Rarete.Legendaire) }, Is.EqualTo(PoidsAttendus[prises]), ou);
                Assert.That(run.Chiffres.FacteurDeVie, Is.EqualTo(prises >= 1 ? 1.5m : 1m), ou);
                Assert.That(run.Chiffres.DegatsEnPlus, Is.EqualTo(prises >= 2 ? 1 : 0), ou);
                Assert.That(run.Chiffres.SoinDeLaHalte, Is.EqualTo(prises >= 3 ? 2 : (int?)null), ou);
                Assert.That(run.Chiffres.FacteurDeDelai, Is.EqualTo(prises >= 4 ? 0.5m : 1m), ou);
                Assert.That(run.Recit.Contraintes, Is.EqualTo(run.Contraintes.Select(c => c.Nom)), ou);
                Assert.That(run.Recit.Poids, Is.EqualTo(PoidsAttendus[prises]), ou);
                Assert.That(run.Recit.VictoiresAuDepart, Is.EqualTo(prises), ou);
            }
        }

        // Le premier objet d'une run est tiré au moins rare : un commun tiré monte à rare, le légendaire garde son poids.
        // Sur quatre mille graines, sa part de légendaires suit donc le poids légendaire de la run sur leur somme.
        [Test]
        public void LePremierObjetSuitLesPoidsDeLaRunSansDescendreSousRare()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            const int Graines = 4000;
            var parts = new double[5];

            for (int prises = 0; prises <= 4; prises++)
            {
                EtatDuJoueur etat = Etat(plan, butin, prises);
                int legendaires = 0, communs = 0, absents = 0;
                for (ulong graine = 1; graine <= Graines; graine++)
                {
                    var run = new Run(plan, butin, graine, etat);
                    run.Nettoyer();
                    Objet? premier = run.AuSeuil;
                    absents += premier == null ? 1 : 0;
                    communs += premier?.Rarete == Rarete.Commun ? 1 : 0;
                    legendaires += premier?.Rarete == Rarete.Legendaire ? 1 : 0;
                }
                int[] poids = PoidsAttendus[prises];
                double attendue = 100.0 * poids[2] / poids.Sum();
                parts[prises] = 100.0 * legendaires / Graines;
                string ou = $"{prises} contrainte(s) : {parts[prises]:0.00} % de légendaires, {attendue:0.00} % attendus";
                Assert.That(absents, Is.EqualTo(0), ou);
                Assert.That(communs, Is.EqualTo(0), $"{ou} : le plancher « au moins rare » ne tient plus");
                Assert.That(Math.Abs(parts[prises] - attendue), Is.LessThanOrEqualTo(MesureDuTirage.EcartTolere), ou);
            }
            Assert.That(parts[3], Is.GreaterThan(parts[0] + 10), "trois contraintes ne paient pas mieux que zéro");
        }

        // Un étal tire avec les poids de la run : sous trois contraintes, il dresse plus de légendaires que sans.
        [Test]
        public void LesEtalsTirentAvecLesPoidsDeLaRun()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            int Legendaires(int prises) => Enumerable.Range(1, 400)
                .Select(g => JoueurDeRun.Jouer(plan, butin, (ulong)g, Etat(plan, butin, prises)))
                .Sum(r => r.Haltes.Sum(h => h.Etal.Count(o => o.Objet.Rarete == Rarete.Legendaire)));

            int sans = Legendaires(0);
            int sous = Legendaires(3);

            Assert.That(sans, Is.GreaterThan(0), "aucun légendaire à l'étal : le test ne prouve rien");
            Assert.That(sous, Is.GreaterThan(sans * 3 / 2), $"{sous} légendaires à l'étal sous trois contraintes, {sans} sans");
        }

        // Le fichier d'essai privé de ses lignes `garde`, et le fichier d'objets de sa ligne `depart` : la paire des cinq
        // récits épinglés. On y retire aussi, ou non, les lignes `contrainte` et `butin`.
        private static string TexteSans(string chemin, params string[] cles) =>
            string.Join("\n", File.ReadAllLines(chemin).Where(l => !cles.Any(cle => Regex.IsMatch(l, @"^\s*" + cle + @"(\s|#|$)"))));

        [Test]
        public void SansContraintePriseLesRecitsEpinglesNeBougentPas()
        {
            string recits = Path.Combine(DossierDuCoeur.Racine(), "Larsen.Coeur.Tests", "Recits");
            Butin butin = Butin.Lire(TexteSans(RunsDEssai.CheminDesObjets, Butin.CleDepart));
            PlanDeRun avecContraintes = PlanDeRun.Lire(TexteSans(RunsDEssai.CheminDeLaRun, PlanDeRun.CleGarde));
            PlanDeRun sansContrainte = PlanDeRun.Lire(TexteSans(RunsDEssai.CheminDeLaRun, PlanDeRun.CleGarde, PlanDeRun.CleContrainte, PlanDeRun.CleButin));
            Assert.That(avecContraintes.Contraintes, Is.Not.Empty);
            Assert.That(sansContrainte.Contraintes, Is.Empty);
            int compares = 0, differents = 0;

            for (ulong graine = 1; graine <= 5; graine++)
            {
                string[] epingle = File.ReadAllLines(Path.Combine(recits, $"essai-graine-{graine}.txt"), new UTF8Encoding(false));
                Assert.That(epingle, Is.Not.Empty);
                Assert.That(JoueurDeRun.Jouer(sansContrainte, butin, graine).Lignes(), Is.EqualTo(epingle), $"graine {graine}, fichier sans contrainte");
                Assert.That(JoueurDeRun.Jouer(avecContraintes, butin, graine).Lignes(), Is.EqualTo(epingle), $"graine {graine}, contraintes déclarées non prises");
                compares += 2;
                // Les poids d'une contrainte prise changent le tirage : au moins un des cinq récits n'est plus le même.
                var une = new EtatDuJoueur(butin, butin.Objets, new Objet[0], 1, new[] { avecContraintes.Contraintes[0].Nom });
                differents += JoueurDeRun.Jouer(avecContraintes, butin, graine, une).Lignes().SequenceEqual(epingle) ? 0 : 1;
            }
            Assert.That(compares, Is.EqualTo(10));
            Assert.That(differents, Is.GreaterThan(0), "une contrainte prise ne change aucun récit : ses poids ne servent pas");
        }

        [Test]
        public void UneRunRefuseUneContrainteNonDeclareeEtUnButinQuiNePaiePasMieux()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            var inconnue = new EtatDuJoueur(butin, butin.Depart, new Objet[0], 1, new[] { "ennemis-geants" });
            Assert.Throws<ArgumentException>(() => new Run(plan, butin, 1, inconnue));

            PlanDeRun moinsBon = PlanDeRun.Lire(RunRefuseeTests.Valide + Contraintes + "butin 1 : commun 70 rare 20 legendaire 10\n");
            RunRefusee refus = Assert.Throws<RunRefusee>(() => new Run(moinsBon, butin, 1))!;
            Assert.That(refus.Ligne, Is.EqualTo(12));
        }

        // ------------------------------- l'épreuve de la run voit des contraintes faussées

        [Test]
        public void SousContrainteLEpreuveDeLaRunNeTrouveAucuneFaute()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            for (int prises = 1; prises <= 4; prises++)
            {
                for (ulong graine = 1; graine <= 150; graine++)
                {
                    RecitDeRun recit = JoueurDeRun.Jouer(plan, butin, graine, Etat(plan, butin, prises));
                    Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, $"{prises} contrainte(s), graine {graine}");
                }
            }
        }

        [Test]
        public void UneRunAuxPoidsOuAuxContraintesFaussesEstVue()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            RecitDeRun juste = JoueurDeRun.Jouer(plan, butin, 3, Etat(plan, butin, 2));
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, juste), Is.Empty, "le récit de départ doit être juste");
            IReadOnlyList<string> Fautes(RecitDeRun r) => EpreuveDeLaRun.Verifier(plan, butin, r);

            Assert.That(Fautes(RunsDEssai.Copie(juste, poids: new[] { 45, 40, 15 })), Has.Some.Contain("poids").And.Contain("30 / 50 / 20"), "des poids d'une contrainte de moins");
            Assert.That(Fautes(RunsDEssai.Copie(juste, poids: new[] { 60, 30, 10 })), Has.Some.Contain("poids"), "les poids du fichier d'objets sous deux contraintes");
            Assert.That(Fautes(RunsDEssai.Copie(juste, contraintes: new[] { "ennemis-endurcis", "ennemis-geants" })), Has.Some.Contain("ennemis-geants").And.Contain("ne déclare pas"));
            Assert.That(Fautes(RunsDEssai.Copie(juste, contraintes: new[] { "ennemis-endurcis", "ennemis-endurcis" })), Has.Some.Contain("deux fois"));
            RecitDeRun sansPoids = new RecitDeRun(juste.Graine, juste.Salles, juste.Haltes, juste.Fin, juste.SerieDeLaMort, juste.SalleDeLaMort, juste.BourseFinale,
                juste.EquipementFinal, juste.Boss, juste.Repertoire, juste.GardesAuDepart, juste.Rencontres, juste.PorteALaFin, juste.Gardes, juste.VictoiresAuDepart,
                juste.Contraintes, null);
            Assert.That(Fautes(sansPoids), Has.Some.Contain("ne dit pas ses poids"));
        }

        // ------------------------------- la suite de runs

        [Test]
        public void DansUneSuiteLesContraintesViennentApresLaPremiereVictoireEtSuiventDeRunEnRun()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            int sousContrainte = 0, plafonnees = 0;

            for (ulong graine = 1; graine <= 20; graine++)
            {
                SuiteDeRuns suite = SuiteDeRuns.Jouer(plan, butin, graine, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
                string ou = $"suite {graine}";
                Assert.That(suite.Fautes, Is.Empty, $"{ou} :\n{string.Join("\n", suite.Fautes)}");
                Assert.That(suite.RunsSousContrainte, Is.EqualTo(suite.Runs.Count(r => r.Recit.Contraintes.Count > 0)), ou);
                int victoires = 0;
                foreach (RunDeLaSuite run in suite.Runs)
                {
                    RecitDeRun recit = run.Recit;
                    string laRun = $"{ou}, run {run.Numero}";
                    Assert.That(recit.VictoiresAuDepart, Is.EqualTo(victoires), laRun);
                    // Le joueur simulé porte une contrainte par victoire, les premières du fichier, au plus toutes.
                    int prises = Math.Min(victoires, plan.Contraintes.Count);
                    Assert.That(recit.Contraintes, Is.EqualTo(plan.Contraintes.Take(prises).Select(c => c.Nom)), laRun);
                    Assert.That(recit.Poids, Is.EqualTo(PoidsAttendus[prises]), laRun);
                    sousContrainte += prises > 0 ? 1 : 0;
                    plafonnees += prises > plan.LignesDuButin.Count ? 1 : 0;
                    victoires += recit.BossVaincu ? 1 : 0;
                }
                Assert.That(suite.EtatFinal.Victoires, Is.EqualTo(victoires), ou);
            }
            Assert.That(sousContrainte, Is.GreaterThan(0), "aucune run sous contrainte en vingt suites");
            SuiteDeRuns premiere = SuiteDeRuns.Jouer(plan, butin, 1, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
            Assert.That(premiere.RunsSousContrainte, Is.GreaterThan(0), "la suite de graine 1, celle du relevé, ne porte aucune contrainte");
            Assert.That(premiere.Runs[0].Recit.Contraintes, Is.Empty);
        }

        [Test]
        public void UneSuiteAuxVictoiresOuAuxContraintesFausseesEstVue()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            SuiteDeRuns suite = SuiteDeRuns.Jouer(plan, butin, 1, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
            Assert.That(suite.Fautes, Is.Empty, "la suite de départ doit être juste");
            List<RunDeLaSuite> runs = suite.Runs.ToList();
            int k = runs.FindIndex(r => r.Recit.Contraintes.Count > 0);
            Assert.That(k, Is.GreaterThan(0), "aucune run sous contrainte : le test ne prouve rien");
            // La dernière run partie sans victoire : la première, ou une autre si le premier boss tombe plus tard.
            int avantLaVictoire = runs.FindLastIndex(r => r.Recit.VictoiresAuDepart == 0);
            Assert.That(avantLaVictoire, Is.GreaterThanOrEqualTo(0));

            List<RunDeLaSuite> Avec(int indice, RecitDeRun recit) => runs.Select((r, i) => i == indice ? new RunDeLaSuite(r.Numero, r.Graine, recit) : r).ToList();
            IReadOnlyList<string> Fautes(List<RunDeLaSuite> l) => SuiteDeRuns.Verifier(plan, butin, l);
            RecitDeRun premiere = runs[0].Recit;
            RecitDeRun sous = runs[k].Recit;

            Assert.That(Fautes(Avec(0, RunsDEssai.Copie(premiere, victoiresAuDepart: 1))), Has.Some.Contain("run 1").And.Contain("première run"));
            Assert.That(Fautes(Avec(avantLaVictoire, RunsDEssai.Copie(runs[avantLaVictoire].Recit, contraintes: new[] { "ennemis-endurcis" }, poids: new[] { 45, 40, 15 }))),
                Has.Some.Contain("avant la première victoire"));
            Assert.That(Fautes(Avec(k, RunsDEssai.Copie(sous, victoiresAuDepart: sous.VictoiresAuDepart + 1))), Has.Some.Contain("victoire(s)"));
            Assert.That(Fautes(Avec(k, RunsDEssai.Copie(sous, poids: new[] { 60, 30, 10 }))), Has.Some.Contain($"run {k + 1}").And.Contain("poids"));
            int suivante = runs.FindIndex(k + 1, r => r.Recit.Contraintes.Count > 0);
            Assert.That(suivante, Is.GreaterThan(k), "une seule run sous contrainte : la perte ne s'éprouve pas");
            RecitDeRun apres = runs[suivante].Recit;
            Assert.That(Fautes(Avec(suivante, RunsDEssai.Copie(apres, contraintes: new string[0], poids: PoidsAttendus[0]))),
                Has.Some.Contain("perd la contrainte").And.Contain(plan.Contraintes[0].Nom));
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
