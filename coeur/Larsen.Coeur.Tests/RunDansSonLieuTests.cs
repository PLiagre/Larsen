using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Une run se joue dans un lieu : celui que l'état du départ a choisi, ou le premier du fichier. Elle tire ses salles
    /// dans les séries de ce lieu seulement, mène à son boss et le dit en tête de son récit ; le reste (bourse, prix,
    /// contraintes, butin) est commun. Dans le premier lieu, la run est celle du même fichier sans lieu. L'épreuve voit une
    /// salle ou un boss d'un autre lieu, un lieu tu ou un lieu que le fichier ne déclare pas. Les fichiers sont ceux d'essai.
    /// </summary>
    public class RunDansSonLieuTests
    {
        private const int CentGraines = 100;

        private static EtatDuJoueur DepartDans(Butin butin, string? lieu) => EtatDuJoueur.Depart(butin).ChoisirLeLieu(lieu);

        private static RecitDeRun Jouer(PlanDeRun plan, Butin butin, ulong graine, string? lieu) => JoueurDeRun.Jouer(plan, butin, graine, DepartDans(butin, lieu));

        private static HashSet<string> SallesDu(LieuDeRun lieu) => new HashSet<string>(lieu.Series.SelectMany(s => s.Salles));

        // ------------------------------- la run dans son lieu

        [Test]
        public void UneRunDeChaqueLieuNeJoueQueSesSallesEtSonBoss()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();
            Assert.That(plan.Lieux, Has.Count.EqualTo(2), "le fichier d'essai à lieux en a deux");

            foreach (LieuDeRun lieu in plan.Lieux)
            {
                HashSet<string> siennes = SallesDu(lieu);
                HashSet<string> autres = new HashSet<string>(plan.Lieux.Where(l => l != lieu).SelectMany(SallesDu));
                int jouees = 0;
                for (ulong graine = 1; graine <= CentGraines; graine++)
                {
                    string ou = $"lieu {lieu.Nom}, graine {graine}";
                    RecitDeRun recit = Jouer(plan, butin, graine, lieu.Nom);
                    Assert.That(recit.Lieu, Is.EqualTo(lieu.Nom), $"{ou} : le récit ne dit pas son lieu");
                    Assert.That(recit.Lignes()[0], Is.EqualTo($"lieu : {lieu.Nom}"), $"{ou} : le récit ne s'ouvre pas sur son lieu");
                    Assert.That(recit.Salles, Has.Count.EqualTo(lieu.NombreDeSalles), ou);
                    foreach (SalleJouee salle in recit.Salles)
                    {
                        Assert.That(siennes, Does.Contain(salle.Nom), $"{ou} : {salle.Nom} n'est pas une salle du lieu");
                        Assert.That(autres, Does.Not.Contain(salle.Nom), $"{ou} : {salle.Nom} est d'un autre lieu");
                        jouees++;
                    }
                    Assert.That(recit.Boss, Is.EqualTo(lieu.Boss), $"{ou} : la run ne mène pas au boss du lieu");
                    Assert.That(recit.BossVaincu, Is.True, $"{ou} : le joueur simulé sans chute bat toujours le boss");
                    Assert.That(recit.Haltes, Has.Count.EqualTo(lieu.Haltes), ou);
                }
                Assert.That(jouees, Is.EqualTo(CentGraines * 12), $"lieu {lieu.Nom} : douze salles par run, cent runs");
            }
        }

        [Test]
        public void LEpreuveAccepteCentRunsDeChaqueLieu()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();

            foreach (LieuDeRun lieu in plan.Lieux)
            {
                EpreuveDeLaRun epreuve = EpreuveDeLaRun.Jouer(plan, butin, 1, CentGraines, lieu.Nom);

                Assert.That(epreuve.Graines, Is.EqualTo(CentGraines));
                Assert.That(epreuve.Fautes, Is.Empty, $"lieu {lieu.Nom} :\n" + string.Join("\n", epreuve.Fautes.Take(10)));
                Assert.That(epreuve.Accepte, Is.True);
            }
        }

        [Test]
        public void LaRunDeLaFonderieEstCelleDeLEssaiALaLigneDuLieuPres()
        {
            PlanDeRun lieux = RunsDEssai.PlanALieux();
            PlanDeRun essai = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();

            for (ulong graine = 1; graine <= CentGraines; graine++)
            {
                IReadOnlyList<string> attendu = JoueurDeRun.Jouer(essai, butin, graine).Lignes();
                IReadOnlyList<string> choisie = Jouer(lieux, butin, graine, "fonderie").Lignes();
                IReadOnlyList<string> parDefaut = JoueurDeRun.Jouer(lieux, butin, graine).Lignes();

                Assert.That(choisie[0], Is.EqualTo("lieu : fonderie"), $"graine {graine}");
                Assert.That(choisie.Skip(1), Is.EqualTo(attendu), $"graine {graine} : la fonderie ne joue pas la run de l'essai");
                Assert.That(parDefaut, Is.EqualTo(choisie), $"graine {graine} : sans lieu choisi, la run part dans le premier lieu");
                Assert.That(attendu.Any(l => l.StartsWith("lieu")), Is.False, $"graine {graine} : un récit sans lieu ne dit aucun lieu");
            }
        }

        [Test]
        public void LaMemeGraineEtLeMemeLieuRedonnentLaMemeRun()
        {
            Butin butin = RunsDEssai.Butin();
            int differentes = 0;
            for (ulong graine = 1; graine <= 20; graine++)
            {
                IReadOnlyList<string> premiere = Jouer(RunsDEssai.PlanALieux(), butin, graine, "orgues").Lignes();
                IReadOnlyList<string> seconde = Jouer(RunsDEssai.PlanALieux(), RunsDEssai.Butin(), graine, "orgues").Lignes();
                IReadOnlyList<string> fonderie = Jouer(RunsDEssai.PlanALieux(), butin, graine, "fonderie").Lignes();

                Assert.That(seconde, Is.EqualTo(premiere), $"graine {graine} : la même graine dans le même lieu raconte une autre run");
                differentes += fonderie.SequenceEqual(premiere) ? 0 : 1;
            }
            Assert.That(differentes, Is.EqualTo(20), "un autre lieu, à la même graine, raconte la même run");
        }

        [Test]
        public void LeLieuNeChangePasEnCoursDeRun()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();
            var run = new Run(plan, butin, 3, DepartDans(butin, "orgues"));
            LieuDeRun auDepart = run.Lieu;

            new JoueurDeRun(~3UL).Jouer(run);

            Assert.That(auDepart.Nom, Is.EqualTo("orgues"));
            Assert.That(run.Lieu, Is.SameAs(auDepart));
            Assert.That(run.SallesTirees.SelectMany(s => s), Is.SubsetOf(SallesDu(auDepart)));
        }

        // ------------------------------- l'état que laisse une run

        [Test]
        public void LEtatSuivantGardeLeLieuEtUneVictoireDansLesOrguesCompte()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();

            Run premiere = RunsDEssai.Jouer(plan, butin, 1, DepartDans(butin, "orgues"));
            Assert.That(premiere.Recit.BossVaincu, Is.True);
            Assert.That(premiere.Recit.Boss, Is.EqualTo("sonneur"));
            Assert.That(premiere.EtatSuivant.Lieu, Is.EqualTo("orgues"), "le lieu choisi reste choisi");
            Assert.That(premiere.EtatSuivant.Victoires, Is.EqualTo(1), "le sonneur vaincu compte une victoire");

            // La contrainte prise vaut dans l'autre lieu, et la victoire d'orgues compte pour la fonderie.
            EtatDuJoueur vers = premiere.EtatSuivant.Prendre(new[] { "coups-lourds" }).ChoisirLeLieu("fonderie");
            Run seconde = RunsDEssai.Jouer(plan, butin, 2, vers);
            Assert.That(seconde.Lieu.Nom, Is.EqualTo("fonderie"));
            Assert.That(seconde.Contraintes.Select(c => c.Nom), Is.EqualTo(new[] { "coups-lourds" }));
            Assert.That(seconde.Recit.Contraintes, Is.EqualTo(new[] { "coups-lourds" }));
            Assert.That(seconde.Recit.VictoiresAuDepart, Is.EqualTo(1));
            Assert.That(seconde.EtatSuivant.Victoires, Is.EqualTo(2));
            Assert.That(seconde.EtatSuivant.Contraintes, Is.EqualTo(new[] { "coups-lourds" }));
            Assert.That(seconde.EtatSuivant.Lieu, Is.EqualTo("fonderie"));
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, seconde.Recit), Is.Empty);
        }

        [Test]
        public void LaMortGardeAussiLeLieu()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();
            var run = new Run(plan, butin, 1, DepartDans(butin, "orgues"));

            run.Mourir();

            Assert.That(run.EtatSuivant.Lieu, Is.EqualTo("orgues"));
            Assert.That(run.EtatSuivant.Victoires, Is.EqualTo(0));
            Assert.That(run.Recit.Lignes()[0], Is.EqualTo("lieu : orgues"));
        }

        [Test]
        public void UnLieuQueLePlanNeDeclarePasEstRefuseAuDepart()
        {
            Butin butin = RunsDEssai.Butin();

            ArgumentException inconnu = Assert.Throws<ArgumentException>(() => new Run(RunsDEssai.PlanALieux(), butin, 1, DepartDans(butin, "cathedrale")))!;
            Assert.That(inconnu.Message, Does.Contain("cathedrale"));
            Assert.Throws<ArgumentException>(() => new Run(RunsDEssai.Plan(), butin, 1, DepartDans(butin, "fonderie")), "un fichier sans lieu n'en déclare aucun");
            Assert.Throws<ArgumentException>(() => EpreuveDeLaRun.Jouer(RunsDEssai.PlanALieux(), butin, 1, 1, "cathedrale"));
        }

        // ------------------------------- l'épreuve voit un récit faussé

        // Le récit de la fonderie à la graine 1, que l'épreuve trouve juste avant qu'un test le fausse.
        private static (PlanDeRun plan, Butin butin, RecitDeRun recit) RecitJusteDeLaFonderie()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();
            RecitDeRun recit = Jouer(plan, butin, 1, "fonderie");
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, "le récit de départ est déjà fautif");
            return (plan, butin, recit);
        }

        private static void Voit(IReadOnlyList<string> fautes, params string[] mots)
        {
            Assert.That(fautes.Any(f => mots.All(f.Contains)), Is.True,
                $"aucune faute ne dit « {string.Join(" », « ", mots)} » :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UneSalleDesOrguesDansUneRunDeLaFonderieEstVue()
        {
            (PlanDeRun plan, Butin butin, RecitDeRun recit) = RecitJusteDeLaFonderie();
            string orgue = plan.Lieux[1].Series[0].Salles[0];
            List<SalleJouee> salles = recit.Salles.ToList();
            salles[0] = RunsDEssai.Renommee(salles[0], orgue);

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, RunsDEssai.Copie(recit, salles: salles));

            Voit(fautes, $"({orgue})", "du lieu « orgues »", "« fonderie »");
        }

        [Test]
        public void LeBossDesOrguesDansUneRunDeLaFonderieEstVu()
        {
            (PlanDeRun plan, Butin butin, RecitDeRun recit) = RecitJusteDeLaFonderie();

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, RunsDEssai.Copie(recit, boss: "sonneur"));

            Voit(fautes, "« sonneur »", "du lieu « orgues »");
        }

        [Test]
        public void UneRunDesOrguesQuiSeDitDeLaFonderieEstVue()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();
            RecitDeRun orgues = Jouer(plan, butin, 1, "orgues");
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, orgues), Is.Empty);

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, RunsDEssai.Copie(orgues, lieu: "fonderie"));

            Voit(fautes, "du lieu « orgues »", "« fonderie »");
            Voit(fautes, "« sonneur »");
        }

        [Test]
        public void UnRecitQuiTaitSonLieuEstVu()
        {
            (PlanDeRun plan, Butin butin, RecitDeRun recit) = RecitJusteDeLaFonderie();

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, RunsDEssai.Copie(recit, sansLieu: true));

            Voit(fautes, "ne dit pas son lieu", "fonderie", "orgues");
        }

        [Test]
        public void UnLieuQueLeFichierNeDeclarePasEstVu()
        {
            (PlanDeRun plan, Butin butin, RecitDeRun recit) = RecitJusteDeLaFonderie();

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, RunsDEssai.Copie(recit, lieu: "cathedrale"));

            Voit(fautes, "« cathedrale »", "ne déclare pas");
        }

        [Test]
        public void UnLieuDansLeRecitDUnFichierSansLieuEstVu()
        {
            PlanDeRun essai = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            RecitDeRun recit = JoueurDeRun.Jouer(essai, butin, 1);
            Assert.That(recit.Lieu, Is.Null, "un fichier sans lieu ne nomme pas le lieu de sa run");
            Assert.That(EpreuveDeLaRun.Verifier(essai, butin, recit), Is.Empty);

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(essai, butin, RunsDEssai.Copie(recit, lieu: "fonderie"));

            Voit(fautes, "« fonderie »", "aucun lieu");
        }
    }
}
