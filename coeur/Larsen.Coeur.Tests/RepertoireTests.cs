using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le répertoire : le seuil ne donne et les portes ne promettent que du répertoire du départ de la run, l'étal tire
    /// dans tout le butin et ce qu'il dresse est connu à la run suivante ; le répertoire ne perd jamais un objet. Le
    /// tableau « Le répertoire » de docs/REGLES.md dit, pour chaque objet du fichier d'essai, son emplacement, sa rareté
    /// et s'il est connu dès la première run. Les chiffres viennent du fichier d'essai, jamais du code.
    /// </summary>
    public class RepertoireTests
    {
        // Une ligne de données du tableau : l'objet, son emplacement, sa rareté telle que le tableau l'écrit, et s'il est
        // connu au départ.
        private sealed class LigneDuRepertoire
        {
            public LigneDuRepertoire(string objet, string emplacement, string rarete, bool auDepart)
            {
                Objet = objet;
                Emplacement = emplacement;
                Rarete = rarete;
                AuDepart = auDepart;
            }

            public string Objet { get; }

            public string Emplacement { get; }

            public string Rarete { get; }

            public bool AuDepart { get; }
        }

        private static Butin ButinDEssai() => Butin.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt"));

        // Le tableau de la sous-section « Le répertoire » de la section « Le butin » : les lignes dont la première
        // colonne est un nom entre accents graves. Il s'arrête au titre suivant. La dernière colonne est « oui » ou « non ».
        private static List<LigneDuRepertoire> TableauDuRepertoire(string regles)
        {
            List<string> lignes = regles.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int section = lignes.FindIndex(l => l.TrimEnd() == "## Le butin");
            Assert.That(section, Is.GreaterThanOrEqualTo(0), "docs/REGLES.md n'a pas de section « Le butin »");
            int debut = lignes.FindIndex(section, l => l.TrimEnd() == "### Le répertoire");
            Assert.That(debut, Is.GreaterThan(section), "la section « Le butin » n'a pas de « Le répertoire »");
            int fin = lignes.FindIndex(debut + 1, l => l.StartsWith("#"));
            var tableau = new List<LigneDuRepertoire>();
            foreach (string ligne in lignes.Skip(debut).Take((fin < 0 ? lignes.Count : fin) - debut))
            {
                string[] colonnes = ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (!ligne.TrimStart().StartsWith("|") || colonnes.Length < 4 || !Regex.IsMatch(colonnes[0], "^`[^`]+`$"))
                {
                    continue;
                }
                string dernier = colonnes[colonnes.Length - 1];
                Assert.That(dernier, Is.EqualTo("oui").Or.EqualTo("non"), $"« {dernier} » : la colonne « au départ » de {colonnes[0]} dit « oui » ou « non »");
                tableau.Add(new LigneDuRepertoire(colonnes[0].Trim('`'), colonnes[1], colonnes[2], dernier == "oui"));
            }
            return tableau;
        }

        // Les écarts entre le tableau et le butin : un objet absent du tableau, écrit deux fois, inconnu du butin, ou dont
        // l'emplacement, la rareté ou le départ diffèrent. La rareté se compare sans accent (« légendaire » vaut `legendaire`).
        private static List<string> Ecarts(List<LigneDuRepertoire> tableau, Butin butin)
        {
            var ecarts = new List<string>();
            foreach (IGrouping<string, LigneDuRepertoire> groupe in tableau.GroupBy(l => l.Objet).Where(g => g.Count() > 1))
            {
                ecarts.Add($"{groupe.Key} est écrit {groupe.Count()} fois dans le tableau");
            }
            foreach (LigneDuRepertoire ligne in tableau)
            {
                Objet? objet = butin.Trouver(ligne.Objet);
                if (objet == null)
                {
                    ecarts.Add($"{ligne.Objet} est dans le tableau et pas dans le fichier");
                    continue;
                }
                if (ligne.Emplacement != objet.Emplacement)
                {
                    ecarts.Add($"{ligne.Objet} : l'emplacement est {ligne.Emplacement} dans le tableau, {objet.Emplacement} dans le fichier");
                }
                if (SansAccent(ligne.Rarete) != Butin.Nom(objet.Rarete))
                {
                    ecarts.Add($"{ligne.Objet} : la rareté est {ligne.Rarete} dans le tableau, {Butin.Nom(objet.Rarete)} dans le fichier");
                }
                bool auDepart = butin.Depart.Any(o => o.Nom == objet.Nom);
                if (ligne.AuDepart != auDepart)
                {
                    ecarts.Add($"{ligne.Objet} : au départ « {(ligne.AuDepart ? "oui" : "non")} » dans le tableau, « {(auDepart ? "oui" : "non")} » dans le fichier");
                }
            }
            foreach (Objet objet in butin.Objets.Where(o => tableau.All(l => l.Objet != o.Nom)))
            {
                ecarts.Add($"{objet.Nom} est dans le fichier et pas dans le tableau");
            }
            return ecarts;
        }

        private static string SansAccent(string mot) => mot.Replace('é', 'e').Replace('è', 'e').Replace('ê', 'e');

        [Test]
        public void LeTableauDuRepertoireEstLeFichierDEssai()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), $"docs/REGLES.md est introuvable à {chemin}");

            List<LigneDuRepertoire> tableau = TableauDuRepertoire(File.ReadAllText(chemin));

            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau : le contrôle ne prouve rien");
            Assert.That(Ecarts(tableau, ButinDEssai()), Is.Empty, "le tableau de docs/REGLES.md dit autre chose que coeur/objets/essai.txt");
        }

        [Test]
        public void UnTableauDuRepertoireQuiDitAutreChoseQueLeFichierEstVu()
        {
            const string regles =
                "## Le butin\n\n### Le répertoire\n\n| objet | emplacement | rareté | au départ |\n|---|---|---|---|\n" +
                "| `hache-rouillee` | arme | commun | oui |\n| `tambour-de-poing` | arme | commun | oui |\n| `fendoir-hurlant` | arme | légendaire | oui |\n\n" +
                "### Le seuil\n\n| `dent-de-loup` | talisman | commun | non |\n";
            Butin butin = ButinDEssai();

            List<LigneDuRepertoire> tableau = TableauDuRepertoire(regles);
            List<string> ecarts = Ecarts(tableau, butin);

            Assert.That(tableau.Select(l => l.Objet), Is.EqualTo(new[] { "hache-rouillee", "tambour-de-poing", "fendoir-hurlant" }), "le tableau s'arrête au titre suivant");
            Assert.That(ecarts, Has.Some.Contain("tambour-de-poing").And.Contain("au départ"), "un objet à rencontrer marqué « oui » est vu");
            Assert.That(ecarts, Has.None.Contain("fendoir-hurlant"), "la rareté « légendaire » s'accorde avec `legendaire`");
            Assert.That(ecarts, Has.Some.Contain("marteau-ampli").And.Contain("pas dans le tableau"), "un objet du fichier absent du tableau est vu");
        }
    
        // ------------------------------- la run ne tire que dans son répertoire

        private const int DeuxCents = 200;

        // Vrai si l'emplacement a un objet parmi `tirables`, ni porté ni réservé, d'une rareté de poids non nul.
        private static bool Tenable(Butin butin, string emplacement, IReadOnlyList<Objet> tirables, IReadOnlyList<Objet> portes, IReadOnlyList<Objet> reserves) =>
            tirables.Any(o => o.Emplacement == emplacement && butin.Poids(o.Rarete) > 0 && !portes.Contains(o) && !reserves.Contains(o));

        // Rouge d'abord : sur deux cents graines, la première run d'un joueur, puis la suivante partie de l'état qu'elle
        // laisse (un répertoire grandi, un objet gardé), ne posent sur un seuil que des objets du répertoire de leur
        // départ, sans les gardés, et chaque porte « objet » promet un emplacement qui en a encore un de libre. La
        // seconde run pose aussi sur un seuil des objets que la première a rencontrés : sans eux, un cœur qui tirerait
        // toujours dans le départ du butin passerait. Un échantillon sans objet nouveau à l'étal, sans porte « objet »
        // ou sans objet gardé ne prouve rien.
        [Test]
        public void SurDeuxCentsGrainesAucunSeuilNiAucunePorteNeSortDuRepertoireDuDepart()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            Assert.That(butin.Depart, Has.Count.LessThan(butin.Objets.Count), "le fichier d'essai connaît tout au départ : le test ne prouve rien");
            int donnes = 0, portesObjet = 0, nouveaux = 0, runsAvecUnGarde = 0, rencontresDonnees = 0;

            for (ulong graine = 1; graine <= DeuxCents; graine++)
            {
                Run premiere = RunsDEssai.Jouer(plan, butin, graine, EtatDuJoueur.Depart(butin));
                Run seconde = RunsDEssai.Jouer(plan, butin, graine + 100000, premiere.EtatSuivant);
                foreach (Run run in new[] { premiere, seconde })
                {
                    RecitDeRun recit = run.Recit;
                    string ou = $"graine {run.Graine}";
                    List<Objet> tirables = run.EtatDeDepart.Repertoire.Where(o => !run.EtatDeDepart.Gardes.Contains(o)).ToList();
                    runsAvecUnGarde += run.EtatDeDepart.Gardes.Count > 0 ? 1 : 0;
                    Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, ou);

                    foreach (SalleJouee salle in recit.Salles)
                    {
                        if (salle.Donne != null)
                        {
                            donnes++;
                            Assert.That(tirables, Does.Contain(salle.Donne), $"{ou}, {salle.Nom} : {salle.Donne.Nom} est donné hors du répertoire du départ");
                            rencontresDonnees += run == seconde && !butin.Depart.Contains(salle.Donne) ? 1 : 0;
                        }
                        IReadOnlyList<Objet> reserves = salle.Donne == null ? new Objet[0] : new[] { salle.Donne };
                        foreach (PorteDeRun porte in salle.Portes.Where(p => p.Recompense?.Nature == NatureDeRecompense.Objet))
                        {
                            portesObjet++;
                            Assert.That(Tenable(butin, porte.Recompense!.Value.Emplacement!, tirables, salle.EquipementAvant, reserves),
                                $"{ou}, {salle.Nom} : la porte {porte} promet un emplacement sans objet du répertoire de libre");
                        }
                    }
                    foreach (HalteJouee halte in recit.Haltes)
                    {
                        nouveaux += halte.Etal.Count(o => !run.EtatDeDepart.Connait(o.Objet));
                        IReadOnlyList<Objet> reserves = halte.Etal.Select(o => o.Objet).ToList();
                        foreach (PorteDeRun porte in halte.Portes.Where(p => p.Recompense?.Nature == NatureDeRecompense.Objet))
                        {
                            portesObjet++;
                            Assert.That(Tenable(butin, porte.Recompense!.Value.Emplacement!, tirables, halte.EquipementEnArrivant, reserves),
                                $"{ou}, halte après la série {halte.ApresSerie + 1} : la porte {porte} promet un emplacement sans objet du répertoire de libre");
                        }
                    }
                }
            }
            Assert.That(donnes, Is.GreaterThan(0), "aucun objet donné");
            Assert.That(portesObjet, Is.GreaterThan(0), "aucune porte « objet »");
            Assert.That(nouveaux, Is.GreaterThan(0), "aucun objet nouveau dressé à l'étal : l'étal ne tire pas hors du répertoire");
            Assert.That(runsAvecUnGarde, Is.GreaterThan(0), "aucune run partie avec un objet gardé");
            Assert.That(rencontresDonnees, Is.GreaterThan(0), "aucun seuil de la seconde run ne pose un objet rencontré à la première : ce que l'étal fait connaître ne devient jamais donnable");
        }

        // Une run qui tire dans tout le butin (la même graine, sur le fichier d'objets sans sa ligne `depart`), jugée
        // contre le répertoire de départ du fichier d'essai : l'épreuve voit sur l'échantillon des objets donnés hors du
        // répertoire.
        [Test]
        public void UnTirageQuiIgnoreLeRepertoireEstVu()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            Butin toutConnu = Butin.Lire(RunsDEssai.TexteSans(RunsDEssai.CheminDesObjets, Butin.CleDepart));
            int vues = 0;

            for (ulong graine = 1; graine <= DeuxCents; graine++)
            {
                RecitDeRun ignore = JoueurDeRun.Jouer(plan, toutConnu, graine);
                RecitDeRun juge = RunsDEssai.Copie(ignore, repertoire: butin.Depart);
                vues += EpreuveDeLaRun.Verifier(plan, butin, juge).Any(f => f.Contains("hors du répertoire")) ? 1 : 0;
            }
            Assert.That(vues, Is.GreaterThan(0), "sur deux cents graines, l'épreuve ne voit aucun objet donné hors du répertoire");
        }

        // Un butin dont le répertoire n'a aucune armure : une porte qui promettrait l'armure ne peut pas tenir, et
        // l'épreuve le voit.
        [Test]
        public void UnePorteQuiPrometUnEmplacementHorsDuRepertoireEstVue()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = Butin.Lire(ButinTests.TexteMinimal +
                "objet a : arme rare couches 1\nobjet b : armure rare couches 1\nobjet c : talisman rare couches 1\nobjet d : arme commun couches 0\nobjet e : talisman commun couches 0\ndepart a c d e\n");
            RecitDeRun recit = JoueurDeRun.Jouer(plan, butin, 1);
            Assert.That(EpreuveDeLaRun.Verifier(plan, butin, recit), Is.Empty, "le récit de départ doit être juste");
            Assert.That(recit.Salles.SelectMany(s => s.Portes).Select(p => p.Recompense), Does.Not.Contain((RecompenseDePorte?)RecompenseDePorte.Objet("armure")));
            var portes = new[] { PorteDeRun.VersUneSalle(RecompenseDePorte.Objet("armure")), PorteDeRun.VersUneSalle(RecompenseDePorte.Cuivre) };
            RecitDeRun faux = RunsDEssai.Copie(recit, salles: recit.Salles.Select((s, i) => i == 0 ? RunsDEssai.CopieDeLaSalle(s, portes: portes) : s));

            IReadOnlyList<string> fautes = EpreuveDeLaRun.Verifier(plan, butin, faux);

            Assert.That(fautes.Any(f => f.Contains("armure") && f.Contains("ne peut pas tenir")), string.Join(" | ", fautes));
        }

        // ------------------------------- l'étal fait connaître, le répertoire ne perd rien

        // Sur cent graines enchaînées, chaque objet dressé à un étal est connu à la run suivante, acheté ou non ; les
        // rencontres d'une run sont ses objets d'étal hors du répertoire ; le répertoire ne perd jamais un objet.
        [Test]
        public void ChaqueObjetDresseAUnEtalEstConnuALaRunSuivanteEtLeRepertoireNeRetrecitJamais()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            EtatDuJoueur etat = EtatDuJoueur.Depart(butin);
            int rencontres = 0, grandi = 0;

            for (ulong graine = 1; graine <= 100; graine++)
            {
                Run run = RunsDEssai.Jouer(plan, butin, graine, etat);
                EtatDuJoueur suivant = run.EtatSuivant;
                string ou = $"graine {graine}";
                List<Objet> dresses = run.Recit.Haltes.SelectMany(h => h.Etal).Select(o => o.Objet).Distinct().ToList();

                Assert.That(suivant.Repertoire, Is.SupersetOf(dresses), $"{ou} : un objet dressé à l'étal n'est pas connu à la run suivante");
                Assert.That(suivant.Repertoire, Is.SupersetOf(etat.Repertoire), $"{ou} : le répertoire perd un objet");
                Assert.That(run.Rencontres, Is.EquivalentTo(dresses.Where(o => !etat.Connait(o))), $"{ou} : les rencontres ne sont pas les objets d'étal hors du répertoire");
                Assert.That(run.Recit.Rencontres, Is.EqualTo(run.Rencontres), ou);
                rencontres += run.Rencontres.Count;
                grandi += suivant.Repertoire.Count > etat.Repertoire.Count ? 1 : 0;
                etat = suivant;
            }
            Assert.That(rencontres, Is.GreaterThan(0), "aucune rencontre : l'échantillon ne prouve rien");
            Assert.That(grandi, Is.GreaterThan(0), "le répertoire n'a jamais grandi");
            Assert.That(etat.Repertoire, Has.Count.EqualTo(butin.Objets.Count), "cent runs ne rendent pas le répertoire complet");
        }

        // Ce qu'une run rencontre ne compte que pour les suivantes : elle tire avec le répertoire de son départ.
        [Test]
        public void LeRepertoireDUneRunEstCeluiDeSonDepart()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            int apresUneRencontre = 0;

            for (ulong graine = 1; graine <= DeuxCents; graine++)
            {
                Run run = RunsDEssai.Jouer(plan, butin, graine, EtatDuJoueur.Depart(butin));
                Assert.That(run.EtatDeDepart.Repertoire, Is.EqualTo(butin.Depart), $"graine {graine} : le répertoire du départ a bougé pendant la run");
                RecitDeRun recit = run.Recit;
                if (recit.Haltes.Count == 0 || recit.Haltes[0].Etal.All(o => run.EtatDeDepart.Connait(o.Objet)))
                {
                    continue;
                }
                foreach (SalleJouee salle in recit.Salles.Where(s => s.Serie > 0 && s.Donne != null))
                {
                    apresUneRencontre++;
                    Assert.That(butin.Depart, Does.Contain(salle.Donne), $"graine {graine}, {salle.Nom} : un objet rencontré pendant la run est donné par la même run");
                }
            }
            Assert.That(apresUneRencontre, Is.GreaterThan(0), "aucun objet donné après une rencontre : le test ne prouve rien");
        }

        [Test]
        public void MemeGraineMemeRepertoireMemeGardeMemesChoixMemeRun()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            EtatDuJoueur etat = RunsDEssai.Jouer(plan, butin, 3, EtatDuJoueur.Depart(butin)).EtatSuivant;
            Assert.That(etat.Gardes, Is.Not.Empty, "l'état ne garde rien : le test ne prouve rien");
            int differentes = 0;

            for (ulong graine = 1; graine <= 20; graine++)
            {
                IReadOnlyList<string> premier = JoueurDeRun.Jouer(plan, butin, graine, etat).Lignes();
                Butin autre = RunsDEssai.Butin();
                EtatDuJoueur relu = EtatDuJoueur.Lire(etat.Ecrire(), autre);
                Assert.That(JoueurDeRun.Jouer(RunsDEssai.Plan(), autre, graine, relu).Lignes(), Is.EqualTo(premier), $"graine {graine}");
                differentes += JoueurDeRun.Jouer(plan, butin, graine).Lignes().SequenceEqual(premier) ? 0 : 1;
            }
            Assert.That(differentes, Is.GreaterThan(0), "un autre état redonne toujours la même run");
        }

        // Rouge d'abord : sur deux cents graines, le fichier d'essai lu sans genre fait jouer les mêmes runs, ligne de récit
        // pour ligne, et laisse le même répertoire à l'état suivant.
        [Test]
        public void UnFichierSansGenreJoueLesMemesRunsEtLeMemeRepertoire()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin avec = RunsDEssai.Butin();
            Butin sans = Butin.Lire(RunsDEssai.TexteSansGenre(RunsDEssai.CheminDesObjets));
            Assert.That(avec.Genres, Is.Not.Empty, "le fichier d'essai n'a aucun genre : le test ne prouve rien");
            Assert.That(sans.Genres, Is.Empty);
            int lignes = 0;

            for (ulong graine = 1; graine <= DeuxCents; graine++)
            {
                Run runAvec = RunsDEssai.Jouer(plan, avec, graine, EtatDuJoueur.Depart(avec));
                Run runSans = RunsDEssai.Jouer(plan, sans, graine, EtatDuJoueur.Depart(sans));
                IReadOnlyList<string> recit = runAvec.Recit.Lignes();
                lignes += recit.Count;
                Assert.That(runSans.Recit.Lignes(), Is.EqualTo(recit), $"graine {graine}");
                Assert.That(runSans.EtatSuivant.Repertoire.Select(o => o.Nom), Is.EqualTo(runAvec.EtatSuivant.Repertoire.Select(o => o.Nom)), $"graine {graine}");
            }
            Assert.That(lignes, Is.GreaterThan(0), "aucune ligne de récit : le test ne prouve rien");
        }

        // ------------------------------- le tirage dans un répertoire

        [Test]
        public void LeTirageNeRendQueDesObjetsDuRepertoire()
        {
            Butin butin = RunsDEssai.Butin();
            var equipement = new Equipement(butin);
            var tirage = new Tirage(butin, 7);
            for (int i = 0; i < 1000; i++)
            {
                Assert.That(butin.Depart, Does.Contain(tirage.Tirer(equipement, butin.Depart)));
                foreach (string emplacement in butin.Emplacements)
                {
                    Assert.That(butin.Depart, Does.Contain(tirage.TirerDansLEmplacement(equipement, emplacement, null, butin.Depart)));
                }
            }
            Objet[] sansArmure = butin.Depart.Where(o => o.Emplacement != "armure").ToArray();
            Assert.That(tirage.PeutTirerDansLEmplacement(equipement, "armure", null, sansArmure), Is.False, "un emplacement sans objet du répertoire est tirable");
            Assert.That(tirage.TirerDansLEmplacement(equipement, "armure", null, sansArmure), Is.Null);
            Assert.That(tirage.PeutTirerDansLEmplacement(equipement, "armure"), Is.True, "sans répertoire, tout le butin compte");
        }

        // Dans l'arme, le répertoire n'a qu'un commun et un légendaire : seules leurs raretés ont une part, selon leurs
        // poids lus dans le fichier (60 / 70 et 10 / 70), à deux points près sur dix mille tirages.
        [Test]
        public void LesRaretesSansObjetDuRepertoireNOntPasDePart()
        {
            Butin butin = RunsDEssai.Butin();
            Objet[] repertoire = { RunsDEssai.Trouve(butin, "hache-rouillee"), RunsDEssai.Trouve(butin, "fendoir-hurlant") };
            var tirage = new Tirage(butin, 11);
            var equipement = new Equipement(butin);
            var compte = new Dictionary<Rarete, int> { [Rarete.Commun] = 0, [Rarete.Rare] = 0, [Rarete.Legendaire] = 0 };
            for (int i = 0; i < 10000; i++)
            {
                compte[tirage.TirerDansLEmplacement(equipement, "arme", null, repertoire)!.Rarete]++;
            }
            double somme = butin.Poids(Rarete.Commun) + butin.Poids(Rarete.Legendaire);
            Assert.That(compte[Rarete.Rare], Is.EqualTo(0), "un rare hors du répertoire sort");
            Assert.That(compte[Rarete.Commun] / 10000.0, Is.EqualTo(butin.Poids(Rarete.Commun) / somme).Within(0.02));
            Assert.That(compte[Rarete.Legendaire] / 10000.0, Is.EqualTo(butin.Poids(Rarete.Legendaire) / somme).Within(0.02));
        }
    
        // ------------------------------- une suite de runs

        // Vingt suites de dix runs, le joueur simulé tombant comme le relevé le fait tomber : chaque suite est acceptée,
        // le répertoire d'une run contient celui de la précédente et chaque objet dressé à ses étals, et la run du
        // répertoire complet est la première qui finit en connaissant tout le butin. L'échantillon doit compter des
        // chutes, des victoires, des rencontres, une suite complète et une suite qui ne l'est pas.
        [Test]
        public void DansUneSuiteChaqueObjetDEtalEstConnuALaSuivanteEtLeRepertoireNeRetrecitJamais()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            int chutes = 0, victoires = 0, rencontres = 0, completes = 0, incompletes = 0, rencontresDonnees = 0, portesDeRencontre = 0;

            for (ulong graine = 1; graine <= 20; graine++)
            {
                SuiteDeRuns suite = SuiteDeRuns.Jouer(plan, butin, graine, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
                string ou = $"suite {graine}";
                Assert.That(suite.Runs, Has.Count.EqualTo(SuiteDeRuns.RunsParDefaut), ou);
                Assert.That(suite.Fautes, Is.Empty, $"{ou} :\n{string.Join("\n", suite.Fautes)}");
                Assert.That(suite.Accepte, Is.True, ou);
                Assert.That(suite.Runs[0].Recit.Repertoire, Is.EqualTo(butin.Depart), $"{ou} : la première run ne part pas du départ");

                int complete = -1;
                for (int k = 0; k < suite.Runs.Count; k++)
                {
                    RecitDeRun recit = suite.Runs[k].Recit;
                    chutes += recit.Fin == FinDeRun.Morte ? 1 : 0;
                    victoires += recit.Fin == FinDeRun.Finie ? 1 : 0;
                    rencontres += recit.Rencontres.Count;
                    // Un objet posé sur un seuil hors du départ du butin n'a pu être connu que par l'étal d'une run d'avant.
                    rencontresDonnees += recit.Salles.Count(s => s.Donne != null && !butin.Depart.Contains(s.Donne));
                    portesDeRencontre += recit.Salles.Count(s => s.Promesse.Nature == NatureDeRecompense.Objet && s.Donne != null && !butin.Depart.Contains(s.Donne));
                    if (complete < 0 && recit.Repertoire!.Union(recit.Rencontres).Distinct().Count() == butin.Objets.Count)
                    {
                        complete = k + 1;
                    }
                    if (k == 0)
                    {
                        continue;
                    }
                    RecitDeRun avant = suite.Runs[k - 1].Recit;
                    Assert.That(recit.Repertoire, Is.SupersetOf(avant.Repertoire!), $"{ou}, run {k + 1} : le répertoire perd un objet");
                    Assert.That(recit.Repertoire, Is.SupersetOf(avant.Haltes.SelectMany(h => h.Etal).Select(o => o.Objet).Distinct()),
                        $"{ou}, run {k + 1} : un objet dressé à l'étal de la run d'avant n'est pas connu");
                }
                Assert.That(suite.RunDuRepertoireComplet, Is.EqualTo(complete), ou);
                Assert.That(suite.EtatFinal.Repertoire, Is.SupersetOf(suite.Runs[suite.Runs.Count - 1].Recit.Repertoire!), ou);
                completes += complete > 0 ? 1 : 0;
                incompletes += complete < 0 ? 1 : 0;
            }
            Assert.That(chutes, Is.GreaterThan(0), "aucune chute");
            Assert.That(victoires, Is.GreaterThan(0), "aucune victoire");
            Assert.That(rencontres, Is.GreaterThan(0), "aucune rencontre");
            Assert.That(rencontresDonnees, Is.GreaterThan(0), "aucun seuil ne pose un objet rencontré à une run d'avant");
            Assert.That(portesDeRencontre, Is.GreaterThan(0), "aucune porte ne donne un objet rencontré à une run d'avant");
            Assert.That(completes, Is.GreaterThan(0), "aucune suite ne rend le répertoire complet");
            Assert.That(incompletes, Is.GreaterThan(0), "toutes les suites rendent le répertoire complet : le -1 n'est jamais éprouvé");
        }

        [Test]
        public void MemeGraineMemeSuite()
        {
            SuiteDeRuns a = SuiteDeRuns.Jouer(RunsDEssai.Plan(), RunsDEssai.Butin(), 1, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
            SuiteDeRuns b = SuiteDeRuns.Jouer(RunsDEssai.Plan(), RunsDEssai.Butin(), 1, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
            SuiteDeRuns c = SuiteDeRuns.Jouer(RunsDEssai.Plan(), RunsDEssai.Butin(), 2, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);

            Assert.That(b.Runs.Select(r => r.Graine), Is.EqualTo(a.Runs.Select(r => r.Graine)));
            Assert.That(b.Runs.SelectMany(r => r.Recit.Lignes()), Is.EqualTo(a.Runs.SelectMany(r => r.Recit.Lignes())));
            Assert.That(b.RunDuRepertoireComplet, Is.EqualTo(a.RunDuRepertoireComplet));
            Assert.That(c.Runs.SelectMany(r => r.Recit.Lignes()), Is.Not.EqualTo(a.Runs.SelectMany(r => r.Recit.Lignes())), "une autre graine joue la même suite");
        }

        // Une suite juste, faussée : un répertoire qui perd un objet, un objet d'étal oublié à la run suivante, des
        // rencontres oubliées, une première run hors du départ, un répertoire qui gagne un objet jamais dressé.
        [Test]
        public void UneSuiteFausseeEstVue()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            SuiteDeRuns suite = SuiteDeRuns.Jouer(plan, butin, 1, SuiteDeRuns.RunsParDefaut, SuiteDeRuns.ChuteParDefaut);
            Assert.That(suite.Fautes, Is.Empty, "la suite de départ doit être juste");
            int k = suite.Runs.ToList().FindIndex(r => r.Recit.Rencontres.Count > 0);
            Assert.That(k, Is.GreaterThanOrEqualTo(0).And.LessThan(suite.Runs.Count - 1), "aucune run ne rencontre avant la dernière : le test ne prouve rien");
            RunDeLaSuite avant = suite.Runs[k];
            RunDeLaSuite apres = suite.Runs[k + 1];
            Objet perdu = avant.Recit.Repertoire![0];
            Objet rencontre = avant.Recit.Rencontres[0];

            List<RunDeLaSuite> Avec(int indice, RecitDeRun recit) =>
                suite.Runs.Select((r, i) => i == indice ? new RunDeLaSuite(r.Numero, r.Graine, recit) : r).ToList();
            IReadOnlyList<string> Fautes(List<RunDeLaSuite> runs) => SuiteDeRuns.Verifier(plan, butin, runs);

            Assert.That(Fautes(Avec(k + 1, RunsDEssai.Copie(apres.Recit, repertoire: apres.Recit.Repertoire!.Where(o => o != perdu).ToArray()))),
                Has.Some.Contain("perd").And.Contain(perdu.Nom));
            Assert.That(Fautes(Avec(k + 1, RunsDEssai.Copie(apres.Recit, repertoire: apres.Recit.Repertoire!.Where(o => o != rencontre).ToArray()))),
                Has.Some.Contain("dressé à un étal").And.Contain(rencontre.Nom));
            Assert.That(Fautes(Avec(k, RunsDEssai.Copie(avant.Recit, rencontres: new Objet[0]))), Has.Some.Contain("rencontré"));
            Assert.That(Fautes(Avec(0, RunsDEssai.Copie(suite.Runs[0].Recit, repertoire: butin.Objets))), Has.Some.Contain("ne part pas du départ"));

            // Un répertoire qui gagne un objet qu'aucun étal de la run d'avant n'a dressé.
            int incomplet = suite.Runs.ToList().FindIndex(r => r.Numero > 1 && r.Recit.Repertoire!.Count < butin.Objets.Count);
            Assert.That(incomplet, Is.GreaterThan(0), "aucune run après la première n'a un répertoire incomplet : le test ne prouve rien");
            RunDeLaSuite courte = suite.Runs[incomplet];
            Objet inconnu = butin.Objets.First(o => !courte.Recit.Repertoire!.Contains(o));
            Assert.That(Fautes(Avec(incomplet, RunsDEssai.Copie(courte.Recit, repertoire: courte.Recit.Repertoire!.Append(inconnu).ToArray()))),
                Has.Some.Contain("gagne").And.Contain(inconnu.Nom));
        }

        // Trois runs chaînées, chacune tombée dans sa première salle : aucun objet n'est donné, la suite ne prouve rien.
        // Une suite de zéro run n'est jamais acceptée.
        [Test]
        public void UneSuiteOuAucunObjetNEstDonneEchoue()
        {
            PlanDeRun plan = RunsDEssai.Plan();
            Butin butin = RunsDEssai.Butin();
            EtatDuJoueur etat = EtatDuJoueur.Depart(butin);
            var runs = new List<RunDeLaSuite>();
            for (int i = 1; i <= 3; i++)
            {
                var run = new Run(plan, butin, (ulong)i, etat);
                run.Mourir();
                runs.Add(new RunDeLaSuite(i, (ulong)i, run.Recit));
                etat = run.EtatSuivant;
            }

            IReadOnlyList<string> fautes = SuiteDeRuns.Verifier(plan, butin, runs);

            Assert.That(fautes, Is.EqualTo(new[] { "aucun objet n'a été donné de toute la suite : elle ne prouve rien" }));
            SuiteDeRuns vide = SuiteDeRuns.Jouer(plan, butin, 1, 0, SuiteDeRuns.ChuteParDefaut);
            Assert.That(vide.Accepte, Is.False, "une suite de zéro run ne prouve rien");
            Assert.That(vide.RunDuRepertoireComplet, Is.EqualTo(-1));
        }
    }
}
