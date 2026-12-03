using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Les douze salles de la run, `unity/Assets/Larsen/Salles/Run/` : trois séries de quatre fichiers, nommés par leur
    // série (`serie-1-salle-1.txt` à `serie-3-salle-4.txt`).
    //   - Le dossier est jugé en entier par `Fautes` : douze fichiers aux noms attendus, chacun accepté par le cœur avec les
    //     types du catalogue et les entrées de la scène, chaque vague avec ses temps (`apres`), chaque ennemi avec son
    //     entrée. Un dossier jugé n'est jamais lu par un cas par fichier : un dossier vide ne donnerait aucun cas, et le
    //     test passerait.
    //   - Les bornes de chaque série sont lues dans les fichiers (`FautesDesBornes`) : le nombre de vagues et d'ennemis,
    //     les types, la première vague au temps de la règle, la dernière au plus tard au temps de la règle.
    //   - Le répit : chaque salle jouée aux mesures de l'arène (`SalleLivreeEnEssai`) laisse un héros immobile sans coup
    //     pendant `tempsAvantLePremierCoup` temps, lus dans les réglages de la salle, sans contrainte comme sous celle
    //     qui presse les vagues, lue dans le fichier de run du jeu.
    // Chaque contrôle a son cas qui échoue : une faute posée dans un fichier copié est vue.
    public class SallesDeLaRunTests
    {
        const int SERIES = 3;
        const int SALLES_PAR_SERIE = 4;
        const int NOMBRE_DE_SALLES = SERIES * SALLES_PAR_SERIE;
        // La règle : la première vague part 8 temps après l'ouverture.
        const int PREMIERE_VAGUE_APRES = 8;
        // La règle : la dernière vague part au plus tard 64 temps après l'ouverture (32 s à 120 battements par minute).
        const int DERNIERE_VAGUE_AU_PLUS_TARD = 64;
        // La règle : série 1, 2 vagues et 3 à 5 ennemis, un seul type par salle ; série 2, 3 vagues et 5 à 7 ennemis, deux
        // types mêlés ; série 3, 3 ou 4 vagues et 7 à 9 ennemis, les trois types. Série 1 : le contact d'abord, le tireur
        // puis le lourd présentés seuls (salles 1 à 3).
        static readonly (int vaguesMin, int vaguesMax, int ennemisMin, int ennemisMax, int types)[] BORNES =
        {
            (2, 2, 3, 5, 1),
            (3, 3, 5, 7, 2),
            (3, 4, 7, 9, 3),
        };
        static readonly string[] TYPES_SEULS_DE_LA_SERIE_1 = { "contact", "tireur", "lourd" };
        static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        static readonly Regex NOM_D_UNE_SALLE = new Regex(@"^serie-([1-3])-salle-([1-4])\.txt$");
        static readonly Vector3 AILLEURS = new Vector3(-600, 0, -600);
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués après l'ouverture : bien plus que ce qu'il faut à la première vague de chaque salle pour entrer et
        // frapper, le lourd compris.
        const int TEMPS_JOUES = 48;

        static string DossierDesSalles => Path.Combine(Application.dataPath, "Larsen", "Salles", "Run");

        static string NomDeLaSalle(int serie, int salle) => "serie-" + serie + "-salle-" + salle + ".txt";

        static IEnumerable<string> NomsAttendus() =>
            Enumerable.Range(1, SERIES).SelectMany(s => Enumerable.Range(1, SALLES_PAR_SERIE).Select(n => NomDeLaSalle(s, n)));

        static List<string> TypesDuCatalogue() => TroisEnnemisTests.CatalogueLivre().Noms();

        // Les salles livrées : nom du fichier → texte.
        static Dictionary<string, string> Livrees()
        {
            Assert.That(Directory.Exists(DossierDesSalles), Is.True, "le dossier des salles n'est pas à " + DossierDesSalles);
            var salles = Directory.EnumerateFiles(DossierDesSalles, "*.txt").ToDictionary(f => Path.GetFileName(f), f => File.ReadAllText(f, System.Text.Encoding.UTF8));
            Assert.That(salles, Has.Count.EqualTo(NOMBRE_DE_SALLES), "le dossier des salles n'a pas " + NOMBRE_DE_SALLES + " fichiers");
            return salles;
        }

        // Les fautes du dossier `dossier` : aucune quand il a ses douze fichiers aux noms attendus, que le cœur accepte
        // chacun avec ces types et ces entrées, que chaque vague a ses temps (`apres`) et chaque ennemi son entrée.
        static List<string> Fautes(string dossier, IReadOnlyCollection<string> types, IReadOnlyCollection<string> entrees)
        {
            var fautes = new List<string>();
            if (!Directory.Exists(dossier))
            {
                fautes.Add("le dossier des salles est absent : " + dossier);
                return fautes;
            }
            var fichiers = Directory.EnumerateFiles(dossier, "*.txt").OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (fichiers.Count != NOMBRE_DE_SALLES)
                fautes.Add("le dossier des salles a " + fichiers.Count + " fichiers au lieu de " + NOMBRE_DE_SALLES);
            var noms = fichiers.Select(f => Path.GetFileName(f)).ToList();
            foreach (var attendu in NomsAttendus().Where(n => !noms.Contains(n)))
                fautes.Add("la salle " + attendu + " manque");
            foreach (var inattendu in noms.Where(n => !NOM_D_UNE_SALLE.IsMatch(n)))
                fautes.Add("le fichier " + inattendu + " n'est pas nommé par sa série");
            foreach (var fichier in fichiers)
            {
                string nom = Path.GetFileName(fichier);
                Salle salle;
                try
                {
                    salle = Salle.Lire(File.ReadAllText(fichier, System.Text.Encoding.UTF8), types, entrees);
                }
                catch (SalleRefusee refus)
                {
                    fautes.Add(nom + " : " + refus.Message);
                    continue;
                }
                for (int i = 0; i < salle.Vagues.Count; i++)
                {
                    var vague = salle.Vagues[i];
                    if (vague.TempsApres < 0)
                        fautes.Add(nom + " : la vague " + (i + 1) + " n'a pas d'apres (ligne " + vague.Ligne + ") : une salle ne doit pas s'arrêter sur un joueur qui fuit");
                    foreach (var ennemi in vague.Ennemis.Where(e => e.Entree == null))
                        fautes.Add(nom + " : un ennemi (" + ennemi.Type + ") de la vague " + (i + 1) + " ne nomme pas son entrée (ligne " + vague.Ligne + ")");
                }
            }
            return fautes;
        }

        // Les bornes de série dépassées par les fichiers de `dossier` que le cœur accepte (les autres sont l'affaire de
        // `Fautes`) : vagues, ennemis, types, première vague, dernière vague au plus tard.
        static List<string> FautesDesBornes(string dossier, IReadOnlyCollection<string> types, IReadOnlyCollection<string> entrees)
        {
            var fautes = new List<string>();
            int lues = 0;
            if (Directory.Exists(dossier))
            {
                foreach (var fichier in Directory.EnumerateFiles(dossier, "*.txt").OrderBy(f => f, StringComparer.Ordinal))
                {
                    string nom = Path.GetFileName(fichier);
                    var nommee = NOM_D_UNE_SALLE.Match(nom);
                    if (!nommee.Success) continue;
                    Salle salle;
                    try
                    {
                        salle = Salle.Lire(File.ReadAllText(fichier, System.Text.Encoding.UTF8), types, entrees);
                    }
                    catch (SalleRefusee)
                    {
                        continue;
                    }
                    lues++;
                    int serie = int.Parse(nommee.Groups[1].Value);
                    int rang = int.Parse(nommee.Groups[2].Value);
                    var bornes = BORNES[serie - 1];
                    int vagues = salle.Vagues.Count;
                    if (vagues < bornes.vaguesMin || vagues > bornes.vaguesMax)
                        fautes.Add(nom + " : " + vagues + " vagues, la série " + serie + " en veut " + bornes.vaguesMin + " à " + bornes.vaguesMax);
                    if (salle.NombreDEnnemis < bornes.ennemisMin || salle.NombreDEnnemis > bornes.ennemisMax)
                        fautes.Add(nom + " : " + salle.NombreDEnnemis + " ennemis, la série " + serie + " en veut " + bornes.ennemisMin + " à " + bornes.ennemisMax);
                    var typesDeLaSalle = salle.Vagues.SelectMany(v => v.Ennemis).Select(e => e.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();
                    if (typesDeLaSalle.Count != bornes.types)
                        fautes.Add(nom + " : " + typesDeLaSalle.Count + " types (" + string.Join(", ", typesDeLaSalle) + "), la série " + serie + " en veut " + bornes.types);
                    if (serie == 1 && rang <= TYPES_SEULS_DE_LA_SERIE_1.Length && !(typesDeLaSalle.Count == 1 && typesDeLaSalle[0] == TYPES_SEULS_DE_LA_SERIE_1[rang - 1]))
                        fautes.Add(nom + " : la salle présente le type " + TYPES_SEULS_DE_LA_SERIE_1[rang - 1] + " seul, elle a " + string.Join(", ", typesDeLaSalle));
                    if (salle.Vagues[0].TempsApres != PREMIERE_VAGUE_APRES)
                        fautes.Add(nom + " : la première vague part " + salle.Vagues[0].TempsApres + " temps après l'ouverture au lieu de " + PREMIERE_VAGUE_APRES);
                    var auPlusTard = salle.DepartsAuPlusTard();
                    if (auPlusTard.Any(t => t < 0))
                        fautes.Add(nom + " : une vague ne part jamais seule : la salle s'arrête sur un joueur qui fuit");
                    else if (auPlusTard[auPlusTard.Count - 1] > DERNIERE_VAGUE_AU_PLUS_TARD)
                        fautes.Add(nom + " : la dernière vague part au plus tard au temps " + auPlusTard[auPlusTard.Count - 1] + ", après le temps " + DERNIERE_VAGUE_AU_PLUS_TARD);
                }
            }
            if (lues == 0) fautes.Add("aucune salle lue dans " + dossier + " : les bornes ne prouvent rien");
            return fautes;
        }

        // Ce que `jugement` rend d'un dossier temporaire qui contient `salles` (nom → texte), détruit après.
        static T DansUnDossier<T>(Dictionary<string, string> salles, Func<string, T> jugement)
        {
            string dossier = Path.Combine(Path.GetTempPath(), "larsen-salles-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dossier);
            try
            {
                foreach (var salle in salles) File.WriteAllText(Path.Combine(dossier, salle.Key), salle.Value, new System.Text.UTF8Encoding(false));
                return jugement(dossier);
            }
            finally
            {
                Directory.Delete(dossier, true);
            }
        }

        // Les salles livrées, dont le fichier `nom` passe par `change` ; le changement doit toucher le texte.
        static Dictionary<string, string> Changee(string nom, Func<string, string> change)
        {
            var salles = new Dictionary<string, string>(Livrees());
            string avant = salles[nom];
            salles[nom] = change(avant);
            Assert.That(salles[nom], Is.Not.EqualTo(avant), "le changement de " + nom + " ne touche pas son texte : le cas ne prouve rien");
            return salles;
        }

        static Func<string, string> Remplace(string ancien, string nouveau) => texte =>
        {
            Assert.That(texte, Does.Contain(ancien), "« " + ancien + " » n'est pas dans le texte : le cas ne prouve rien");
            int i = texte.IndexOf(ancien, StringComparison.Ordinal);
            return texte.Substring(0, i) + nouveau + texte.Substring(i + ancien.Length);
        };

        static Func<string, string> RemplaceTout(string ancien, string nouveau) => texte =>
        {
            Assert.That(texte, Does.Contain(ancien), "« " + ancien + " » n'est pas dans le texte : le cas ne prouve rien");
            return texte.Replace(ancien, nouveau);
        };

        // ------------------------------- le dossier et ses douze fichiers

        [Test]
        public void LesDouzeSallesSontAccepteesAvecLesTypesDuCatalogueEtLesEntreesDeLaScene()
        {
            var fautes = Fautes(DossierDesSalles, TypesDuCatalogue(), ENTREES);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void UnDossierVideOuAbsentEstUneFaute()
        {
            var types = TypesDuCatalogue();
            var vide = DansUnDossier(new Dictionary<string, string>(), d => Fautes(d, types, ENTREES));
            Assert.That(vide, Is.Not.Empty, "un dossier vide passe");
            Assert.That(string.Join("\n", vide), Does.Contain("0 fichiers"));
            var absent = Fautes(Path.Combine(Path.GetTempPath(), "larsen-salles-absent-" + Guid.NewGuid().ToString("N")), types, ENTREES);
            Assert.That(absent, Is.Not.Empty, "un dossier absent passe");
            Assert.That(FautesDesBornes(Path.Combine(Path.GetTempPath(), "larsen-salles-absent-" + Guid.NewGuid().ToString("N")), types, ENTREES), Is.Not.Empty, "des bornes sans salle passent");
            Assert.That(DansUnDossier(new Dictionary<string, string>(), d => FautesDesBornes(d, types, ENTREES)), Is.Not.Empty, "des bornes sans salle passent");
        }

        [Test]
        public void UnDossierSansDouzeFichiersEstUneFaute()
        {
            var types = TypesDuCatalogue();
            var onze = new Dictionary<string, string>(Livrees());
            onze.Remove(NomDeLaSalle(2, 3));
            var fautes = DansUnDossier(onze, d => Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain("11 fichiers").And.Contain(NomDeLaSalle(2, 3)));

            var treize = new Dictionary<string, string>(Livrees()) { ["serie-4-salle-1.txt"] = Livrees()[NomDeLaSalle(1, 1)] };
            fautes = DansUnDossier(treize, d => Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain("13 fichiers").And.Contain("serie-4-salle-1.txt"));

            var mal = new Dictionary<string, string>(Livrees());
            mal["salle-un.txt"] = mal[NomDeLaSalle(1, 1)];
            mal.Remove(NomDeLaSalle(1, 1));
            fautes = DansUnDossier(mal, d => Fautes(d, types, ENTREES));
            Assert.That(string.Join("\n", fautes), Does.Contain(NomDeLaSalle(1, 1) + " manque").And.Contain("salle-un.txt"));
        }

        // Chaque faute posée dans un fichier copié est vue, avec son nom et sa raison.
        [Test]
        public void UneSalleFausseDansLeDossierEstVue()
        {
            var types = TypesDuCatalogue();
            var cas = new (string libelle, Dictionary<string, string> salles, string[] dit)[]
            {
                ("un type inconnu", Changee(NomDeLaSalle(1, 1), Remplace("contact@nord-est", "dragon@nord-est")), new[] { NomDeLaSalle(1, 1), "dragon" }),
                ("une entrée inconnue", Changee(NomDeLaSalle(2, 2), Remplace("@nord-est", "@centre")), new[] { NomDeLaSalle(2, 2), "centre" }),
                ("une vague sans apres, seulement restants", Changee(NomDeLaSalle(2, 1), Remplace("apres 24 restants 1 : tireur@sud-est", "restants 1 : tireur@sud-est")), new[] { NomDeLaSalle(2, 1), "n'a pas d'apres" }),
                ("une vague qui ne part jamais", Changee(NomDeLaSalle(3, 4), Remplace("apres 12 restants 2 : lourd@nord-ouest", "restants 2 : lourd@nord-ouest")), new[] { NomDeLaSalle(3, 4), "n'a pas d'apres" }),
                ("un ennemi sans entrée", Changee(NomDeLaSalle(1, 1), Remplace("contact@nord-est contact@nord-ouest", "contact contact@nord-ouest")), new[] { NomDeLaSalle(1, 1), "ne nomme pas son entrée" }),
                ("une salle vide", Changee(NomDeLaSalle(3, 3), _ => "# rien\n"), new[] { NomDeLaSalle(3, 3), "vide" }),
            };
            foreach (var c in cas)
            {
                var fautes = DansUnDossier(c.salles, d => Fautes(d, types, ENTREES));
                Assert.That(fautes, Is.Not.Empty, c.libelle + " passe");
                foreach (var mot in c.dit)
                    Assert.That(string.Join("\n", fautes), Does.Contain(mot), c.libelle + " : la faute ne dit pas « " + mot + " »");
            }
        }

        // ------------------------------- les bornes de chaque série

        [Test]
        public void ChaqueSalleTientLesBornesDeSaSerie()
        {
            var fautes = FautesDesBornes(DossierDesSalles, TypesDuCatalogue(), ENTREES);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Le relevé des bornes lues, pour la PR : une ligne par salle.
        [Test]
        public void LesBornesSontLuesDansChaqueFichier()
        {
            var types = TypesDuCatalogue();
            int lues = 0;
            foreach (var salle in Livrees().OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                var donnees = Salle.Lire(salle.Value, types, ENTREES);
                var auPlusTard = donnees.DepartsAuPlusTard();
                TestContext.WriteLine(salle.Key + " : " + donnees.Vagues.Count + " vagues, " + donnees.NombreDEnnemis + " ennemis, départs au plus tard " + string.Join(", ", auPlusTard));
                lues++;
            }
            Assert.That(lues, Is.EqualTo(NOMBRE_DE_SALLES));
        }

        // Chaque borne dépassée dans un fichier copié est vue.
        [Test]
        public void UneBorneDepasseeEstVue()
        {
            var types = TypesDuCatalogue();
            var cas = new (string libelle, Dictionary<string, string> salles, string dit)[]
            {
                ("une vague de trop en série 1", Changee(NomDeLaSalle(1, 1), t => t + "vague apres 8 : contact@sud-est\n"), "vagues"),
                ("une vague de moins en série 2", Changee(NomDeLaSalle(2, 1), Remplace("vague apres 24 restants 1 : tireur@nord-est contact@nord-ouest", "")), "vagues"),
                ("trop d'ennemis en série 1", Changee(NomDeLaSalle(1, 1), Remplace("contact@sud-est", "contact@sud-est contact@sud-est contact@sud-ouest contact@sud-ouest")), "ennemis"),
                ("la première vague à 9 temps", Changee(NomDeLaSalle(1, 1), Remplace("vague apres 8 :", "vague apres 9 :")), "première vague"),
                ("la dernière vague après le temps 64", Changee(NomDeLaSalle(1, 4), Remplace("apres 24", "apres 60")), "au plus tard"),
                ("une vague qui ne part jamais seule", Changee(NomDeLaSalle(3, 4), Remplace("apres 12 restants 2 : lourd@nord-ouest", "restants 2 : lourd@nord-ouest")), "ne part jamais seule"),
                ("deux types en série 1", Changee(NomDeLaSalle(1, 1), Remplace("contact@sud-est", "tireur@sud-est")), "types"),
                ("un autre type que le tireur en salle 2 de la série 1", Changee(NomDeLaSalle(1, 2), RemplaceTout("tireur", "contact")), "tireur seul"),
                ("un seul type en série 2", Changee(NomDeLaSalle(2, 1), RemplaceTout("tireur", "contact")), "types"),
                ("sans lourd en série 3", Changee(NomDeLaSalle(3, 1), Remplace("lourd@nord-ouest", "contact@nord-ouest")), "types"),
            };
            foreach (var c in cas)
            {
                var fautes = DansUnDossier(c.salles, d => FautesDesBornes(d, types, ENTREES));
                Assert.That(fautes, Is.Not.Empty, c.libelle + " passe");
                Assert.That(string.Join("\n", fautes), Does.Contain(c.dit), c.libelle + " : la faute ne dit pas « " + c.dit + " »");
            }
        }

        // ------------------------------- le tableau de docs/REGLES.md

        const string TITRE_DES_SALLES = "## Les salles";
        const string TITRE_DU_TABLEAU = "### Les douze salles de la run";
        static readonly string[] ENTETES_DU_TABLEAU = { "série", "rang", "fichier", "vagues", "ennemis", "types", "départs au plus tard" };
        const int COLONNE_DU_FICHIER = 2;
        const int COLONNE_DES_TYPES = 5;
        const int COLONNE_DES_DEPARTS = 6;

        static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

        // Le texte de la sous-section « Les douze salles de la run » de docs/REGLES.md, titre compris.
        static string TableauDeLaDoc()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DES_SALLES);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DES_SALLES + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DU_TABLEAU);
            Assert.That(sousSection, Is.Not.Null, "docs/REGLES.md n'a pas de sous-section « " + TITRE_DU_TABLEAU + " »");
            return sousSection;
        }

        static string[] Cellules(string ligne) => ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();

        // Les lignes de salle du tableau : celles qui ont autant de cellules que d'en-têtes, la première étant un entier (la
        // série). L'en-tête et le filet n'en sont pas.
        static List<string[]> LignesDuTableau(string texte) =>
            texte.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("|")).Select(Cellules)
                .Where(c => c.Length == ENTETES_DU_TABLEAU.Length && int.TryParse(c[0], out _)).ToList();

        // Les fautes d'un tableau jugé contre `salles` (nom → texte) : ce que le cœur lit dans chaque fichier, calculé ici, est
        // ce que le tableau doit dire, cellule par cellule.
        static List<string> FautesDuTableau(string tableau, Dictionary<string, string> salles, IReadOnlyCollection<string> types)
        {
            var fautes = new List<string>();
            var lignes = LignesDuTableau(tableau);
            if (lignes.Count != NOMBRE_DE_SALLES)
                fautes.Add("le tableau a " + lignes.Count + " lignes de salle au lieu de " + NOMBRE_DE_SALLES);
            foreach (var nom in salles.Keys.OrderBy(n => n, StringComparer.Ordinal))
            {
                var siennes = lignes.Where(l => l[COLONNE_DU_FICHIER] == nom).ToList();
                if (siennes.Count == 0)
                {
                    fautes.Add("le tableau n'a pas de ligne pour " + nom);
                    continue;
                }
                if (siennes.Count > 1) fautes.Add("le tableau a " + siennes.Count + " lignes pour " + nom);
                var donnees = Salle.Lire(salles[nom], types, ENTREES);
                var rang = NOM_D_UNE_SALLE.Match(nom);
                var attendues = new[]
                {
                    rang.Groups[1].Value,
                    rang.Groups[2].Value,
                    nom,
                    donnees.Vagues.Count.ToString(),
                    donnees.NombreDEnnemis.ToString(),
                    string.Join(", ", donnees.Vagues.SelectMany(v => v.Ennemis).Select(e => e.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal)),
                    string.Join(", ", donnees.DepartsAuPlusTard()),
                };
                for (int c = 0; c < attendues.Length; c++)
                    if (siennes[0][c] != attendues[c])
                        fautes.Add(nom + " : colonne « " + ENTETES_DU_TABLEAU[c] + " » : le tableau dit « " + siennes[0][c] + " », le fichier « " + attendues[c] + " »");
            }
            foreach (var ligne in lignes.Where(l => !salles.ContainsKey(l[COLONNE_DU_FICHIER])))
                fautes.Add("le tableau parle de " + ligne[COLONNE_DU_FICHIER] + ", qui n'est pas un fichier du dossier");
            return fautes;
        }

        // Le tableau dont la cellule `colonne` de la ligne de `nom` est fausse d'un seul chiffre (ou d'un seul mot).
        static string Altere(string tableau, string nom, int colonne)
        {
            var lignes = tableau.Split('\n').ToList();
            int i = lignes.FindIndex(l => l.Trim().StartsWith("|") && Cellules(l).Length == ENTETES_DU_TABLEAU.Length && Cellules(l)[COLONNE_DU_FICHIER] == nom);
            Assert.That(i, Is.GreaterThanOrEqualTo(0), "le tableau n'a pas de ligne pour " + nom + " : le cas ne prouve rien");
            var cellules = Cellules(lignes[i]);
            string cellule = cellules[colonne];
            if (colonne == COLONNE_DU_FICHIER) cellule = "autre.txt";
            else if (colonne == COLONNE_DES_TYPES) cellule = cellule.StartsWith("contact") ? cellule.Replace("contact", "lourd") : "contact";
            else if (colonne == COLONNE_DES_DEPARTS) cellule = Regex.Replace(cellule, @"\d+$", m => (int.Parse(m.Value) + 1).ToString());
            else cellule = (int.Parse(cellule) + 1).ToString();
            cellules[colonne] = cellule;
            lignes[i] = "| " + string.Join(" | ", cellules) + " |";
            return string.Join("\n", lignes);
        }

        // Rouge d'abord : le tableau de docs/REGLES.md dit ce que le cœur lit dans chacun des douze fichiers.
        [Test]
        public void LeTableauDesDouzeSallesEstEgalAuxFichiers()
        {
            var fautes = FautesDuTableau(TableauDeLaDoc(), Livrees(), TypesDuCatalogue());
            Assert.That(fautes, Is.Empty, "le tableau des douze salles de docs/REGLES.md dit autre chose que les fichiers :\n" + string.Join("\n", fautes));
            Assert.That(LignesDuTableau(TableauDeLaDoc()), Has.Count.EqualTo(NOMBRE_DE_SALLES));
        }

        // Un tableau sans ligne, sans une ligne, avec une ligne en double, ou dont une cellule est fausse d'un seul chiffre est
        // vu : la comparaison lit chaque cellule.
        [Test]
        public void UnTableauSansLigneOuAltereEstVu()
        {
            var salles = Livrees();
            var types = TypesDuCatalogue();
            string tableau = TableauDeLaDoc();
            Assert.That(FautesDuTableau(tableau, salles, types), Is.Empty, "le tableau de la doc est déjà faux : les cas qui suivent ne prouvent rien");

            var sansLigne = string.Join("\n", tableau.Split('\n').Where(l => !l.Trim().StartsWith("|") || Cellules(l).Length != ENTETES_DU_TABLEAU.Length || !int.TryParse(Cellules(l)[0], out _)));
            Assert.That(sansLigne, Is.Not.EqualTo(tableau), "le cas du tableau sans ligne ne retire rien");
            Assert.That(string.Join("\n", FautesDuTableau(sansLigne, salles, types)), Does.Contain("0 lignes"), "un tableau sans ligne passe");

            var lignesDeSalle = tableau.Split('\n').Where(l => l.Trim().StartsWith("|") && int.TryParse(Cellules(l)[0], out _) && Cellules(l).Length == ENTETES_DU_TABLEAU.Length).ToList();
            var sansUne = string.Join("\n", tableau.Split('\n').Where(l => l != lignesDeSalle[0]));
            Assert.That(string.Join("\n", FautesDuTableau(sansUne, salles, types)), Does.Contain("11 lignes").And.Contain(NomDeLaSalle(1, 1)), "un tableau sans une ligne passe");
            var doublee = tableau + "\n" + lignesDeSalle[0];
            Assert.That(string.Join("\n", FautesDuTableau(doublee, salles, types)), Does.Contain("13 lignes").And.Contain("2 lignes pour " + NomDeLaSalle(1, 1)), "un tableau à une ligne en double passe");

            foreach (var nom in new[] { NomDeLaSalle(1, 1), NomDeLaSalle(2, 1), NomDeLaSalle(3, 4) })
            {
                for (int colonne = 0; colonne < ENTETES_DU_TABLEAU.Length; colonne++)
                {
                    string altere = Altere(tableau, nom, colonne);
                    Assert.That(altere, Is.Not.EqualTo(tableau), "le cas de " + nom + ", colonne " + ENTETES_DU_TABLEAU[colonne] + ", ne change rien");
                    var fautes = FautesDuTableau(altere, salles, types);
                    Assert.That(fautes, Is.Not.Empty, nom + " : une cellule fausse de la colonne « " + ENTETES_DU_TABLEAU[colonne] + " » passe");
                    Assert.That(string.Join("\n", fautes), Does.Contain(nom), nom + " : la faute de la colonne « " + ENTETES_DU_TABLEAU[colonne] + " » ne nomme pas la salle");
                }
            }
        }

        // ------------------------------- le répit, aux mesures de l'arène

        // Joue la salle de fichier `texte` aux mesures de la scène, sous les chiffres de contraintes `chiffres`, le héros
        // immobile : dans le cercle dès l'image où il y entre, puis, avec `auDepart`, posé à sa place de départ dès l'image
        // de l'ouverture. Jusqu'au premier coup résolu ou `TEMPS_JOUES` temps après l'ouverture.
        static PremierCoupTests.Releve Jouer(string texte, ReglagesDeLaSalle reglages, bool auDepart, ChiffresDesContraintes chiffres)
        {
            using (var essai = new SalleLivreeEnEssai(texte, reglages, AILLEURS))
            {
                var salle = essai.Salle;
                // La salle se lit à sa première image : ses vagues prennent ces chiffres.
                salle.Contraintes = chiffres;
                long ouverture = -1;
                double premier = -1;
                string auteur = null;
                var suivis = new HashSet<ControleDeLEnnemi>();
                salle.UneVagueEstPartie += _ =>
                {
                    foreach (var ennemi in salle.Ennemis)
                    {
                        if (!suivis.Add(ennemi)) continue;
                        var lui = ennemi;
                        lui.UnCoupEstResolu += issue =>
                        {
                            if (premier >= 0) return;
                            premier = essai.Maintenant;
                            auteur = lui.reglages.type + " (" + issue + ")";
                        };
                    }
                };

                essai.PlacerLeHerosDansLeCercle();
                Assert.That(salle.HerosDansLeCercle(), Is.True, "le héros n'est pas dans le cercle : il ne lance pas la salle");
                for (int i = 0; premier < 0; i++)
                {
                    double t = TEMPS_DE_L_ENTREE + (double)i / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                    if (ouverture >= 0 && t > ouverture + TEMPS_JOUES) break;
                    essai.Image(t);
                    if (ouverture < 0)
                    {
                        ouverture = salle.TempsDOuverture;
                        Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                        if (auDepart) essai.PlacerLeHerosAuDepart();
                    }
                }
                Assert.That(salle.VaguesParties, Is.GreaterThan(0), "aucune vague n'est entrée : le relevé ne prouve rien");
                var place = auDepart ? essai.DepartDuHeros : essai.DansLeCercle;
                Assert.That(Vector3.Distance(essai.Heros.transform.position, place), Is.LessThan(1e-3f), "le héros a bougé : il n'est plus immobile à sa place");
                return new PremierCoupTests.Releve(ouverture, premier, auteur);
            }
        }

        // Rouge d'abord : chaque salle laisse au moins le plancher de la donnée entre l'ouverture et le premier coup, que le
        // héros reste dans le cercle ou soit à sa place de départ.
        [Test]
        public void ChaqueSalleLaisseLePlancherAvantLePremierCoupSurUnHerosImmobile() => LePlancherTientSousLesChiffres(ChiffresDesContraintes.Aucune);

        // Le même répit sous la contrainte qui presse les vagues, telle que le fichier de run du jeu la déclare : chaque
        // salle laisse encore le plancher entre l'ouverture et le premier coup. Le facteur lu presse vraiment, sinon le
        // contrôle ne prouve rien.
        [Test]
        public void ChaqueSalleLaisseLePlancherAvecLesVaguesPressees()
        {
            var plan = PlanDeRun.LireFichier(Path.Combine(Application.dataPath, "Larsen", "Run", "RunDuJeu.txt"));
            var pressees = plan.Contraintes.Where(c => c.Effet == EffetDeContrainte.DelaiDesVagues).ToList();
            Assert.That(pressees, Has.Count.EqualTo(1), "le fichier de run du jeu ne déclare pas une contrainte qui presse les vagues");
            var chiffres = new ChiffresDesContraintes(pressees);
            Assert.That(chiffres.FacteurDeDelai, Is.LessThan(1m), "la contrainte ne presse pas les vagues : le contrôle ne prouve rien");
            LePlancherTientSousLesChiffres(chiffres);
        }

        void LePlancherTientSousLesChiffres(ChiffresDesContraintes chiffres)
        {
            var reglages = PremierCoupTests.ReglagesLivres();
            var fautes = new List<string>();
            foreach (var salle in Livrees().OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                foreach (bool auDepart in new[] { false, true })
                {
                    var releve = Jouer(salle.Value, reglages, auDepart, chiffres);
                    string lieu = auDepart ? "héros à sa place de départ" : "héros dans le cercle";
                    TestContext.WriteLine(salle.Key + " (" + lieu + ", délais ×" + chiffres.FacteurDeDelai + ") : " + releve + " ; plancher " + reglages.tempsAvantLePremierCoup + " temps");
                    fautes.AddRange(PremierCoupTests.Fautes(releve, reglages.tempsAvantLePremierCoup).Select(f => salle.Key + " (" + lieu + ") : " + f));
                }
            }
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Rouge d'abord, salle par salle : jouée telle qu'elle est livrée, la salle frappe pour la première fois E temps après
        // l'ouverture, au plancher ou après. Sa première vague, avancée de floor(E − plancher) + 1 temps, puis d'un temps de
        // plus tant qu'elle passe encore, jusqu'à « apres 0 », fait tomber le premier coup sous le plancher : l'échantillon
        // est la salle avancée juste au-delà de sa marge, et la preuve sait échouer sur chaque salle, quel que soit son délai
        // livré. Une salle dont la marge dépasse son délai, ou qui passe encore à « apres 0 », est une faute : rien de ce que
        // son fichier règle ne la ferait frapper trop tôt. Une salle dont la première vague n'a que des lourds (ils sont
        // lents) ne frappe pas si tôt : elle n'est pas essayée.
        [Test]
        public void ChaqueSalleAvanceeAuDelaDeSaMargeTombeSousLePlancher()
        {
            var reglages = PremierCoupTests.ReglagesLivres();
            int plancher = reglages.tempsAvantLePremierCoup;
            var types = TypesDuCatalogue();
            var premiere = new Regex(@"^(\s*vague\b[^:\n]*\bapres\s+)\d+", RegexOptions.Multiline);
            var fautes = new List<string>();
            int essayees = 0;
            foreach (var salle in Livrees().OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                var lue = Salle.Lire(salle.Value, types, ENTREES);
                if (lue.Vagues[0].Ennemis.All(e => e.Type == "lourd")) continue;
                Assert.That(premiere.IsMatch(salle.Value), Is.True, salle.Key + " : la première vague n'a pas de délai « apres » à changer");
                int apres = lue.Vagues[0].TempsApres;
                Assert.That(apres, Is.GreaterThanOrEqualTo(0), salle.Key + " : la première vague n'a pas de délai « apres » lu");

                var livree = Jouer(salle.Value, reglages, false, ChiffresDesContraintes.Aucune);
                Assert.That(livree.Ecart, Is.GreaterThanOrEqualTo(plancher), salle.Key + " livrée frappe déjà sous le plancher : " + livree);
                int avance = (int)Math.Floor(livree.Ecart - plancher) + 1;
                if (avance > apres)
                {
                    fautes.Add(salle.Key + " : sa marge de " + (livree.Ecart - plancher).ToString("0.###") + " temps dépasse son délai « apres " + apres + " » : la preuve ne sait pas échouer");
                    continue;
                }
                essayees++;
                bool sous = false;
                for (; avance <= apres && !sous; avance++)
                {
                    var avancee = Jouer(premiere.Replace(salle.Value, "${1}" + (apres - avance), 1), reglages, false, ChiffresDesContraintes.Aucune);
                    TestContext.WriteLine(salle.Key + " livrée : " + livree + " ; avec apres " + (apres - avance) + " : " + avancee);
                    Assert.That(avancee.Ecart, Is.GreaterThanOrEqualTo(0), salle.Key + " avec apres " + (apres - avance) + " : aucun coup résolu, le relevé ne prouve rien");
                    sous = PremierCoupTests.Fautes(avancee, plancher).Count > 0;
                }
                if (!sous) fautes.Add(salle.Key + " avancée jusqu'à « apres 0 » frappe encore au plancher ou après : la preuve ne sait pas échouer");
            }
            Assert.That(essayees, Is.GreaterThan(0), "aucune salle essayée : le contrôle ne prouve rien");
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }
    }
}
