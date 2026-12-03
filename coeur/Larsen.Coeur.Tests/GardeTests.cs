using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// L'objet gardé : à la fin d'une run, le héros garde au plus <c>garde</c> objets parmi ceux qu'il porte, le plus
    /// rare sans choix ; la run suivante part en le portant, ne le pose sur aucun seuil ni aucun étal, et chaque effet
    /// reste sous son plafond. Sans ligne <c>garde</c>, la mort vide tout. Les chiffres viennent des fichiers d'essai.
    /// </summary>
    public class GardeTests
    {
        private const int DeuxCents = 200;

        private static PlanDeRun PlanSansGarde() => PlanDeRun.Lire(RunsDEssai.TexteSans(RunsDEssai.CheminDeLaRun, PlanDeRun.CleGarde));

        // Le plus rare des objets portés, et à rareté égale celui du premier emplacement : les objets portés suivent
        // l'ordre des emplacements.
        private static Objet LePlusRare(IReadOnlyList<Objet> portes) => portes.OrderByDescending(o => o.Rarete).First();

        // Mène la run par la première porte, en équipant ce que chaque seuil pose, jusqu'à la salle `salles` comprise.
        private static void Avancer(Run run, int salles)
        {
            for (int salle = 1; salle <= salles; salle++)
            {
                run.Nettoyer();
                run.EchangerSurLeSeuil();
                if (salle == salles)
                {
                    break;
                }
                run.Prendre(0);
                if (run.Etat == EtatDeRun.ALaHalte)
                {
                    run.Prendre(0);
                }
            }
            run.Prendre(0);
            if (run.Etat == EtatDeRun.ALaHalte)
            {
                run.Prendre(0);
            }
        }

        // ------------------------------- ce qu'on garde

        // Sur deux cents graines, la run finie garde un objet, celui que le fichier d'essai permet, parmi ceux que le
        // héros porte : le plus rare, et à rareté égale celui du premier emplacement. Un échantillon sans égalité de
        // rareté ne prouve pas la règle du premier emplacement.
        [Test]
        public void SansChoixLaRunGardeLePlusRareDesObjetsPortes()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            Assert.That(plan.Garde, Is.EqualTo(1), "le fichier d'essai garde un objet");
            int egalites = 0;

            for (ulong graine = 1; graine <= DeuxCents; graine++)
            {
                Run run = RunsDEssai.Jouer(plan, butin, graine, EtatDuJoueur.Depart(butin));
                string ou = $"graine {graine}";
                Assert.That(run.Etat, Is.EqualTo(EtatDeRun.Finie), ou);
                Assert.That(run.PorteALaFin, Is.EqualTo(run.Equipement.Portes), ou);
                Assert.That(run.PorteALaFin, Is.Not.Empty, $"{ou} : le héros ne porte rien à la fin");
                Assert.That(run.Gardes, Is.EqualTo(new[] { LePlusRare(run.PorteALaFin) }), ou);
                Assert.That(run.Recit.Gardes, Is.EqualTo(run.Gardes), ou);
                Assert.That(run.EtatSuivant.Gardes, Is.EqualTo(run.Gardes), ou);
                Rarete plusHaute = run.PorteALaFin.Max(o => o.Rarete);
                egalites += run.PorteALaFin.Count(o => o.Rarete == plusHaute) > 1 ? 1 : 0;
            }
            Assert.That(egalites, Is.GreaterThan(0), "aucune égalité de rareté parmi les objets portés : le test ne prouve rien");
        }

        // Le héros tombé dans une salle garde le plus rare de ce qu'il portait ; l'équipement et la bourse se vident.
        [Test]
        public void TomberEnSalleGardeLePlusRareEtVideLeReste()
        {
            // La première graine où le héros porte au moins deux objets en salle 7 : le choix du plus rare compte.
            Run run = new Run(RunsDEssai.Plan(), RunsDEssai.Butin(), 1);
            for (ulong graine = 1; graine <= 50; graine++)
            {
                run = new Run(RunsDEssai.Plan(), RunsDEssai.Butin(), graine);
                Avancer(run, 6);
                if (run.Equipement.Portes.Count > 1)
                {
                    break;
                }
            }
            IReadOnlyList<Objet> portes = run.Equipement.Portes;
            Assert.That(portes, Has.Count.GreaterThan(1), "sur cinquante graines, le héros porte moins de deux objets : le test ne prouve rien");
            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.EnSalle));

            run.Mourir();

            Assert.That(run.Equipement.Portes, Is.Empty);
            Assert.That(run.Bourse.Cuivre, Is.EqualTo(0));
            Assert.That(run.PorteALaFin, Is.EqualTo(portes));
            Assert.That(run.Gardes, Is.EqualTo(new[] { LePlusRare(portes) }));
            Assert.That(EpreuveDeLaRun.Verifier(run.Plan, run.Butin, run.Recit), Is.Empty);
        }

        [Test]
        public void GarderUnObjetNonPorteOuEnTropEstRefuseEtNeChangeRien()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            Run run = RunsDEssai.Jouer(plan, butin, 4, EtatDuJoueur.Depart(butin));
            IReadOnlyList<Objet> portes = run.PorteALaFin;
            Assert.That(portes, Has.Count.GreaterThan(1), "le héros porte moins de deux objets : le test ne prouve rien");
            Objet[] avant = run.Gardes.ToArray();
            Objet nonPorte = butin.Objets.First(o => !portes.Contains(o));
            Objet dUneAutreLecture = RunsDEssai.Trouve(RunsDEssai.Butin(), portes[0].Nom);

            Assert.That(run.Garder(new[] { nonPorte }), Is.False, "un objet qu'on ne porte pas");
            Assert.That(run.Garder(new[] { portes[0], portes[1] }), Is.False, "deux objets quand le plan en laisse garder un");
            Assert.That(run.Garder(new[] { portes[0], portes[0] }), Is.False, "le même objet deux fois");
            Assert.That(run.Garder(new[] { dUneAutreLecture }), Is.False, "un objet d'une autre lecture du butin");
            Assert.That(run.Gardes, Is.EqualTo(avant), "un choix refusé a changé ce qui est gardé");
            Assert.That(run.EtatSuivant.Gardes, Is.EqualTo(avant));

            Objet moinsRare = portes.OrderBy(o => o.Rarete).First();
            Assert.That(run.Garder(new[] { moinsRare }), Is.True);
            Assert.That(run.Gardes, Is.EqualTo(new[] { moinsRare }));
            Assert.That(run.EtatSuivant.Gardes, Is.EqualTo(new[] { moinsRare }));
            Assert.That(run.Garder(new Objet[0]), Is.True, "on peut ne rien garder");
            Assert.That(run.Gardes, Is.Empty);
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, run.Recit), Is.Empty);
        }

        [Test]
        public void OnNeGardeQuALaFinDeLaRun()
        {
            var run = new Run(RunsDEssai.Plan(), RunsDEssai.Butin(), 1);
            Assert.Throws<InvalidOperationException>(() => run.Garder(new Objet[0]));
            Assert.Throws<InvalidOperationException>(() => _ = run.EtatSuivant);
            run.Nettoyer();
            Assert.Throws<InvalidOperationException>(() => run.Garder(new Objet[0]));
            Assert.That(run.Gardes, Is.Empty, "une run en cours ne garde rien");
            Assert.That(run.PorteALaFin, Is.Empty);
        }

        // ------------------------------- la run suivante

        // Rouge d'abord : sur deux cents graines, la run suivante part en portant l'objet gardé, ne le pose sur aucun
        // seuil ni aucun étal, même quand le héros l'a laissé sur un seuil pour un autre objet, et l'épreuve ne trouve
        // aucune faute. Un échantillon où le gardé n'est jamais laissé ne prouve pas qu'il ne revient pas.
        [Test]
        public void LaRunSuivantePartEnPortantLObjetGardeEtNeLeTireJamais()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            int laisses = 0;

            for (ulong graine = 1; graine <= DeuxCents; graine++)
            {
                EtatDuJoueur etat = RunsDEssai.Jouer(plan, butin, graine, EtatDuJoueur.Depart(butin)).EtatSuivant;
                Assert.That(etat.Gardes, Has.Count.EqualTo(1), $"graine {graine}");
                Objet garde = etat.Gardes[0];
                ulong suivante = graine + 100000;
                string ou = $"graine {suivante}, gardé {garde.Nom}";

                var depart = new Run(plan, butin, suivante, etat);
                Assert.That(depart.Equipement.Portes, Is.EqualTo(new[] { garde }), $"{ou} : la run ne part pas en portant l'objet gardé");

                RecitDeRun recit = RunsDEssai.Jouer(plan, butin, suivante, etat).Recit;
                Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, ou);
                Assert.That(recit.GardesAuDepart, Is.EqualTo(new[] { garde }), ou);
                Assert.That(recit.Lignes()[0], Is.EqualTo($"porté au départ, gardé de la run d'avant : {garde.Nom}"), ou);
                Assert.That(recit.Salles.Select(s => s.Donne), Does.Not.Contain(garde), $"{ou} : un seuil pose l'objet gardé");
                Assert.That(recit.Haltes.SelectMany(h => h.Etal).Select(o => o.Objet), Does.Not.Contain(garde), $"{ou} : un étal vend l'objet gardé");
                laisses += recit.Salles.Any(s => !s.EquipementAvant.Contains(garde)) ? 1 : 0;
            }
            Assert.That(laisses, Is.GreaterThan(0), "l'objet gardé n'est jamais laissé : le test ne prouve rien");
        }

        // Avec un objet gardé qui porte 3 points de dégâts, et deux autres objets qui en portent autant, la somme brute (9)
        // dépasse le plafond du fichier (5) : l'effet vaut le plafond, et les couches s'arrêtent à celles du morceau.
        [Test]
        public void AvecUnObjetGardeChaqueEffetResteSousSonPlafond()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            Objet crane = RunsDEssai.Trouve(butin, "crane-a-lampes");
            var etat = new EtatDuJoueur(butin, butin.Depart, new[] { crane });
            var run = new Run(plan, butin, 1, etat);
            Assert.That(run.Equipement.Effet(TypeDEffet.Degats), Is.EqualTo(crane.ValeurDEffet));

            run.Equipement.Equiper(RunsDEssai.Trouve(butin, "marteau-ampli"));
            run.Equipement.Equiper(RunsDEssai.Trouve(butin, "cuirasse-a-rivets"));

            double brut = run.Equipement.Portes.Where(o => o.Effet == TypeDEffet.Degats).Sum(o => o.ValeurDEffet);
            Assert.That(brut, Is.GreaterThan(butin.Plafond(TypeDEffet.Degats)), "la somme brute ne dépasse pas le plafond : le test ne prouve rien");
            Assert.That(run.Equipement.Effet(TypeDEffet.Degats), Is.EqualTo(butin.Plafond(TypeDEffet.Degats)));
            Assert.That(run.Equipement.PlafondDesCouches(4), Is.EqualTo(4), "les couches dépassent celles du morceau");

            // Sur des runs jouées avec un objet gardé, aucun effet ne dépasse son plafond à aucune salle.
            for (ulong graine = 1; graine <= 50; graine++)
            {
                foreach (SalleJouee salle in RunsDEssai.Jouer(plan, butin, graine, etat).Recit.Salles)
                {
                    var porte = new Equipement(butin);
                    foreach (Objet objet in salle.EquipementAvant)
                    {
                        porte.Equiper(objet);
                    }
                    foreach (TypeDEffet effet in new[] { TypeDEffet.Degats, TypeDEffet.Dash, TypeDEffet.Ultime })
                    {
                        Assert.That(porte.Effet(effet), Is.LessThanOrEqualTo(butin.Plafond(effet)), $"graine {graine}, {salle.Nom}, {effet}");
                    }
                }
            }
        }

        [Test]
        public void UnEtatQuiGardeTropOuQuiVientDUneAutreLectureEstRefuse()
        {
            Butin butin = RunsDEssai.Butin();
            Objet crane = RunsDEssai.Trouve(butin, "crane-a-lampes");
            Objet marteau = RunsDEssai.Trouve(butin, "marteau-ampli");

            Assert.Throws<ArgumentException>(() => new Run(PlanSansGarde(), butin, 1, new EtatDuJoueur(butin, butin.Depart, new[] { crane })));
            Assert.Throws<ArgumentException>(() => new Run(RunsDEssai.Plan(), butin, 1, new EtatDuJoueur(butin, butin.Depart, new[] { crane, marteau })));
            Assert.Throws<ArgumentException>(() => new Run(RunsDEssai.Plan(), RunsDEssai.Butin(), 1, EtatDuJoueur.Depart(butin)));
            Assert.Throws<ArgumentNullException>(() => new Run(RunsDEssai.Plan(), butin, 1, null!));
        }

        // ------------------------------- sans ligne garde

        // Le jeu d'aujourd'hui : sans ligne `garde`, la mort vide tout et rien n'est gardé, la run finie non plus, et le
        // récit ne dit rien de plus.
        [Test]
        public void SansLigneGardeLaMortVideToutEtRienNEstGarde()
        {
            PlanDeRun plan = PlanSansGarde();
            Butin butin = RunsDEssai.Butin();
            Assert.That(plan.Garde, Is.EqualTo(0));
            var run = new Run(plan, butin, 5);
            Avancer(run, 3);
            Assert.That(run.Equipement.Portes, Is.Not.Empty, "le héros ne porte rien : le test ne prouve rien");
            Objet porte = run.Equipement.Portes[0];

            run.Mourir();

            Assert.That(run.Equipement.Portes, Is.Empty);
            Assert.That(run.Bourse.Cuivre, Is.EqualTo(0));
            Assert.That(run.Gardes, Is.Empty);
            Assert.That(run.Garder(new[] { porte }), Is.False, "le plan ne laisse rien garder");
            Assert.That(run.EtatSuivant.Gardes, Is.Empty);
            Assert.That(run.Recit.Lignes().Any(l => l.StartsWith("gardé")), Is.False);

            Run finie = RunsDEssai.Jouer(plan, butin, 5, EtatDuJoueur.Depart(butin));
            Assert.That(finie.Etat, Is.EqualTo(EtatDeRun.Finie));
            Assert.That(finie.Gardes, Is.Empty);
        }

        // ------------------------------- l'épreuve voit un gardé faussé

        private static (PlanDeRun Plan, Butin Butin, RecitDeRun Recit) RecitAvecUnGarde()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            EtatDuJoueur etat = RunsDEssai.Jouer(plan, butin, 2, EtatDuJoueur.Depart(butin)).EtatSuivant;
            RecitDeRun recit = RunsDEssai.Jouer(plan, butin, 3, etat).Recit;
            Assert.That(recit.GardesAuDepart, Is.Not.Empty);
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, "le récit de départ doit être juste");
            return (plan, butin, recit);
        }

        private static void DoitVoir(PlanDeRun plan, Butin butin, RecitDeRun faux, string mot)
        {
            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, faux);
            Assert.That(fautes.Any(f => f.Contains(mot)), $"aucune faute ne dit « {mot} » : {string.Join(" | ", fautes)}");
        }

        [Test]
        public void UnObjetGardePoseSurUnSeuilOuSurUnEtalEstVu()
        {
            (PlanDeRun plan, Butin butin, RecitDeRun recit) = RecitAvecUnGarde();
            Objet garde = recit.GardesAuDepart[0];
            int salle = recit.Salles.ToList().FindIndex(s => s.Donne != null);
            HalteJouee h = recit.Haltes[0];
            var etal = h.Etal.Where(o => o.Objet.Emplacement != garde.Emplacement).Append(new ObjetDEtal(garde, plan.Prix(garde.Rarete))).ToArray();
            var halte = new HalteJouee(h.ApresSerie, h.EquipementEnArrivant, etal, h.Operations, h.BourseEnPartant, h.Portes, h.PorteChoisie);

            DoitVoir(plan, butin, RunsDEssai.Copie(recit, salles: recit.Salles.Select((s, i) => i == salle ? RunsDEssai.CopieDeLaSalle(s, donne: garde) : s)), "objet gardé");
            DoitVoir(plan, butin, RunsDEssai.Copie(recit, haltes: recit.Haltes.Select((x, i) => i == 0 ? halte : x)), "objet gardé");
        }

        // Une run tombée dont le récit dit, avec l'objet gardé, que le héros portait à la fin un objet qu'aucune salle ni
        // aucune halte ne lui a laissé : l'épreuve le voit, même quand les deux sont faussés ensemble.
        [Test]
        public void UneChuteQuiGardeUnObjetJamaisPorteEstVue()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            var run = new Run(plan, butin, 5);
            Avancer(run, 6);
            run.Mourir();
            RecitDeRun recit = run.Recit;
            Assert.That(recit.Fin, Is.EqualTo(FinDeRun.Morte));
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, "le récit de départ doit être juste");
            Objet jamaisPorte = butin.Objets.First(o => !recit.PorteALaFin.Contains(o) && recit.PorteALaFin.All(p => p.Emplacement != o.Emplacement || p.Rarete <= o.Rarete));
            Objet[] faux = recit.PorteALaFin.Where(o => o.Emplacement != jamaisPorte.Emplacement).Append(jamaisPorte).ToArray();

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, RunsDEssai.Copie(recit, porteALaFin: faux, gardes: new[] { jamaisPorte }));

            Assert.That(fautes, Has.Some.Contain("ses salles et ses haltes donnent"), string.Join(" | ", fautes));
        }

        [Test]
        public void UnGardeNonPorteEnTropOuAbsentAuDepartEstVu()
        {
            (PlanDeRun plan, Butin butin, RecitDeRun recit) = RecitAvecUnGarde();
            Objet absent = butin.Objets.First(o => !recit.PorteALaFin.Contains(o) && !recit.Salles[0].EquipementAvant.Contains(o));
            Objet[] deux = recit.PorteALaFin.Take(2).ToArray();
            Assert.That(deux, Has.Length.EqualTo(2), "le héros porte moins de deux objets à la fin : le test ne prouve rien");

            DoitVoir(plan, butin, RunsDEssai.Copie(recit, gardes: new[] { absent }), "ne portait pas");
            DoitVoir(plan, butin, RunsDEssai.Copie(recit, gardes: deux), "n'en laisse garder que");
            DoitVoir(plan, butin, RunsDEssai.Copie(recit, gardesAuDepart: new[] { absent }), "ne part pas en portant");
            Assert.That(recit.Rencontres, Is.Not.Empty, "la run ne rencontre rien : oublier ses rencontres ne se voit pas");
            DoitVoir(plan, butin, RunsDEssai.Copie(recit, rencontres: new Objet[0]), "rencontré");
        }
    
        // ------------------------------- une suite de runs

        // Vingt suites de dix runs : chaque run part en portant ce que la précédente a gardé, ne le pose sur aucun seuil
        // ni aucun étal, et le gardé d'une run tombée est le plus rare de ce que le héros portait. L'échantillon doit
        // compter des runs parties avec un gardé venu d'une chute et d'une victoire.
        [Test]
        public void DansUneSuiteChaqueRunPartAvecCeQueLaPrecedenteAGarde()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            int apresUneChute = 0, apresUneVictoire = 0;

            for (ulong graine = 1; graine <= 20; graine++)
            {
                SuiteDeRuns suite = SuiteDeRuns.Jouer(plan, butin, graine, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
                Assert.That(suite.Fautes, Is.Empty, $"suite {graine} :\n{string.Join("\n", suite.Fautes)}");
                for (int k = 0; k < suite.Runs.Count; k++)
                {
                    RecitDeRun recit = suite.Runs[k].Recit;
                    string ou = $"suite {graine}, run {k + 1}";
                    Assert.That(recit.Gardes, Has.Count.LessThanOrEqualTo(plan.Garde), ou);
                    if (recit.PorteALaFin.Count > 0)
                    {
                        Assert.That(recit.Gardes, Is.EqualTo(new[] { LePlusRare(recit.PorteALaFin) }), ou);
                    }
                    if (k == 0)
                    {
                        Assert.That(recit.GardesAuDepart, Is.Empty, ou);
                        continue;
                    }
                    RecitDeRun avant = suite.Runs[k - 1].Recit;
                    Assert.That(recit.GardesAuDepart, Is.EqualTo(avant.Gardes), $"{ou} : elle ne part pas avec ce que la run d'avant a gardé");
                    if (recit.Salles.Count > 0)
                    {
                        Assert.That(recit.Salles[0].EquipementAvant, Is.SupersetOf(recit.GardesAuDepart), $"{ou} : elle ne part pas en portant le gardé");
                    }
                    Assert.That(recit.Salles.Select(s => s.Donne).Intersect(recit.GardesAuDepart), Is.Empty, $"{ou} : un seuil pose le gardé");
                    Assert.That(recit.Haltes.SelectMany(h => h.Etal).Select(o => o.Objet).Intersect(recit.GardesAuDepart), Is.Empty, $"{ou} : un étal vend le gardé");
                    if (recit.GardesAuDepart.Count > 0)
                    {
                        apresUneChute += avant.Fin == FinDeRun.Morte ? 1 : 0;
                        apresUneVictoire += avant.Fin == FinDeRun.Finie ? 1 : 0;
                    }
                }
            }
            Assert.That(apresUneChute, Is.GreaterThan(0), "aucune run partie avec un objet gardé d'une chute");
            Assert.That(apresUneVictoire, Is.GreaterThan(0), "aucune run partie avec un objet gardé d'une victoire");
        }

        [Test]
        public void UneSuiteOuUneRunNePartPasAvecSonGardeEstVue()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            SuiteDeRuns suite = SuiteDeRuns.Jouer(plan, butin, 1, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
            int k = suite.Runs.ToList().FindIndex(r => r.Recit.GardesAuDepart.Count > 0 && r.Recit.Salles.Count == 0);
            k = k >= 0 ? k : suite.Runs.ToList().FindIndex(r => r.Recit.GardesAuDepart.Count > 0);
            Assert.That(k, Is.GreaterThan(0), "aucune run ne part avec un objet gardé : le test ne prouve rien");
            RunDeLaSuite run = suite.Runs[k];
            var runs = suite.Runs.Select((r, i) => i == k ? new RunDeLaSuite(r.Numero, r.Graine, RunsDEssai.Copie(r.Recit, gardesAuDepart: new Objet[0])) : r).ToList();

            IReadOnlyList<string> fautes = SuiteDeRuns.Verifier(plan, butin, runs);

            Assert.That(fautes, Has.Some.Contain("la run d'avant a gardé").And.Contain(run.Recit.GardesAuDepart[0].Nom));
        }
    }
}
