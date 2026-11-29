using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Garde les sections « Le héros », « Les ennemis » et « Le jugement du temps » de docs/REGLES.md : chacune a son
    // tableau des réglages, qui dit champ par champ la valeur de son asset (`ReglagesDuHeros`, `ReglagesDeLEnnemi`,
    // `ReglagesDuTemps`). Chaque champ
    // chiffré de la classe y a sa ligne, aucune ligne ne parle d'un champ qui n'existe pas, et chaque valeur égale
    // celle de l'asset. La lecture du tableau et la comparaison
    // sont des fonctions pures, prouvées sur de petits textes où un champ manque, où une valeur diffère, où un
    // champ est inconnu : le contrôle sait échouer.
    public class ReglesDuHerosTests
    {
        const string TITRE_DE_LA_SECTION = "## Le héros";

        // L'écart toléré entre le tableau et l'asset, en unités du tableau.
        const float TOLERANCE = 1e-4f;

        static readonly Regex NOMBRE_EN_TETE = new Regex(@"^\s*-?\d+(?:[.,]\d+)?");

        static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

        [Test]
        public void LeTableauDesReglagesEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin));
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");

            var tableau = Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau (| réglage | `champ` | valeur |) dans la section « Le héros » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(asset, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            var champs = typeof(ReglagesDuHeros)
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int))
                .Select(f => (f.Name, Convert.ToSingle(f.GetValue(asset))))
                .ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        const string TITRE_DES_ENNEMIS = "## Les ennemis";

        // Le tableau des réglages de l'ennemi dit, champ par champ, la valeur de son asset : chaque champ chiffré de
        // `ReglagesDeLEnnemi` y a sa ligne, et aucune ligne ne parle d'un champ qui n'existe pas.
        [Test]
        public void LeTableauDesReglagesDeLEnnemiEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DES_ENNEMIS);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DES_ENNEMIS + " »");

            var tableau = Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « Les ennemis » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(asset, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            var champs = typeof(ReglagesDeLEnnemi)
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int))
                .Select(f => (f.Name, Convert.ToSingle(f.GetValue(asset))))
                .ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de l'ennemi de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        const string TITRE_DU_TEMPS = "## Le jugement du temps";

        // Le tableau des réglages du temps dit, champ par champ, la valeur de son asset : chaque champ chiffré de
        // `ReglagesDuTemps` (nombre réel ou entier) y a sa ligne, et aucune ligne ne parle d'un champ qui n'existe pas.
        [Test]
        public void LeTableauDesReglagesDuTempsEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DU_TEMPS);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DU_TEMPS + " »");

            var tableau = Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « Le jugement du temps » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du temps ne sont pas à " + HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            var champs = typeof(ReglagesDuTemps)
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int))
                .Select(f => (f.Name, Convert.ToSingle(f.GetValue(asset))))
                .ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau du temps de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UneSectionSeTrouvePArSonTitre()
        {
            string texte = "## Le héros\nh\n\n## Le jugement du temps\nj\n\n## Après\na\n";
            Assert.That(Section(texte, TITRE_DU_TEMPS), Does.Contain("j"));
            Assert.That(Section(texte, TITRE_DU_TEMPS), Does.Not.Contain("h\n"));
            Assert.That(Section(texte), Does.Not.Contain("jugement"));
            Assert.That(Section("## Le héros\nh\n", TITRE_DU_TEMPS), Is.Null);
        }

        const string EN_TETE_DU_TABLEAU = "| réglage | champ | valeur |\n|---|---|---|\n";

        const string TABLEAU_JUSTE = EN_TETE_DU_TABLEAU + "| la marche | `marche` | 7 m/s |\n| l'élan | `elan` | 0,08 s |\n";

        static readonly (string, float)[] ASSET_D_ESSAI = { ("marche", 7f), ("elan", 0.08f) };

        [Test]
        public void UnTableauJusteNeDonneAucuneFaute()
        {
            Assert.That(Fautes(Tableau(TABLEAU_JUSTE), ASSET_D_ESSAI), Is.Empty);
        }

        // Le contrôle doit signaler le champ en faute, et lui seul.
        [TestCase("| la marche | `marche` | 7 m/s |\n", "elan", TestName = "UnChampQuiManqueAuTableauEstSignale")]
        [TestCase("| la marche | `marche` | 7 m/s |\n| l'élan | `elan` | 0,09 s |\n", "elan", TestName = "UneValeurQuiDiffereEstSignalee")]
        [TestCase("| la marche | `marche` | 8 m/s |\n| l'élan | `elan` | 0,08 s |\n", "marche", TestName = "UneValeurEntiereQuiDiffereEstSignalee")]
        [TestCase("| la marche | `marche` | 7 m/s |\n| l'élan | `elan` | 0,08 s |\n| le saut | `saut` | 2 m |\n", "saut", TestName = "UnChampQueLaClasseNAPasEstSignale")]
        [TestCase("| la marche | `marche` | 7 m/s |\n| l'élan | `elan` | beaucoup |\n", "elan", TestName = "UneValeurSansNombreEstSignalee")]
        public void UnTableauFautifSignaleLeChampEnFaute(string lignes, string champEnFaute)
        {
            var fautes = Fautes(Tableau(EN_TETE_DU_TABLEAU + lignes), ASSET_D_ESSAI);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith(champEnFaute + " :"));
        }

        [Test]
        public void UnTableauVideSignaleTousLesChamps()
        {
            var fautes = Fautes(new Dictionary<string, string>(), ASSET_D_ESSAI);
            Assert.That(fautes, Has.Count.EqualTo(ASSET_D_ESSAI.Length));
        }

        [Test]
        public void UneSectionVideDonneUnTableauVide()
        {
            Assert.That(Tableau(""), Is.Empty);
        }

        [Test]
        public void LeTableauRendChaqueChampEtSaValeur()
        {
            var tableau = Tableau(TABLEAU_JUSTE);
            Assert.That(tableau.Keys, Is.EquivalentTo(new[] { "marche", "elan" }));
            Assert.That(tableau["marche"], Is.EqualTo("7 m/s"));
            Assert.That(tableau["elan"], Is.EqualTo("0,08 s"));
        }

        [TestCase("| réglage | champ | valeur |\n|---|---|---|\n")]
        [TestCase("une phrase avec | une barre | seulement\n")]
        [TestCase("| deux | colonnes |\n")]
        [TestCase("| la marche | marche | 7 m/s |\n")]
        [TestCase("| la marche | `` | 7 m/s |\n")]
        public void UneLigneQuiNEstPasUnChampNEstPasLue(string texte)
        {
            Assert.That(Tableau(texte), Is.Empty);
        }

        [Test]
        public void UnChampEnDoubleDansLeTableauEstRefuse()
        {
            Assert.Throws<FormatException>(() => Tableau("| a | `marche` | 7 m/s |\n| b | `marche` | 8 m/s |\n"));
        }

        [Test]
        public void LaSectionVaDeSonTitreAuTitreSuivant()
        {
            string section = Section("# Les règles\n\n## Avant\navant\n\n## Le héros\nlignes\n\n### Un sous-titre\nsuite\n\n## Après\naprès\n");
            Assert.That(section, Does.Contain("lignes"));
            Assert.That(section, Does.Contain("suite"));
            Assert.That(section, Does.Not.Contain("avant"));
            Assert.That(section, Does.Not.Contain("après"));
        }

        [Test]
        public void LaSectionVaJusquAuBoutDuFichierSiAucunTitreNeSuit()
        {
            Assert.That(Section("## Le héros\r\ndernière ligne\r\n"), Does.Contain("dernière ligne"));
        }

        [Test]
        public void UneSectionAbsenteEstSignalee()
        {
            Assert.That(Section("# Les règles\n\n## L'horloge\nx\n"), Is.Null);
        }

        [TestCase("0,08 s", 0.08f)]
        [TestCase("7 m/s", 7f)]
        [TestCase("1.8 m", 1.8f)]
        [TestCase("60 °", 60f)]
        [TestCase("30 tours/s", 30f)]
        [TestCase("-2,5 m", -2.5f)]
        public void UnNombreSeLitEnTeteDeLaValeur(string texte, float attendu)
        {
            Assert.That(Nombre(texte), Is.EqualTo(attendu).Within(1e-6));
        }

        [TestCase("")]
        [TestCase("beaucoup")]
        [TestCase("s 0,08")]
        public void UneValeurSansNombreEnTeteEstRefusee(string texte)
        {
            Assert.Throws<FormatException>(() => Nombre(texte));
        }

        // Le texte de la section « Le héros », titre compris, jusqu'au titre `## ` suivant ou à la fin ; null si le
        // titre manque. `###` n'ouvre pas une autre section : c'est un sous-titre.
        public static string Section(string texte) => Section(texte, TITRE_DE_LA_SECTION);

        // Le texte de la section de titre `titre` (« ## … »), titre compris, jusqu'au titre `## ` suivant ou à la fin ;
        // null si le titre manque.
        public static string Section(string texte, string titre)
        {
            var lignes = texte.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int debut = lignes.FindIndex(l => l.TrimEnd() == titre);
            if (debut < 0) return null;
            int fin = lignes.FindIndex(debut + 1, l => l.StartsWith("## "));
            if (fin < 0) fin = lignes.Count;
            return string.Join("\n", lignes.Skip(debut).Take(fin - debut));
        }

        // Les lignes de tableau de `section` dont la deuxième colonne est un champ entre backticks : champ → texte
        // de la valeur (troisième colonne). Un champ écrit deux fois est refusé : l'une des deux valeurs serait
        // ignorée sans que personne le voie.
        public static Dictionary<string, string> Tableau(string section)
        {
            var tableau = new Dictionary<string, string>();
            foreach (var ligne in section.Split('\n'))
            {
                string brute = ligne.Trim();
                if (!brute.StartsWith("|")) continue;
                var colonnes = brute.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (colonnes.Length < 3) continue;
                string champ = colonnes[1];
                if (champ.Length < 3 || !champ.StartsWith("`") || !champ.EndsWith("`")) continue;
                champ = champ.Substring(1, champ.Length - 2);
                if (tableau.ContainsKey(champ)) throw new FormatException("le champ `" + champ + "` est écrit deux fois dans le tableau");
                tableau.Add(champ, colonnes[2]);
            }
            return tableau;
        }

        // Le nombre en tête d'une valeur du tableau (« 0,08 s » donne 0,08) : la virgule ou le point sépare les
        // décimales, quelle que soit la langue de la machine.
        public static float Nombre(string valeur)
        {
            var tete = NOMBRE_EN_TETE.Match(valeur);
            if (!tete.Success) throw new FormatException("aucun nombre en tête de « " + valeur + " »");
            return float.Parse(tete.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);
        }

        // Ce que dit le tableau de faux face à l'asset : une ligne par champ en faute, avec ce que dit chacun.
        public static List<string> Fautes(Dictionary<string, string> tableau, IEnumerable<(string champ, float valeur)> asset)
        {
            var fautes = new List<string>();
            var connus = new HashSet<string>();
            foreach (var (champ, valeur) in asset)
            {
                connus.Add(champ);
                string dit = valeur.ToString(CultureInfo.InvariantCulture);
                if (!tableau.TryGetValue(champ, out string texte))
                {
                    fautes.Add(champ + " : le tableau n'a pas de ligne ; l'asset dit " + dit);
                    continue;
                }
                float ecrit;
                try
                {
                    ecrit = Nombre(texte);
                }
                catch (FormatException)
                {
                    fautes.Add(champ + " : le tableau dit « " + texte + " », qui n'est pas un nombre ; l'asset dit " + dit);
                    continue;
                }
                if (Mathf.Abs(ecrit - valeur) > TOLERANCE)
                    fautes.Add(champ + " : le tableau dit " + texte + " ; l'asset dit " + dit);
            }
            foreach (var champ in tableau.Keys)
                if (!connus.Contains(champ))
                    fautes.Add(champ + " : le tableau dit " + tableau[champ] + " ; ReglagesDuHeros n'a pas ce champ");
            return fautes;
        }
    }
}
