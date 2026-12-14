using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Garde la règle « un chiffre de réglage vit dans une donnée, pas dans le code » : le code du héros, du combat,
    // de la vue, de l'arène, du morceau, des écrans, des ennemis et des corps n'écrit aucun littéral autre que 0 et 1 ; l'asset des réglages est entièrement réglé
    // (un champ à 0 veut dire « non réglé ») ; et l'automate lit ses durées dans l'asset, puisqu'un réglage allongé
    // allonge ses phases. L'auto-test du balayage prouve qu'il sait échouer : sur un texte qui porte un chiffre, il
    // le signale.
    public class ReglagesDuHerosTests
    {
        // Les dossiers du code du jeu que le balayage lit ; un dossier qui n'existe pas encore est toléré.
        static readonly string[] DOSSIERS_DU_CODE = { "Heros", "Combat", "Vue", "Arene", "Musique", "Ecrans", "Ennemis", "Salles", "Run", "Boss", "Corps" };

        // Autant de pas par coup que d'états du héros : un pas fin, qui ne tient à aucun chiffre de réglage.
        static readonly int PAS_PAR_COUP = Enum.GetValues(typeof(EtatDuHeros)).Length;

        [Test]
        public void LeCodeDuHerosNEcritAucunChiffreDeReglage()
        {
            var lus = 0;
            var fautes = new List<string>();
            foreach (var dossier in DOSSIERS_DU_CODE)
            {
                string chemin = Application.dataPath + "/Larsen/" + dossier;
                if (!Directory.Exists(chemin)) continue;
                foreach (var fichier in Directory.EnumerateFiles(chemin, "*.cs", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                {
                    lus++;
                    string nom = "Assets/Larsen/" + dossier + fichier.Substring(chemin.Length).Replace('\\', '/');
                    foreach (var (ligne, litteral) in Chiffres(File.ReadAllText(fichier)))
                        fautes.Add(nom + ":" + ligne + " : " + litteral);
                }
            }
            Assert.That(lus, Is.GreaterThan(0), "aucun fichier .cs lu : le balayage ne prouve rien");
            Assert.That(fautes, Is.Empty, "des littéraux numériques autres que 0 et 1 dans le code du jeu, à ranger dans ReglagesDuHeros :\n" + string.Join("\n", fautes));
        }

        // Le balayage doit signaler ce qui est une valeur écrite, et seulement cela.
        [TestCase("float x = 0.12f;", "0.12f", 1)]
        [TestCase("int n = 7;", "7", 1)]
        [TestCase("int a = 0;\nfloat b = 1f;\nint n = 7;", "7", 3)]
        [TestCase("// 0.5 s\nint n = 2;", "2", 2)]
        [TestCase("/* un\ncommentaire\nsur trois lignes */ int n = 2;", "2", 3)]
        [TestCase("string s = \"a\nb\"; int n = 2;", "2", 2)]
        [TestCase("string s = \"x\" + 7;", "7", 1)]
        [TestCase("float x = 1e3f;", "1e3f", 1)]
        [TestCase("int x = 0x10;", "0x10", 1)]
        [TestCase("float x = .5f;", ".5f", 1)]
        [TestCase("float x = 1.5f;", "1.5f", 1)]
        [TestCase("var v = new Vector2(3, 1);", "3", 1)]
        public void LeBalayageSignaleUnLitteralEtSaLigne(string texte, string attendu, int ligne)
        {
            Assert.That(Chiffres(texte).ToList(), Is.EqualTo(new[] { (ligne, attendu) }));
        }

        [TestCase("// 0.5 s")]
        [TestCase("/* 3 */")]
        [TestCase("\"x2\"")]
        [TestCase("@\"a\"\"9\"\"\"")]
        [TestCase("$\"x{y}9\"")]
        [TestCase("'5'")]
        [TestCase("'\\''")]
        [TestCase("Vector2 v;")]
        [TestCase("float a = Mathf.Rad2Deg;")]
        [TestCase("Vector3 v3;")]
        [TestCase("0")]
        [TestCase("1f")]
        [TestCase("-1")]
        [TestCase("0f")]
        [TestCase("1.0f")]
        [TestCase("float x = a.b2 * -1;")]
        public void LeBalayageNeSignalePasCeQuiNEstPasUneValeur(string texte)
        {
            Assert.That(Chiffres(texte).ToList(), Is.Empty);
        }

        [Test]
        public void LAssetDesReglagesEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(asset, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            var champs = typeof(ReglagesDuHeros)
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int))
                .ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToSingle(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
            // Les coups de la suite et le coup de dash ne sont pas des champs chiffrés : leur réglage se lit par leurs fautes.
            Assert.That(asset.Fautes(), Is.Empty, "coups non réglés : " + string.Join(", ", asset.Fautes()));
            Assert.That(asset.FautesDesChiffres(), Is.Empty, "coups sans style de chiffre : " + string.Join(", ", asset.FautesDesChiffres()));
            // Les lignes de son ne bloquent pas le héros, mais une ligne livrée non réglée resterait muette.
            Assert.That(asset.FautesDesSons(), Is.Empty, "lignes de son non réglées : " + string.Join(", ", asset.FautesDesSons()));
        }

        // Le style du chiffre de chaque coup se déclare : un coup de la suite, le coup de dash, la spéciale ou l'ultime sans
        // échelle est nommé, et le coup reste jouable (le style n'est pas dans `Fautes`).
        [Test]
        public void UnCoupSansStyleDeChiffreEstDeclare()
        {
            var reglages = HerosTests.ReglageLivre();
            try
            {
                Assert.That(reglages.FautesDesChiffres(), Is.Empty, "le réglage livré a des fautes de chiffre : la preuve ne part pas du vert");
                reglages.suiteDeLAttaque[2].echelleDuChiffre = 0;
                reglages.coupDeDash.echelleDuChiffre = 0;
                reglages.echelleDuChiffreDeLaSpeciale = 0;
                reglages.echelleDuChiffreDeLUltime = 0;
                var fautes = reglages.FautesDesChiffres();
                Assert.That(fautes, Has.Count.EqualTo(4), string.Join(", ", fautes));
                Assert.That(fautes, Has.Some.Contains("coup 3"));
                Assert.That(fautes, Has.Some.Contains("coup de dash"));
                Assert.That(fautes, Has.Some.Contains("spéciale"));
                Assert.That(fautes, Has.Some.Contains("ultime"));
                Assert.That(reglages.Fautes(), Is.Empty, "un style de chiffre manquant rend le coup injouable");
            }
            finally
            {
                Object.DestroyImmediate(reglages);
            }
        }

        // La durée, la montée et la taille d'un chiffre, son échelle et l'allumage d'une icône se lisent sous leur plafond.
        [Test]
        public void LesChiffresEtLAllumageSeLisentSousLeurPlafond()
        {
            var reglages = HerosTests.ReglageLivre();
            try
            {
                Assert.That(reglages.DureeDuChiffre, Is.EqualTo(reglages.dureeDuChiffre), "la durée livrée passe son plafond");
                Assert.That(reglages.DureeDeLAllumage, Is.EqualTo(reglages.dureeDeLAllumage), "l'allumage livré passe son plafond");
                reglages.dureeDuChiffre = reglages.dureeMaximaleDuChiffre * 2;
                reglages.monteeDuChiffre = reglages.monteeMaximaleDuChiffre * 2;
                reglages.tailleDuChiffre = reglages.tailleMaximaleDuChiffre * 2;
                reglages.dureeDeLAllumage = reglages.dureeMaximaleDeLAllumage * 2;
                Assert.That(reglages.DureeDuChiffre, Is.EqualTo(reglages.dureeMaximaleDuChiffre));
                Assert.That(reglages.MonteeDuChiffre, Is.EqualTo(reglages.monteeMaximaleDuChiffre));
                Assert.That(reglages.TailleDuChiffre, Is.EqualTo(reglages.tailleMaximaleDuChiffre));
                Assert.That(reglages.DureeDeLAllumage, Is.EqualTo(reglages.dureeMaximaleDeLAllumage));
                Assert.That(reglages.EchelleDuChiffreBornee(reglages.echelleMaximaleDuChiffre * 2), Is.EqualTo(reglages.echelleMaximaleDuChiffre));
            }
            finally
            {
                Object.DestroyImmediate(reglages);
            }
        }

        // Le même automate sur un réglage aux durées de l'élan du premier coup et du dash allongées : il sort de ces phases plus
        // tard, et à l'heure que dit chaque réglage. Une durée écrite dans le code ne suivrait pas.
        [Test]
        public void LaDureeVientDeLaDonnee()
        {
            var livre = HerosTests.ReglageLivre();
            var allonge = HerosTests.ReglageLivre();
            try
            {
                allonge.suiteDeLAttaque[0].elan += livre.suiteDeLAttaque[0].elan;
                allonge.dureeDuDash += livre.dureeDuDash;

                float pas = livre.suiteDeLAttaque[0].coup / PAS_PAR_COUP;
                Assert.That(pas, Is.GreaterThan(0), "le coup du premier coup de la suite n'est pas réglé");
                int limite = Mathf.CeilToInt((allonge.suiteDeLAttaque[0].elan + allonge.dureeDuDash) / pas);
                // Un pas, plus la marge d'arrondi d'une somme de flottants.
                float ecart = pas + pas / PAS_PAR_COUP;

                float elanLivre = InstantDeSortie(livre, ActionDuHeros.Attaque, EtatDuHeros.Elan, pas, limite);
                float elanAllonge = InstantDeSortie(allonge, ActionDuHeros.Attaque, EtatDuHeros.Elan, pas, limite);
                float dashLivre = InstantDeSortie(livre, ActionDuHeros.Dash, EtatDuHeros.Dash, pas, limite);
                float dashAllonge = InstantDeSortie(allonge, ActionDuHeros.Dash, EtatDuHeros.Dash, pas, limite);

                Assert.That(elanAllonge, Is.GreaterThan(elanLivre), "l'élan ne suit pas son réglage");
                Assert.That(dashAllonge, Is.GreaterThan(dashLivre), "le dash ne suit pas son réglage");
                Assert.That(elanLivre, Is.EqualTo(livre.suiteDeLAttaque[0].elan).Within(ecart));
                Assert.That(elanAllonge, Is.EqualTo(allonge.suiteDeLAttaque[0].elan).Within(ecart));
                Assert.That(dashLivre, Is.EqualTo(livre.dureeDuDash).Within(ecart));
                Assert.That(dashAllonge, Is.EqualTo(allonge.dureeDuDash).Within(ecart));
            }
            finally
            {
                Object.DestroyImmediate(livre);
                Object.DestroyImmediate(allonge);
            }
        }

        // L'instant, en secondes de jeu, où le héros quitte `etat` après la pression de `action`, mesuré par pas
        // de `pas` ; la boucle est bornée par `limite` pas pour qu'un automate bloqué échoue au lieu de tourner.
        static float InstantDeSortie(ReglagesDuHeros reglage, ActionDuHeros action, EtatDuHeros etat, float pas, int limite)
        {
            var h = new Heros(reglage);
            Assert.That(h.Presser(action), Is.True);
            Assert.That(h.Etat, Is.EqualTo(etat));
            int pasFaits = 0;
            while (h.Etat == etat && pasFaits < limite)
            {
                h.Avancer(pas);
                pasFaits++;
            }
            Assert.That(h.Etat, Is.Not.EqualTo(etat), "le héros n'est pas sorti de " + etat + " en " + limite + " pas");
            return pasFaits * pas;
        }

        // Les littéraux numériques du code `source`, avec leur ligne (de 1 en 1), hors 0 et 1 et hors commentaires,
        // chaînes et caractères. Un chiffre dans un identifiant (Vector2, Rad2Deg) n'est pas un littéral : on lit des
        // jetons, et un littéral commence là où rien de ce qui l'entoure n'est lettre, chiffre ou `_`.
        public static IEnumerable<(int ligne, string litteral)> Chiffres(string source)
        {
            string t = Epurer(source);
            int n = t.Length;
            int ligne = 1;
            int i = 0;
            while (i < n)
            {
                char c = t[i];
                if (c == '\n')
                {
                    ligne++;
                    i++;
                }
                else if (char.IsLetter(c) || c == '_')
                {
                    i++;
                    while (i < n && (char.IsLetterOrDigit(t[i]) || t[i] == '_')) i++;
                }
                else if (EstChiffre(c) || (c == '.' && i + 1 < n && EstChiffre(t[i + 1])))
                {
                    int debut = i;
                    i = FinDuNombre(t, i);
                    string litteral = t.Substring(debut, i - debut);
                    if (!EstZeroOuUn(litteral)) yield return (ligne, litteral);
                }
                else
                {
                    i++;
                }
            }
        }

        // Le texte sans commentaires, chaînes ni caractères : chaque caractère ôté devient une espace, et les
        // retours à la ligne restent, pour que les numéros de ligne tombent juste.
        public static string Epurer(string source)
        {
            var s = source.ToCharArray();
            int n = s.Length;
            int i = 0;
            while (i < n)
            {
                char c = s[i];
                char suivant = i + 1 < n ? s[i + 1] : '\0';
                int fin;
                if (c == '/' && suivant == '/')
                {
                    fin = i;
                    while (fin < n && s[fin] != '\n') fin++;
                }
                else if (c == '/' && suivant == '*')
                {
                    fin = source.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    fin = fin < 0 ? n : fin + 2;
                }
                else if (c == '\'')
                {
                    fin = i + 1;
                    while (fin < n && s[fin] != '\'' && s[fin] != '\n') fin += s[fin] == '\\' ? 2 : 1;
                    fin = Math.Min(fin + 1, n);
                }
                else if (c == '"' || c == '@' || c == '$')
                {
                    int guillemet = i;
                    bool verbatim = false;
                    while (guillemet < n && (s[guillemet] == '@' || s[guillemet] == '$'))
                    {
                        verbatim |= s[guillemet] == '@';
                        guillemet++;
                    }
                    if (guillemet >= n || s[guillemet] != '"')
                    {
                        i++;
                        continue;
                    }
                    fin = guillemet + 1;
                    while (fin < n)
                    {
                        if (verbatim && s[fin] == '"' && fin + 1 < n && s[fin + 1] == '"') fin += 2;
                        else if (s[fin] == '"') break;
                        else if (!verbatim && s[fin] == '\\') fin += 2;
                        else fin++;
                    }
                    fin = Math.Min(fin + 1, n);
                }
                else
                {
                    i++;
                    continue;
                }
                for (int k = i; k < fin; k++)
                    if (s[k] != '\n' && s[k] != '\r') s[k] = ' ';
                i = fin;
            }
            return new string(s);
        }

        static bool EstChiffre(char c) => c >= '0' && c <= '9';

        static bool EstChiffreHexa(char c) => EstChiffre(c) || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');

        // L'indice qui suit le littéral numérique commencé en `i` : préfixe 0x ou 0b, partie entière, fraction,
        // exposant, suffixe.
        static int FinDuNombre(string t, int i)
        {
            int n = t.Length;
            if (t[i] == '0' && i + 1 < n && "xXbB".IndexOf(t[i + 1]) >= 0)
            {
                i += 2;
                while (i < n && (EstChiffreHexa(t[i]) || t[i] == '_')) i++;
                while (i < n && "uUlL".IndexOf(t[i]) >= 0) i++;
                return i;
            }
            while (i < n && (EstChiffre(t[i]) || t[i] == '_')) i++;
            if (i + 1 < n && t[i] == '.' && EstChiffre(t[i + 1]))
            {
                i++;
                while (i < n && (EstChiffre(t[i]) || t[i] == '_')) i++;
            }
            if (i < n && (t[i] == 'e' || t[i] == 'E'))
            {
                int k = i + 1;
                if (k < n && (t[k] == '+' || t[k] == '-')) k++;
                if (k < n && EstChiffre(t[k]))
                {
                    while (k < n && EstChiffre(t[k])) k++;
                    i = k;
                }
            }
            while (i < n && "fFdDmMuUlL".IndexOf(t[i]) >= 0) i++;
            return i;
        }

        // Vrai si le littéral vaut 0 ou 1, sous toute écriture : 0, 1f, 1.0f, 0x01, 0b1, 1e0.
        static bool EstZeroOuUn(string litteral)
        {
            string l = litteral.Replace("_", "").ToLowerInvariant();
            if (l.StartsWith("0x") || l.StartsWith("0b"))
            {
                string chiffres = l.Substring(2).TrimEnd('u', 'l').TrimStart('0');
                return chiffres == "" || chiffres == "1";
            }
            l = l.TrimEnd('f', 'd', 'm', 'u', 'l');
            return double.TryParse(l, NumberStyles.Float, CultureInfo.InvariantCulture, out double valeur) && (valeur == 0 || valeur == 1);
        }
    }
}
