using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Une suite de runs sur un fichier à lieux : le joueur simulé change de lieu à chaque run, à tour de rôle dans l'ordre
    /// du fichier, et ses victoires, ses contraintes, son répertoire et son objet gardé le suivent d'un lieu à l'autre. Une
    /// suite où un lieu n'a porté aucune run ne prouve rien et échoue. Un fichier sans lieu joue la suite d'avant.
    /// </summary>
    public class SuiteDeRunsLieuxTests
    {
        private const int Graines = 20;

        private static SuiteDeRuns Suite(ulong graine, int runs = SuiteDeRuns.RunsParDefaut) =>
            SuiteDeRuns.Jouer(RunsDEssai.PlanALieux(), RunsDEssai.Butin(), graine, runs, SuiteDeRuns.ChuteParDefaut);

        [Test]
        public void DixRunsAlternentFonderieEtOrguesEtSontAcceptees()
        {
            for (ulong graine = 1; graine <= Graines; graine++)
            {
                SuiteDeRuns suite = Suite(graine);

                Assert.That(suite.Fautes, Is.Empty, $"graine {graine} :\n" + string.Join("\n", suite.Fautes.Take(10)));
                Assert.That(suite.Accepte, Is.True);
                Assert.That(suite.Runs, Has.Count.EqualTo(10));
                for (int k = 0; k < suite.Runs.Count; k++)
                {
                    Assert.That(suite.Runs[k].Recit.Lieu, Is.EqualTo(k % 2 == 0 ? "fonderie" : "orgues"), $"graine {graine}, run {k + 1}");
                }
                Assert.That(suite.RunsDuLieu("fonderie"), Is.EqualTo(5), $"graine {graine}");
                Assert.That(suite.RunsDuLieu("orgues"), Is.EqualTo(5), $"graine {graine}");
                Assert.That(suite.RunsDuLieu(null), Is.EqualTo(0), $"graine {graine} : une run ne dit pas son lieu");
                Assert.That(suite.EtatFinal.Lieu, Is.EqualTo("orgues"), $"graine {graine} : l'état final garde le lieu de la dernière run");
            }
        }

        [Test]
        public void LesVictoiresEtLesContraintesSuiventDUnLieuALAutre()
        {
            var vaincusParLieu = new Dictionary<string, int> { ["fonderie"] = 0, ["orgues"] = 0 };
            int contraintesPassees = 0;
            for (ulong graine = 1; graine <= Graines; graine++)
            {
                SuiteDeRuns suite = Suite(graine);
                for (int k = 1; k < suite.Runs.Count; k++)
                {
                    RecitDeRun avant = suite.Runs[k - 1].Recit;
                    RecitDeRun recit = suite.Runs[k].Recit;
                    string ou = $"graine {graine}, run {k + 1}";
                    Assert.That(recit.Lieu, Is.Not.EqualTo(avant.Lieu), $"{ou} : le lieu ne change pas");
                    Assert.That(recit.VictoiresAuDepart, Is.EqualTo(avant.VictoiresAuDepart + (avant.BossVaincu ? 1 : 0)),
                        $"{ou} : les victoires ne montent pas d'une par boss vaincu, quel que soit le lieu");
                    Assert.That(avant.Contraintes, Is.SubsetOf(recit.Contraintes), $"{ou} : une contrainte prise ne suit pas");
                    contraintesPassees += avant.Contraintes.Count > 0 ? 1 : 0;
                }
                foreach (RunDeLaSuite run in suite.Runs.Where(r => r.Recit.BossVaincu))
                {
                    vaincusParLieu[run.Recit.Lieu!]++;
                }
            }
            Assert.That(vaincusParLieu["fonderie"], Is.GreaterThan(0), "aucun boss de la fonderie vaincu : le contrôle ne prouve rien");
            Assert.That(vaincusParLieu["orgues"], Is.GreaterThan(0), "aucun boss des orgues vaincu : le contrôle ne prouve rien");
            Assert.That(contraintesPassees, Is.GreaterThan(0), "aucune contrainte n'a changé de lieu : le contrôle ne prouve rien");
        }

        [Test]
        public void UneSuiteDUneSeuleRunEchoueEnNommantLesOrgues()
        {
            SuiteDeRuns suite = Suite(1, 1);

            Assert.That(suite.Accepte, Is.False);
            Assert.That(suite.Fautes, Has.Some.Contain("« orgues »").And.Contain("aucune run"));
            Assert.That(suite.Fautes, Has.None.Contain("« fonderie »"), "la fonderie a porté la seule run");
        }

        [Test]
        public void UneSuiteJoueeToujoursDansLaFonderieEchoueEnNommantLesOrgues()
        {
            PlanDeRun plan = RunsDEssai.PlanALieux();
            Butin butin = RunsDEssai.Butin();
            // Une suite honnête en tout, sauf qu'elle ne quitte jamais le premier lieu.
            var graines = new GenerateurAGraine(1);
            EtatDuJoueur etat = EtatDuJoueur.Depart(butin);
            var runs = new List<RunDeLaSuite>();
            for (int i = 1; i <= 10; i++)
            {
                ulong graine = graines.Suivant();
                var run = new Run(plan, butin, graine, etat);
                new JoueurDeRun(~graine, SuiteDeRuns.ChuteParDefaut).Jouer(run);
                runs.Add(new RunDeLaSuite(i, graine, run.Recit));
                etat = run.EtatSuivant;
            }
            Assert.That(runs.Select(r => r.Recit.Lieu), Has.All.EqualTo("fonderie"));

            IReadOnlyList<string> fautes = SuiteDeRuns.Verifier(plan, butin, runs);

            Assert.That(fautes, Is.EqualTo(new[] { "le lieu « orgues » n'a porté aucune run : la suite ne prouve rien" }));
        }

        [Test]
        public void UneSuiteSurUnFichierSansLieuNeNommeAucunLieu()
        {
            SuiteDeRuns suite = SuiteDeRuns.Jouer(RunsDEssai.Plan(), RunsDEssai.Butin(), 1, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);

            Assert.That(suite.Accepte, Is.True, string.Join("\n", suite.Fautes));
            Assert.That(suite.RunsDuLieu(null), Is.EqualTo(10));
            Assert.That(suite.EtatFinal.Lieu, Is.Null);
            Assert.That(suite.Runs.SelectMany(r => r.Recit.Lignes()).Any(l => l.StartsWith("lieu")), Is.False, "un récit sans lieu ne dit aucun lieu");
        }
    }
}
