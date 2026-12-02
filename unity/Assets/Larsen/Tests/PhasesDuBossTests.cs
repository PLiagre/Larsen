using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Les phases du boss en scène, sur une horloge audio qui avance par tampons entiers :
    //   - une part vidée demande la section suivante au morceau, une seule fois, quels que soient les coups suivants ;
    //   - la phase change à la première image dont l'échantillon atteint celui où le plan des sections fait entendre la
    //     section, et le premier échantillon de la mesure où le cœur fait entrer la phase lui est égal, à 0 échantillon
    //     d'écart ; un coup du héros porté à l'image même du changement, avant que le boss n'ait joué la sienne, mord déjà
    //     sur la part de la nouvelle phase ;
    //   - sous des coups qui vident chaque part, aucune phase n'est sautée et le boss ne tombe qu'au final ;
    //   - un combat joué en scène, pause comprise, se raconte sans faute pour l'épreuve du cœur ; tombé, le boss efface ses
    //     zones et disparaît, et la durée du combat ne compte pas la pause ;
    //   - la remise retire le boss et revient au morceau des salles.
    public class PhasesDuBossTests : BossEnSceneEnEssai
    {
        int Demandes => Combat.Recit.Evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee);

        [Test]
        public void UnePartVideeDemandeLaSectionSuivanteUneSeuleFois()
        {
            Monter();
            Entrer();
            AttendreLaPremierePhase();
            Assert.That(horloge.PlanDesSections.Changements, Is.Empty, "une section est demandée avant que la part soit vidée");
            ViderLaPart();
            Assert.That(Combat.Chancelle, Is.True);
            Assert.That(horloge.PlanDesSections.SectionVoulue, Is.EqualTo(1), "la part vidée ne demande pas la section suivante");
            Assert.That(horloge.PlanDesSections.Changements, Has.Count.EqualTo(1));
            for (int i = 0; i < 5; i++)
            {
                ViderLaPart();
                Image(ProchaineImage);
            }
            Assert.That(Demandes, Is.EqualTo(1), "la section suivante est demandée plus d'une fois");
            Assert.That(horloge.PlanDesSections.Changements, Has.Count.EqualTo(1), "le morceau reçoit plus d'une demande");
        }

        [TestCase(48000, 256)]
        [TestCase(44100, 512)]
        [TestCase(48000, 1024)]
        public void LaPhaseChangeALEchantillonOuLaSectionSEntend(int frequence, int tampon)
        {
            Monter(frequence, tampon);
            Entrer();
            AttendreLaPremierePhase();
            for (int phase = 0; phase + 1 < Plan.Phases.Count; phase++)
            {
                JouerPendant(0.37 * (phase + 1));
                ViderLaPart();
                var changement = horloge.PlanDesSections.Changements.Last();
                Assert.That(changement.Section, Is.EqualTo(phase + 1));
                bool vu = false;
                for (int i = 0; i < 2000 && !vu; i++)
                {
                    Image(ProchaineImage);
                    if (Echantillons < changement.Echantillon)
                        Assert.That(Combat.Phase, Is.EqualTo(phase), "la phase change avant que sa section s'entende, à l'échantillon " + Echantillons);
                    else
                    {
                        Assert.That(Combat.Phase, Is.EqualTo(phase + 1), "la première image qui entend la section ne change pas la phase");
                        vu = true;
                    }
                }
                Assert.That(vu, Is.True, "la section demandée ne s'entend jamais");
                var entree = Combat.Recit.Evenements.Last(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree);
                Assert.That(entree.Phase, Is.EqualTo(phase + 1));
                Assert.That(entree.DebutDeLaMesure % morceauDuBoss.tempsParMesure, Is.EqualTo(0), "la phase n'entre pas sur un début de mesure");
                long premier = horloge.PlanDesSections.PremierEchantillonDeLaMesure(entree.DebutDeLaMesure / morceauDuBoss.tempsParMesure);
                Assert.That(premier - changement.Echantillon, Is.EqualTo(0), "la phase entre à une autre mesure que celle où sa section s'entend");
            }
        }

        // Le héros frappe à l'image même où la section s'entend, avant que le boss ne joue la sienne : le cœur voit d'abord la
        // nouvelle section, et le coup mord sur la part de la nouvelle phase.
        [Test]
        public void UnCoupALImageDuChangementMordSurLaNouvellePart()
        {
            Monter();
            Entrer();
            AttendreLaPremierePhase();
            ViderLaPart();
            long changement = horloge.PlanDesSections.Changements.Last().Echantillon;
            // On s'arrête à moins d'une image du changement, sans l'avoir passé.
            long fenetre = (long)(PlusGrandeImage * Frequence) + source.Tampon + source.Tampon;
            JouerJusqua(() => Echantillons + fenetre >= changement, 10, "le changement n'approche pas");
            Assert.That(Echantillons, Is.LessThan(changement), "le changement est déjà passé : le test ne prouve rien");
            Assert.That(Combat.Phase, Is.EqualTo(0));
            // L'horloge audio passe le changement ; le héros frappe avant toute image du boss.
            source.Poser(horloge.Depart + (double)changement / Frequence);
            const int coup = 10;
            boss.Corps.Encaisser(reglages, coup, true);
            Assert.That(Combat.Phase, Is.EqualTo(1), "le coup du héros fait avancer le cœur sans qu'il voie la nouvelle section");
            Assert.That(Combat.VieDeLaPart, Is.EqualTo(Plan.Phases[1].Vie - coup), "le coup ne mord pas sur la part de la nouvelle phase");
        }

        [Test]
        public void AucunePhaseNEstSauteeEtLeBossNeTombeQuAuFinal()
        {
            Monter();
            Entrer();
            AttendreLaPremierePhase();
            var phases = new List<int>();
            bool vaincu = false;
            boss.EstVaincu += () => vaincu = true;
            for (int i = 0; i < 20000 && !boss.Vaincu; i++)
            {
                if (!Combat.Chancelle && Combat.Phase >= 0) ViderLaPart();
                Assert.That(Combat.Tombe, Is.EqualTo(Combat.Phase == Plan.Phases.Count - 1 && Combat.VieDeLaPart == 0), "le boss tombe hors du final");
                Image(ProchaineImage);
                if (phases.Count == 0 || phases.Last() != Combat.Phase) phases.Add(Combat.Phase);
            }
            Assert.That(boss.Vaincu, Is.True, "le boss ne tombe pas");
            Assert.That(vaincu, Is.True, "la chute n'est pas annoncée");
            Assert.That(phases, Is.EqualTo(Enumerable.Range(0, Plan.Phases.Count)), "une phase est sautée ou rejouée");
            Assert.That(Combat.Recit.Evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree).Select(e => e.Section),
                Is.EqualTo(Plan.Phases.Select(p => p.Section)), "les phases n'entrent pas dans l'ordre du fichier");
            Assert.That(Demandes, Is.EqualTo(Plan.Phases.Count - 1), "une part vidée ne demande pas sa section, ou la demande deux fois");
        }

        // Un combat joué en scène : trois coups frappés dans chaque phase, une pause au milieu du couplet, puis la part vidée.
        [Test]
        public void UnCombatJoueEnSceneSeRaconteSansFauteEtLeBossTombe()
        {
            Monter();
            Entrer();
            AttendreLaPremierePhase();
            double pause = 0;
            for (int phase = 0; phase < Plan.Phases.Count; phase++)
            {
                int p = phase;
                int FrappesDeLaPhase() => Combat.Recit.Evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.CoupFrappe && e.Phase == p);
                JouerJusqua(() => FrappesDeLaPhase() >= 3, 60, "la phase " + Plan.Phases[phase].Section + " ne frappe pas");
                if (phase == 0)
                {
                    controle.SuspendreLeCombat(true);
                    Image(ProchaineImage);
                    Assert.That(boss.Zones, Is.Empty, "la pause garde les zones du boss");
                    Assert.That(Combat.Suspendu, Is.True, "la pause ne suspend pas le combat du boss");
                    long avant = boss.EchantillonsDuCombat;
                    double debut = Instant;
                    JouerPendant(3);
                    pause = Instant - debut;
                    Assert.That(boss.EchantillonsDuCombat, Is.EqualTo(avant), "la pause compte dans la durée du combat");
                    Assert.That(Combat.CoupsAnnonces, Is.Empty, "le boss annonce pendant la pause");
                    controle.SuspendreLeCombat(false);
                    JouerJusqua(() => FrappesDeLaPhase() >= 5, 60, "le boss ne frappe plus après la pause");
                }
                // Juste après un début de mesure : la section suivante ne s'entendra pas avant deux temps au moins.
                JouerJusqua(() => Temps % morceauDuBoss.tempsParMesure == 1, 5, "aucune mesure ne commence");
                ViderLaPart();
                if (phase + 1 < Plan.Phases.Count)
                {
                    Image(ProchaineImage);
                    Assert.That(boss.Zones, Is.Empty, "le boss qui chancelle garde ses zones");
                    JouerPendant(0.3);
                    Assert.That(Combat.Phase, Is.EqualTo(p), "la phase suivante arrive avant que le chancellement se voie");
                    Assert.That(boss.Inclinaison, Is.EqualTo(boss.Reglages.inclinaisonDuChancellement).Within(1e-3f), "le boss qui chancelle ne penche pas de l'angle de ses réglages");
                    JouerJusqua(() => Combat.Phase == p + 1, 10, "la phase suivante n'arrive pas");
                    Assert.That(boss.Inclinaison, Is.EqualTo(0f), "le boss penche encore dans la phase suivante");
                }
            }
            Assert.That(boss.Vaincu, Is.True, "la dernière part vidée ne fait pas tomber le boss");
            Assert.That(boss.Zones, Is.Empty, "le boss tombé garde ses zones");
            Assert.That(boss.Corps.Visible, Is.False, "le boss tombé se voit encore");
            Assert.That(boss.Corps.Touchable, Is.False, "le boss tombé se touche encore");
            var fautes = EpreuveDuBoss.Verifier(Plan, Combat.Recit);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            double joue = horloge.EchantillonsJoues / (double)Frequence;
            Assert.That(boss.DureeDuCombat, Is.GreaterThan(0).And.LessThanOrEqualTo(joue - pause + 0.1), "la durée du combat compte la pause");
            long fige = boss.EchantillonsDuCombat;
            JouerPendant(1);
            Assert.That(boss.EchantillonsDuCombat, Is.EqualTo(fige), "la durée court encore après la chute");
        }

        [Test]
        public void LaRemiseRetireLeBossEtRevientAuMorceauDesSalles()
        {
            Monter();
            Entrer();
            AttendreLaPremierePhase();
            JouerJusqua(() => boss.Zones.Count > 0, 20, "aucune zone n'est posée");
            var corps = boss.Corps;
            int numero = horloge.NumeroDuMorceau;
            boss.Remettre();
            salle.Remettre();
            Assert.That(corps == null, Is.True, "le corps du boss reste dans la scène");
            Assert.That(boss.Combat, Is.Null);
            Assert.That(boss.Zones, Is.Empty);
            Assert.That(horloge.ReglagesEnSections, Is.Null, "le morceau du boss joue encore");
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1), "le jeu ne revient pas au morceau des salles");
            Image(ProchaineImage);
            Assert.That(boss.RenduDuCercle.enabled, Is.True, "le cercle du boss ne revient pas");
            Assert.That(salle.Cercle.enabled, Is.True, "le cercle de départ ne revient pas");
        }
    }
}
