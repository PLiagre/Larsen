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
    // Un dossier de douze salles en trois séries de quatre, et les contrôles qui le jugent : ceux de la run
    // (`SallesDeLaRunTests`) et ceux des Orgues (`SallesDesOrguesTests`). Le dossier décrit ce qui change de l'un à l'autre :
    // son chemin, le nom de ses fichiers, les bornes de chaque série, ce que chaque série veut de ses types, la sous-section
    // de docs/REGLES.md qui porte son tableau, et le tempo auquel son répit se joue.
    //   - `Fautes` juge le dossier en entier : douze fichiers aux noms attendus, chacun accepté par le cœur avec les types du
    //     catalogue et les entrées de la scène, chaque vague avec ses temps (`apres`), chaque ennemi avec son entrée. Un dossier
    //     jugé n'est jamais lu par un cas par fichier : un dossier vide ne donnerait aucun cas, et le test passerait.
    //   - `FautesDesBornes` lit les bornes dans les fichiers : le nombre de vagues et d'ennemis, les types de la série, la
    //     première vague au temps de la règle (et par le nord, si le dossier le veut), la dernière au plus tard au temps de la
    //     règle. La première salle de la run (`NomDeLaPremiere`) a ses propres bornes, sa première vague toujours par le nord.
    //   - `FautesDuTableau` compare le tableau de docs/REGLES.md à ce que le cœur lit dans chaque fichier, cellule par cellule.
    //   - Le répit : chaque salle jouée aux mesures de l'arène (`SalleLivreeEnEssai`), au tempo du dossier, laisse un héros
    //     immobile sans coup pendant `tempsAvantLePremierCoup` temps (la première salle de la run, pendant le sien,
    //     `tempsAvantLePremierCoupDeLaPremiereSalle`) ; et la première vague de chaque autre salle, avancée au-delà de sa
    //     marge, tombe sous ce plancher.
    public sealed class DouzeSalles
    {
        public const int SERIES = 3;
        public const int SALLES_PAR_SERIE = 4;
        public const int NOMBRE_DE_SALLES = SERIES * SALLES_PAR_SERIE;
        // La règle : la première vague part 8 temps après l'ouverture, sauf dans la première salle de la run.
        public const int PREMIERE_VAGUE_APRES = 8;
        // La règle : la dernière vague part au plus tard 64 temps après l'ouverture.
        public const int DERNIERE_VAGUE_AU_PLUS_TARD = 64;
        public static readonly string[] ENTREES = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };
        // Les entrées du nord : celles qui sont loin du cercle de départ.
        const string NORD = "nord-";
        static readonly Vector3 AILLEURS = new Vector3(-600, 0, -600);
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués après l'ouverture : bien plus que ce qu'il faut à la première vague de chaque salle pour entrer et
        // frapper, le lourd compris.
        const int TEMPS_JOUES = 48;
        static readonly string[] ENTETES_DU_TABLEAU = { "série", "rang", "fichier", "vagues", "ennemis", "types", "départs au plus tard" };
        const int COLONNE_DU_FICHIER = 2;
        const int COLONNE_DES_TYPES = 5;
        const int COLONNE_DES_DEPARTS = 6;
        const string TITRE_DES_SALLES = "## Les salles";

        // Le chemin absolu du dossier.
        public string Dossier;
        // Le nom d'un fichier : groupe 1, la série ; groupe 2, son rang.
        public Regex Nommage;
        // Le nom du fichier de la salle `rang` de la série `serie`.
        public Func<int, int, string> Nom;
        // Par série : les vagues et les ennemis permis.
        public (int vaguesMin, int vaguesMax, int ennemisMin, int ennemisMax)[] Bornes;
        // Ce que la série `serie` veut des types de sa salle de rang `rang` : une phrase par faute, sans le nom du fichier.
        public Func<int, int, List<string>, IEnumerable<string>> FautesDesTypes;
        // Vrai si chaque ennemi de la première vague doit entrer par le nord.
        public bool PremiereVagueParLeNord;
        // Le titre de la sous-section de « Les salles » qui porte le tableau.
        public string TitreDuTableau;
        // Le tempo du répit, en battements par minute ; 0 : celui des réglages du temps livrés.
        public double Tempo;
        // Vrai pour une première vague trop lente pour frapper si tôt : sa salle n'est pas avancée au-delà de sa marge.
        public Func<IEnumerable<string>, bool> PremiereVagueTropLente = _ => false;
        // La salle qui ouvre toute run, à part des bornes de sa série : le nom de son fichier, nul sans salle à part. Elle a
        // ses vagues, ses ennemis, le délai de sa première vague (qui n'entre que par le nord), et son propre répit,
        // `tempsAvantLePremierCoupDeLaPremiereSalle` ; elle n'est pas avancée au-delà de sa marge, sa preuve de répit qui
        // échoue est dans `PremiereSalleTests`.
        public string NomDeLaPremiere;
        public (int vagues, int ennemis, int premiereVagueApres) BornesDeLaPremiere;

        // Le répit que la salle `nom` doit laisser au héros immobile : le sien pour la première salle, celui des salles sinon.
        public int Plancher(string nom, ReglagesDeLaSalle reglages) =>
            nom == NomDeLaPremiere ? reglages.tempsAvantLePremierCoupDeLaPremiereSalle : reglages.tempsAvantLePremierCoup;

        public static List<string> TypesDuCatalogue() => TroisEnnemisTests.CatalogueLivre().Noms();

        IEnumerable<string> NomsAttendus() =>
            Enumerable.Range(1, SERIES).SelectMany(s => Enumerable.Range(1, SALLES_PAR_SERIE).Select(n => Nom(s, n)));

        // Les salles livrées : nom du fichier → texte.
        public Dictionary<string, string> Livrees()
        {
            Assert.That(Directory.Exists(Dossier), Is.True, "le dossier des salles n'est pas à " + Dossier);
            var salles = Directory.EnumerateFiles(Dossier, "*.txt").ToDictionary(f => Path.GetFileName(f), f => File.ReadAllText(f, System.Text.Encoding.UTF8));
            Assert.That(salles, Has.Count.EqualTo(NOMBRE_DE_SALLES), "le dossier des salles n'a pas " + NOMBRE_DE_SALLES + " fichiers");
            return salles;
        }

        // Les fautes du dossier `dossier` : aucune quand il a ses douze fichiers aux noms attendus, que le cœur accepte
        // chacun avec ces types et ces entrées, que chaque vague a ses temps (`apres`) et chaque ennemi son entrée.
        public List<string> Fautes(string dossier, IReadOnlyCollection<string> types, IReadOnlyCollection<string> entrees)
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
            foreach (var inattendu in noms.Where(n => !Nommage.IsMatch(n)))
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

        // Les salles de `dossier` que le cœur accepte et que le nommage reconnaît (les autres sont l'affaire de `Fautes`) :
        // nom, série, rang, salle lue.
        public List<(string nom, int serie, int rang, Salle salle)> Lues(string dossier, IReadOnlyCollection<string> types, IReadOnlyCollection<string> entrees)
        {
            var lues = new List<(string, int, int, Salle)>();
            if (!Directory.Exists(dossier)) return lues;
            foreach (var fichier in Directory.EnumerateFiles(dossier, "*.txt").OrderBy(f => f, StringComparer.Ordinal))
            {
                string nom = Path.GetFileName(fichier);
                var nommee = Nommage.Match(nom);
                if (!nommee.Success) continue;
                try
                {
                    lues.Add((nom, int.Parse(nommee.Groups[1].Value), int.Parse(nommee.Groups[2].Value), Salle.Lire(File.ReadAllText(fichier, System.Text.Encoding.UTF8), types, entrees)));
                }
                catch (SalleRefusee)
                {
                }
            }
            return lues;
        }

        // Les types d'une salle, sans doublon, dans l'ordre ordinal.
        public static List<string> TypesDe(Salle salle) =>
            salle.Vagues.SelectMany(v => v.Ennemis).Select(e => e.Type).Distinct().OrderBy(t => t, StringComparer.Ordinal).ToList();

        // Les bornes de série dépassées par les fichiers de `dossier` que le cœur accepte : vagues, ennemis, types, première
        // vague (son temps, et son entrée si le dossier le veut), dernière vague au plus tard.
        public List<string> FautesDesBornes(string dossier, IReadOnlyCollection<string> types, IReadOnlyCollection<string> entrees)
        {
            var fautes = new List<string>();
            var lues = Lues(dossier, types, entrees);
            foreach (var (nom, serie, rang, salle) in lues)
            {
                if (nom == NomDeLaPremiere)
                {
                    fautes.AddRange(FautesDeLaPremiere(nom, serie, rang, salle));
                    continue;
                }
                var bornes = Bornes[serie - 1];
                int vagues = salle.Vagues.Count;
                if (vagues < bornes.vaguesMin || vagues > bornes.vaguesMax)
                    fautes.Add(nom + " : " + vagues + " vagues, la série " + serie + " en veut " + bornes.vaguesMin + " à " + bornes.vaguesMax);
                if (salle.NombreDEnnemis < bornes.ennemisMin || salle.NombreDEnnemis > bornes.ennemisMax)
                    fautes.Add(nom + " : " + salle.NombreDEnnemis + " ennemis, la série " + serie + " en veut " + bornes.ennemisMin + " à " + bornes.ennemisMax);
                fautes.AddRange(FautesDesTypes(serie, rang, TypesDe(salle)).Select(f => nom + " : " + f));
                if (salle.Vagues[0].TempsApres != PREMIERE_VAGUE_APRES)
                    fautes.Add(nom + " : la première vague part " + salle.Vagues[0].TempsApres + " temps après l'ouverture au lieu de " + PREMIERE_VAGUE_APRES);
                if (PremiereVagueParLeNord)
                    foreach (var ennemi in salle.Vagues[0].Ennemis.Where(e => e.Entree == null || !e.Entree.StartsWith(NORD, StringComparison.Ordinal)))
                        fautes.Add(nom + " : la première vague fait entrer un " + ennemi.Type + " par " + (ennemi.Entree ?? "une entrée au choix") + ", hors du nord");
                var auPlusTard = salle.DepartsAuPlusTard();
                if (auPlusTard.Any(t => t < 0))
                    fautes.Add(nom + " : une vague ne part jamais seule : la salle s'arrête sur un joueur qui fuit");
                else if (auPlusTard[auPlusTard.Count - 1] > DERNIERE_VAGUE_AU_PLUS_TARD)
                    fautes.Add(nom + " : la dernière vague part au plus tard au temps " + auPlusTard[auPlusTard.Count - 1] + ", après le temps " + DERNIERE_VAGUE_AU_PLUS_TARD);
            }
            if (lues.Count == 0) fautes.Add("aucune salle lue dans " + dossier + " : les bornes ne prouvent rien");
            return fautes;
        }

        // Les bornes de la première salle : ses vagues, ses ennemis, ses types (ceux de sa série), sa première vague à son
        // délai et par le nord, sa dernière vague au plus tard au temps de la règle.
        List<string> FautesDeLaPremiere(string nom, int serie, int rang, Salle salle)
        {
            var fautes = new List<string>();
            var bornes = BornesDeLaPremiere;
            if (salle.Vagues.Count != bornes.vagues)
                fautes.Add(nom + " : " + salle.Vagues.Count + " vagues, la première salle de la run en veut " + bornes.vagues);
            if (salle.NombreDEnnemis != bornes.ennemis)
                fautes.Add(nom + " : " + salle.NombreDEnnemis + " ennemis, la première salle de la run en veut " + bornes.ennemis);
            fautes.AddRange(FautesDesTypes(serie, rang, TypesDe(salle)).Select(f => nom + " : " + f));
            if (salle.Vagues[0].TempsApres != bornes.premiereVagueApres)
                fautes.Add(nom + " : la première vague part " + salle.Vagues[0].TempsApres + " temps après l'ouverture au lieu de " + bornes.premiereVagueApres);
            foreach (var ennemi in salle.Vagues[0].Ennemis.Where(e => e.Entree == null || !e.Entree.StartsWith(NORD, StringComparison.Ordinal)))
                fautes.Add(nom + " : la première vague fait entrer un " + ennemi.Type + " par " + (ennemi.Entree ?? "une entrée au choix") + ", hors du nord");
            var auPlusTard = salle.DepartsAuPlusTard();
            if (auPlusTard.Any(t => t < 0))
                fautes.Add(nom + " : une vague ne part jamais seule : la salle s'arrête sur un joueur qui fuit");
            else if (auPlusTard[auPlusTard.Count - 1] > DERNIERE_VAGUE_AU_PLUS_TARD)
                fautes.Add(nom + " : la dernière vague part au plus tard au temps " + auPlusTard[auPlusTard.Count - 1] + ", après le temps " + DERNIERE_VAGUE_AU_PLUS_TARD);
            return fautes;
        }

        // Ce que `jugement` rend d'un dossier temporaire qui contient `salles` (nom → texte), détruit après.
        public static T DansUnDossier<T>(Dictionary<string, string> salles, Func<string, T> jugement)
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
        public Dictionary<string, string> Changee(string nom, Func<string, string> change)
        {
            var salles = new Dictionary<string, string>(Livrees());
            string avant = salles[nom];
            salles[nom] = change(avant);
            Assert.That(salles[nom], Is.Not.EqualTo(avant), "le changement de " + nom + " ne touche pas son texte : le cas ne prouve rien");
            return salles;
        }

        public static Func<string, string> Remplace(string ancien, string nouveau) => texte =>
        {
            Assert.That(texte, Does.Contain(ancien), "« " + ancien + " » n'est pas dans le texte : le cas ne prouve rien");
            int i = texte.IndexOf(ancien, StringComparison.Ordinal);
            return texte.Substring(0, i) + nouveau + texte.Substring(i + ancien.Length);
        };

        public static Func<string, string> RemplaceTout(string ancien, string nouveau) => texte =>
        {
            Assert.That(texte, Does.Contain(ancien), "« " + ancien + " » n'est pas dans le texte : le cas ne prouve rien");
            return texte.Replace(ancien, nouveau);
        };

        // ------------------------------- le tableau de docs/REGLES.md

        static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

        // Le texte de la sous-section du tableau, titre compris.
        public string TableauDeLaDoc()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DES_SALLES);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DES_SALLES + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TitreDuTableau);
            Assert.That(sousSection, Is.Not.Null, "docs/REGLES.md n'a pas de sous-section « " + TitreDuTableau + " »");
            return sousSection;
        }

        static string[] Cellules(string ligne) => ligne.Trim().Trim('|').Split('|').Select(c => c.Trim()).ToArray();

        // Les lignes de salle du tableau : celles qui ont autant de cellules que d'en-têtes, la première étant un entier (la
        // série). L'en-tête et le filet n'en sont pas.
        public static List<string[]> LignesDuTableau(string texte) =>
            texte.Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith("|")).Select(Cellules)
                .Where(c => c.Length == ENTETES_DU_TABLEAU.Length && int.TryParse(c[0], out _)).ToList();

        // Les fautes d'un tableau jugé contre `salles` (nom → texte) : ce que le cœur lit dans chaque fichier, calculé ici, est
        // ce que le tableau doit dire, cellule par cellule.
        public List<string> FautesDuTableau(string tableau, Dictionary<string, string> salles, IReadOnlyCollection<string> types)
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
                var rang = Nommage.Match(nom);
                var attendues = new[]
                {
                    rang.Groups[1].Value,
                    rang.Groups[2].Value,
                    nom,
                    donnees.Vagues.Count.ToString(),
                    donnees.NombreDEnnemis.ToString(),
                    string.Join(", ", TypesDe(donnees)),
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
        public void LeTableauEstEgalAuxFichiers()
        {
            var fautes = FautesDuTableau(TableauDeLaDoc(), Livrees(), TypesDuCatalogue());
            Assert.That(fautes, Is.Empty, "le tableau « " + TitreDuTableau + " » de docs/REGLES.md dit autre chose que les fichiers :\n" + string.Join("\n", fautes));
            Assert.That(LignesDuTableau(TableauDeLaDoc()), Has.Count.EqualTo(NOMBRE_DE_SALLES));
        }

        // Un tableau sans ligne, sans une ligne, avec une ligne en double, ou dont une cellule est fausse d'un seul chiffre
        // est vu : la comparaison lit chaque cellule. Les salles altérées sont celles de `nomsAlteres`.
        public void UnTableauSansLigneOuAltereEstVu(params string[] nomsAlteres)
        {
            var salles = Livrees();
            var types = TypesDuCatalogue();
            string tableau = TableauDeLaDoc();
            Assert.That(FautesDuTableau(tableau, salles, types), Is.Empty, "le tableau de la doc est déjà faux : les cas qui suivent ne prouvent rien");

            var sansLigne = string.Join("\n", tableau.Split('\n').Where(l => !l.Trim().StartsWith("|") || Cellules(l).Length != ENTETES_DU_TABLEAU.Length || !int.TryParse(Cellules(l)[0], out _)));
            Assert.That(sansLigne, Is.Not.EqualTo(tableau), "le cas du tableau sans ligne ne retire rien");
            Assert.That(string.Join("\n", FautesDuTableau(sansLigne, salles, types)), Does.Contain("0 lignes"), "un tableau sans ligne passe");

            var lignesDeSalle = tableau.Split('\n').Where(l => l.Trim().StartsWith("|") && int.TryParse(Cellules(l)[0], out _) && Cellules(l).Length == ENTETES_DU_TABLEAU.Length).ToList();
            string premiere = Nom(1, 1);
            var sansUne = string.Join("\n", tableau.Split('\n').Where(l => l != lignesDeSalle[0]));
            Assert.That(string.Join("\n", FautesDuTableau(sansUne, salles, types)), Does.Contain("11 lignes").And.Contain(premiere), "un tableau sans une ligne passe");
            var doublee = tableau + "\n" + lignesDeSalle[0];
            Assert.That(string.Join("\n", FautesDuTableau(doublee, salles, types)), Does.Contain("13 lignes").And.Contain("2 lignes pour " + premiere), "un tableau à une ligne en double passe");

            foreach (var nom in nomsAlteres)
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

        // Joue la salle de fichier `texte` aux mesures de la scène, au tempo du dossier, sous les chiffres de contraintes
        // `chiffres`, le héros immobile : dans le cercle dès l'image où il y entre, puis, avec `auDepart`, posé à sa place de
        // départ dès l'image de l'ouverture. Jusqu'au premier coup résolu ou `TEMPS_JOUES` temps après l'ouverture.
        public PremierCoupTests.Releve Jouer(string texte, ReglagesDeLaSalle reglages, bool auDepart, ChiffresDesContraintes chiffres)
        {
            using (var essai = new SalleLivreeEnEssai(texte, reglages, AILLEURS, Tempo))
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
        public void LePlancherTientSousLesChiffres(ChiffresDesContraintes chiffres)
        {
            var reglages = PremierCoupTests.ReglagesLivres();
            var fautes = new List<string>();
            foreach (var salle in Livrees().OrderBy(s => s.Key, StringComparer.Ordinal))
            {
                foreach (bool auDepart in new[] { false, true })
                {
                    var releve = Jouer(salle.Value, reglages, auDepart, chiffres);
                    string lieu = auDepart ? "héros à sa place de départ" : "héros dans le cercle";
                    int plancher = Plancher(salle.Key, reglages);
                    TestContext.WriteLine(salle.Key + " (" + lieu + ", délais ×" + chiffres.FacteurDeDelai + ") : " + releve + " ; plancher " + plancher + " temps");
                    fautes.AddRange(PremierCoupTests.Fautes(releve, plancher).Select(f => salle.Key + " (" + lieu + ") : " + f));
                }
            }
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Rouge d'abord, salle par salle : jouée telle qu'elle est livrée, la salle frappe pour la première fois E temps après
        // l'ouverture, au plancher ou après. Sa première vague, avancée de floor(E − plancher) + 1 temps, puis d'un temps de
        // plus tant qu'elle passe encore, jusqu'à « apres 0 », fait tomber le premier coup sous le plancher : l'échantillon
        // est la salle avancée juste au-delà de sa marge, et la preuve sait échouer sur chaque salle, quel que soit son délai
        // livré. Une salle dont la marge dépasse son délai, ou qui passe encore à « apres 0 », est une faute : rien de ce que
        // son fichier règle ne la ferait frapper trop tôt. Une salle dont la première vague est trop lente pour frapper si tôt
        // (`PremiereVagueTropLente`) n'est pas essayée.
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
                if (salle.Key == NomDeLaPremiere) continue;
                var lue = Salle.Lire(salle.Value, types, ENTREES);
                if (PremiereVagueTropLente(lue.Vagues[0].Ennemis.Select(e => e.Type))) continue;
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
