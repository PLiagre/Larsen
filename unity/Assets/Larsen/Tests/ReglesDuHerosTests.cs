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
    // Garde les sections « Le héros », « Les ennemis », « Le jugement du temps », « L'intensité et les couches » et « Les
    // salles » de docs/REGLES.md, et les sous-sections « Les réglages du seuil » de « Le butin » et « Les réglages de la
    // run en scène » de « La run », « Les réglages du morceau du boss » de « Le morceau du boss » et « Les réglages du
    // boss en scène » de « Le boss » : chacune a son tableau des réglages, qui dit champ par champ la valeur de son asset
    // (et « Les légendes de l'arène » redit ceux du panneau des commandes)
    // (`ReglagesDuHeros`, `ReglagesDeLEnnemi`, `ReglagesDuTemps`, `ReglagesDesCouches`, `ReglagesDeLaSalle`,
    // `ReglagesDuButin`, `ReglagesDeLaRun`, `ReglagesDuMorceauEnSections`, `ReglagesDuBoss`). Chaque champ chiffré de la
    // classe y a sa ligne, aucune ligne ne parle d'un champ qui n'existe pas, et chaque valeur égale celle de l'asset.
    // Un tableau de nombres (`seuils`) a une ligne par case (`seuils[0]`, `seuils[1]`, …), et un `Vector2` deux
    // lignes (`decalage.x`, `decalage.y`). Chaque coup de la suite de l'attaque du héros et son coup de dash ont une
    // ligne par case (`suiteDeLAttaque[0].elan`, `coupDeDash.avancee`…) ; leur ligne d'impact a son tableau. La
    // lecture du tableau, celle des champs chiffrés et la comparaison sont des fonctions pures, prouvées sur de petits
    // textes et de petites classes où un champ manque, où une valeur diffère, où un champ est inconnu, où une case
    // manque ou déborde : le contrôle sait échouer.
    public class ReglesDuHerosTests
    {
        const string TITRE_DE_LA_SECTION = "## Le héros";

        // L'écart toléré entre le tableau et l'asset, en unités du tableau.
        const float TOLERANCE = 1e-4f;

        static readonly Regex NOMBRE_EN_TETE = new Regex(@"^\s*-?\d+(?:[.,]\d+)?");

        // « oui » ou « non » : le texte entier, ou en tête suivi d'un espace ou d'une parenthèse.
        static readonly Regex BOOLEEN_EN_TETE = new Regex(@"^\s*(oui|non)(?=$|[\s(])");

        public static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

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
            var champs = LignesDuHeros(asset);
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Les lignes que le tableau du héros doit avoir : chaque champ chiffré de `ReglagesDuHeros` (nombre réel ou entier,
        // booléen en 1 ou 0, comme l'or du chiffre de la spéciale), puis chaque case de chaque coup de la suite de l'attaque
        // (`suiteDeLAttaque[0].elan`…) et du coup de dash (`coupDeDash.elan`…). La ligne d'impact de chaque coup n'y est
        // pas : elle a son tableau, dans « Les impacts ».
        public static List<(string champ, float valeur)> LignesDuHeros(ReglagesDuHeros asset)
        {
            var lignes = typeof(ReglagesDuHeros)
                .GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int) || f.FieldType == typeof(bool))
                .Select(f => (f.Name, f.FieldType == typeof(bool) ? ((bool)f.GetValue(asset) ? 1f : 0f) : Convert.ToSingle(f.GetValue(asset))))
                .ToList();
            var suite = asset.suiteDeLAttaque ?? new CoupDeLaSuite[0];
            for (int i = 0; i < suite.Length; i++)
                foreach (var (champ, valeur) in ChampsChiffres(suite[i]))
                    lignes.Add(("suiteDeLAttaque[" + i + "]." + champ, valeur));
            foreach (var (champ, valeur) in ChampsChiffres(asset.coupDeDash))
                lignes.Add(("coupDeDash." + champ, valeur));
            return lignes;
        }

        // Le tableau du héros, comparé à une copie dont la suite est autre, est vu : un coup lu pour un autre, ou un coup
        // que l'asset n'a pas, ne passent pas.
        [Test]
        public void UnTableauDuHerosLuPourUneAutreSuiteEstVu()
        {
            var tableau = Tableau(Section(File.ReadAllText(CheminDesRegles)));
            var faux = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE));
            try
            {
                Assert.That(Fautes(tableau, LignesDuHeros(faux)), Is.Empty, "la copie de l'asset ne passe pas le tableau : l'essai ne prouve rien");

                var echange = (CoupDeLaSuite[])faux.suiteDeLAttaque.Clone();
                (echange[0], echange[2]) = (echange[2], echange[0]);
                faux.suiteDeLAttaque = echange;
                Assert.That(Fautes(tableau, LignesDuHeros(faux)), Is.Not.Empty, "le troisième coup lu pour le premier passe le tableau : le contrôle ne distingue pas les coups");

                var court = new CoupDeLaSuite[faux.suiteDeLAttaque.Length - 1];
                Array.Copy(faux.suiteDeLAttaque, court, court.Length);
                faux.suiteDeLAttaque = court;
                Assert.That(Fautes(tableau, LignesDuHeros(faux)), Has.Some.StartWith("suiteDeLAttaque[2]"), "un tableau qui parle d'un coup que l'asset n'a pas passe : le contrôle ne le voit pas");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(faux);
            }
        }

        const string TITRE_DES_ENNEMIS = "## Les ennemis";

        // Le tableau des réglages des ennemis dit, champ par champ, la valeur de l'asset de chaque type, une colonne par
        // type : chaque champ chiffré de `ReglagesDeLEnnemi` y a sa ligne (un tableau de nombres, une ligne par case), et
        // aucune ligne ne parle d'un champ qui n'existe pas. Les cinq colonnes de valeurs suivent celle du champ.
        [TestCase("contact", 2)]
        [TestCase("tireur", 3)]
        [TestCase("lourd", 4)]
        [TestCase("rodeur", 5)]
        [TestCase("mortier", 6)]
        public void LeTableauDesReglagesDesEnnemisEstEgalALAssetDeChaqueType(string type, int colonne)
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DES_ENNEMIS);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DES_ENNEMIS + " »");

            var tableau = Tableau(section, colonne);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « Les ennemis » : le contrôle ne prouve rien");

            var asset = TroisEnnemisTests.CatalogueLivre().Trouver(type);
            Assert.That(asset, Is.Not.Null, "le catalogue n'a pas le type " + type);
            var champs = ChampsChiffres(asset);
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "la colonne « " + type + " » du tableau des ennemis de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Une colonne lue à la place d'une autre est vue : les types n'ont pas les mêmes chiffres.
        [Test]
        public void UneColonneDuTableauDesEnnemisLuePourUnAutreTypeEstVue()
        {
            string section = Section(File.ReadAllText(CheminDesRegles), TITRE_DES_ENNEMIS);
            var catalogue = TroisEnnemisTests.CatalogueLivre();
            var colonneDuTireur = Tableau(section, 3);
            var fautes = Fautes(colonneDuTireur, ChampsChiffres(catalogue.Trouver("lourd")));
            Assert.That(fautes, Is.Not.Empty, "la colonne du tireur décrit aussi le lourd : le contrôle ne distingue pas les colonnes");
            var colonneDuRodeur = Tableau(section, 5);
            Assert.That(Fautes(colonneDuRodeur, ChampsChiffres(catalogue.Trouver("contact"))), Is.Not.Empty, "la colonne du rôdeur décrit aussi le contact : le contrôle ne distingue pas les colonnes");
            var colonneDuMortier = Tableau(section, 6);
            Assert.That(Fautes(colonneDuMortier, ChampsChiffres(catalogue.Trouver("lourd"))), Is.Not.Empty, "la colonne du mortier décrit aussi le lourd : le contrôle ne distingue pas les colonnes");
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

        const string TITRE_DES_COUCHES = "## L'intensité et les couches";

        // Le tableau des réglages des couches dit, case par case, la valeur de son asset : chaque champ chiffré de
        // `ReglagesDesCouches` y a sa ligne, chaque case d'un tableau de nombres la sienne, chaque moitié du
        // `Vector2` la sienne, et aucune ligne ne parle d'un champ qui n'existe pas.
        [Test]
        public void LeTableauDesReglagesDesCouchesEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DES_COUCHES);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DES_COUCHES + " »");

            var tableau = Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « L'intensité et les couches » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CouchesEnSceneTests.CHEMIN_DES_COUCHES);
            Assert.That(asset, Is.Not.Null, "les réglages des couches ne sont pas à " + CouchesEnSceneTests.CHEMIN_DES_COUCHES);
            var champs = ChampsChiffres(asset);
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau des couches de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        const string TITRE_DES_SALLES = "## Les salles";

        // Le tableau des réglages de la salle dit, champ par champ, la valeur de son asset : chaque champ chiffré de
        // `ReglagesDeLaSalle` y a sa ligne, et aucune ligne ne parle d'un champ qui n'existe pas.
        [Test]
        public void LeTableauDesReglagesDeLaSalleEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DES_SALLES);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DES_SALLES + " »");

            var tableau = Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « Les salles » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages de la salle ne sont pas à " + SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            var champs = ChampsChiffres(asset);
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau des salles de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        const string TITRE_DU_BUTIN = "## Le butin";
        const string TITRE_DES_REGLAGES_DU_SEUIL = "### Les réglages du seuil";

        // Le tableau des réglages du seuil dit, case par case, la valeur de son asset : chaque champ chiffré de
        // `ReglagesDuButin` y a sa ligne, et aucune ligne ne parle d'un champ qui n'existe pas. La section « Le butin »
        // porte aussi le tableau du fichier d'essai, qui n'est pas un champ de l'asset : seule la sous-section est lue.
        [Test]
        public void LeTableauDesReglagesDuSeuilEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DU_BUTIN);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DU_BUTIN + " »");
            string sousSection = SousSection(section, TITRE_DES_REGLAGES_DU_SEUIL);
            Assert.That(sousSection, Is.Not.Null, "la section « Le butin » n'a pas de sous-section « " + TITRE_DES_REGLAGES_DU_SEUIL + " »");

            var tableau = Tableau(sousSection);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages du seuil » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            var champs = ChampsChiffres(asset);
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau du seuil de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        const string TITRE_DE_LA_RUN = "## La run";
        const string TITRE_DES_REGLAGES_DE_LA_RUN = "### Les réglages de la run en scène";

        // Le tableau des réglages de la run en scène dit, case par case, la valeur de son asset : chaque champ chiffré de
        // `ReglagesDeLaRun` y a sa ligne, et aucune ligne ne parle d'un champ qui n'existe pas. La section « La run » porte
        // aussi le tableau du fichier d'essai du cœur, qui n'est pas un champ de l'asset : seule la sous-section est lue.
        [Test]
        public void LeTableauDesReglagesDeLaRunEnSceneEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DE_LA_RUN);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_RUN + " »");
            string sousSection = SousSection(section, TITRE_DES_REGLAGES_DE_LA_RUN);
            Assert.That(sousSection, Is.Not.Null, "la section « La run » n'a pas de sous-section « " + TITRE_DES_REGLAGES_DE_LA_RUN + " »");

            var tableau = Tableau(sousSection);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages de la run en scène » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(asset, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            var champs = ChampsChiffres(asset);
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré lu : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de la run en scène de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        const string TITRE_DU_MORCEAU_DU_BOSS = "## Le morceau du boss";
        const string TITRE_DES_REGLAGES_DU_MORCEAU_DU_BOSS = "### Les réglages du morceau du boss";

        // Une ligne de texte d'une section du morceau : `sections[i].nom` ou l'un des trois motifs.
        public static readonly Regex LIGNE_DE_TEXTE_D_UNE_SECTION = new Regex(@"^sections\[\d+\]\.(nom|grosseCaisse|caisseClaire|charleston)$");

        // Le tableau des réglages du morceau du boss dit, ligne par ligne, ce que dit son asset : chaque champ chiffré de
        // `ReglagesDuMorceauEnSections` y a sa ligne, chaque case d'un tableau de nombres et chaque fondamentale de chaque
        // section la sienne, et chaque nom et chaque motif de tambour de chaque section la sienne, comparés comme du texte
        // (backticks ôtés). Une ligne qui manque, qui dit autre chose, ou qui parle d'une section ou d'un champ que l'asset
        // n'a pas est une faute. La section « Le morceau du boss » dira d'autres choses : seule la sous-section est lue.
        [Test]
        public void LeTableauDuMorceauDuBossEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DU_MORCEAU_DU_BOSS);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DU_MORCEAU_DU_BOSS + " »");
            string sousSection = SousSection(section, TITRE_DES_REGLAGES_DU_MORCEAU_DU_BOSS);
            Assert.That(sousSection, Is.Not.Null, "la section « Le morceau du boss » n'a pas de sous-section « " + TITRE_DES_REGLAGES_DU_MORCEAU_DU_BOSS + " »");

            var tableau = Tableau(sousSection);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages du morceau du boss » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(SectionsEnSceneTests.CHEMIN_DU_BOSS);
            Assert.That(asset, Is.Not.Null, "le morceau du boss n'est pas à " + SectionsEnSceneTests.CHEMIN_DU_BOSS);
            Assert.That(asset.sections, Is.Not.Null.And.Not.Empty, "le morceau du boss n'a aucune section : le contrôle ne prouve rien");

            var fautes = FautesDuTableauDUnMorceauEnSections(sousSection, asset);
            Assert.That(fautes, Is.Empty, "le tableau du morceau du boss de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Ce que dit de faux le tableau d'une sous-section « Les réglages d'un morceau en sections » face à son asset : les
        // nombres (chaque champ chiffré, chaque case d'un tableau, chaque fondamentale de chaque section) et les textes
        // (le nom et les trois motifs de chaque section), une faute par ligne en désaccord. Un tableau sans ligne, un asset
        // sans section ou avec une section vide en est aussi une : un contrôle sans rien à comparer ne prouve rien.
        public static List<string> FautesDuTableauDUnMorceauEnSections(string sousSection, ReglagesDuMorceauEnSections asset)
        {
            var fautes = new List<string>();
            var tableau = Tableau(sousSection ?? "");
            if (tableau.Count == 0)
                fautes.Add("aucune ligne de tableau (| réglage | `champ` | valeur |) : le contrôle ne prouve rien");
            if (asset.sections == null || asset.sections.Length == 0)
            {
                fautes.Add("le morceau n'a aucune section : le contrôle ne prouve rien");
                return fautes;
            }

            var champs = ChampsChiffres(asset);
            if (champs.Count == 0)
                fautes.Add("aucun champ chiffré lu : le contrôle ne prouve rien");
            var textes = new List<(string champ, string valeur)>();
            for (int i = 0; i < asset.sections.Length; i++)
            {
                var s = asset.sections[i];
                if (s == null)
                {
                    fautes.Add("la section " + i + " du morceau est vide");
                    continue;
                }
                string prefixe = "sections[" + i + "].";
                textes.Add((prefixe + "nom", s.nom ?? ""));
                textes.Add((prefixe + "grosseCaisse", s.grosseCaisse ?? ""));
                textes.Add((prefixe + "caisseClaire", s.caisseClaire ?? ""));
                textes.Add((prefixe + "charleston", s.charleston ?? ""));
                var fondamentales = s.fondamentales ?? new float[0];
                for (int j = 0; j < fondamentales.Length; j++)
                    champs.Add((prefixe + "fondamentales[" + j + "]", fondamentales[j]));
            }

            // Les lignes de texte sortent du tableau avant la comparaison des nombres : `Fautes` ne connaît que des nombres.
            var nombres = tableau.Where(l => !LIGNE_DE_TEXTE_D_UNE_SECTION.IsMatch(l.Key)).ToDictionary(l => l.Key, l => l.Value);
            fautes.AddRange(Fautes(nombres, champs));
            fautes.AddRange(FautesDesTextes(tableau, textes));
            return fautes;
        }

        // Ce que dit le tableau de faux sur les textes de l'asset : une ligne par texte qui manque ou qui diffère (la valeur
        // du tableau, backticks ôtés, doit être égale au texte), et par ligne de texte de section que l'asset n'a pas.
        static List<string> FautesDesTextes(Dictionary<string, string> tableau, IEnumerable<(string champ, string valeur)> textes) =>
            FautesDesTextes(tableau, textes, LIGNE_DE_TEXTE_D_UNE_SECTION);

        public static List<string> FautesDesTextes(Dictionary<string, string> tableau, IEnumerable<(string champ, string valeur)> textes, Regex lignesDeTexte)
        {
            var fautes = new List<string>();
            var connus = new HashSet<string>();
            foreach (var (champ, valeur) in textes)
            {
                connus.Add(champ);
                if (!tableau.TryGetValue(champ, out string dit))
                    fautes.Add(champ + " : le tableau n'a pas de ligne ; l'asset dit « " + valeur + " »");
                else if (dit.Replace("`", "") != valeur)
                    fautes.Add(champ + " : le tableau dit « " + dit.Replace("`", "") + " » ; l'asset dit « " + valeur + " »");
            }
            foreach (var champ in tableau.Keys)
                if (lignesDeTexte.IsMatch(champ) && !connus.Contains(champ))
                    fautes.Add(champ + " : le tableau dit « " + tableau[champ].Replace("`", "") + " » ; l'asset n'a pas ce champ");
            return fautes;
        }

        const string TITRE_DU_BOSS = "## Le boss";
        const string TITRE_DES_REGLAGES_DU_BOSS = "### Les réglages du boss en scène";

        // Une ligne de texte des réglages du boss : son type, son nom à l'écran, le nom et la forme de chaque attaque.
        public static readonly Regex LIGNE_DE_TEXTE_DU_BOSS = new Regex(@"^(type|nomALEcran|attaques\[\d+\]\.(nom|formeDeLaZone))$");

        // Les lignes que le tableau du boss doit avoir : chaque champ chiffré de `ReglagesDuBoss`, chaque champ chiffré de
        // chaque attaque (`attaques[0].rayonDeLaZone`…), et les textes (le type, le nom à l'écran, le nom et la forme de
        // chaque attaque, la forme en minuscules : `disque`, `couloir`). La silhouette, comme celle des ennemis, n'a pas de
        // ligne : ses formes sont dites en phrases.
        public static (List<(string champ, float valeur)> nombres, List<(string champ, string valeur)> textes) LignesDuBoss(ReglagesDuBoss asset)
        {
            var nombres = ChampsChiffres(asset);
            var textes = new List<(string champ, string valeur)> { ("type", asset.type ?? ""), ("nomALEcran", asset.nomALEcran ?? "") };
            var attaques = asset.attaques ?? new AttaqueDuBossEnScene[0];
            for (int i = 0; i < attaques.Length; i++)
            {
                string prefixe = "attaques[" + i + "].";
                textes.Add((prefixe + "nom", attaques[i].nom ?? ""));
                textes.Add((prefixe + "formeDeLaZone", attaques[i].formeDeLaZone.ToString().ToLowerInvariant()));
                foreach (var (champ, valeur) in ChampsChiffres(attaques[i]))
                    nombres.Add((prefixe + champ, valeur));
            }
            return (nombres, textes);
        }

        // Le tableau des réglages du boss en scène dit, ligne par ligne, ce que dit son asset. Une ligne qui manque, qui dit
        // autre chose, ou qui parle d'une attaque ou d'un champ que l'asset n'a pas est une faute. La section « Le boss »
        // porte aussi le tableau du fichier d'essai du cœur : seule la sous-section est lue.
        [Test]
        public void LeTableauDesReglagesDuBossEstEgalALAsset()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DU_BOSS);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DU_BOSS + " »");
            string sousSection = SousSection(section, TITRE_DES_REGLAGES_DU_BOSS);
            Assert.That(sousSection, Is.Not.Null, "la section « Le boss » n'a pas de sous-section « " + TITRE_DES_REGLAGES_DU_BOSS + " »");

            var tableau = Tableau(sousSection);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages du boss en scène » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(TroisEnnemisTests.CHEMIN_DU_BOSS);
            Assert.That(asset, Is.Not.Null, "les réglages du boss ne sont pas à " + TroisEnnemisTests.CHEMIN_DU_BOSS);
            Assert.That(asset.attaques, Is.Not.Null.And.Not.Empty, "le boss n'a aucune attaque : le contrôle ne prouve rien");

            var (nombres, textes) = LignesDuBoss(asset);
            var lignesDeNombres = tableau.Where(l => !LIGNE_DE_TEXTE_DU_BOSS.IsMatch(l.Key)).ToDictionary(l => l.Key, l => l.Value);
            var fautes = Fautes(lignesDeNombres, nombres);
            fautes.AddRange(FautesDesTextes(tableau, textes, LIGNE_DE_TEXTE_DU_BOSS));
            Assert.That(fautes, Is.Empty, "le tableau du boss de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Le même tableau, comparé à un boss dont la frappe a la forme de l'onde, est vu : les attaques ne se confondent pas.
        [Test]
        public void UnTableauDuBossLuPourUneAutreAttaqueEstVu()
        {
            string section = SousSection(Section(File.ReadAllText(CheminDesRegles), TITRE_DU_BOSS), TITRE_DES_REGLAGES_DU_BOSS);
            var tableau = Tableau(section);
            var faux = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(TroisEnnemisTests.CHEMIN_DU_BOSS));
            try
            {
                var attaques = (AttaqueDuBossEnScene[])faux.attaques.Clone();
                string nom = attaques[0].nom;
                attaques[0] = attaques[attaques.Length - 1];
                attaques[0].nom = nom;
                faux.attaques = attaques;
                var (nombres, _) = LignesDuBoss(faux);
                var lignesDeNombres = tableau.Where(l => !LIGNE_DE_TEXTE_DU_BOSS.IsMatch(l.Key)).ToDictionary(l => l.Key, l => l.Value);
                Assert.That(Fautes(lignesDeNombres, nombres), Is.Not.Empty, "une frappe aux chiffres de l'onde passe le tableau : le contrôle ne distingue pas les attaques");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(faux);
            }
        }

        // Aucun champ chiffré de l'asset des réglages de la run n'est à 0 ou négatif (« non réglé »), et les couleurs se
        // voient.
        [Test]
        public void LAssetDesReglagesDeLaRunEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(asset, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            var champs = typeof(ReglagesDeLaRun).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));
            Assert.That(asset.couleurDuCompteur.a, Is.GreaterThan(0f), "le texte du compteur est transparent");
            Assert.That(asset.couleurDesMots.a, Is.GreaterThan(0f), "le texte des mots est transparent");
            Assert.That(asset.couleurDuFondDesMots.a, Is.GreaterThan(0f), "le fond des mots est transparent");
            Assert.That(asset.couleurDuPlateau.a, Is.GreaterThan(0f), "le plateau de l'étal est transparent");
        }

        const string TITRE_DES_LEGENDES = "## Les légendes de l'arène";
        const string ENTETE_DU_PANNEAU = "Le panneau des commandes";

        // Le tableau des légendes de l'arène redit les réglages du panneau des commandes, champ par champ : chaque champ
        // chiffré de `ReglagesDuHeros` rangé sous l'en-tête « Le panneau des commandes » y a sa ligne, aucune ligne ne parle
        // d'un autre champ, et chaque valeur égale celle de l'asset. Le tableau de la section « Le héros » les porte aussi.
        [Test]
        public void LeTableauDesLegendesDeLArenEstEgalALAssetPourLePanneau()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = Section(File.ReadAllText(chemin), TITRE_DES_LEGENDES);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DES_LEGENDES + " »");

            var tableau = Tableau(section);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la section « Les légendes de l'arène » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(asset, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            var champs = ChampsSousLEnTete(asset, ENTETE_DU_PANNEAU);
            Assert.That(champs, Is.Not.Empty, "aucun champ chiffré sous l'en-tête « " + ENTETE_DU_PANNEAU + " » : le contrôle ne prouve rien");

            var fautes = Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau des légendes de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Les champs chiffrés de `asset` rangés sous l'en-tête `[Header(entete)]`, dans l'ordre de la classe : un en-tête
        // vaut jusqu'au suivant.
        public static List<(string champ, float valeur)> ChampsSousLEnTete(object asset, string entete)
        {
            var champs = new List<(string champ, float valeur)>();
            string courant = null;
            foreach (var f in asset.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance).OrderBy(f => f.MetadataToken))
            {
                var enTete = f.GetCustomAttribute<HeaderAttribute>();
                if (enTete != null) courant = enTete.header;
                if (courant == entete && (f.FieldType == typeof(int) || f.FieldType == typeof(float)))
                    champs.Add((f.Name, Convert.ToSingle(f.GetValue(asset))));
            }
            return champs;
        }

        sealed class ReglagesEnTetes
        {
            public int avant = 1;
            [Header("Le premier")] public float a = 2;
            public int b = 3;
            public Color couleur = Color.red;
            [Header("Le second")] public float c = 4;
        }

        [Test]
        public void UnEnTeteDonneSesChampsChiffresEtLuiSeul()
        {
            var champs = ChampsSousLEnTete(new ReglagesEnTetes(), "Le premier");
            Assert.That(champs, Is.EqualTo(new[] { ("a", 2f), ("b", 3f) }), "l'en-tête ne donne pas ses champs, ou donne ceux d'un autre");
            Assert.That(ChampsSousLEnTete(new ReglagesEnTetes(), "Le second"), Is.EqualTo(new[] { ("c", 4f) }));
            Assert.That(ChampsSousLEnTete(new ReglagesEnTetes(), "Aucun"), Is.Empty, "un en-tête inconnu donne des champs");
        }

        // Une petite classe de réglages, où chaque sorte de champ se trouve : des nombres, des tableaux, un Vector2, et
        // ce que la lecture ignore (une couleur, un texte, une référence, un champ statique).
        sealed class ReglagesDEssai
        {
            public int entier = 3;
            public float reel = 0.5f;
            public int[] seuils = { 0, 4, 10, 18 };
            public float[] notes = { 55f, 43.654f };
            public Vector2 decalage = new Vector2(24f, 8f);
            public Color couleur = Color.cyan;
            public string nom = "essai";
            public GameObject reference = null;
            public static int statique = 9;
        }

        // Les lignes qu'un tableau juste dirait de ces champs : une par champ, de la forme « | x | `champ` | valeur |».
        static string TableauDesChamps(IEnumerable<(string champ, float valeur)> champs) =>
            EN_TETE_DU_TABLEAU + string.Concat(champs.Select(c =>
                "| " + c.champ + " | `" + c.champ + "` | " + c.valeur.ToString(CultureInfo.InvariantCulture).Replace('.', ',') + " s |\n"));

        [Test]
        public void UnTableauDeNombresDonneUneEntreeParCase()
        {
            var champs = ChampsChiffres(new ReglagesDEssai());
            Assert.That(champs.Where(c => c.champ.StartsWith("seuils[")).Select(c => (c.champ, c.valeur)),
                Is.EqualTo(new[] { ("seuils[0]", 0f), ("seuils[1]", 4f), ("seuils[2]", 10f), ("seuils[3]", 18f) }));
            Assert.That(champs.Where(c => c.champ.StartsWith("notes[")).Select(c => (c.champ, c.valeur)),
                Is.EqualTo(new[] { ("notes[0]", 55f), ("notes[1]", 43.654f) }));
        }

        [Test]
        public void UnTableauVideNeDonneAucuneEntree()
        {
            var champs = ChampsChiffres(new ReglagesDEssai { seuils = new int[0], notes = new float[0] });
            Assert.That(champs.Where(c => c.champ.StartsWith("seuils") || c.champ.StartsWith("notes")), Is.Empty);
            Assert.That(champs, Is.Not.Empty, "les autres champs sont lus");
            Assert.That(ChampsChiffres(new ReglagesDEssai { seuils = null, notes = null }).Where(c => c.champ.Contains("[")), Is.Empty);
        }

        [Test]
        public void UnVector2DonneXEtY()
        {
            var champs = ChampsChiffres(new ReglagesDEssai());
            Assert.That(champs.Where(c => c.champ.StartsWith("decalage")).Select(c => (c.champ, c.valeur)),
                Is.EqualTo(new[] { ("decalage.x", 24f), ("decalage.y", 8f) }));
        }

        [Test]
        public void LesNombresEntiersEtReelsSontLusTelsQuels()
        {
            var champs = ChampsChiffres(new ReglagesDEssai());
            Assert.That(champs.Single(c => c.champ == "entier").valeur, Is.EqualTo(3f));
            Assert.That(champs.Single(c => c.champ == "reel").valeur, Is.EqualTo(0.5f));
        }

        [Test]
        public void LesCouleursLesTextesLesReferencesEtLesChampsStatiquesSontIgnores()
        {
            var noms = ChampsChiffres(new ReglagesDEssai()).Select(c => c.champ).ToList();
            Assert.That(noms, Is.EquivalentTo(new[]
            {
                "entier", "reel", "seuils[0]", "seuils[1]", "seuils[2]", "seuils[3]", "notes[0]", "notes[1]", "decalage.x", "decalage.y",
            }));
        }

        [Test]
        public void UnTableauJusteDesChampsDEssaiNeDonneAucuneFaute()
        {
            var champs = ChampsChiffres(new ReglagesDEssai());
            Assert.That(Fautes(Tableau(TableauDesChamps(champs)), champs), Is.Empty);
        }

        [Test]
        public void UnTableauQuiOublieUneCaseEstSignale()
        {
            var champs = ChampsChiffres(new ReglagesDEssai());
            var sansCase = champs.Where(c => c.champ != "seuils[2]").ToList();
            var fautes = Fautes(Tableau(TableauDesChamps(sansCase)), champs);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("seuils[2] :"));
        }

        [Test]
        public void UneCaseDeTropDansLeTableauEstSignalee()
        {
            var champs = ChampsChiffres(new ReglagesDEssai());
            var avecUneCaseDeTrop = champs.Append(("seuils[4]", 26f)).ToList();
            var fautes = Fautes(Tableau(TableauDesChamps(avecUneCaseDeTrop)), champs);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("seuils[4] :"));
        }

        [Test]
        public void UnVector2DontUneMoitieDiffereEstSignale()
        {
            var champs = ChampsChiffres(new ReglagesDEssai());
            var autre = champs.Select(c => c.champ == "decalage.y" ? (c.champ, 9f) : (c.champ, c.valeur)).ToList();
            var fautes = Fautes(Tableau(TableauDesChamps(autre)), champs);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("decalage.y :"));
        }

        [TestCase("oui", 1f)]
        [TestCase("non", 0f)]
        [TestCase("oui (réglé)", 1f)]
        [TestCase("non  ", 0f)]
        [TestCase("0,5 m", 0.5f)]
        [TestCase("2 temps", 2f)]
        [TestCase("0 (sans objet)", 0f)]
        public void OuiEtNonSontLus1Et0EtUnNombreResteUnNombre(string texte, float attendu)
        {
            Assert.That(Valeur(texte), Is.EqualTo(attendu).Within(1e-6));
        }

        [TestCase("")]
        [TestCase("ouiii")]
        [TestCase("nonobstant")]
        [TestCase("peut-être")]
        public void UnTexteQuiNEstNiNombreNiOuiNiNonEstRefuse(string texte)
        {
            Assert.Throws<FormatException>(() => Valeur(texte));
        }

        sealed class ReglagesAvecUnBooleen
        {
            public bool sansRecul = true;
            public float distance = 0.5f;
            public static bool statique = true;
        }

        [Test]
        public void UnChampBooleenDonne1SiVraiEt0SiFaux()
        {
            var champs = ChampsChiffres(new ReglagesAvecUnBooleen());
            Assert.That(champs, Is.EqualTo(new[] { ("sansRecul", 1f), ("distance", 0.5f) }), "un champ booléen n'est pas lu, ou le statique l'est");
            Assert.That(ChampsChiffres(new ReglagesAvecUnBooleen { sansRecul = false }).Single(c => c.champ == "sansRecul").valeur, Is.EqualTo(0f));
        }

        [Test]
        public void UnBooleenQuiDitLeContraireDuTableauEstSignale()
        {
            var vrai = ChampsChiffres(new ReglagesAvecUnBooleen());
            const string lignes = "| sans recul | `sansRecul` | non |\n| distance | `distance` | 0,5 m |\n";
            var fautes = Fautes(Tableau(EN_TETE_DU_TABLEAU + lignes), vrai);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("sansRecul :"));

            var faux = ChampsChiffres(new ReglagesAvecUnBooleen { sansRecul = false });
            fautes = Fautes(Tableau(EN_TETE_DU_TABLEAU + lignes.Replace("| non |", "| oui |")), faux);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("sansRecul :"));

            Assert.That(Fautes(Tableau(EN_TETE_DU_TABLEAU + lignes.Replace("| non |", "| oui |")), vrai), Is.Empty, "« oui » n'est pas lu comme vrai");
            Assert.That(Fautes(Tableau(EN_TETE_DU_TABLEAU + lignes), faux), Is.Empty, "« non » n'est pas lu comme faux");
        }

        // Une case de bool changée dans le texte du tableau livré, ou dans l'asset du lourd, est vue : le contrôle lit bien
        // « oui » et « non » de la colonne du type.
        [Test]
        public void UneCaseBooleenneChangeeDansLeTableauDesEnnemisEstVue()
        {
            string section = Section(File.ReadAllText(CheminDesRegles), TITRE_DES_ENNEMIS);
            const string ligne = "| sans recul | `sansRecul` | non | non | oui | non | oui |";
            Assert.That(section, Does.Contain(ligne), "la ligne « sans recul » du tableau des ennemis a changé : le test ne prouve rien");
            var lourd = ChampsChiffres(TroisEnnemisTests.CatalogueLivre().Trouver("lourd"));
            Assert.That(lourd.Single(c => c.champ == "sansRecul").valeur, Is.EqualTo(1f), "le lourd livré a du recul : le test ne prouve rien");

            var fautes = Fautes(Tableau(section.Replace(ligne, "| sans recul | `sansRecul` | non | non | non | non | oui |"), 4), lourd);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("sansRecul :"));

            var reculant = lourd.Select(c => c.champ == "sansRecul" ? (c.champ, 0f) : (c.champ, c.valeur)).ToList();
            fautes = Fautes(Tableau(section, 4), reculant);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("sansRecul :"));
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

        // Une sous-section ne lit que son tableau : ni celui qui la précède, ni celui qui la suit.
        [Test]
        public void UneSousSectionNeDonneQueSonTableau()
        {
            const string texte = "## Le butin\n\n### Le premier\n\n| réglage | champ | valeur |\n|---|---|---|\n| a | `un` | 1 |\n\n" +
                "### Le second\n\n| réglage | champ | valeur |\n|---|---|---|\n| b | `deux` | 2 |\n\n### Le dernier\n\n| c | `trois` | 3 |\n\n## Après\n\n| d | `quatre` | 4 |\n";

            var second = Tableau(SousSection(texte, "### Le second"));
            Assert.That(second.Keys, Is.EquivalentTo(new[] { "deux" }), "la sous-section lit le tableau d'une autre");
            Assert.That(Tableau(SousSection(texte, "### Le premier")).Keys, Is.EquivalentTo(new[] { "un" }));
            Assert.That(Tableau(SousSection(texte, "### Le dernier")).Keys, Is.EquivalentTo(new[] { "trois" }), "la dernière sous-section déborde sur la section suivante");
            Assert.That(SousSection(texte, "### Un titre absent"), Is.Null);
            Assert.That(SousSection("## Le butin\r\n\r\n### Le second\r\ndernière ligne\r\n", "### Le second"), Does.Contain("dernière ligne"));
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

        // Le texte de la sous-section de titre `titre` (« ### … »), titre compris, jusqu'au titre `###` ou `##` suivant
        // ou à la fin ; null si le titre manque. `section` est le texte où la chercher.
        public static string SousSection(string section, string titre)
        {
            var lignes = section.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
            int debut = lignes.FindIndex(l => l.TrimEnd() == titre);
            if (debut < 0) return null;
            int fin = lignes.FindIndex(debut + 1, l => l.StartsWith("## ") || l.StartsWith("### "));
            if (fin < 0) fin = lignes.Count;
            return string.Join("\n", lignes.Skip(debut).Take(fin - debut));
        }

        // Les lignes de tableau de `section` dont la deuxième colonne est un champ entre backticks : champ → texte
        // de la valeur (troisième colonne). Un champ écrit deux fois est refusé : l'une des deux valeurs serait
        // ignorée sans que personne le voie.
        public static Dictionary<string, string> Tableau(string section) => Tableau(section, 2);

        // Le même tableau, la valeur lue dans la colonne de rang `colonne` (0 pour la première) : un tableau à plusieurs
        // colonnes de valeurs en donne une par asset. Une ligne trop courte pour cette colonne n'est pas lue.
        public static Dictionary<string, string> Tableau(string section, int colonne)
        {
            var tableau = new Dictionary<string, string>();
            foreach (var ligne in section.Split('\n'))
            {
                string brute = ligne.Trim();
                if (!brute.StartsWith("|")) continue;
                var colonnes = brute.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (colonnes.Length < 3 || colonnes.Length <= colonne) continue;
                string champ = colonnes[1];
                if (champ.Length < 3 || !champ.StartsWith("`") || !champ.EndsWith("`")) continue;
                champ = champ.Substring(1, champ.Length - 2);
                if (tableau.ContainsKey(champ)) throw new FormatException("le champ `" + champ + "` est écrit deux fois dans le tableau");
                tableau.Add(champ, colonnes[colonne]);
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

        // La valeur écrite dans une case du tableau : « oui » vaut 1 et « non » vaut 0 (le texte entier, ou en tête suivi
        // d'un espace ou d'une parenthèse), sinon le nombre en tête (« 0,08 s » donne 0,08).
        public static float Valeur(string valeur)
        {
            var booleen = BOOLEEN_EN_TETE.Match(valeur);
            if (booleen.Success) return booleen.Groups[1].Value == "oui" ? 1f : 0f;
            return Nombre(valeur);
        }

        // Les champs chiffrés d'un asset, dans l'ordre de la classe : chaque champ public entier ou réel tel quel, chaque
        // champ booléen en 1 (vrai) ou 0 (faux), chaque tableau d'entiers ou de réels case par case (`seuils[0]`,
        // `seuils[1]`, …), chaque `Vector2` en `.x` et `.y`. Un tableau vide ou absent ne donne rien. Les couleurs, les
        // textes, les références et les champs statiques sont ignorés.
        public static List<(string champ, float valeur)> ChampsChiffres(object asset)
        {
            var champs = new List<(string champ, float valeur)>();
            foreach (var f in asset.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                object valeur = f.GetValue(asset);
                if (f.FieldType == typeof(int) || f.FieldType == typeof(float))
                {
                    champs.Add((f.Name, Convert.ToSingle(valeur)));
                }
                else if (f.FieldType == typeof(bool))
                {
                    champs.Add((f.Name, (bool)valeur ? 1f : 0f));
                }
                else if (f.FieldType == typeof(int[]) || f.FieldType == typeof(float[]))
                {
                    if (valeur == null) continue;
                    var cases = (Array)valeur;
                    for (int i = 0; i < cases.Length; i++)
                        champs.Add((f.Name + "[" + i + "]", Convert.ToSingle(cases.GetValue(i))));
                }
                else if (f.FieldType == typeof(Vector2))
                {
                    var v = (Vector2)valeur;
                    champs.Add((f.Name + ".x", v.x));
                    champs.Add((f.Name + ".y", v.y));
                }
            }
            return champs;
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
                    ecrit = Valeur(texte);
                }
                catch (FormatException)
                {
                    fautes.Add(champ + " : le tableau dit « " + texte + " », qui n'est ni un nombre ni « oui » ou « non » ; l'asset dit " + dit);
                    continue;
                }
                if (Mathf.Abs(ecrit - valeur) > TOLERANCE)
                    fautes.Add(champ + " : le tableau dit " + texte + " ; l'asset dit " + dit);
            }
            foreach (var champ in tableau.Keys)
                if (!connus.Contains(champ))
                    fautes.Add(champ + " : le tableau dit " + tableau[champ] + " ; l'asset n'a pas ce champ");
            return fautes;
        }
    }
}
