using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// La run : sur mille graines, chaque run du fichier d'essai joue ses séries et ses haltes sans jamais deux fois
    /// la même salle ; deux portes ne promettent jamais la même récompense ; ce qu'une porte promet est toujours
    /// donné ; la bourse suit les gains, les achats et les reprises. L'épreuve qui le juge voit un récit faussé, et
    /// n'accepte jamais un échantillon de zéro graine. Les chiffres viennent des fichiers d'essai.
    /// </summary>
    public class RunTests
    {
        private const int MilleGraines = 1000;

        private static PlanDeRun PlanDEssai() => PlanDeRun.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "runs", "essai.txt"));

        private static Butin ButinDEssai() => Butin.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt"));

        // Le boss du fichier d'essai.
        private const string BossDEssai = "hurleur-de-fonte";

        // Le fichier d'essai sans sa ligne `boss`, s'il en a une : ses séries, ses gains et ses prix.
        private static string TexteSansBoss() =>
            string.Join("\n", File.ReadAllLines(Path.Combine(DossierDuCoeur.Racine(), "runs", "essai.txt"))
                .Where(l => !Regex.IsMatch(l, @"^\s*" + PlanDeRun.CleBoss + @"(\s|#|$)")));

        private static PlanDeRun PlanSansBoss() => PlanDeRun.Lire(TexteSansBoss());

        // ------------------------------- les mille graines

        [Test]
        public void SurMilleGrainesLEpreuveNeTrouveAucuneFaute()
        {
            EpreuveDeLaRun epreuve = EpreuveDeLaRun.Jouer(PlanDEssai(), ButinDEssai(), 1, MilleGraines);

            Assert.That(epreuve.Graines, Is.EqualTo(MilleGraines));
            Assert.That(epreuve.Fautes, Is.Empty, string.Join("\n", epreuve.Fautes.Take(20)));
            Assert.That(epreuve.Accepte, Is.True);
        }

        // Le récit d'une run qui a battu son boss passe, dans cet ordre, sa dernière salle, la halte qui suit la dernière
        // série, la porte du boss, le boss, sa défaite et la fin ; la ligne de ce que la run garde, quand elle garde un
        // objet, vient après la fin et la clôt.
        private static void VerifierLOrdreDuBoss(RecitDeRun recit, PlanDeRun plan, string ou)
        {
            List<string> lignes = recit.Lignes().ToList();
            if (recit.Gardes.Count > 0)
            {
                Assert.That(lignes[lignes.Count - 1], Is.EqualTo("gardé pour la run suivante : " + string.Join(", ", recit.Gardes.Select(o => o.Nom))), ou);
                lignes.RemoveAt(lignes.Count - 1);
            }
            var ordre = new[]
            {
                lignes.FindLastIndex(l => l.StartsWith("  salle ")),
                lignes.IndexOf($"halte après la série {plan.Series.Count.ToString(CultureInfo.InvariantCulture)}"),
                lignes.IndexOf("  portes : [1] vers le boss  → prise : 1"),
                lignes.IndexOf("boss : " + plan.Boss),
                lignes.IndexOf("boss : vaincu"),
                lignes.Count - 1,
            };
            string recitEcrit = $"{ou} :\n{string.Join("\n", lignes)}";
            Assert.That(ordre, Is.All.GreaterThanOrEqualTo(0), recitEcrit);
            Assert.That(ordre, Is.Ordered.Ascending.And.Unique, recitEcrit);
            Assert.That(lignes[lignes.Count - 1], Does.StartWith("fin : la run est finie"), recitEcrit);
        }

        // Rouge d'abord : sur mille graines, chaque run du fichier d'essai, qui a un boss, passe dans cet ordre sa
        // dernière série, une halte, la porte du boss, le boss et la fin, sans qu'aucune autre porte mène au boss, et
        // l'épreuve n'y trouve aucune faute. Un échantillon sans run à boss ne prouve rien.
        [Test]
        public void SurMilleGrainesChaqueRunABossPasseSaDerniereSerieUneHalteLaPorteBossLeBossEtLaFin()
        {
            PlanDeRun plan = PlanDEssai();
            Butin butin = ButinDEssai();
            Assert.That(plan.Boss, Is.Not.Null, "le fichier d'essai n'a pas de boss : le test ne prouve rien");
            int runsABoss = 0;

            for (ulong graine = 1; graine <= MilleGraines; graine++)
            {
                RecitDeRun recit = JoueurDeRun.Jouer(plan, butin, graine);
                string ou = $"graine {graine}";

                Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, ou);
                Assert.That(recit.Fin, Is.EqualTo(FinDeRun.Finie), ou);
                Assert.That(recit.Boss, Is.EqualTo(plan.Boss), $"{ou} : la run finit sans passer le boss");
                Assert.That(recit.Salles, Has.Count.EqualTo(plan.NombreDeSalles), ou);
                Assert.That(recit.Haltes.Select(h => h.ApresSerie), Is.EqualTo(Enumerable.Range(0, plan.Series.Count)), $"{ou} : la dernière série ne mène pas à une halte");
                HalteJouee derniere = recit.Haltes[recit.Haltes.Count - 1];
                Assert.That(derniere.Portes, Is.EqualTo(new[] { PorteDeRun.VersLeBoss }), $"{ou} : la dernière halte n'ouvre pas la seule porte du boss");
                Assert.That(derniere.Etal, Is.Not.Empty, $"{ou} : la halte d'avant le boss n'a pas d'étal");
                IEnumerable<PorteDeRun> ailleurs = recit.Salles.SelectMany(s => s.Portes).Concat(recit.Haltes.Take(recit.Haltes.Count - 1).SelectMany(h => h.Portes));
                Assert.That(ailleurs.Select(p => p.Destination), Does.Not.Contain(DestinationDePorte.Boss), $"{ou} : une porte mène au boss avant la dernière halte");
                VerifierLOrdreDuBoss(recit, plan, ou);
                runsABoss++;
            }
            Assert.That(runsABoss, Is.EqualTo(MilleGraines), "aucune run à boss jouée");
        }

        // Les mêmes règles comptées ici, à côté de l'épreuve : une épreuve qui ne dirait rien ne suffit pas à passer.
        [Test]
        public void SurMilleGrainesChaqueRunJoueSesSeriesSesHaltesEtTientSesPortes()
        {
            PlanDeRun plan = PlanDEssai();
            Butin butin = ButinDEssai();
            int portesCuivre = 0, achats = 0, reprises = 0, laisses = 0, objetsPromis = 0;

            for (ulong graine = 1; graine <= MilleGraines; graine++)
            {
                RecitDeRun recit = JoueurDeRun.Jouer(plan, butin, graine);
                string ou = $"graine {graine}";

                Assert.That(recit.Fin, Is.EqualTo(FinDeRun.Finie), ou);
                Assert.That(recit.Salles, Has.Count.EqualTo(plan.NombreDeSalles), ou);
                for (int s = 0; s < plan.Series.Count; s++)
                {
                    List<SalleJouee> serie = recit.Salles.Where(x => x.Serie == s).ToList();
                    Assert.That(serie, Has.Count.EqualTo(plan.Series[s].SallesJouees), $"{ou}, série {s + 1}");
                    Assert.That(serie.Select(x => x.Nom), Is.SubsetOf(plan.Series[s].Salles), $"{ou}, série {s + 1}");
                }
                Assert.That(recit.Salles.Select(x => x.Nom).Distinct().Count(), Is.EqualTo(recit.Salles.Count), $"{ou} : une salle revient");
                Assert.That(recit.Haltes.Select(h => h.ApresSerie), Is.EqualTo(Enumerable.Range(0, plan.Haltes)), ou);

                var promesses = new List<(RecompenseDePorte Promesse, Objet? Donne)>();
                foreach (SalleJouee salle in recit.Salles)
                {
                    bool derniere = salle.Rang == plan.Series[salle.Serie].SallesJouees - 1;
                    if (!derniere)
                    {
                        Assert.That(salle.Portes, Has.Count.EqualTo(2), $"{ou}, {salle.Nom}");
                        Assert.That(salle.Portes[0].Recompense, Is.Not.EqualTo(salle.Portes[1].Recompense), $"{ou}, {salle.Nom} : deux portes égales");
                    }
                    if (salle.Promesse.Nature == NatureDeRecompense.Objet)
                    {
                        objetsPromis++;
                        Assert.That(salle.Donne, Is.Not.Null, $"{ou}, {salle.Nom} : la promesse {salle.Promesse} n'est pas tenue");
                        Assert.That(salle.Donne!.Emplacement, Is.EqualTo(salle.Promesse.Emplacement), $"{ou}, {salle.Nom}");
                        Assert.That(salle.EquipementAvant, Does.Not.Contain(salle.Donne), $"{ou}, {salle.Nom} : un objet porté est donné");
                    }
                    portesCuivre += salle.Promesse.Nature == NatureDeRecompense.Cuivre ? 1 : 0;
                    laisses += salle.Donne != null && !salle.Equipe ? 1 : 0;
                }
                foreach (HalteJouee halte in recit.Haltes)
                {
                    if (halte.ApresSerie == plan.Series.Count - 1)
                    {
                        Assert.That(halte.Portes, Is.EqualTo(new[] { PorteDeRun.VersLeBoss }), $"{ou} : la halte d'avant le boss n'ouvre pas sa seule porte");
                    }
                    else
                    {
                        Assert.That(halte.Portes, Has.Count.EqualTo(2), ou);
                        Assert.That(halte.Portes[0].Recompense, Is.Not.EqualTo(halte.Portes[1].Recompense), $"{ou} : deux portes égales à la halte");
                    }
                    Assert.That(halte.Etal.Select(o => o.Objet.Emplacement), Is.EqualTo(butin.Emplacements), $"{ou} : l'étal n'a pas un objet par emplacement");
                    achats += halte.Operations.Count(o => o.Nature == NatureDOperation.Achat);
                    reprises += halte.Operations.Count(o => o.Nature == NatureDOperation.Reprise);
                }
            }

            // Un échantillon qui n'exerce pas chaque règle ne prouve rien.
            Assert.That(objetsPromis, Is.GreaterThan(0), "aucune porte « objet » prise");
            Assert.That(portesCuivre, Is.GreaterThan(0), "aucune porte « cuivre » prise");
            Assert.That(achats, Is.GreaterThan(0), "aucun achat");
            Assert.That(reprises, Is.GreaterThan(0), "aucune reprise");
            Assert.That(laisses, Is.GreaterThan(0), "aucun objet laissé sur le seuil");
        }

        // Un butin d'un seul objet par emplacement : l'objet du seuil est le seul de son emplacement, et les portes, les
        // étals s'épuisent. Une porte qui promettrait son emplacement ne pourrait pas tenir si le héros l'équipe.
        private static Butin ButinMaigre() => Butin.Lire(ButinTests.TexteMinimal +
            "objet a : arme rare\nobjet b : armure rare\nobjet c : talisman rare\n");

        [Test]
        public void AvecUnButinMaigreLesPortesNePromettentQueCeQuEllesPeuventTenir()
        {
            PlanDeRun plan = PlanDEssai();
            Butin butin = ButinMaigre();
            int portesSeules = 0, etalsIncomplets = 0;

            EpreuveDeLaRun epreuve = EpreuveDeLaRun.Jouer(plan, butin, 1, 300);

            Assert.That(epreuve.Fautes, Is.Empty, string.Join("\n", epreuve.Fautes.Take(20)));
            for (ulong graine = 1; graine <= 300; graine++)
            {
                RecitDeRun recit = JoueurDeRun.Jouer(plan, butin, graine);
                foreach (SalleJouee salle in recit.Salles)
                {
                    if (salle.Donne != null)
                    {
                        Assert.That(salle.Portes.Select(p => p.Recompense), Does.Not.Contain((RecompenseDePorte?)RecompenseDePorte.Objet(salle.Donne.Emplacement)),
                            $"graine {graine}, {salle.Nom} : une porte promet l'emplacement de l'objet du seuil, qui en est le seul");
                    }
                    portesSeules += salle.Portes.Count == 1 && salle.Portes[0].Destination == DestinationDePorte.Salle ? 1 : 0;
                }
                etalsIncomplets += recit.Haltes.Count(h => h.Etal.Count < butin.Emplacements.Count);
            }
            Assert.That(portesSeules, Is.GreaterThan(0), "aucune porte seule vers le cuivre : l'échantillon n'épuise pas le butin");
            Assert.That(etalsIncomplets, Is.GreaterThan(0), "aucun étal incomplet : l'échantillon n'épuise pas le butin");
        }

        [Test]
        public void UnePorteQuiNePeutPasTenirEstVue()
        {
            Butin butin = ButinMaigre();
            RecitDeRun recit = JoueurDeRun.Jouer(PlanDEssai(), butin, 1);
            Assert.That(EpreuveDeLaRun.Verifier(PlanDEssai(), butin, recit), Is.Empty, "le récit de départ doit être juste");
            SalleJouee premiere = recit.Salles[0];
            var portes = new[] { PorteDeRun.VersUneSalle(RecompenseDePorte.Objet(premiere.Donne!.Emplacement)), PorteDeRun.VersUneSalle(RecompenseDePorte.Cuivre) };

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(PlanDEssai(), butin, AvecLaSalle(recit, 0, Copie(premiere, portes: portes)));

            Assert.That(fautes.Any(f => f.Contains("ne peut pas tenir")), string.Join(" | ", fautes));
        }

        [Test]
        public void ZeroGraineNEstJamaisAcceptee()
        {
            EpreuveDeLaRun epreuve = EpreuveDeLaRun.Jouer(PlanDEssai(), ButinDEssai(), 1, 0);

            Assert.That(epreuve.Graines, Is.EqualTo(0));
            Assert.That(epreuve.Accepte, Is.False, "un échantillon vide ne prouve rien");
            Assert.Throws<ArgumentOutOfRangeException>(() => EpreuveDeLaRun.Jouer(PlanDEssai(), ButinDEssai(), 1, -1));
        }

        [Test]
        public void MemeGraineMemeRecit()
        {
            PlanDeRun plan = PlanDEssai();
            Butin butin = ButinDEssai();

            IReadOnlyList<string> premier = JoueurDeRun.Jouer(plan, butin, 7).Lignes();
            IReadOnlyList<string> second = JoueurDeRun.Jouer(PlanDEssai(), ButinDEssai(), 7).Lignes();

            Assert.That(second, Is.EqualTo(premier));
            Assert.That(JoueurDeRun.Jouer(plan, butin, 8).Lignes(), Is.Not.EqualTo(premier), "une autre graine raconte la même run");
        }

        [Test]
        public void LesSallesDUneSerieSontTireesSansRemiseEtVarientSelonLaGraine()
        {
            PlanDeRun plan = PlanDEssai();
            Butin butin = ButinDEssai();
            var premieres = new HashSet<string>();

            for (ulong graine = 1; graine <= 200; graine++)
            {
                var run = new Run(plan, butin, graine);
                for (int s = 0; s < plan.Series.Count; s++)
                {
                    Assert.That(run.SallesTirees[s], Has.Count.EqualTo(plan.Series[s].SallesJouees));
                    Assert.That(run.SallesTirees[s].Distinct().Count(), Is.EqualTo(run.SallesTirees[s].Count));
                }
                premieres.Add(run.SallesTirees[0][0]);
            }
            Assert.That(premieres, Is.EquivalentTo(plan.Series[0].Salles), "chaque salle de la liste ouvre une run sur deux cents graines");
        }

        // ------------------------------- la première salle déclarée

        // La salle de la première série que le plan d'essai fait ouvrir chaque run.
        private const string PremiereDEssai = "forge-froide";

        // Le fichier d'essai, sa première salle déclarée.
        private static PlanDeRun PlanAvecPremiere() => PlanDeRun.Lire(File.ReadAllText(Path.Combine(DossierDuCoeur.Racine(), "runs", "essai.txt")) + "\n" + PlanDeRun.ClePremiere + " " + PremiereDEssai + "\n");

        // Les lignes d'un récit dont chaque salle de la première série est écrite sous un même nom : ce qui reste est ce
        // que la place de la première salle ne doit pas changer.
        private static List<string> SansLesNomsDeLaPremiereSerie(RecitDeRun recit, PlanDeRun plan) =>
            recit.Lignes().Select(l => plan.Series[0].Salles.Aggregate(l, (ligne, nom) => ligne.Replace(nom, "<salle de la série 1>"))).ToList();

        // Rouge d'abord : sur deux cents graines, la run s'ouvre sur la salle que le fichier déclare, et les autres salles
        // de la série sont tirées : chacune vient en deuxième au fil des graines.
        [Test]
        public void SurDeuxCentsGrainesLaRunSOuvreSurLaSalleDeclareeEtTireLesAutres()
        {
            PlanDeRun plan = PlanAvecPremiere();
            Butin butin = ButinDEssai();
            Assert.That(plan.PremiereSalle, Is.EqualTo(PremiereDEssai));
            Assert.That(plan.Series[0].SallesJouees, Is.LessThan(plan.Series[0].Salles.Count), "la série joue toute sa liste : le cas d'une salle déclarée non tirée ne se voit pas");
            var deuxiemes = new HashSet<string>();
            int remplacees = 0;
            int echangees = 0;

            for (ulong graine = 1; graine <= 200; graine++)
            {
                var run = new Run(plan, butin, graine);
                var sans = new Run(PlanDEssai(), butin, graine);
                IReadOnlyList<string> serie = run.SallesTirees[0];
                Assert.That(serie[0], Is.EqualTo(PremiereDEssai), $"graine {graine}");
                Assert.That(serie, Has.Count.EqualTo(plan.Series[0].SallesJouees), $"graine {graine}");
                Assert.That(serie, Is.Unique, $"graine {graine}");
                Assert.That(serie, Is.SubsetOf(plan.Series[0].Salles), $"graine {graine}");
                for (int s = 1; s < plan.Series.Count; s++)
                {
                    Assert.That(run.SallesTirees[s], Is.EqualTo(sans.SallesTirees[s]), $"graine {graine} : la série {s + 1} change");
                }
                if (sans.SallesTirees[0].Contains(PremiereDEssai))
                {
                    echangees += sans.SallesTirees[0][0] == PremiereDEssai ? 0 : 1;
                }
                else
                {
                    remplacees++;
                }
                deuxiemes.Add(serie[1]);
                Assert.That(EpreuveDeLaRun.Verifier(plan, butin, JoueurDeRun.Jouer(plan, butin, graine)), Is.Empty, $"graine {graine}");
            }
            Assert.That(deuxiemes, Is.EquivalentTo(plan.Series[0].Salles.Where(s => s != PremiereDEssai)), "une salle de la série ne vient jamais en deuxième");
            Assert.That(echangees, Is.GreaterThan(0), "aucune graine où la salle déclarée était tirée plus loin : l'échange n'est pas essayé");
            Assert.That(remplacees, Is.GreaterThan(0), "aucune graine où la salle déclarée n'était pas tirée : le remplacement n'est pas essayé");
        }

        // Rouge d'abord : la déclaration ne déplace pas le hasard. Graine pour graine, la run qui déclare sa première salle
        // et la même sans déclaration ont le même récit, aux noms des salles de la première série près : mêmes séries
        // suivantes, mêmes objets, mêmes étals, mêmes portes, même boss.
        [Test]
        public void LaPremiereSalleDeclareeNeChangeQueLesNomsDeLaPremiereSerie()
        {
            PlanDeRun avec = PlanAvecPremiere();
            PlanDeRun sans = PlanDEssai();
            Butin butin = ButinDEssai();
            int differents = 0;

            for (ulong graine = 1; graine <= 200; graine++)
            {
                RecitDeRun a = JoueurDeRun.Jouer(avec, butin, graine);
                RecitDeRun b = JoueurDeRun.Jouer(sans, butin, graine);
                Assert.That(SansLesNomsDeLaPremiereSerie(a, avec), Is.EqualTo(SansLesNomsDeLaPremiereSerie(b, sans)), $"graine {graine}");
                differents += a.Lignes().SequenceEqual(b.Lignes()) ? 0 : 1;
            }
            Assert.That(differents, Is.GreaterThan(0), "la déclaration ne change aucun récit : la comparaison ne prouve rien");
        }

        // L'épreuve voit un récit qui ne s'ouvre pas sur la salle déclarée.
        [Test]
        public void UnRecitQuiNeSOuvrePasSurLaSalleDeclareeEstVu()
        {
            PlanDeRun plan = PlanAvecPremiere();
            Butin butin = ButinDEssai();
            RecitDeRun recit = JoueurDeRun.Jouer(plan, butin, 5);
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, "le récit de départ doit être juste");
            var salles = recit.Salles.ToList();
            (salles[0], salles[1]) = (RunsDEssai.Renommee(salles[0], salles[1].Nom), RunsDEssai.Renommee(salles[1], salles[0].Nom));
            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, RunsDEssai.Copie(recit, salles: salles));
            Assert.That(fautes.Any(f => f.Contains("ouvre la run") && f.Contains(PremiereDEssai)), $"aucune faute ne dit la salle qui ouvre la run : {string.Join(" | ", fautes)}");
        }

        // ------------------------------- l'automate

        [Test]
        public void LaPremiereSalleDonneUnObjetAuMoinsRareEtLaDerniereDUneSerieMeneALaHalte()
        {
            PlanDeRun plan = PlanDEssai();
            var run = new Run(plan, ButinDEssai(), 3);

            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.EnSalle));
            Assert.That(run.Promesse, Is.EqualTo(RecompenseDePorte.PremierObjet));
            run.Nettoyer();
            Assert.That(run.AuSeuil, Is.Not.Null);
            Assert.That(run.AuSeuil!.Rarete, Is.Not.EqualTo(Rarete.Commun));
            Assert.That(run.Bourse.Cuivre, Is.EqualTo(plan.GainParSalle));

            for (int rang = 1; rang < plan.Series[0].SallesJouees; rang++)
            {
                run.Prendre(0);
                run.Nettoyer();
            }
            Assert.That(run.Portes, Is.EqualTo(new[] { PorteDeRun.VersLaHalte }));
            run.Prendre(0);
            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.ALaHalte));
            Assert.That(run.Etal, Is.Not.Null);
            Assert.That(run.Portes, Has.Count.EqualTo(2));
        }

        [Test]
        public void UnGesteHorsDeSonEtatEstRefuse()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 1);

            Assert.Throws<InvalidOperationException>(() => run.Prendre(0));
            Assert.Throws<InvalidOperationException>(() => run.EchangerSurLeSeuil());
            Assert.Throws<InvalidOperationException>(() => run.Acheter("arme"));
            run.Nettoyer();
            Assert.Throws<InvalidOperationException>(() => run.Nettoyer());
            Assert.Throws<InvalidOperationException>(() => run.Mourir());
            Assert.Throws<ArgumentOutOfRangeException>(() => run.Prendre(run.Portes.Count));
        }

        [Test]
        public void EchangerSurLeSeuilEquipePuisRendLAncien()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 5);
            run.Nettoyer();
            Objet pose = run.AuSeuil!;

            Assert.That(run.EchangerSurLeSeuil(), Is.True);
            Assert.That(run.Equipement.Porte(pose.Emplacement), Is.SameAs(pose));
            Assert.That(run.AuSeuil, Is.Null, "l'emplacement était vide : rien ne reste au sol");
            Assert.That(run.EchangerSurLeSeuil(), Is.True, "reprendre rien");
            Assert.That(run.Equipement.Porte(pose.Emplacement), Is.Null);
            Assert.That(run.AuSeuil, Is.SameAs(pose));
        }

        // ------------------------------- le boss

        // Mène la run jusqu'au boss par la première porte, en équipant ce que chaque seuil pose, sans rien acheter.
        private static void AllerAuBoss(Run run)
        {
            for (int pas = 0; run.Etat != EtatDeRun.AuBoss; pas++)
            {
                Assert.That(pas, Is.LessThan(100), "la run n'arrive pas au boss");
                switch (run.Etat)
                {
                    case EtatDeRun.EnSalle:
                        run.Nettoyer();
                        break;
                    case EtatDeRun.SurLeSeuil:
                        run.EchangerSurLeSeuil();
                        run.Prendre(0);
                        break;
                    case EtatDeRun.ALaHalte:
                        run.Prendre(0);
                        break;
                    default:
                        Assert.Fail($"la run est {run.Etat} avant d'arriver au boss");
                        break;
                }
            }
        }

        [Test]
        public void AvecUnBossLaDerniereSalleMeneAUneHalteDontLaSeulePorteMeneAuBoss()
        {
            PlanDeRun plan = PlanDEssai();
            var run = new Run(plan, ButinDEssai(), 3);
            for (int salle = 1; salle <= plan.NombreDeSalles; salle++)
            {
                Assert.That(run.Etat, Is.EqualTo(EtatDeRun.EnSalle), $"salle {salle}");
                run.Nettoyer();
                if (salle == plan.NombreDeSalles)
                {
                    break;
                }
                run.Prendre(0);
                if (run.Etat == EtatDeRun.ALaHalte)
                {
                    run.Prendre(0);
                }
            }

            Assert.That(run.Portes, Is.EqualTo(new[] { PorteDeRun.VersLaHalte }), "la dernière salle ne mène pas à la halte");
            run.Prendre(0);
            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.ALaHalte));
            Assert.That(run.Serie, Is.EqualTo(plan.Series.Count - 1), "la halte ne suit pas la dernière série");
            Assert.That(run.Etal, Is.Not.Null, "la halte d'avant le boss n'a pas d'étal");
            Assert.That(run.Etal!.Reserves, Is.Not.Empty);
            Assert.That(run.Portes, Is.EqualTo(new[] { PorteDeRun.VersLeBoss }), "la dernière halte n'ouvre pas la seule porte du boss");
            Assert.That(run.Portes[0].Recompense, Is.Null, "la porte du boss promet une récompense");

            int bourse = run.Bourse.Cuivre;
            IReadOnlyList<Objet> porte = run.Equipement.Portes;
            run.Prendre(0);
            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.AuBoss));
            Assert.That(run.Portes, Is.Empty);
            Assert.That(run.Etal, Is.Null, "l'étal reste ouvert au boss");
            run.VaincreLeBoss();
            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.Finie));
            Assert.That(run.Bourse.Cuivre, Is.EqualTo(bourse), "le boss paie du cuivre");
            Assert.That(run.Equipement.Portes, Is.EqualTo(porte), "le boss change l'équipement");

            RecitDeRun recit = run.Recit;
            Assert.That(recit.Fin, Is.EqualTo(FinDeRun.Finie));
            Assert.That(recit.Boss, Is.EqualTo(BossDEssai));
            Assert.That(recit.Salles, Has.Count.EqualTo(plan.NombreDeSalles), "le boss n'est pas une salle");
            Assert.That(recit.Haltes.Select(h => h.ApresSerie), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(recit.Haltes[2].Portes, Is.EqualTo(new[] { PorteDeRun.VersLeBoss }));
            VerifierLOrdreDuBoss(recit, plan, "graine 3");
        }

        [Test]
        public void LeBossSeBatOuSeTombeEtRienDAutre()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 1);
            Assert.Throws<InvalidOperationException>(() => run.VaincreLeBoss());
            run.Nettoyer();
            Assert.Throws<InvalidOperationException>(() => run.VaincreLeBoss());

            AllerAuBoss(run);

            Assert.Throws<InvalidOperationException>(() => run.Prendre(0));
            Assert.Throws<InvalidOperationException>(() => run.Nettoyer());
            Assert.Throws<InvalidOperationException>(() => run.EchangerSurLeSeuil());
            Assert.Throws<InvalidOperationException>(() => run.Acheter("arme"));
            Assert.Throws<InvalidOperationException>(() => run.Reprendre("arme"));
            Assert.That(run.Recit.Fin, Is.EqualTo(FinDeRun.EnCours));
            Assert.That(run.Recit.Lignes().Last(), Is.EqualTo("la run est au boss"));
            run.VaincreLeBoss();
            Assert.Throws<InvalidOperationException>(() => run.VaincreLeBoss());
            Assert.Throws<InvalidOperationException>(() => run.Mourir());
        }

        [Test]
        public void TomberAuBossVideLaBourseEtLEquipementEtClotLaRun()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 2);
            AllerAuBoss(run);
            Assert.That(run.Bourse.Cuivre, Is.GreaterThan(0), "la bourse est vide avant le boss : le test ne prouve rien");
            Assert.That(run.Equipement.Portes, Is.Not.Empty, "le héros ne porte rien avant le boss : le test ne prouve rien");
            IReadOnlyList<Objet> porteAvant = run.Equipement.Portes;

            run.Mourir();

            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.Morte));
            Assert.That(run.Bourse.Cuivre, Is.EqualTo(0));
            Assert.That(run.Equipement.Portes, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => run.VaincreLeBoss(), "la run morte se reprend");
            RecitDeRun recit = run.Recit;
            Assert.That(recit.Fin, Is.EqualTo(FinDeRun.Morte));
            Assert.That(recit.Boss, Is.EqualTo(BossDEssai));
            Assert.That(recit.SerieDeLaMort, Is.EqualTo(-1), "le héros n'est pas tombé dans une salle");
            Assert.That(recit.SalleDeLaMort, Is.Null);
            Assert.That(recit.BourseFinale, Is.EqualTo(0));
            Assert.That(recit.EquipementFinal, Is.Empty);
            // Le fichier d'essai garde un objet : le plus rare de ceux que le héros portait quand il est tombé.
            Assert.That(PlanDEssai().Garde, Is.EqualTo(1));
            Objet garde = porteAvant.OrderByDescending(o => o.Rarete).First();
            Assert.That(recit.Gardes, Is.EqualTo(new[] { garde }));
            IReadOnlyList<string> lignes = recit.Lignes();
            Assert.That(lignes[lignes.Count - 2], Is.EqualTo($"mort face au boss {BossDEssai} ; bourse 0 ; porté : rien"));
            Assert.That(lignes[lignes.Count - 1], Is.EqualTo($"gardé pour la run suivante : {garde.Nom}"));
        }

        // Le boss ne déplace pas le hasard : pour une même graine, les douze salles et les deux premières haltes sont les
        // mêmes, ligne pour ligne, à la porte de la dernière salle près ; seul l'étal de la halte d'avant le boss s'ajoute.
        [Test]
        public void PourUneMemeGraineLesDouzeSallesSontLesMemesAvecEtSansBoss()
        {
            PlanDeRun sans = PlanSansBoss();
            PlanDeRun avec = PlanDEssai();
            Butin butin = ButinDEssai();
            Assert.That(sans.Boss, Is.Null);
            Assert.That(avec.Boss, Is.EqualTo(BossDEssai));
            const string VersLaFin = "    portes : [1] vers la fin  → prise : 1";
            const string VersLaHalte = "    portes : [1] vers la halte  → prise : 1";

            for (ulong graine = 1; graine <= 200; graine++)
            {
                string ou = $"graine {graine}";
                Assert.That(new Run(avec, butin, graine).SallesTirees, Is.EqualTo(new Run(sans, butin, graine).SallesTirees), ou);
                RecitDeRun a = JoueurDeRun.Jouer(sans, butin, graine);
                RecitDeRun b = JoueurDeRun.Jouer(avec, butin, graine);

                Assert.That(a.Fin, Is.EqualTo(FinDeRun.Finie), ou);
                Assert.That(a.Boss, Is.Null, ou);
                Assert.That(a.Haltes, Has.Count.EqualTo(2), $"{ou} : sans boss, la run finit après sa dernière série");
                Assert.That(b.Fin, Is.EqualTo(FinDeRun.Finie), ou);
                Assert.That(b.Boss, Is.EqualTo(BossDEssai), $"{ou} : le joueur simulé ne passe pas le boss");
                Assert.That(b.Haltes, Has.Count.EqualTo(3), ou);
                Assert.That(b.Salles, Has.Count.EqualTo(a.Salles.Count).And.Count.EqualTo(12), ou);

                // Les deux runs gardent un objet : la ligne qui le dit clôt chaque récit, après la fin.
                List<string> lignesSans = a.Lignes().ToList();
                List<string> lignesAvec = b.Lignes().ToList();
                Assert.That(lignesSans.Last(), Does.StartWith("gardé pour la run suivante : "), ou);
                Assert.That(lignesAvec.Last(), Does.StartWith("gardé pour la run suivante : "), ou);
                lignesSans.RemoveAt(lignesSans.Count - 1);
                lignesAvec.RemoveAt(lignesAvec.Count - 1);
                int porte = lignesSans.IndexOf(VersLaFin);
                Assert.That(porte, Is.EqualTo(lignesSans.Count - 2), $"{ou} : la porte de la fin n'est pas la dernière avant la fin");
                Assert.That(lignesAvec.Take(porte + 1), Is.EqualTo(lignesSans.Take(porte).Append(VersLaHalte)), $"{ou} : le boss change les douze salles");
                Assert.That(lignesAvec[porte + 1], Is.EqualTo("halte après la série 3"), ou);
                for (int k = 0; k < a.Salles.Count; k++)
                {
                    Assert.That(b.Salles[k].EquipementAvant.Select(o => o.Nom), Is.EqualTo(a.Salles[k].EquipementAvant.Select(o => o.Nom)), $"{ou}, salle {k + 1}");
                }
                for (int h = 0; h < a.Haltes.Count; h++)
                {
                    Assert.That(b.Haltes[h].EquipementEnArrivant.Select(o => o.Nom), Is.EqualTo(a.Haltes[h].EquipementEnArrivant.Select(o => o.Nom)), $"{ou}, halte {h + 1}");
                }
                Assert.That(b.BourseFinale, Is.EqualTo(b.Haltes[2].BourseEnPartant), $"{ou} : le boss paie du cuivre");
            }
        }

        // ------------------------------- le récit sans depart ni garde ne bouge pas

        // Le texte d'un fichier sans ses lignes qui s'ouvrent par `mot`.
        private static string TexteSansLigne(string chemin, string mot) =>
            string.Join("\n", File.ReadAllLines(chemin)
                .Where(l => !Regex.IsMatch(l, @"^\s*" + mot + @"(\s|#|$)")));

        [Test]
        public void LeRecitDUneRunSansDepartNiGardeEstCeluiDAujourdHui()
        {
            string coeur = DossierDuCoeur.Racine();
            string recits = Path.Combine(coeur, "Larsen.Coeur.Tests", "Recits");
            // Les fichiers du jeu ont leurs lignes `depart` et `garde` : seul l'essai, privé de ces deux lignes, épingle le
            // récit d'une run qui ne les connaît pas.
            (string paire, string texteDeLaRun, string texteDesObjets)[] paires =
            {
                ("essai", TexteSansLigne(Path.Combine(coeur, "runs", "essai.txt"), PlanDeRun.CleGarde), TexteSansLigne(Path.Combine(coeur, "objets", "essai.txt"), Butin.CleDepart)),
            };

            int compares = 0;
            foreach ((string paire, string texteDeLaRun, string texteDesObjets) in paires)
            {
                PlanDeRun plan = PlanDeRun.Lire(texteDeLaRun);
                Butin butin = Butin.Lire(texteDesObjets);
                for (ulong graine = 1; graine <= 5; graine++)
                {
                    string ou = $"paire « {paire} », graine {graine}";
                    string fichier = Path.Combine(recits, $"{paire}-graine-{graine}.txt");
                    Assert.That(File.Exists(fichier), $"{ou} : le récit épinglé manque ({fichier})");
                    string[] epingle = File.ReadAllLines(fichier, new UTF8Encoding(false));
                    IReadOnlyList<string> recit = JoueurDeRun.Jouer(plan, butin, graine).Lignes();
                    Assert.That(epingle, Is.Not.Empty, $"{ou} : le récit épinglé est vide");
                    Assert.That(recit.Count, Is.EqualTo(epingle.Length), $"{ou} : le récit n'a plus le même nombre de lignes");
                    for (int i = 0; i < epingle.Length; i++)
                    {
                        Assert.That(recit[i], Is.EqualTo(epingle[i]), $"{ou}, ligne {i + 1}");
                    }
                    compares++;
                }
            }
            Assert.That(compares, Is.EqualTo(5), "cinq récits comparés : une paire, cinq graines");
        }

        // ------------------------------- l'épreuve voit un récit faussé

        // Le récit d'une graine, que l'épreuve trouve juste avant qu'un test le fausse.
        private static RecitDeRun Jouer(ulong graine)
        {
            RecitDeRun recit = JoueurDeRun.Jouer(PlanDEssai(), ButinDEssai(), graine);
            Assert.That(Fautes(recit), Is.Empty, "le récit de départ doit être juste");
            return recit;
        }

        private static IReadOnlyList<string> Fautes(RecitDeRun recit) => EpreuveDeLaRun.Verifier(PlanDEssai(), ButinDEssai(), recit);

        private static SalleJouee Copie(SalleJouee s, string? nom = null, Objet? donne = null, bool sansDonne = false, int? cuivreGagne = null,
            int? bourseApres = null, IReadOnlyList<PorteDeRun>? portes = null) =>
            new SalleJouee(s.Serie, s.Rang, nom ?? s.Nom, s.Promesse, s.EquipementAvant, sansDonne ? null : donne ?? s.Donne, s.Equipe,
                cuivreGagne ?? s.CuivreGagne, bourseApres ?? s.BourseApres, portes ?? s.Portes, s.PorteChoisie);

        private static RecitDeRun Avec(RecitDeRun r, IEnumerable<SalleJouee>? salles = null, IEnumerable<HalteJouee>? haltes = null, FinDeRun? fin = null,
            int? bourseFinale = null, IReadOnlyList<Objet>? equipementFinal = null, string? boss = null, bool sansBoss = false) =>
            new RecitDeRun(r.Graine, (salles ?? r.Salles).ToArray(), (haltes ?? r.Haltes).ToArray(), fin ?? r.Fin, r.SerieDeLaMort, r.SalleDeLaMort,
                bourseFinale ?? r.BourseFinale, equipementFinal ?? r.EquipementFinal, sansBoss ? null : boss ?? r.Boss, r.Repertoire, r.GardesAuDepart, r.Rencontres,
                r.PorteALaFin, r.Gardes);

        private static RecitDeRun AvecLaSalle(RecitDeRun r, int indice, SalleJouee salle) =>
            Avec(r, r.Salles.Select((s, i) => i == indice ? salle : s));

        private static void DoitVoir(RecitDeRun faux, string mot)
        {
            IReadOnlyList<string> fautes = Fautes(faux);
            Assert.That(fautes, Is.Not.Empty, "l'épreuve ne voit pas le récit faussé");
            Assert.That(fautes.Any(f => f.Contains(mot)), $"aucune faute ne dit « {mot} » : {string.Join(" | ", fautes)}");
        }

        [Test]
        public void UneSalleRepeteeEstVue()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(AvecLaSalle(recit, 1, Copie(recit.Salles[1], nom: recit.Salles[0].Nom)), "revient");
        }

        [Test]
        public void UneSalleHorsDeSaSerieEstVue()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(AvecLaSalle(recit, 0, Copie(recit.Salles[0], nom: PlanDEssai().Series[1].Salles[0])), "n'est pas dans la liste");
        }

        [Test]
        public void DeuxPortesEgalesSontVues()
        {
            RecitDeRun recit = Jouer(1);
            var egales = new[] { PorteDeRun.VersUneSalle(RecompenseDePorte.Objet("arme")), PorteDeRun.VersUneSalle(RecompenseDePorte.Objet("arme")) };
            SalleJouee premiere = recit.Salles[0];
            var fausse = new SalleJouee(premiere.Serie, premiere.Rang, premiere.Nom, premiere.Promesse, premiere.EquipementAvant, premiere.Donne, premiere.Equipe,
                premiere.CuivreGagne, premiere.BourseApres, egales, 0);

            DoitVoir(AvecLaSalle(recit, 0, fausse), "même récompense");
        }

        [Test]
        public void UnePromesseVideEstVue()
        {
            for (ulong graine = 1; graine < 50; graine++)
            {
                RecitDeRun recit = Jouer(graine);
                int indice = recit.Salles.ToList().FindIndex(s => s.Promesse.Nature == NatureDeRecompense.Objet);
                if (indice < 0)
                {
                    continue;
                }
                DoitVoir(AvecLaSalle(recit, indice, Copie(recit.Salles[indice], sansDonne: true)), "promesse");
                return;
            }
            Assert.Fail("aucune porte « objet » prise sur cinquante graines : le test ne prouve rien");
        }

        [Test]
        public void UnObjetDejaPorteDonneEstVu()
        {
            for (ulong graine = 1; graine < 50; graine++)
            {
                RecitDeRun recit = Jouer(graine);
                int indice = recit.Salles.ToList().FindIndex(s => s.Donne != null && s.EquipementAvant.Any(o => o.Emplacement == s.Donne.Emplacement));
                if (indice < 0)
                {
                    continue;
                }
                SalleJouee salle = recit.Salles[indice];
                DoitVoir(AvecLaSalle(recit, indice, Copie(salle, donne: salle.EquipementAvant.First(o => o.Emplacement == salle.Donne!.Emplacement))), "déjà porté");
                return;
            }
            Assert.Fail("aucune salle ne donne un objet d'un emplacement déjà occupé sur cinquante graines : le test ne prouve rien");
        }

        [Test]
        public void UneHalteManquanteEstVue()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(Avec(recit, haltes: recit.Haltes.Skip(1)), "halte");
        }

        [Test]
        public void UneSerieTropCourteEstVue()
        {
            RecitDeRun recit = Jouer(1);
            int derniereDeLaPremiere = recit.Salles.ToList().FindLastIndex(s => s.Serie == 0);

            DoitVoir(Avec(recit, recit.Salles.Where((s, i) => i != derniereDeLaPremiere)), "série 1");
        }

        [Test]
        public void UneDerniereSalleQuiNeMenePasALaHalteEstVue()
        {
            RecitDeRun recit = Jouer(1);
            int indice = recit.Salles.ToList().FindLastIndex(s => s.Serie == 0);
            var portes = new[] { PorteDeRun.VersUneSalle(RecompenseDePorte.Cuivre), PorteDeRun.VersUneSalle(RecompenseDePorte.Objet("arme")) };

            DoitVoir(AvecLaSalle(recit, indice, Copie(recit.Salles[indice], portes: portes)), "halte");
        }

        [Test]
        public void UneBourseQuiNeSuitPasLesGainsEstVue()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(AvecLaSalle(recit, 2, Copie(recit.Salles[2], bourseApres: recit.Salles[2].BourseApres + 5)), "bourse");
            DoitVoir(AvecLaSalle(recit, 2, Copie(recit.Salles[2], cuivreGagne: recit.Salles[2].CuivreGagne + 30)), "cuivre");
        }

        [Test]
        public void UneBourseSousZeroEstVue()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(AvecLaSalle(recit, 0, Copie(recit.Salles[0], bourseApres: -1)), "sous zéro");
        }

        [Test]
        public void UnAchatQuiNeSuitPasLePrixEstVu()
        {
            for (ulong graine = 1; graine < 50; graine++)
            {
                RecitDeRun recit = Jouer(graine);
                int indice = recit.Haltes.ToList().FindIndex(h => h.Operations.Any(o => o.Nature == NatureDOperation.Achat));
                if (indice < 0)
                {
                    continue;
                }
                HalteJouee halte = recit.Haltes[indice];
                OperationDEtal[] operations = halte.Operations.Select((o, i) => i == 0 ? new OperationDEtal(o.Nature, o.Objet, o.Prix - 1) : o).ToArray();
                var fausse = new HalteJouee(halte.ApresSerie, halte.EquipementEnArrivant, halte.Etal, operations, halte.BourseEnPartant, halte.Portes, halte.PorteChoisie);

                DoitVoir(Avec(recit, haltes: recit.Haltes.Select((h, i) => i == indice ? fausse : h)), "prix");
                return;
            }
            Assert.Fail("aucun achat sur cinquante graines : le test ne prouve rien");
        }

        [Test]
        public void UneMortQuiNeVidePasLaBourseEstVue()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 1);
            run.Nettoyer();
            run.Prendre(0);
            run.Mourir();
            RecitDeRun mort = run.Recit;
            Assert.That(Fautes(mort), Is.Empty, "la mort racontée est juste");

            IReadOnlyList<string> fautes = Fautes(Avec(mort, bourseFinale: 10));

            Assert.That(fautes.Any(f => f.Contains("mort")), string.Join(" | ", fautes));
        }

        [Test]
        public void UneRunEnCoursNEstPasUneRunJouee()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 1);
            run.Nettoyer();

            IReadOnlyList<string> fautes = Fautes(run.Recit);

            Assert.That(fautes.Any(f => f.Contains("en cours")), string.Join(" | ", fautes));
        }

        private static RecitDeRun AvecLaHalte(RecitDeRun r, int indice, IReadOnlyList<PorteDeRun> portes)
        {
            HalteJouee h = r.Haltes[indice];
            var fausse = new HalteJouee(h.ApresSerie, h.EquipementEnArrivant, h.Etal, h.Operations, h.BourseEnPartant, portes, 0);
            return Avec(r, haltes: r.Haltes.Select((x, i) => i == indice ? fausse : x));
        }

        [Test]
        public void UnePorteDuBossApresUneSalleEstVue()
        {
            RecitDeRun recit = Jouer(1);
            int derniereDeLaPremiere = recit.Salles.ToList().FindLastIndex(s => s.Serie == 0);
            var versLeBoss = new[] { PorteDeRun.VersLeBoss };

            DoitVoir(AvecLaSalle(recit, 0, Copie(recit.Salles[0], portes: versLeBoss)), "vers le boss");
            DoitVoir(AvecLaSalle(recit, derniereDeLaPremiere, Copie(recit.Salles[derniereDeLaPremiere], portes: versLeBoss)), "vers le boss");
            DoitVoir(AvecLaSalle(recit, recit.Salles.Count - 1, Copie(recit.Salles[recit.Salles.Count - 1], portes: versLeBoss)), "vers le boss");
        }

        [Test]
        public void UnePorteDuBossALaPremiereHalteEstVue()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(AvecLaHalte(recit, 0, new[] { PorteDeRun.VersLeBoss }), "vers le boss");
        }

        [Test]
        public void UneRecompensePromiseALaHalteDuBossEstVue()
        {
            RecitDeRun recit = Jouer(1);
            int derniere = recit.Haltes.Count - 1;

            DoitVoir(AvecLaHalte(recit, derniere, new[] { PorteDeRun.VersUneSalle(RecompenseDePorte.Cuivre) }), "vers le boss");
            DoitVoir(AvecLaHalte(recit, derniere, new[] { PorteDeRun.VersLeBoss, PorteDeRun.VersUneSalle(RecompenseDePorte.Objet("arme")) }), "vers le boss");
        }

        [Test]
        public void UneRunABossFinieSansLAvoirPasseEstVue()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(Avec(recit, sansBoss: true), "sans avoir passé le boss");
        }

        [Test]
        public void UnBossQueLePlanNAPasEstVu()
        {
            RecitDeRun recit = Jouer(1);

            DoitVoir(Avec(recit, boss: "autre-boss"), "le boss du plan est « " + BossDEssai + " »");
            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(PlanSansBoss(), ButinDEssai(), recit);
            Assert.That(fautes.Any(f => f.Contains("le plan n'a pas de boss")), string.Join(" | ", fautes));
        }

        [Test]
        public void UnBossQuiPaieEstVu()
        {
            RecitDeRun recit = Jouer(1);
            Objet absent = ButinDEssai().Objets.First(o => recit.EquipementFinal.All(p => p.Nom != o.Nom));

            DoitVoir(Avec(recit, bourseFinale: recit.BourseFinale + PlanDEssai().GainDuCuivre), "le boss paie");
            DoitVoir(Avec(recit, equipementFinal: recit.EquipementFinal.Append(absent).ToArray()), "le boss change l'équipement");
        }

        [Test]
        public void UneMortAuBossQuiNeVidePasLaBourseEstVue()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 2);
            AllerAuBoss(run);
            run.Mourir();
            RecitDeRun mort = run.Recit;
            Assert.That(Fautes(mort), Is.Empty, "la mort au boss racontée est juste");

            DoitVoir(Avec(mort, bourseFinale: 10), "mort");
        }

        // ------------------------------- les règles écrites

        // Le tableau « Les chiffres de la run » de docs/REGLES.md : les lignes dont la deuxième colonne est une clé entre
        // accents graves. Une valeur qui est exactement un mot entre accents graves est un nom (le boss) ; une valeur
        // « a / b / c » donne les poids d'une ligne de butin ; toute autre commence par un nombre (« 4 salles, tirées dans
        // une liste de 6 » donne 4), et le premier mot entre accents graves qui la suit, s'il y en a un, est l'effet d'une
        // contrainte. Une clé écrite deux fois est refusée, quelle que soit sa valeur.
        private sealed class Tableau
        {
            public Dictionary<string, double> Nombres { get; } = new Dictionary<string, double>();

            public Dictionary<string, string> Noms { get; } = new Dictionary<string, string>();

            public Dictionary<string, string> Poids { get; } = new Dictionary<string, string>();

            public Dictionary<string, string> Effets { get; } = new Dictionary<string, string>();
        }

        private static Tableau TableauDesChiffres(string regles)
        {
            List<string> lignes = regles.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int section = lignes.FindIndex(l => l.TrimEnd() == "## La run");
            Assert.That(section, Is.GreaterThanOrEqualTo(0), "docs/REGLES.md n'a pas de section « La run »");
            int debut = lignes.FindIndex(section, l => l.TrimEnd() == "### Les chiffres de la run");
            Assert.That(debut, Is.GreaterThan(section), "la section « La run » n'a pas de « Les chiffres de la run »");
            int fin = lignes.FindIndex(debut + 1, l => l.StartsWith("#"));
            var tableau = new Tableau();
            foreach (string ligne in lignes.Skip(debut).Take((fin < 0 ? lignes.Count : fin) - debut))
            {
                string[] colonnes = ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (!ligne.TrimStart().StartsWith("|") || colonnes.Length < 3 || !Regex.IsMatch(colonnes[1], "^`[^`]+`$"))
                {
                    continue;
                }
                string cle = colonnes[1].Trim('`');
                bool deja = tableau.Nombres.ContainsKey(cle) || tableau.Noms.ContainsKey(cle) || tableau.Poids.ContainsKey(cle);
                Assert.That(deja, Is.False, $"{cle} est écrit deux fois dans le tableau");
                Match nom = Regex.Match(colonnes[2], "^`([^`]+)`$");
                if (nom.Success)
                {
                    tableau.Noms.Add(cle, nom.Groups[1].Value);
                    continue;
                }
                Match poids = Regex.Match(colonnes[2], @"^([0-9]+) / ([0-9]+) / ([0-9]+)$");
                if (poids.Success)
                {
                    tableau.Poids.Add(cle, poids.Value);
                    continue;
                }
                Match nombre = Regex.Match(colonnes[2], @"^[0-9]+([,.][0-9]+)?");
                Assert.That(nombre.Success, $"la valeur « {colonnes[2]} » de {colonnes[1]} ne commence pas par un nombre");
                tableau.Nombres.Add(cle, double.Parse(nombre.Value.Replace(',', '.'), CultureInfo.InvariantCulture));
                Match effet = Regex.Match(colonnes[2], "`([^`]+)`");
                if (effet.Success)
                {
                    tableau.Effets.Add(cle, effet.Groups[1].Value);
                }
            }
            return tableau;
        }

        [Test]
        public void LeTableauDesChiffresDeLaRunEstLeFichierDEssai()
        {
            PlanDeRun plan = PlanDEssai();
            var attendu = new Dictionary<string, double>();
            for (int i = 0; i < plan.Series.Count; i++)
            {
                attendu[PlanDeRun.CleSerie + " " + (i + 1).ToString(CultureInfo.InvariantCulture)] = plan.Series[i].SallesJouees;
            }
            attendu[PlanDeRun.CleGain + " " + PlanDeRun.MotSalle] = plan.GainParSalle;
            attendu[PlanDeRun.CleGain + " " + PlanDeRun.MotCuivre] = plan.GainDuCuivre;
            foreach (Rarete rarete in new[] { Rarete.Commun, Rarete.Rare, Rarete.Legendaire })
            {
                attendu[PlanDeRun.ClePrix + " " + Butin.Nom(rarete)] = plan.Prix(rarete);
            }
            attendu[PlanDeRun.CleGarde] = plan.Garde;
            var attenduDesEffets = new Dictionary<string, string>();
            foreach (Contrainte contrainte in plan.Contraintes)
            {
                string cle = PlanDeRun.CleContrainte + " " + contrainte.Nom;
                attendu[cle] = (double)contrainte.Valeur;
                attenduDesEffets[cle] = Contrainte.NomDeLEffet(contrainte.Effet);
            }
            var attenduDesPoids = new Dictionary<string, string>();
            foreach (LigneDuButin ligne in plan.LignesDuButin)
            {
                attenduDesPoids[PlanDeRun.CleButin + " " + ligne.Contraintes.ToString(CultureInfo.InvariantCulture)] = string.Join(" / ", ligne.Poids);
            }
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), $"docs/REGLES.md est introuvable à {chemin}");

            var attenduDesNoms = new Dictionary<string, string>();
            if (plan.Boss != null)
            {
                attenduDesNoms[PlanDeRun.CleBoss] = plan.Boss;
            }

            Tableau tableau = TableauDesChiffres(File.ReadAllText(chemin));

            Assert.That(tableau.Nombres.Count + tableau.Noms.Count, Is.GreaterThan(0), "aucune ligne de tableau : le contrôle ne prouve rien");
            Assert.That(plan.Contraintes, Is.Not.Empty, "le fichier d'essai n'a pas de contrainte : le tableau n'en éprouve aucune");
            Assert.That(plan.LignesDuButin, Is.Not.Empty, "le fichier d'essai n'a pas de ligne de butin : le tableau n'en éprouve aucune");
            Assert.That(tableau.Nombres, Is.EquivalentTo(attendu), "le tableau de docs/REGLES.md dit autre chose que coeur/runs/essai.txt");
            Assert.That(tableau.Noms, Is.EquivalentTo(attenduDesNoms), "le tableau de docs/REGLES.md ne nomme pas le boss de coeur/runs/essai.txt");
            Assert.That(tableau.Effets, Is.EquivalentTo(attenduDesEffets), "le tableau de docs/REGLES.md ne donne pas l'effet de chaque contrainte de coeur/runs/essai.txt");
            Assert.That(tableau.Poids, Is.EquivalentTo(attenduDesPoids), "le tableau de docs/REGLES.md ne donne pas les lignes de butin de coeur/runs/essai.txt");
        }

        [Test]
        public void UnTableauDesChiffresQuiDitAutreChoseQueLeFichierEstVu()
        {
            const string regles =
                "## La run\n\n### Les chiffres de la run\n\n| réglage | clé | valeur |\n|---|---|---|\n" +
                "| salles jouées de la série 1 | `serie 1` | 4 salles, tirées dans une liste de 6 |\n| cuivre par salle nettoyée | `gain salle` | 11 cuivre |\n| boss de la run | `boss` | `autre-boss` |\n" +
                "| vie des ennemis | `contrainte ennemis-endurcis` | 1,25, effet `degats-recus` |\n| poids à une contrainte | `butin 1` | 50 / 40 / 10 |\n\n### Ses preuves\n\n| a | `b` | 9 |\n";

            Tableau tableau = TableauDesChiffres(regles);

            Assert.That(tableau.Nombres, Is.EquivalentTo(new Dictionary<string, double> { ["serie 1"] = 4, ["gain salle"] = 11, ["contrainte ennemis-endurcis"] = 1.25 }),
                "le tableau s'arrête à la sous-section suivante");
            Assert.That(tableau.Nombres["gain salle"], Is.Not.EqualTo(PlanDEssai().GainParSalle));
            Assert.That(tableau.Noms, Is.EquivalentTo(new Dictionary<string, string> { ["boss"] = "autre-boss" }), "un nom entre accents graves est lu comme un nom");
            Assert.That(tableau.Noms["boss"], Is.Not.EqualTo(PlanDEssai().Boss));
            Contrainte endurcis = PlanDEssai().Trouver("ennemis-endurcis")!;
            Assert.That(tableau.Nombres["contrainte ennemis-endurcis"], Is.Not.EqualTo((double)endurcis.Valeur));
            Assert.That(tableau.Effets["contrainte ennemis-endurcis"], Is.Not.EqualTo(Contrainte.NomDeLEffet(endurcis.Effet)));
            Assert.That(tableau.Poids, Is.EquivalentTo(new Dictionary<string, string> { ["butin 1"] = "50 / 40 / 10" }));
            Assert.That(tableau.Poids["butin 1"], Is.Not.EqualTo(string.Join(" / ", PlanDEssai().LignesDuButin[0].Poids)));
        }
    
        // ------------------------------- le joueur qui tombe

        // Le joueur qui tombe fait les mêmes choix qu'un joueur qui ne tombe pas, jusqu'à sa chute : ses salles nettoyées
        // sont celles du joueur sans chute, ligne pour ligne. L'échantillon doit compter des chutes en salle et au boss,
        // et des runs menées au bout.
        [Test]
        public void UnJoueurQuiTombeFaitLesChoixDUnJoueurQuiNeTombePasJusquASaChute()
        {
            PlanDeRun plan = PlanDEssai();
            Butin butin = ButinDEssai();
            int enSalle = 0, auBoss = 0, auBout = 0;

            for (ulong graine = 1; graine <= 300; graine++)
            {
                RecitDeRun sansChute = new JoueurDeRun(~graine).Jouer(new Run(plan, butin, graine));
                RecitDeRun avecChute = new JoueurDeRun(~graine, 8).Jouer(new Run(plan, butin, graine));
                string ou = $"graine {graine}";
                Assert.That(EpreuveDeLaRun.Verifier(plan, butin, avecChute), Is.Empty, ou);
                List<string> attendues = new RecitDeRun(sansChute.Graine, sansChute.Salles.Take(avecChute.Salles.Count).ToArray(), sansChute.Haltes.Take(avecChute.Haltes.Count).ToArray(),
                    FinDeRun.EnCours, -1, null, 0, new Objet[0]).Lignes().ToList();
                List<string> jouees = new RecitDeRun(avecChute.Graine, avecChute.Salles.ToArray(), avecChute.Haltes.ToArray(), FinDeRun.EnCours, -1, null, 0, new Objet[0]).Lignes().ToList();
                Assert.That(jouees, Is.EqualTo(attendues), ou);
                enSalle += avecChute.Fin == FinDeRun.Morte && avecChute.SalleDeLaMort != null ? 1 : 0;
                auBoss += avecChute.Fin == FinDeRun.Morte && avecChute.SalleDeLaMort == null ? 1 : 0;
                auBout += avecChute.Fin == FinDeRun.Finie ? 1 : 0;
            }
            Assert.That(enSalle, Is.GreaterThan(0), "aucune chute en salle");
            Assert.That(auBoss, Is.GreaterThan(0), "aucune chute au boss");
            Assert.That(auBout, Is.GreaterThan(0), "aucune run menée au bout");
            Assert.Throws<ArgumentOutOfRangeException>(() => new JoueurDeRun(1, 1));
            Assert.Throws<ArgumentOutOfRangeException>(() => new JoueurDeRun(1, -2));
        }
    }
}
