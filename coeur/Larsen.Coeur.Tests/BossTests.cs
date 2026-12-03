using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le boss : son fichier d'essai se lit, quatre phases dans l'ordre du morceau (couplet, refrain, pont, final),
    /// trois attaques et leur annonce, les chiffres du renvoi. Les chiffres viennent du fichier d'essai.
    /// </summary>
    public class BossTests
    {
        private static string CheminDuBossDEssai => Path.Combine(DossierDuCoeur.Racine(), "boss", "essai.txt");

        private static PlanDuBoss PlanDEssai() => PlanDuBoss.LireFichier(CheminDuBossDEssai);

        private static readonly string[] Sections = { "couplet", "refrain", "pont", "final" };

        private static readonly string[] AttaquesDessinees = { "frappe", "salve", "onde" };

        // ------------------------------- le fichier d'essai

        [Test]
        public void LeFichierDEssaiDonneQuatrePhasesDansLOrdreDuMorceau()
        {
            PlanDuBoss plan = PlanDuBoss.LireFichier(CheminDuBossDEssai, Sections, AttaquesDessinees);

            Assert.That(plan.Phases.Select(p => p.Section), Is.EqualTo(Sections));
            Assert.That(plan.Phases.Select(p => p.Vie), Is.EqualTo(new[] { 250, 300, 200, 350 }));
            Assert.That(plan.Phases.Select(p => p.Cycle), Is.EqualTo(new[] { 8, 8, 4, 8 }));
            Assert.That(plan.VieTotale, Is.EqualTo(1100), "1 100 points en tout");
        }

        [Test]
        public void LeFichierDEssaiDonneLaPartitionDeChaquePhase()
        {
            PlanDuBoss plan = PlanDEssai();

            Assert.That(plan.Phases.Select(p => string.Join(" ", p.Coups)), Is.EqualTo(new[]
            {
                "frappe@3 frappe@7",
                "frappe@1 salve@3 frappe@5 onde@7",
                "salve@1 salve@3",
                "frappe@1 salve@2 frappe@3 onde@5 salve@6 frappe@7",
            }));
            foreach (PhaseDuBoss phase in plan.Phases)
            {
                Assert.That(phase.Coups.All(c => c.Temps >= 0 && c.Temps < phase.Cycle), phase.Section);
            }
        }

        [Test]
        public void LeFichierDEssaiDonneLesAttaquesEtLeRenvoi()
        {
            PlanDuBoss plan = PlanDEssai();

            Assert.That(plan.Attaques.Select(a => a.Nom), Is.EqualTo(AttaquesDessinees));
            Assert.That(plan.Attaques.Select(a => a.Annonce), Is.EqualTo(new[] { 2, 2, 4 }));
            Assert.That(plan.Attaque("onde").Annonce, Is.EqualTo(4));
            Assert.That(plan.Renvoi, Is.EqualTo(40));
            Assert.That(plan.Etourdissement, Is.EqualTo(2));
        }

        [Test]
        public void UneAttaqueQueLePlanNAPasEstUneErreur()
        {
            Assert.Throws<System.ArgumentException>(() => PlanDEssai().Attaque("griffe"));
        }

        [Test]
        public void UneAttaqueDeclareeApresLaPhaseQuiLaJoueSeLit()
        {
            PlanDuBoss plan = PlanDuBoss.Lire("phase a vie 10 cycle 4 : coup@0\nrenvoi 0\netourdissement 0\nattaque coup annonce 1\n");

            Assert.That(plan.Phases.Single().Coups.Single(), Is.EqualTo(new CoupDuBoss("coup", 0)));
            Assert.That(plan.Renvoi, Is.Zero);
            Assert.That(plan.Etourdissement, Is.Zero);
        }

        // ------------------------------- le combat, règle par règle, sur des situations posées à la main

        // Trois phases courtes : « a » frappe au temps 1 d'un cycle de 4 ; « b » frappe d'une attaque longue au temps 2
        // d'un cycle de 8, trop tôt pour que la première annonce tienne dans la phase ; « c », le final, frappe au
        // temps 0 d'un cycle de 2.
        private const string TroisPhases =
            "attaque coup annonce 2\n" +
            "attaque long annonce 4\n" +
            "renvoi 40\n" +
            "etourdissement 2\n" +
            "phase a vie 100 cycle 4 : coup@1\n" +
            "phase b vie 50 cycle 8 : long@2\n" +
            "phase c vie 30 cycle 2 : coup@0\n";

        private static CombatDuBoss Combat(string texte = TroisPhases) => new CombatDuBoss(PlanDuBoss.Lire(texte));

        private static List<EvenementDuBoss> Les(CombatDuBoss combat, SorteDEvenementDuBoss sorte) =>
            combat.Recit.Evenements.Where(e => e.Sorte == sorte).ToList();

        // Avance temps par temps de `de` à `a` compris, sur la section donnée, commencée à `debut`.
        private static void Avancer(CombatDuBoss combat, long de, long a, string section, long debut)
        {
            for (long t = de; t <= a; t++)
            {
                combat.Avancer(t, section, debut);
            }
        }

        // Vide la part en cours d'un coup de dix mille points, puis fait entendre la section demandée à la mesure suivante.
        private static long ViderPuisEntendre(CombatDuBoss combat, long temps)
        {
            combat.Blesser(temps, 10000);
            string? demandee = combat.SectionDemandee;
            if (demandee == null)
            {
                return temps;
            }
            long debut = temps + 4 - temps % 4;
            combat.Avancer(debut, demandee, debut);
            return debut;
        }

        [Test]
        public void AvantQueLaPremiereSectionSEntendeRienNeSePasse()
        {
            CombatDuBoss combat = Combat();

            combat.Avancer(10, "b", 8);
            combat.Blesser(10, 500);
            combat.Renvoyer(11);

            Assert.That(combat.Phase, Is.EqualTo(-1));
            Assert.That(combat.Recit.Evenements, Is.Empty, string.Join("\n", combat.Recit.Lignes()));
            Assert.That(combat.VieRestante, Is.EqualTo(180));
        }

        [Test]
        public void LaPhaseEntreAuPremierTempsDeLaMesureOuSaSectionCommence()
        {
            CombatDuBoss combat = Combat();

            combat.Avancer(6, "a", 4);

            EvenementDuBoss entree = Les(combat, SorteDEvenementDuBoss.PhaseEntree).Single();
            Assert.That((entree.Temps, entree.Section, entree.DebutDeLaMesure, entree.Points), Is.EqualTo((4L, "a", 4L, 100)));
            Assert.That(combat.Phase, Is.Zero);
            Assert.That(combat.VieDeLaPart, Is.EqualTo(100));
        }

        [Test]
        public void ChaqueCoupFrappeSurSonTempsDuCycleEtSAnnonceSesTempsEntiersAvant()
        {
            CombatDuBoss combat = Combat();

            Avancer(combat, 4, 40, "a", 4);

            // Le cycle part du temps 4 : le coup frappe aux temps 5, 9, 13… La frappe du temps 5 s'annoncerait au temps
            // 3, avant la phase : elle ne part pas.
            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupFrappe).Select(e => e.Temps), Is.EqualTo(Enumerable.Range(0, 8).Select(k => 9L + 4 * k)));
            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupFrappe).All(e => e.Frappe - e.DebutDeLAnnonce == 2), Is.True);
            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupAnnonce).Select(e => e.Temps), Is.EqualTo(Enumerable.Range(0, 9).Select(k => 7L + 4 * k)));
            Assert.That(combat.CoupsAnnonces.Single().Frappe, Is.EqualTo(41), "le coup annoncé au temps 39 attend sa frappe");
        }

        [Test]
        public void UneSectionQuiTourneNeRemetPasLeCycleAZero()
        {
            CombatDuBoss combat = Combat();

            Avancer(combat, 4, 37, "a", 4);
            // La section reprend à la mesure du temps 38 : le cycle compte toujours depuis le temps 4.
            Avancer(combat, 38, 46, "a", 38);

            List<long> frappes = Les(combat, SorteDEvenementDuBoss.CoupFrappe).Select(e => e.Temps).ToList();
            Assert.That(frappes, Does.Contain(41L).And.Contain(45L));
            Assert.That(frappes, Does.Not.Contain(39L).And.Not.Contain(43L));
        }

        [Test]
        public void LeCombatNeDependPasDeLaCadenceDesAppels()
        {
            CombatDuBoss tempsParTemps = Combat();
            CombatDuBoss parSauts = Combat();

            Avancer(tempsParTemps, 4, 60, "a", 4);
            for (long t = 4; t <= 60; t += 7)
            {
                parSauts.Avancer(t, "a", 4);
            }
            parSauts.Avancer(60, "a", 4);

            Assert.That(parSauts.Recit.Lignes(), Is.EqualTo(tempsParTemps.Recit.Lignes()));
        }

        [Test]
        public void PlusieursCoupsPeuventEtreAnnoncesEnMemeTemps()
        {
            CombatDuBoss combat = Combat(TroisPhases.Replace("phase a vie 100 cycle 4 : coup@1", "phase a vie 100 cycle 8 : coup@4 long@6"));

            Avancer(combat, 0, 3, "a", 0);

            Assert.That(combat.CoupsAnnonces.Select(c => (c.Attaque, c.Frappe)), Is.EquivalentTo(new[] { ("coup", 4L), ("long", 6L) }));
        }

        [Test]
        public void AucunCoupNeFrappeMoinsDAnnonceTempsApresUnChangementDePhase()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 10, "a", 0);

            long debut = ViderPuisEntendre(combat, 10);
            Avancer(combat, debut, debut + 30, "b", debut);

            // « b » frappe au temps 2 de son cycle : sa première frappe s'annoncerait 2 temps avant la phase, elle ne
            // part pas ; la suivante, au temps 10 du cycle, frappe 4 temps après une annonce tenue dans la phase.
            List<EvenementDuBoss> frappes = Les(combat, SorteDEvenementDuBoss.CoupFrappe).Where(e => e.Phase == 1).ToList();
            Assert.That(frappes.Select(e => e.Temps - debut), Is.EqualTo(new[] { 10L, 18L, 26L }));
            Assert.That(frappes.All(e => e.DebutDeLAnnonce >= debut), Is.True);
        }

        [Test]
        public void LesDegatsNeMordentQueSurLaPartEntendue()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 8, "a", 0);

            combat.Blesser(8, 30);
            combat.Blesser(8, 10000);

            List<EvenementDuBoss> degats = Les(combat, SorteDEvenementDuBoss.Degats);
            Assert.That(degats.Select(e => (e.Points, e.Reste)), Is.EqualTo(new[] { (30, 70), (70, 0) }), "un coup de trop ne déborde pas sur la part suivante");
            Assert.That(combat.VieRestante, Is.EqualTo(80));
            Assert.That(combat.Chancelle, Is.True);
        }

        [Test]
        public void LaPartVideeAbandonneSesCoupsEtDemandeLaSectionSuivanteUneSeuleFois()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 8, "a", 0);
            Assert.That(combat.CoupsAnnonces, Is.Not.Empty, "un coup est annoncé au temps 7, pour le temps 9");

            combat.Blesser(8, 10000);
            combat.Blesser(8, 10000);
            combat.Renvoyer(8);
            Avancer(combat, 9, 30, "a", 0);
            combat.Blesser(30, 50);

            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupAbandonne).Select(e => e.Frappe), Is.EqualTo(new[] { 9L }));
            Assert.That(Les(combat, SorteDEvenementDuBoss.SectionDemandee).Select(e => (e.Temps, e.Section)), Is.EqualTo(new[] { (8L, "b") }));
            Assert.That(Les(combat, SorteDEvenementDuBoss.Degats), Has.Count.EqualTo(1), "rien ne mord tant que la section suivante ne s'entend pas");
            Assert.That(Les(combat, SorteDEvenementDuBoss.Renvoi), Is.Empty, "le boss qui chancelle ne reçoit pas de renvoi");
            Assert.That(combat.Recit.Evenements.Where(e => e.Temps > 8 && e.Sorte != SorteDEvenementDuBoss.Degats), Is.Empty, "il ne lance plus rien");
            Assert.That(combat.SectionDemandee, Is.EqualTo("b"));
        }

        [Test]
        public void LeBossReprendQuandLaSectionDemandeeSEntendEtPasAvant()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 8, "a", 0);
            combat.Blesser(8, 10000);

            // « c » n'est pas la section demandée : rien ne change, aucune phase n'est sautée.
            Avancer(combat, 9, 15, "c", 9);
            Assert.That(combat.Phase, Is.Zero);
            Assert.That(combat.Chancelle, Is.True);

            Avancer(combat, 16, 20, "b", 16);
            Assert.That(combat.Phase, Is.EqualTo(1));
            Assert.That(combat.Chancelle, Is.False);
            Assert.That(combat.SectionDemandee, Is.Null);
            combat.Blesser(20, 12);
            Assert.That(combat.VieDeLaPart, Is.EqualTo(38));
        }

        [Test]
        public void SousDesCoupsDeDixMillePointsLesPhasesPassentDansLOrdreEtLeBossNeTombeQuAuFinal()
        {
            CombatDuBoss combat = Combat();
            combat.Avancer(0, "a", 0);
            long temps = 1;
            for (int phase = 0; phase < 3; phase++)
            {
                Assert.That(combat.Tombe, Is.False, $"phase {phase}");
                temps = ViderPuisEntendre(combat, temps) + 1;
                combat.Avancer(temps, combat.SectionDemandee ?? "a", temps);
            }

            Assert.That(Les(combat, SorteDEvenementDuBoss.PhaseEntree).Select(e => e.Section), Is.EqualTo(new[] { "a", "b", "c" }));
            Assert.That(Les(combat, SorteDEvenementDuBoss.SectionDemandee).Select(e => e.Section), Is.EqualTo(new[] { "b", "c" }));
            Assert.That(Les(combat, SorteDEvenementDuBoss.Tombe).Single().Phase, Is.EqualTo(2));
            Assert.That(combat.Tombe, Is.True);
            Assert.That(combat.VieRestante, Is.Zero);
        }

        [Test]
        public void AuFinalLaPartVideeLeBossTombeAussitot()
        {
            CombatDuBoss combat = Combat("attaque coup annonce 2\nrenvoi 40\netourdissement 2\nphase c vie 30 cycle 2 : coup@0\n");
            Avancer(combat, 0, 9, "c", 0);
            Assert.That(combat.CoupsAnnonces, Is.Not.Empty);

            combat.Blesser(9, 31);
            Avancer(combat, 10, 20, "c", 0);
            combat.Blesser(20, 5);

            EvenementDuBoss chute = Les(combat, SorteDEvenementDuBoss.Tombe).Single();
            Assert.That(chute.Temps, Is.EqualTo(9));
            Assert.That(Les(combat, SorteDEvenementDuBoss.SectionDemandee), Is.Empty, "le final ne demande rien");
            Assert.That(combat.CoupsAnnonces, Is.Empty);
            Assert.That(combat.Recit.Evenements.Last(), Is.SameAs(chute), "après la chute, plus rien");
        }

        [Test]
        public void SansPartVideeRienNEstDemande()
        {
            CombatDuBoss combat = Combat();

            Avancer(combat, 0, 400, "a", 0);
            combat.Blesser(400, 99);
            Avancer(combat, 401, 800, "a", 0);

            Assert.That(Les(combat, SorteDEvenementDuBoss.SectionDemandee), Is.Empty);
            Assert.That(combat.Phase, Is.Zero);
            Assert.That(combat.VieDeLaPart, Is.EqualTo(1));
        }

        [Test]
        public void UnRenvoiRetireSesPointsAbandonneSesCoupsEtLEtourdit()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 11, "a", 0);
            Assert.That(combat.CoupsAnnonces.Single().Frappe, Is.EqualTo(13), "le coup annoncé au temps 11");

            combat.Renvoyer(11);
            Avancer(combat, 12, 24, "a", 0);

            Assert.That(Les(combat, SorteDEvenementDuBoss.Degats).Single().Points, Is.EqualTo(40));
            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupAbandonne).Single().Frappe, Is.EqualTo(13));
            Assert.That(Les(combat, SorteDEvenementDuBoss.Etourdi).Single().FinDeLEtourdissement, Is.EqualTo(13));
            Assert.That(combat.FinDeLEtourdissement, Is.EqualTo(13));
            // Étourdi jusqu'au temps 13 : la prochaine annonce commence au temps 15, pour une frappe au temps 17.
            List<EvenementDuBoss> apres = Les(combat, SorteDEvenementDuBoss.CoupAnnonce).Where(e => e.Temps > 11).ToList();
            Assert.That(apres.First().Temps, Is.EqualTo(15));
            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupFrappe).Where(e => e.Temps > 11).All(e => e.Temps >= 13 + 2), Is.True);
        }

        [Test]
        public void UnEtourdissementPlusLongRetardeLaProchaineAnnonce()
        {
            CombatDuBoss combat = Combat(TroisPhases.Replace("etourdissement 2", "etourdissement 6"));
            Avancer(combat, 0, 11, "a", 0);

            combat.Renvoyer(11);
            Avancer(combat, 12, 24, "a", 0);

            // Étourdi jusqu'au temps 17 : l'annonce du temps 15 ne part pas, la suivante au temps 19.
            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupAnnonce).Where(e => e.Temps > 11).First().Temps, Is.EqualTo(19));
        }

        [Test]
        public void UnRenvoiQuiVideLaPartFaitChancelerSansEtourdir()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 11, "a", 0);
            combat.Blesser(11, 70);

            combat.Renvoyer(11);

            Assert.That(Les(combat, SorteDEvenementDuBoss.Degats).Select(e => e.Points), Is.EqualTo(new[] { 70, 30 }));
            Assert.That(Les(combat, SorteDEvenementDuBoss.Etourdi), Is.Empty);
            Assert.That(combat.Chancelle, Is.True);
            Assert.That(combat.SectionDemandee, Is.EqualTo("b"));
        }

        [Test]
        public void SuspenduLeBossAbandonneSesCoupsEtLaRepriseAnnonceLaSuivanteEnEntier()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 11, "a", 0);

            combat.Suspendre(11);
            Avancer(combat, 12, 30, "a", 0);

            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupAbandonne).Single().Frappe, Is.EqualTo(13));
            Assert.That(combat.Recit.Evenements.Where(e => e.Temps > 11), Is.Empty, "suspendu, rien ne s'annonce ni ne frappe");

            combat.Reprendre(29 + 1);
            Avancer(combat, 31, 40, "a", 0);

            EvenementDuBoss annonce = Les(combat, SorteDEvenementDuBoss.CoupAnnonce).First(e => e.Temps > 11);
            Assert.That(annonce.Temps, Is.EqualTo(31), "l'annonce commence au plus tôt au temps qui suit la reprise");
            Assert.That(annonce.Frappe, Is.EqualTo(33));
        }

        [Test]
        public void LaRepriseBorneLAnnonceAuTempsQuiLaSuit()
        {
            CombatDuBoss combat = Combat();
            Avancer(combat, 0, 2, "a", 0);
            combat.Suspendre(2);

            // Reprise au temps 3 : l'annonce du temps 3, pour une frappe au temps 5, ne part pas ; la suivante au temps 7.
            combat.Reprendre(3);
            Avancer(combat, 3, 8, "a", 0);

            Assert.That(Les(combat, SorteDEvenementDuBoss.CoupAnnonce).Select(e => e.Temps), Is.EqualTo(new[] { 7L }));
        }

        [Test]
        public void UnTempsQuiReculeEstUneErreur()
        {
            CombatDuBoss combat = Combat();
            combat.Avancer(10, "a", 8);

            Assert.Throws<System.ArgumentOutOfRangeException>(() => combat.Avancer(9, "a", 8));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => combat.Blesser(9, 1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => combat.Avancer(12, "a", 13), "une section qui commence après le temps en cours");
        }

        [Test]
        public void UneAttaqueNePorteQueSonNomEtSonAnnonce()
        {
            // Le tempo ne punit jamais : une attaque n'a aucun champ qui retirerait son effet à un geste hors du temps.
            Assert.That(typeof(AttaqueDuBoss).GetProperties().Select(p => p.Name), Is.EquivalentTo(new[] { "Nom", "Annonce", "Ligne" }));
            Assert.That(typeof(CoupDuBoss).GetProperties().Select(p => p.Name), Is.EquivalentTo(new[] { "Attaque", "Temps" }));
        }

        // ------------------------------- le banc : le morceau et le joueur simulés, l'épreuve

        private const int TempsParMesure = 4;

        private const int DeuxCentsCycles = 200;

        private static List<string> Fautes(RecitDuBoss recit) => EpreuveDuBoss.Verifier(PlanDEssai(), recit).ToList();

        // Le récit de chaque phase : ses événements, de son entrée à l'entrée de la suivante.
        private static List<EvenementDuBoss> DeLaPhase(RecitDuBoss recit, int phase) => recit.Evenements.Where(e => e.Phase == phase).ToList();

        [Test]
        public void SurDeuxCentsCyclesDeChaquePhaseChaqueFrappeEstSurSaPartitionEtLEpreuveNeTrouveAucuneFaute()
        {
            // Le renvoi ne retire rien ici, pour que deux cents cycles d'étourdissements ne vident pas la part.
            PlanDuBoss plan = PlanDuBoss.Lire(File.ReadAllText(CheminDuBossDEssai).Replace("renvoi 40", "renvoi 0"));

            RecitDuBoss recit = JoueurDuBoss.JouerLongtemps(plan, TempsParMesure, DeuxCentsCycles, 10000);

            List<string> fautes = EpreuveDuBoss.Verifier(plan, recit).ToList();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
            for (int p = 0; p < plan.Phases.Count; p++)
            {
                PhaseDuBoss phase = plan.Phases[p];
                List<EvenementDuBoss> evenements = DeLaPhase(recit, p);
                EvenementDuBoss entree = evenements.Single(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree);
                List<EvenementDuBoss> frappes = evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.CoupFrappe).ToList();
                string ou = $"phase {phase.Section}";

                Assert.That(frappes.Count, Is.GreaterThan(DeuxCentsCycles / 2 * phase.Coups.Count), ou);
                foreach (EvenementDuBoss frappe in frappes)
                {
                    long dansLeCycle = (frappe.Temps - entree.DebutDeLaMesure) % phase.Cycle;
                    Assert.That(phase.Coups.Any(c => c.Attaque == frappe.Attaque && c.Temps == dansLeCycle), $"{ou}, temps {frappe.Temps} : {frappe.Attaque} hors de sa partition");
                    Assert.That(frappe.Temps - frappe.DebutDeLAnnonce, Is.EqualTo(plan.Attaque(frappe.Attaque!).Annonce), $"{ou}, temps {frappe.Temps}");
                }
                Assert.That(evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.Etourdi), Is.GreaterThan(10), $"{ou} : des étourdissements semés");
                Assert.That(evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.Repris), Is.GreaterThan(10), $"{ou} : des reprises semées");
                Assert.That(evenements.Last(e => e.Sorte == SorteDEvenementDuBoss.CoupFrappe || e.Sorte == SorteDEvenementDuBoss.PhaseEntree).Temps - entree.Temps,
                    Is.GreaterThanOrEqualTo((DeuxCentsCycles - 1) * phase.Cycle), $"{ou} : deux cents cycles joués");
            }
        }

        [Test]
        public void LeJoueurSimuleBatLeBossDeBoutEnBoutSansFaute()
        {
            RecitDuBoss recit = JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure);

            Assert.That(Fautes(recit), Is.Empty, string.Join("\n", Fautes(recit)));
            Assert.That(recit.Evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree).Select(e => e.Section), Is.EqualTo(Sections));
            Assert.That(recit.Evenements.Last().Sorte, Is.EqualTo(SorteDEvenementDuBoss.Tombe));
            Assert.That(recit.Evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.Etourdi), Is.GreaterThan(0));
            Assert.That(recit.Evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.Repris), Is.GreaterThanOrEqualTo(4), "une pause par phase");
            Assert.That(recit.Evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.Degats).Sum(e => e.Points), Is.EqualTo(1100));
        }

        [Test]
        public void DeuxCombatsDuMemePlanSeRacontentPareil()
        {
            Assert.That(JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure).Lignes(), Is.EqualTo(JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure).Lignes()));
        }

        [Test]
        public void SousUnCoupDeDixMillePointsChaquePartSeVideSeuleEtLesQuatrePhasesPassentDansLOrdre()
        {
            RecitDuBoss recit = JoueurDuBoss.JouerLongtemps(PlanDEssai(), TempsParMesure, 2, 10000);
            List<EvenementDuBoss> evenements = recit.Evenements.ToList();

            Assert.That(Fautes(recit), Is.Empty, string.Join("\n", Fautes(recit)));
            Assert.That(evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree).Select(e => e.Section), Is.EqualTo(Sections), "aucune phase sautée");
            Assert.That(evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee).Select(e => e.Section), Is.EqualTo(new[] { "refrain", "pont", "final" }), "une demande par part vidée");
            Assert.That(evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.PartVidee), Is.EqualTo(4));
            for (int p = 0; p < 4; p++)
            {
                Assert.That(DeLaPhase(recit, p).Where(e => e.Sorte == SorteDEvenementDuBoss.Degats).Sum(e => e.Points), Is.EqualTo(PlanDEssai().Phases[p].Vie),
                    $"phase {Sections[p]} : le coup ne mord que sur sa part");
            }
            // Entre une demande et l'entrée de la phase suivante, rien ne mord ; la section s'entend au début d'une mesure
            // strictement après la demande.
            foreach (EvenementDuBoss demande in evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee))
            {
                int i = evenements.IndexOf(demande);
                int j = evenements.FindIndex(i, e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree);
                Assert.That(evenements.Skip(i).Take(j - i).Where(e => e.Sorte == SorteDEvenementDuBoss.Degats), Is.Empty, $"temps {demande.Temps}");
                Assert.That(evenements[j].Temps, Is.GreaterThan(demande.Temps));
                Assert.That(evenements[j].Temps % TempsParMesure, Is.Zero);
                Assert.That(evenements[j].Temps - demande.Temps, Is.LessThanOrEqualTo(TempsParMesure));
            }
            Assert.That(evenements.Single(e => e.Sorte == SorteDEvenementDuBoss.Tombe).Phase, Is.EqualTo(3), "le boss ne tombe qu'au final");
            Assert.That(evenements.Last().Sorte, Is.EqualTo(SorteDEvenementDuBoss.Tombe));
        }

        // ------------------------------- l'épreuve voit un récit faussé

        private static RecitDuBoss Demo() => JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure);

        // Le récit, son événement de rang `rang` remplacé par `par` (aucun : retiré).
        private static RecitDuBoss Remplacer(RecitDuBoss recit, int rang, params EvenementDuBoss[] par)
        {
            List<EvenementDuBoss> evenements = recit.Evenements.ToList();
            evenements.RemoveAt(rang);
            evenements.InsertRange(rang, par);
            return new RecitDuBoss(evenements);
        }

        private static int Rang(RecitDuBoss recit, System.Func<EvenementDuBoss, bool> quoi, int depuis = 0)
        {
            for (int i = depuis; i < recit.Evenements.Count; i++)
            {
                if (quoi(recit.Evenements[i]))
                {
                    return i;
                }
            }
            Assert.Fail("le récit de démonstration n'a pas l'événement cherché");
            return -1;
        }

        // Le premier coup frappé après le rang donné, dans la même phase.
        private static EvenementDuBoss FrappeQuiSuit(RecitDuBoss recit, int rang) =>
            recit.Evenements[Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.CoupFrappe && e.Phase == recit.Evenements[rang].Phase, rang)];

        private static void EstVu(RecitDuBoss faux, string mot)
        {
            List<string> fautes = Fautes(faux);
            Assert.That(fautes.Any(f => f.Contains(mot)), $"aucune faute ne dit « {mot} » : {string.Join(" | ", fautes)}");
        }

        [Test]
        public void LeRecitDeDemonstrationEstJuste()
        {
            Assert.That(Fautes(Demo()), Is.Empty, "un récit faussé n'est vu que si le juste passe");
        }

        [Test]
        public void UneFrappeDecaleeDUnTempsEstVue()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.CoupFrappe);
            EvenementDuBoss f = recit.Evenements[i];

            EstVu(Remplacer(recit, i, EvenementDuBoss.CoupFrappe(f.Temps + 1, f.Phase, f.Attaque!, f.DebutDeLAnnonce)), "hors de la partition");
        }

        [Test]
        public void UneAnnonceRaccourcieEstVue()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.CoupAnnonce);
            EvenementDuBoss a = recit.Evenements[i];

            EstVu(Remplacer(recit, i, EvenementDuBoss.CoupAnnonce(a.Temps + 1, a.Phase, a.Attaque!, a.Frappe)), "temps entiers");
        }

        [Test]
        public void UnCoupTropTotApresLEntreeDUnePhaseEstVu()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree && e.Phase == 1);
            EvenementDuBoss entree = recit.Evenements[i];
            EvenementDuBoss frappe = FrappeQuiSuit(recit, i);
            long tropTard = frappe.Temps - PlanDEssai().Attaque(frappe.Attaque!).Annonce + 1;

            EstVu(Remplacer(recit, i, EvenementDuBoss.PhaseEntree(tropTard, 1, entree.Section!, entree.DebutDeLaMesure, entree.Points)), "après l'entrée de la phase");
        }

        [Test]
        public void UnCoupTropTotApresUnEtourdissementEstVu()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.Etourdi);
            EvenementDuBoss etourdi = recit.Evenements[i];
            EvenementDuBoss frappe = FrappeQuiSuit(recit, i);
            long tropTard = frappe.Temps - PlanDEssai().Attaque(frappe.Attaque!).Annonce + 1;

            EstVu(Remplacer(recit, i, EvenementDuBoss.Etourdi(etourdi.Temps, etourdi.Phase, tropTard)), "après la fin de l'étourdissement");
        }

        [Test]
        public void UnCoupTropTotApresUneRepriseEstVu()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.Repris);
            EvenementDuBoss frappe = FrappeQuiSuit(recit, i);
            long tropTard = frappe.Temps - PlanDEssai().Attaque(frappe.Attaque!).Annonce + 1;

            EstVu(Remplacer(recit, i, EvenementDuBoss.Repris(tropTard, recit.Evenements[i].Phase)), "après la reprise");
        }

        [Test]
        public void UnePhaseSauteeEstVue()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree && e.Phase == 1);
            EvenementDuBoss entree = recit.Evenements[i];

            EstVu(Remplacer(recit, i, EvenementDuBoss.PhaseEntree(entree.Temps, 2, "pont", entree.DebutDeLaMesure, 200)), "sautée");
        }

        [Test]
        public void DeuxDemandesEstVu()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee);

            EstVu(Remplacer(recit, i, recit.Evenements[i], recit.Evenements[i]), "deuxième fois");
        }

        [Test]
        public void UneDemandeAbsenteEstVue()
        {
            RecitDuBoss recit = Demo();

            EstVu(Remplacer(recit, Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee)), "sans que la section ait été demandée");
        }

        [Test]
        public void UnDegatPendantQueLeBossChancelleEstVu()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee);
            EvenementDuBoss demande = recit.Evenements[i];

            EstVu(Remplacer(recit, i, demande, EvenementDuBoss.Degats(demande.Temps + 1, demande.Phase, 12, 0)), "chancelle");
        }

        [Test]
        public void UneChuteAvantLeFinalEstVue()
        {
            RecitDuBoss recit = Demo();
            int i = Rang(recit, e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee);
            EvenementDuBoss demande = recit.Evenements[i];

            EstVu(Remplacer(recit, i, demande, EvenementDuBoss.Tombe(demande.Temps, demande.Phase)), "hors du final");
        }

        [Test]
        public void UnePhaseSansAucunCoupFrappeEstVue()
        {
            // Le joueur vide chaque part dès son entrée : aucune phase n'a le temps de frapper.
            EstVu(JoueurDuBoss.JouerLongtemps(PlanDEssai(), TempsParMesure, 0, 10000), "sans aucun coup frappé");
        }

        [Test]
        public void UnRecitVideEstVu()
        {
            EstVu(new RecitDuBoss(), "vide");
        }

        // ------------------------------- la vie endurcie par une contrainte

        private static readonly int[] ViesEndurcies = { 375, 450, 300, 525 };

        private static CombatDuBoss CombatEndurci(decimal facteur) => new CombatDuBoss(PlanDEssai(), facteur);

        [Test]
        public void AvecLeFacteurUnEtDemiChaquePhasePartAvecSaVieEndurcie()
        {
            CombatDuBoss combat = CombatEndurci(1.5m);

            Assert.That(combat.FacteurDeVie, Is.EqualTo(1.5m));
            Assert.That(Enumerable.Range(0, 4).Select(combat.VieDeLaPhase), Is.EqualTo(ViesEndurcies));
            Assert.That(combat.VieRestante, Is.EqualTo(1650));
            Assert.That(combat.VieDeLaPart, Is.EqualTo(375), "la part de la première phase avant qu'elle s'entende");
        }

        [Test]
        public void SansFacteurLaVieDeChaquePhaseEstCelleDuPlan()
        {
            foreach (CombatDuBoss combat in new[] { new CombatDuBoss(PlanDEssai()), CombatEndurci(1m) })
            {
                Assert.That(combat.FacteurDeVie, Is.EqualTo(1m));
                Assert.That(Enumerable.Range(0, 4).Select(combat.VieDeLaPhase), Is.EqualTo(new[] { 250, 300, 200, 350 }));
                Assert.That(combat.VieRestante, Is.EqualTo(1100));
            }
        }

        [Test]
        public void UneVieEndurcieMonteAuPointSuperieur()
        {
            // 100 x 1,05 = 105 ; 50 x 1,05 = 52,5 monte à 53 ; 30 x 1,05 = 31,5 monte à 32.
            var combat = new CombatDuBoss(PlanDuBoss.Lire(TroisPhases), 1.05m);

            Assert.That(Enumerable.Range(0, 3).Select(combat.VieDeLaPhase), Is.EqualTo(new[] { 105, 53, 32 }));
            Assert.That(combat.VieRestante, Is.EqualTo(190));
        }

        [Test]
        public void LaVieDUnePhaseHorsDesBornesEstRefusee()
        {
            CombatDuBoss combat = CombatEndurci(1.5m);

            Assert.Throws<System.ArgumentOutOfRangeException>(() => combat.VieDeLaPhase(-1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => combat.VieDeLaPhase(4));
        }

        [Test]
        public void LaVieDeLaPhaseResteCelleDuDepartQuandLeCombatMord()
        {
            CombatDuBoss combat = CombatEndurci(1.5m);
            Avancer(combat, 0, 3, "couplet", 0);

            combat.Blesser(3, 100);

            Assert.That(combat.VieDeLaPhase(0), Is.EqualTo(375), "la vie au départ, non ce qui reste");
            Assert.That(combat.VieDeLaPart, Is.EqualTo(275));
            Assert.That(combat.VieRestante, Is.EqualTo(1550));
        }

        [Test]
        public void UnFacteurSousUnEstRefuse()
        {
            foreach (decimal facteur in new[] { 0.99m, 0.5m, 0m, -1m })
            {
                Assert.Throws<System.ArgumentOutOfRangeException>(() => new CombatDuBoss(PlanDEssai(), facteur), $"combat, facteur {facteur}");
                Assert.Throws<System.ArgumentOutOfRangeException>(() => JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure, facteur), $"joueur, facteur {facteur}");
                Assert.Throws<System.ArgumentOutOfRangeException>(() => EpreuveDuBoss.Verifier(PlanDEssai(), Demo(), facteur), $"épreuve, facteur {facteur}");
            }
            Assert.Throws<System.ArgumentNullException>(() => new CombatDuBoss(null!, 1.5m));
        }

        [Test]
        public void LeCombatEndurciSeJoueDeBoutEnBoutEtChaquePhaseEntreAvecSaVieEndurcie()
        {
            PlanDuBoss plan = PlanDEssai();

            RecitDuBoss recit = JoueurDuBoss.Jouer(plan, TempsParMesure, 1.5m);

            List<string> fautes = EpreuveDuBoss.Verifier(plan, recit, 1.5m).ToList();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
            List<EvenementDuBoss> entrees = recit.Evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree).ToList();
            Assert.That(entrees.Select(e => e.Section), Is.EqualTo(Sections));
            Assert.That(entrees.Select(e => e.Points), Is.EqualTo(ViesEndurcies));
            Assert.That(recit.Evenements.Last().Sorte, Is.EqualTo(SorteDEvenementDuBoss.Tombe));
            Assert.That(recit.Evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.Degats).Sum(e => e.Points), Is.EqualTo(1650));
            for (int p = 0; p < 4; p++)
            {
                Assert.That(DeLaPhase(recit, p).Where(e => e.Sorte == SorteDEvenementDuBoss.Degats).Sum(e => e.Points), Is.EqualTo(ViesEndurcies[p]), $"phase {Sections[p]}");
            }
        }

        [Test]
        public void LeRecitEndurciJugeAuFacteurUnEstVuFautifSurLesPointsDUnePhase()
        {
            RecitDuBoss recit = JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure, 1.5m);

            EstVu(recit, "entre avec 375 points, son plan en donne 250");
            Assert.That(EpreuveDuBoss.Verifier(PlanDEssai(), recit, 1.5m), Is.Empty);
        }

        [Test]
        public void LeRecitJusteAuFacteurUnEstVuFautifAuFacteurUnEtDemi()
        {
            List<string> fautes = EpreuveDuBoss.Verifier(PlanDEssai(), Demo(), 1.5m).ToList();

            Assert.That(fautes.Any(f => f.Contains("entre avec 250 points, son plan en donne 375")), $"aucune faute sur les points : {string.Join(" | ", fautes)}");
        }

        [Test]
        public void LeFacteurUnRedonneExactementLeRecitDAujourdHui()
        {
            RecitDuBoss sans = JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure);
            RecitDuBoss un = JoueurDuBoss.Jouer(PlanDEssai(), TempsParMesure, 1m);

            Assert.That(un.Lignes(), Is.EqualTo(sans.Lignes()));
            Assert.That(EpreuveDuBoss.Verifier(PlanDEssai(), sans, 1m), Is.EqualTo(EpreuveDuBoss.Verifier(PlanDEssai(), sans)));
            Assert.That(EpreuveDuBoss.Verifier(PlanDEssai(), un), Is.Empty);
        }

        [Test]
        public void LeRenvoiRetireToujoursSesPointsAvecLeFacteurUnEtDemi()
        {
            // Trois phases, la première à 100 points : 150 avec le facteur.
            var combat = new CombatDuBoss(PlanDuBoss.Lire(TroisPhases), 1.5m);
            Avancer(combat, 0, 11, "a", 0);

            combat.Renvoyer(11);
            Avancer(combat, 12, 24, "a", 0);

            EvenementDuBoss degats = Les(combat, SorteDEvenementDuBoss.Degats).Single();
            Assert.That(Les(combat, SorteDEvenementDuBoss.PhaseEntree).Single().Points, Is.EqualTo(150));
            Assert.That(degats.Points, Is.EqualTo(40), "le renvoi ne suit pas le facteur");
            Assert.That(degats.Reste, Is.EqualTo(110));
            Assert.That(combat.FinDeLEtourdissement, Is.EqualTo(13), "l'étourdissement ne change pas");
            Assert.That(Les(combat, SorteDEvenementDuBoss.Etourdi).Single().FinDeLEtourdissement, Is.EqualTo(13));
        }

        // ------------------------------- les règles écrites

        // Le tableau « Les chiffres du boss » de docs/REGLES.md, clé → valeur : les lignes dont la deuxième colonne est
        // une clé entre accents graves. La valeur est le nombre en tête (« 2 temps » donne 2) ou, pour une partition,
        // le texte entre accents graves.
        private static Dictionary<string, string> TableauDesChiffresDuBoss(string regles)
        {
            List<string> lignes = regles.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int section = lignes.FindIndex(l => l.TrimEnd() == "## Le boss");
            Assert.That(section, Is.GreaterThanOrEqualTo(0), "docs/REGLES.md n'a pas de section « Le boss »");
            int debut = lignes.FindIndex(section, l => l.TrimEnd() == "### Les chiffres du boss");
            Assert.That(debut, Is.GreaterThan(section), "la section « Le boss » n'a pas de « Les chiffres du boss »");
            int fin = lignes.FindIndex(debut + 1, l => l.StartsWith("#"));
            var tableau = new Dictionary<string, string>();
            foreach (string ligne in lignes.Skip(debut).Take((fin < 0 ? lignes.Count : fin) - debut))
            {
                string[] colonnes = ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (!ligne.TrimStart().StartsWith("|") || colonnes.Length < 3 || !Regex.IsMatch(colonnes[1], "^`[^`]+`$"))
                {
                    continue;
                }
                string cle = colonnes[1].Trim('`');
                Match partition = Regex.Match(colonnes[2], "^`([^`]+)`$");
                Match nombre = Regex.Match(colonnes[2], "^[0-9]+");
                Assert.That(partition.Success || nombre.Success, $"la valeur « {colonnes[2]} » de {cle} n'est ni un nombre en tête ni une partition entre accents graves");
                Assert.That(tableau.ContainsKey(cle), Is.False, $"{cle} est écrit deux fois dans le tableau");
                tableau.Add(cle, partition.Success ? partition.Groups[1].Value : nombre.Value);
            }
            return tableau;
        }

        private static string Entier(int valeur) => valeur.ToString(CultureInfo.InvariantCulture);

        [Test]
        public void LeTableauDesChiffresDuBossEstLeFichierDEssai()
        {
            PlanDuBoss plan = PlanDEssai();
            var attendu = new Dictionary<string, string>();
            foreach (AttaqueDuBoss attaque in plan.Attaques)
            {
                attendu["attaque " + attaque.Nom] = Entier(attaque.Annonce);
            }
            attendu["renvoi"] = Entier(plan.Renvoi);
            attendu["etourdissement"] = Entier(plan.Etourdissement);
            foreach (PhaseDuBoss phase in plan.Phases)
            {
                attendu[phase.Section + " vie"] = Entier(phase.Vie);
                attendu[phase.Section + " cycle"] = Entier(phase.Cycle);
                attendu[phase.Section + " coups"] = string.Join(" ", phase.Coups);
            }
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), $"docs/REGLES.md est introuvable à {chemin}");

            Dictionary<string, string> tableau = TableauDesChiffresDuBoss(File.ReadAllText(chemin));

            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau : le contrôle ne prouve rien");
            Assert.That(tableau, Is.EquivalentTo(attendu), "le tableau de docs/REGLES.md dit autre chose que coeur/boss/essai.txt");
            Assert.That(tableau.Keys.Where(k => k.EndsWith(" vie")).Select(k => k.Substring(0, k.Length - " vie".Length)),
                Is.EqualTo(plan.Phases.Select(p => p.Section)), "les phases du tableau ne sont pas dans l'ordre du fichier");
        }

        [Test]
        public void UnTableauDesChiffresDuBossQuiDitAutreChoseQueLeFichierEstVu()
        {
            const string regles =
                "## Le boss\n\n### Les chiffres du boss\n\n| réglage | clé | valeur |\n|---|---|---|\n" +
                "| annonce de la frappe | `attaque frappe` | 2 temps |\n| vie du couplet | `couplet vie` | 251 points |\n" +
                "| partition du couplet | `couplet coups` | `frappe@3 frappe@6` |\n\n### Le relevé\n\n| a | `b` | 9 |\n";

            Dictionary<string, string> tableau = TableauDesChiffresDuBoss(regles);

            Assert.That(tableau, Is.EquivalentTo(new Dictionary<string, string>
            {
                ["attaque frappe"] = "2",
                ["couplet vie"] = "251",
                ["couplet coups"] = "frappe@3 frappe@6",
            }), "le tableau s'arrête à la sous-section suivante");
            PhaseDuBoss couplet = PlanDEssai().Phases[0];
            Assert.That(tableau["couplet vie"], Is.Not.EqualTo(Entier(couplet.Vie)));
            Assert.That(tableau["couplet coups"], Is.Not.EqualTo(string.Join(" ", couplet.Coups)));
        }

        [Test]
        public void UnTableauDesChiffresDuBossVideOuIllisibleEchoue()
        {
            const string entete = "## Le boss\n\n### Les chiffres du boss\n\n| réglage | clé | valeur |\n|---|---|---|\n";

            Assert.That(TableauDesChiffresDuBoss(entete + "\n### Le relevé\n\n| a | `b` | 9 |\n"), Is.Empty, "sans ligne de tableau, le contrôle principal échoue sur ce vide");
            Assert.Throws<AssertionException>(() => TableauDesChiffresDuBoss("## La run\n\n### Les chiffres du boss\n"), "sans section « Le boss »");
            Assert.Throws<AssertionException>(() => TableauDesChiffresDuBoss("## Le boss\n\n### Le fichier de boss\n"), "sans « Les chiffres du boss »");
            Assert.Throws<AssertionException>(() => TableauDesChiffresDuBoss(entete + "| a | `renvoi` | beaucoup |\n"), "une valeur illisible");
            Assert.Throws<AssertionException>(() => TableauDesChiffresDuBoss(entete + "| a | `renvoi` | 40 points |\n| b | `renvoi` | 41 points |\n"), "une clé écrite deux fois");
        }
    }
}
