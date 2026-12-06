using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Garde l'affichage du jeu : l'asset livré se charge par `Resources` et par `AssetDatabase` avec des chiffres
    // valides, `Appliquer` règle la synchronisation verticale et le plafond d'images, des réglages nuls ne changent rien
    // et le journal le dit, chaque niveau de qualité du projet porte la synchronisation de l'asset, et le tableau
    // « Les réglages de l'affichage » de docs/REGLES.md est égal à l'asset, entiers, modes d'écran et décimaux compris
    // (ces derniers à une tolérance près). Les chiffres du seuil de cadence de la finition sont valides. La lecture de
    // `QualitySettings.asset` et la comparaison du tableau sont des fonctions pures, prouvées sur des textes abîmés.
    public class AffichageTests
    {
        const string CHEMIN_DE_L_ASSET = "Assets/Larsen/Affichage/Resources/ReglagesDeLAffichage.asset";
        const string TITRE_DE_LA_SECTION = "## L'affichage, la manette et l'écran du Deck";
        const string TITRE_DES_REGLAGES = "### Les réglages de l'affichage";

        int _synchronisationDeLEditeur;
        int _imagesDeLEditeur;

        [SetUp]
        public void RetenirLAffichageDeLEditeur()
        {
            _synchronisationDeLEditeur = QualitySettings.vSyncCount;
            _imagesDeLEditeur = Application.targetFrameRate;
        }

        [TearDown]
        public void RendreLAffichageDeLEditeur()
        {
            QualitySettings.vSyncCount = _synchronisationDeLEditeur;
            Application.targetFrameRate = _imagesDeLEditeur;
        }

        static ReglagesDeLAffichage ReglagesLivres()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(CHEMIN_DE_L_ASSET);
            Assert.That(reglages, Is.Not.Null, "les réglages de l'affichage ne sont pas à " + CHEMIN_DE_L_ASSET);
            return reglages;
        }

        [Test]
        public void LAssetLivreSeChargeParResourcesEtParAssetDatabase()
        {
            var parResources = Resources.Load<ReglagesDeLAffichage>(AffichageDuJeu.CHEMIN_DANS_RESOURCES);
            Assert.That(parResources, Is.Not.Null, "Resources ne trouve rien à « " + AffichageDuJeu.CHEMIN_DANS_RESOURCES + " » : le jeu construit ne règlerait rien");
            Assert.That(AssetDatabase.GetAssetPath(parResources), Is.EqualTo(CHEMIN_DE_L_ASSET));
            Assert.That(ReglagesLivres(), Is.SameAs(parResources));
        }

        [Test]
        public void LesChiffresLivresSontValides()
        {
            var r = ReglagesLivres();
            Assert.That(r.synchronisationVerticale, Is.GreaterThanOrEqualTo(1), "synchronisationVerticale");
            Assert.That(r.imagesParSecondeAuPlus, Is.GreaterThan(0), "imagesParSecondeAuPlus");
            Assert.That(r.tailleMinimaleDuTexte, Is.GreaterThan(0), "tailleMinimaleDuTexte");
            Assert.That(r.imagesParSecondeAuMoins, Is.GreaterThan(0), "imagesParSecondeAuMoins");
            Assert.That(r.partDesImagesTenues, Is.GreaterThan(0f).And.LessThanOrEqualTo(1f), "partDesImagesTenues");
            Assert.That(Enum.IsDefined(typeof(FullScreenMode), r.modeDEcran), Is.True, "modeDEcran");
            Assert.That(r.modeDEcran, Is.EqualTo(FullScreenMode.FullScreenWindow), "le jeu construit se lance en plein écran fenêtré");
        }

        [Test]
        public void AppliquerRegleLaSynchronisationEtLePlafondDImages()
        {
            var livres = ReglagesLivres();

            // L'affichage est posé à des valeurs que l'asset ne dit pas : sans quoi le contrôle ne verrait rien.
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 15;
            Assert.That(livres.synchronisationVerticale, Is.Not.EqualTo(0));
            Assert.That(livres.imagesParSecondeAuPlus, Is.Not.EqualTo(15));

            Assert.That(AffichageDuJeu.Appliquer(livres), Is.True);
            Assert.That(QualitySettings.vSyncCount, Is.EqualTo(livres.synchronisationVerticale));
            Assert.That(Application.targetFrameRate, Is.EqualTo(livres.imagesParSecondeAuPlus));

            var autres = ScriptableObject.CreateInstance<ReglagesDeLAffichage>();
            try
            {
                autres.synchronisationVerticale = 2;
                autres.imagesParSecondeAuPlus = 30;
                Assert.That(autres.synchronisationVerticale, Is.Not.EqualTo(livres.synchronisationVerticale).And.Not.EqualTo(_synchronisationDeLEditeur));
                Assert.That(autres.imagesParSecondeAuPlus, Is.Not.EqualTo(livres.imagesParSecondeAuPlus).And.Not.EqualTo(_imagesDeLEditeur));

                Assert.That(AffichageDuJeu.Appliquer(autres), Is.True);
                Assert.That(QualitySettings.vSyncCount, Is.EqualTo(2));
                Assert.That(Application.targetFrameRate, Is.EqualTo(30));
            }
            finally
            {
                Object.DestroyImmediate(autres);
            }
        }

        [Test]
        public void DesReglagesNulsNeChangentRienEtLeJournalLeDit()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 45;
            LogAssert.Expect(LogType.Error, new Regex("AFFICHAGE"));

            Assert.That(AffichageDuJeu.Appliquer(null), Is.False);
            Assert.That(QualitySettings.vSyncCount, Is.EqualTo(0));
            Assert.That(Application.targetFrameRate, Is.EqualTo(45));
        }

        // Les niveaux de qualité du texte de `QualitySettings.asset`, dans l'ordre : leur nom et leur synchronisation
        // verticale (null si le niveau n'en dit aucune).
        public static List<(string nom, int? synchronisation)> NiveauxDeQualite(string texte)
        {
            var niveaux = new List<(string nom, int? synchronisation)>();
            foreach (var ligne in texte.Split('\n'))
            {
                var nom = Regex.Match(ligne, @"^\s+name: (.*?)\s*$");
                if (nom.Success)
                {
                    niveaux.Add((nom.Groups[1].Value, null));
                    continue;
                }
                var vsync = Regex.Match(ligne, @"^\s+vSyncCount: (-?\d+)\s*$");
                if (vsync.Success && niveaux.Count > 0 && niveaux[niveaux.Count - 1].synchronisation == null)
                    niveaux[niveaux.Count - 1] = (niveaux[niveaux.Count - 1].nom, int.Parse(vsync.Groups[1].Value));
            }
            return niveaux;
        }

        // Les niveaux qui ne portent pas la synchronisation `attendue` ; un texte sans aucun niveau est une faute.
        public static List<string> FautesDesNiveaux(string texte, int attendue)
        {
            var niveaux = NiveauxDeQualite(texte);
            if (niveaux.Count == 0) return new List<string> { "aucun niveau de qualité lu : le contrôle ne prouve rien" };
            return niveaux
                .Where(n => n.synchronisation != attendue)
                .Select(n => n.nom + " : vSyncCount " + (n.synchronisation?.ToString() ?? "absent") + ", l'asset dit " + attendue)
                .ToList();
        }

        static string TexteDesNiveaux()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "ProjectSettings", "QualitySettings.asset");
            Assert.That(File.Exists(chemin), Is.True, "QualitySettings.asset est introuvable à " + chemin);
            return File.ReadAllText(chemin);
        }

        [Test]
        public void ChaqueNiveauDeQualiteSuitLaSynchronisationDeLAsset()
        {
            string texte = TexteDesNiveaux();
            Assert.That(NiveauxDeQualite(texte), Is.Not.Empty, "aucun niveau de qualité dans QualitySettings.asset : le contrôle ne prouve rien");
            var fautes = FautesDesNiveaux(texte, ReglagesLivres().synchronisationVerticale);
            Assert.That(fautes, Is.Empty, "des niveaux de qualité n'ont pas la synchronisation de l'asset :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UnNiveauQuiSeDitAutrementEtUnFichierSansNiveauSontVus()
        {
            string texte = TexteDesNiveaux();
            int niveaux = NiveauxDeQualite(texte).Count;
            string abime = new Regex(@"vSyncCount: \d+").Replace(texte, "vSyncCount: 0", 1);
            Assert.That(abime, Is.Not.EqualTo(texte), "l'essai ne change rien à QualitySettings.asset : il ne prouve rien");
            var fautes = FautesDesNiveaux(abime, 1);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("Very Low :"));

            Assert.That(NiveauxDeQualite(texte.Replace("vSyncCount:", "autreChose:")), Has.Count.EqualTo(niveaux));
            Assert.That(FautesDesNiveaux(texte.Replace("vSyncCount:", "autreChose:"), 1), Has.Count.EqualTo(niveaux), "un niveau sans synchronisation est une faute");

            Assert.That(FautesDesNiveaux("", 1), Is.Not.Empty);
            Assert.That(FautesDesNiveaux("QualitySettings:\n  m_CurrentQuality: 5\n", 1), Is.Not.Empty);
        }

        // L'écart toléré entre le nombre du tableau et celui de l'asset : un décimal écrit en texte n'est pas exactement
        // le `float` de l'asset, mais deux nombres plus éloignés que cela sont deux nombres différents.
        const float TOLERANCE_DU_TABLEAU = 1e-6f;

        // Les champs publics de l'asset, dans l'ordre de la classe : leur nom et leur valeur (un entier ou un mode d'écran
        // se lit par sa valeur entière, un décimal tel quel). Un champ d'un autre type lève une exception qui le nomme :
        // aucun champ ne reste sans ligne.
        public static List<(string champ, float valeur)> ChampsDeLAffichage(object asset)
        {
            var champs = new List<(string champ, float valeur)>();
            foreach (var f in asset.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                if (f.FieldType != typeof(int) && f.FieldType != typeof(float) && !f.FieldType.IsEnum)
                    throw new NotSupportedException("le champ « " + f.Name + " » est de type " + f.FieldType.Name + " : la lecture du tableau ne sait pas le dire");
                champs.Add((f.Name, f.FieldType == typeof(float) ? (float)f.GetValue(asset) : Convert.ToInt32(f.GetValue(asset))));
            }
            return champs;
        }

        // Ce que dit le tableau de faux face à l'asset : une ligne par champ en faute (sans ligne, d'une autre valeur à la
        // tolérance près, sans nombre en tête), et une par ligne dont l'asset n'a pas le champ.
        public static List<string> Fautes(Dictionary<string, string> tableau, IEnumerable<(string champ, float valeur)> asset)
        {
            var fautes = new List<string>();
            var connus = new HashSet<string>();
            foreach (var (champ, valeur) in asset)
            {
                connus.Add(champ);
                if (!tableau.TryGetValue(champ, out string texte))
                {
                    fautes.Add(champ + " : le tableau n'a pas de ligne ; l'asset dit " + valeur);
                    continue;
                }
                float ecrit;
                try
                {
                    ecrit = ReglesDuHerosTests.Nombre(texte);
                }
                catch (FormatException)
                {
                    fautes.Add(champ + " : « " + texte + " » ne commence pas par un nombre ; l'asset dit " + valeur);
                    continue;
                }
                if (Mathf.Abs(ecrit - valeur) > TOLERANCE_DU_TABLEAU)
                    fautes.Add(champ + " : le tableau dit " + ecrit + ", l'asset dit " + valeur);
            }
            foreach (var champ in tableau.Keys.Where(c => !connus.Contains(c)))
                fautes.Add(champ + " : le tableau a une ligne, l'asset n'a pas ce champ");
            return fautes;
        }

        static string TexteDesReglages()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DES_REGLAGES);
            Assert.That(sousSection, Is.Not.Null, "la section « " + TITRE_DE_LA_SECTION + " » n'a pas de sous-section « " + TITRE_DES_REGLAGES + " »");
            return sousSection;
        }

        [Test]
        public void LeTableauDesReglagesEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDesReglages());
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau (| réglage | `champ` | valeur |) dans la sous-section « Les réglages de l'affichage » : le contrôle ne prouve rien");
            var champs = ChampsDeLAffichage(ReglagesLivres());
            Assert.That(champs.Select(c => c.champ), Is.EquivalentTo(new[] { "modeDEcran", "synchronisationVerticale", "imagesParSecondeAuPlus", "tailleMinimaleDuTexte", "imagesParSecondeAuMoins", "partDesImagesTenues" }));

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UneLigneRetireeEtUneValeurChangeeDuTableauSontVues()
        {
            string texte = TexteDesReglages();
            var champs = ChampsDeLAffichage(ReglagesLivres());

            string sans = string.Join("\n", texte.Split('\n').Where(l => !l.Contains("`imagesParSecondeAuPlus`")));
            Assert.That(sans, Is.Not.EqualTo(texte), "la ligne de `imagesParSecondeAuPlus` n'est pas dans le tableau : l'essai ne prouve rien");
            var fautesSans = Fautes(ReglesDuHerosTests.Tableau(sans), champs);
            Assert.That(fautesSans, Has.Count.EqualTo(1), string.Join("\n", fautesSans));
            Assert.That(fautesSans[0], Does.StartWith("imagesParSecondeAuPlus :"));

            string autre = string.Join("\n", texte.Split('\n').Select(l => l.Contains("`tailleMinimaleDuTexte`") ? "| taille minimale du texte | `tailleMinimaleDuTexte` | 14 pixels |" : l));
            Assert.That(autre, Is.Not.EqualTo(texte), "la ligne de `tailleMinimaleDuTexte` n'est pas dans le tableau : l'essai ne prouve rien");
            var fautesAutre = Fautes(ReglesDuHerosTests.Tableau(autre), champs);
            Assert.That(fautesAutre, Has.Count.EqualTo(1), string.Join("\n", fautesAutre));
            Assert.That(fautesAutre[0], Does.StartWith("tailleMinimaleDuTexte :"));

            string decimale = string.Join("\n", texte.Split('\n').Select(l => l.Contains("`partDesImagesTenues`") ? "| part des images tenues au seuil | `partDesImagesTenues` | 0,98 |" : l));
            Assert.That(decimale, Is.Not.EqualTo(texte), "la ligne de `partDesImagesTenues` n'est pas dans le tableau : l'essai ne prouve rien");
            var fautesDecimale = Fautes(ReglesDuHerosTests.Tableau(decimale), champs);
            Assert.That(fautesDecimale, Has.Count.EqualTo(1), string.Join("\n", fautesDecimale));
            Assert.That(fautesDecimale[0], Does.StartWith("partDesImagesTenues :"));

            var enTrop = Fautes(ReglesDuHerosTests.Tableau(texte + "\n| un champ de trop | `inconnu` | 1 |\n"), champs);
            Assert.That(enTrop, Has.Count.EqualTo(1), string.Join("\n", enTrop));
            Assert.That(enTrop[0], Does.StartWith("inconnu :"));

            Assert.That(Fautes(new Dictionary<string, string>(), champs), Has.Count.EqualTo(champs.Count), "un tableau vide doit échouer");
        }

        [Test]
        public void UnAssetDontUneValeurChangeEstVu()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDesReglages());
            var faux = Object.Instantiate(ReglagesLivres());
            try
            {
                faux.modeDEcran = FullScreenMode.Windowed;
                faux.synchronisationVerticale += 1;
                faux.partDesImagesTenues = 0.95f;
                var fautes = Fautes(tableau, ChampsDeLAffichage(faux));
                Assert.That(fautes.Select(f => f.Substring(0, f.IndexOf(' '))), Is.EquivalentTo(new[] { "modeDEcran", "synchronisationVerticale", "partDesImagesTenues" }), string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(faux);
            }
        }
    }
}
