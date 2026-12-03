using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le répertoire : le tableau « Le répertoire » de docs/REGLES.md dit, pour chaque objet du fichier d'essai, son
    /// emplacement, sa rareté et s'il est connu dès la première run. Les chiffres viennent du fichier d'essai, jamais
    /// du code.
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
    }
}
