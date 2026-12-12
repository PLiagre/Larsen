using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Garde la section « L'ambiance » de docs/REGLES.md : son tableau « Les réglages de l'ambiance » dit, valeur par
    // valeur, ce que dit `ReglagesDeLAmbiance.asset`. Chaque valeur de l'asset a exactement une ligne : un nombre (`dureeDuFondu`),
    // une couleur d'une ambiance (`salle.couleurDeLaLumiere`) ou d'une teinte de section (`teintesDesSections[0]`). Un nombre
    // s'écrit à la française, une couleur `(r ; g ; b)` ; l'alpha vaut 1 partout et ne s'écrit pas. Un champ ajouté à l'asset
    // sans ligne, ou une ligne qui ne correspond à aucun champ, fait échouer le test. La lecture des champs et la
    // comparaison sont des fonctions pures, prouvées sur le texte du tableau : une ligne retirée et une valeur changée
    // sont vues.
    public class ReglesDeLAmbianceTests
    {
        const string TITRE_DE_LA_SECTION = "## L'ambiance";
        const string TITRE_DES_REGLAGES = "### Les réglages de l'ambiance";

        // L'écart toléré entre le tableau et l'asset, en unités du tableau.
        const float TOLERANCE = 1e-4f;

        const string NOMBRE = @"-?\d+(?:[.,]\d+)?";
        static readonly Regex COULEUR = new Regex(@"^\(\s*(" + NOMBRE + @")\s*;\s*(" + NOMBRE + @")\s*;\s*(" + NOMBRE + @")\s*\)$");

        static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

        // Le tableau des réglages de l'ambiance, lu dans docs/REGLES.md : le texte de la sous-section, qui échoue si la
        // section ou la sous-section manque.
        static string TexteDesReglages()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DES_REGLAGES);
            Assert.That(sousSection, Is.Not.Null, "la section « L'ambiance » n'a pas de sous-section « " + TITRE_DES_REGLAGES + " »");
            return sousSection;
        }

        [Test]
        public void LeTableauDesReglagesEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDesReglages());
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau (| réglage | `champ` | valeur |) dans la sous-section « Les réglages de l'ambiance » : le contrôle ne prouve rien");

            var champs = ChampsDeLAmbiance(ReglagesDeLAmbianceTests.ReglagesLivres());
            Assert.That(champs, Is.Not.Empty, "aucun champ lu dans l'asset : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Le contrôle lit tous les champs : trois ambiances de quatre valeurs, quatre teintes, sept nombres.
        [Test]
        public void LAssetLivreDonneToutesSesValeursChampParChamp()
        {
            var noms = ChampsDeLAmbiance(ReglagesDeLAmbianceTests.ReglagesLivres()).Select(c => c.champ).ToList();
            var attendus = new List<string>();
            foreach (var lieu in new[] { "salle", "halte", "boss" })
                foreach (var champ in new[] { "couleurDeLaLumiere", "intensiteDeLaLumiere", "couleurAmbiante", "lueurDuDecor" })
                    attendus.Add(lieu + "." + champ);
            for (int i = 0; i < 4; i++) attendus.Add("teintesDesSections[" + i + "]");
            attendus.AddRange(new[] { "dureeDuFondu", "amplitudeDuBattement", "dureeDuBattement", "accentDeLaMesure", "amplitudeMaximale", "contrasteMinimalDuDanger", "contrasteMinimalDesCorps" });
            Assert.That(noms, Is.EquivalentTo(attendus), "la lecture de l'asset ne donne pas les champs attendus");
        }

        // Une ligne retirée du tableau est vue : le champ qu'elle disait est nommé.
        [Test]
        public void UneLigneRetireeDuTableauEstVue()
        {
            string texte = TexteDesReglages();
            string sans = string.Join("\n", texte.Split('\n').Where(l => !l.Contains("`salle.intensiteDeLaLumiere`")));
            Assert.That(sans, Is.Not.EqualTo(texte), "la ligne de `salle.intensiteDeLaLumiere` n'est pas dans le tableau : l'essai ne prouve rien");

            var fautes = Fautes(ReglesDuHerosTests.Tableau(sans), ChampsDeLAmbiance(ReglagesDeLAmbianceTests.ReglagesLivres()));
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("salle.intensiteDeLaLumiere :"));
        }

        // Un nombre changé et une couleur changée sont vus, chacun à son champ.
        [Test]
        public void UneValeurChangeeDansLeTableauEstVue()
        {
            string texte = TexteDesReglages();
            var champs = ChampsDeLAmbiance(ReglagesDeLAmbianceTests.ReglagesLivres());

            string autreNombre = RemplacerLaValeur(texte, "dureeDuFondu", "0,9 s");
            Assert.That(autreNombre, Is.Not.EqualTo(texte), "la ligne de `dureeDuFondu` n'est pas dans le tableau : l'essai ne prouve rien");
            var fautesDuNombre = Fautes(ReglesDuHerosTests.Tableau(autreNombre), champs);
            Assert.That(fautesDuNombre, Has.Count.EqualTo(1), string.Join("\n", fautesDuNombre));
            Assert.That(fautesDuNombre[0], Does.StartWith("dureeDuFondu :"));

            string autreCouleur = RemplacerLaValeur(texte, "teintesDesSections[1]", "(0,2 ; 0,9 ; 0,9)");
            Assert.That(autreCouleur, Is.Not.EqualTo(texte), "la ligne de `teintesDesSections[1]` n'est pas dans le tableau : l'essai ne prouve rien");
            var fautesDeLaCouleur = Fautes(ReglesDuHerosTests.Tableau(autreCouleur), champs);
            Assert.That(fautesDeLaCouleur, Has.Count.EqualTo(1), string.Join("\n", fautesDeLaCouleur));
            Assert.That(fautesDeLaCouleur[0], Does.StartWith("teintesDesSections[1] :"));
        }

        // Une ligne qui ne correspond à aucun champ est vue ; un nombre écrit à la place d'une couleur aussi.
        [Test]
        public void UneLigneSansChampEtUneValeurDUneAutreFormeSontVues()
        {
            string texte = TexteDesReglages();
            var champs = ChampsDeLAmbiance(ReglagesDeLAmbianceTests.ReglagesLivres());

            var enTrop = Fautes(ReglesDuHerosTests.Tableau(texte + "\n| un champ de trop | `salle.inconnu` | 1 |\n"), champs);
            Assert.That(enTrop, Has.Count.EqualTo(1), string.Join("\n", enTrop));
            Assert.That(enTrop[0], Does.StartWith("salle.inconnu :"));

            var nombreAuLieuDUneCouleur = Fautes(ReglesDuHerosTests.Tableau(RemplacerLaValeur(texte, "boss.couleurAmbiante", "0,5")), champs);
            Assert.That(nombreAuLieuDUneCouleur, Has.Count.EqualTo(1), string.Join("\n", nombreAuLieuDUneCouleur));
            Assert.That(nombreAuLieuDUneCouleur[0], Does.StartWith("boss.couleurAmbiante :"));

            var couleurAuLieuDUnNombre = Fautes(ReglesDuHerosTests.Tableau(RemplacerLaValeur(texte, "dureeDuFondu", "(0,8 ; 0,8 ; 0,8)")), champs);
            Assert.That(couleurAuLieuDUnNombre, Has.Count.EqualTo(1), string.Join("\n", couleurAuLieuDUnNombre));
            Assert.That(couleurAuLieuDUnNombre[0], Does.StartWith("dureeDuFondu :"));
        }

        // Un asset dont une valeur change n'est plus celui du tableau : le contrôle compare bien l'asset, pas lui-même.
        [Test]
        public void UnAssetDontUneValeurChangeEstVu()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDesReglages());
            var faux = UnityEngine.Object.Instantiate(ReglagesDeLAmbianceTests.ReglagesLivres());
            try
            {
                faux.halte.lueurDuDecor = new Color(0.5f, faux.halte.lueurDuDecor.g, faux.halte.lueurDuDecor.b, 1f);
                faux.amplitudeMaximale += 0.1f;
                var fautes = Fautes(tableau, ChampsDeLAmbiance(faux));
                Assert.That(fautes.Select(f => f.Substring(0, f.IndexOf(' '))), Is.EquivalentTo(new[] { "halte.lueurDuDecor", "amplitudeMaximale" }), string.Join("\n", fautes));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(faux);
            }
        }

        // L'alpha ne s'écrit pas dans le tableau : il vaut 1 dans l'asset, sans quoi le tableau mentirait.
        [Test]
        public void UneCouleurQuiNEstPasOpaqueEstVue()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDesReglages());
            var faux = UnityEngine.Object.Instantiate(ReglagesDeLAmbianceTests.ReglagesLivres());
            try
            {
                var c = faux.salle.couleurAmbiante;
                faux.salle.couleurAmbiante = new Color(c.r, c.g, c.b, 0.5f);
                var fautes = Fautes(tableau, ChampsDeLAmbiance(faux));
                Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
                Assert.That(fautes[0], Does.StartWith("salle.couleurAmbiante :"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(faux);
            }
        }

        // Un champ d'un type que la lecture ne connaît pas fait échouer la lecture : il ne reste jamais sans ligne.
        [Test]
        public void UnChampDUnTypeInconnuEstRefuse()
        {
            var e = Assert.Throws<NotSupportedException>(() => ChampsDeLAmbiance(new ReglagesAvecUnTexte()));
            StringAssert.Contains("nom", e.Message);
        }

        sealed class ReglagesAvecUnTexte
        {
            public float duree = 1;
            public string nom = "essai";
        }

        [TestCase("0,8 s", 0.8f)]
        [TestCase("3", 3f)]
        [TestCase("0,45 temps", 0.45f)]
        public void UnNombreSeLitEnTeteDeLaValeur(string texte, float attendu)
        {
            Assert.That(Composantes(texte, 1), Is.EqualTo(new[] { attendu }).Within(1e-6));
        }

        [TestCase("(0,62 ; 0,76 ; 0,95)", 0.62f, 0.76f, 0.95f)]
        [TestCase("(0,2 ; 0,9 ; 1)", 0.2f, 0.9f, 1f)]
        [TestCase("(0.5;0.45;0.95)", 0.5f, 0.45f, 0.95f)]
        public void UneCouleurSeLitCommeTroisComposantes(string texte, float r, float g, float b)
        {
            Assert.That(Composantes(texte, 3), Is.EqualTo(new[] { r, g, b }).Within(1e-6));
        }

        [TestCase("(0,62 ; 0,76)", 3)]
        [TestCase("0,62", 3)]
        [TestCase("(0,62 ; 0,76 ; 0,95)", 1)]
        [TestCase("(0,62 ; 0,76 ; beaucoup)", 3)]
        [TestCase("", 1)]
        public void UneValeurQuiNEstPasDeLaBonneFormeEstRefusee(string texte, int composantes)
        {
            Assert.Throws<FormatException>(() => Composantes(texte, composantes));
        }

        // Le texte `texte` du tableau où la valeur de la ligne du champ est remplacée par `valeur` ; le texte est rendu
        // tel quel si la ligne n'y est pas.
        static string RemplacerLaValeur(string texte, string champ, string valeur) =>
            string.Join("\n", texte.Split('\n').Select(ligne =>
            {
                var colonnes = ligne.Split('|');
                if (colonnes.Length < 5 || colonnes[2].Trim() != "`" + champ + "`") return ligne;
                colonnes[3] = " " + valeur + " ";
                return string.Join("|", colonnes);
            }));

        // Les valeurs de l'asset, dans l'ordre de la classe : chaque nombre tel quel (un champ entier ou réel), chaque couleur
        // en trois composantes (rouge, vert, bleu), chaque tableau case par case (`teintesDesSections[0]`…), et chaque
        // classe sérialisable en descendant dans ses champs (`salle.couleurDeLaLumiere`). L'alpha d'une couleur n'est pas
        // une composante : il doit valoir 1, ce que `Fautes` vérifie. Un champ d'un autre type lève une exception, qui
        // nomme le champ : une valeur de l'asset ne reste jamais sans ligne au tableau.
        public static List<(string champ, float[] valeur, float alpha)> ChampsDeLAmbiance(object asset)
        {
            var champs = new List<(string champ, float[] valeur, float alpha)>();
            foreach (var f in asset.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                Lire(f.Name, f.FieldType, f.GetValue(asset), champs);
            return champs;
        }

        static void Lire(string nom, Type type, object valeur, List<(string champ, float[] valeur, float alpha)> champs)
        {
            if (type == typeof(int) || type == typeof(float))
            {
                champs.Add((nom, new[] { Convert.ToSingle(valeur) }, 1f));
            }
            else if (type == typeof(Color))
            {
                var c = (Color)valeur;
                champs.Add((nom, new[] { c.r, c.g, c.b }, c.a));
            }
            else if (type.IsArray)
            {
                if (valeur == null) return;
                var cases = (Array)valeur;
                for (int i = 0; i < cases.Length; i++)
                    Lire(nom + "[" + i + "]", type.GetElementType(), cases.GetValue(i), champs);
            }
            else if (type.IsClass && type != typeof(string) && !typeof(UnityEngine.Object).IsAssignableFrom(type))
            {
                if (valeur == null) return;
                foreach (var f in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
                    Lire(nom + "." + f.Name, f.FieldType, f.GetValue(valeur), champs);
            }
            else
            {
                throw new NotSupportedException("le champ « " + nom + " » est de type " + type.Name + " : la lecture du tableau ne sait pas le dire");
            }
        }

        // Les composantes que dit le texte d'une valeur : un nombre en tête pour une composante (« 0,8 s » donne 0,8), trois
        // nombres entre parenthèses pour une couleur (« (0,62 ; 0,76 ; 0,95) »). La virgule ou le point sépare les
        // décimales. Une valeur d'une autre forme est refusée.
        static float[] Composantes(string texte, int composantes)
        {
            if (composantes == 3)
            {
                var m = COULEUR.Match(texte.Trim());
                if (!m.Success) throw new FormatException("« " + texte + " » n'est pas une couleur (r ; g ; b)");
                return new[] { LireUnDecimal(m.Groups[1].Value), LireUnDecimal(m.Groups[2].Value), LireUnDecimal(m.Groups[3].Value) };
            }
            return new[] { ReglesDuHerosTests.Nombre(texte) };
        }

        static float LireUnDecimal(string nombre) => float.Parse(nombre.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture);

        static string Dit(float[] valeur) =>
            valeur.Length == 1
                ? valeur[0].ToString(CultureInfo.InvariantCulture)
                : "(" + string.Join(" ; ", valeur.Select(v => v.ToString(CultureInfo.InvariantCulture))) + ")";

        // Ce que dit le tableau de faux face à l'asset : une ligne par valeur en faute (qui manque, qui diffère, d'une autre
        // forme, ou d'une couleur qui n'est pas opaque), et une par ligne dont l'asset n'a pas le champ.
        public static List<string> Fautes(Dictionary<string, string> tableau, IEnumerable<(string champ, float[] valeur, float alpha)> asset)
        {
            var fautes = new List<string>();
            var connus = new HashSet<string>();
            foreach (var (champ, valeur, alpha) in asset)
            {
                connus.Add(champ);
                string dit = Dit(valeur);
                if (valeur.Length == 3 && Mathf.Abs(alpha - 1f) > TOLERANCE)
                    fautes.Add(champ + " : l'alpha de l'asset vaut " + alpha.ToString(CultureInfo.InvariantCulture) + ", et le tableau n'écrit que des couleurs opaques ; l'asset dit " + dit);
                if (!tableau.TryGetValue(champ, out string texte))
                {
                    fautes.Add(champ + " : le tableau n'a pas de ligne ; l'asset dit " + dit);
                    continue;
                }
                float[] ecrit;
                try
                {
                    ecrit = Composantes(texte, valeur.Length);
                }
                catch (FormatException)
                {
                    fautes.Add(champ + " : le tableau dit « " + texte + " », qui n'est pas de la forme de l'asset ; l'asset dit " + dit);
                    continue;
                }
                for (int i = 0; i < valeur.Length; i++)
                    if (Mathf.Abs(ecrit[i] - valeur[i]) > TOLERANCE)
                    {
                        fautes.Add(champ + " : le tableau dit " + texte + " ; l'asset dit " + dit);
                        break;
                    }
            }
            foreach (var champ in tableau.Keys)
                if (!connus.Contains(champ))
                    fautes.Add(champ + " : le tableau dit " + tableau[champ] + " ; l'asset n'a pas ce champ");
            return fautes;
        }
    }
}
