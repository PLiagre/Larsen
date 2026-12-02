using System.IO;
using System.Linq;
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
    }
}
