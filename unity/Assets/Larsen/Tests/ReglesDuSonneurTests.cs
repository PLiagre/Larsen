using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Garde les trois tableaux du sonneur de docs/REGLES.md : « Les chiffres du sonneur » (section « Le boss »), égal à
    // son fichier de boss lu par le cœur ; « Les réglages du sonneur en scène » (section « Le boss »), égal à l'asset de
    // ses réglages ; « Les réglages du morceau du sonneur » (section « Le morceau du boss »), égal à l'asset de son
    // morceau. Chaque sous-section est lue seule : un même champ y est écrit une fois, mais il l'est aussi dans les
    // tableaux du premier boss. Chaque contrôle a son rouge, joué sur un texte ou sur une copie : le fichier et les
    // assets livrés ne sont jamais changés.
    public class ReglesDuSonneurTests
    {
        const string TITRE_DU_BOSS = "## Le boss";
        const string TITRE_DES_CHIFFRES = "### Les chiffres du sonneur";
        const string TITRE_DES_REGLAGES = "### Les réglages du sonneur en scène";
        const string TITRE_DU_MORCEAU_DU_BOSS = "## Le morceau du boss";
        const string TITRE_DES_REGLAGES_DU_MORCEAU = "### Les réglages du morceau du sonneur";

        static string CheminDesRegles => Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");

        static string Regles()
        {
            string chemin = CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            return File.ReadAllText(chemin);
        }

        // La sous-section de docs/REGLES.md, cherchée dans sa section ; une section ou une sous-section absente échoue.
        static string SousSectionDesRegles(string titreDeLaSection, string titreDeLaSousSection)
        {
            string section = ReglesDuHerosTests.Section(Regles(), titreDeLaSection);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + titreDeLaSection + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, titreDeLaSousSection);
            Assert.That(sousSection, Is.Not.Null, "la section « " + titreDeLaSection + " » n'a pas de sous-section « " + titreDeLaSousSection + " »");
            return sousSection;
        }

        // ------------------------------- les chiffres du fichier

        // Ce que le tableau des chiffres doit dire du plan : clé → valeur, comme texte. L'annonce de chaque attaque
        // (`attaque <nom>`), le renvoi, l'étourdissement, puis pour chaque phase sa vie, son cycle et sa partition (les
        // coups séparés d'une espace, `attaque@temps`).
        public static Dictionary<string, string> ChiffresAttendus(PlanDuBoss plan)
        {
            var attendus = new Dictionary<string, string>();
            foreach (var attaque in plan.Attaques)
                attendus["attaque " + attaque.Nom] = attaque.Annonce.ToString(CultureInfo.InvariantCulture);
            attendus["renvoi"] = plan.Renvoi.ToString(CultureInfo.InvariantCulture);
            attendus["etourdissement"] = plan.Etourdissement.ToString(CultureInfo.InvariantCulture);
            foreach (var phase in plan.Phases)
            {
                attendus[phase.Section + " vie"] = phase.Vie.ToString(CultureInfo.InvariantCulture);
                attendus[phase.Section + " cycle"] = phase.Cycle.ToString(CultureInfo.InvariantCulture);
                attendus[phase.Section + " coups"] = string.Join(" ", phase.Coups);
            }
            return attendus;
        }

        // Ce que le tableau dit de faux sur les chiffres attendus : une faute par clé attendue qui manque ou qui diffère
        // (la partition, backticks ôtés, égale au texte ; tout autre chiffre, le nombre en tête égal à l'entier), et par
        // clé du tableau que le plan n'a pas.
        public static List<string> FautesDesChiffres(Dictionary<string, string> tableau, Dictionary<string, string> attendus)
        {
            var fautes = new List<string>();
            foreach (var attendu in attendus)
            {
                if (!tableau.TryGetValue(attendu.Key, out string dit))
                {
                    fautes.Add(attendu.Key + " : le tableau n'a pas de ligne ; le fichier dit " + attendu.Value);
                    continue;
                }
                if (attendu.Key.EndsWith(" coups", StringComparison.Ordinal))
                {
                    string partition = dit.Replace("`", "");
                    if (partition != attendu.Value)
                        fautes.Add(attendu.Key + " : le tableau dit « " + partition + " » ; le fichier dit « " + attendu.Value + " »");
                    continue;
                }
                float ecrit;
                try
                {
                    ecrit = ReglesDuHerosTests.Nombre(dit);
                }
                catch (FormatException)
                {
                    fautes.Add(attendu.Key + " : le tableau dit « " + dit + " », qui n'est pas un nombre ; le fichier dit " + attendu.Value);
                    continue;
                }
                if (ecrit != int.Parse(attendu.Value, CultureInfo.InvariantCulture))
                    fautes.Add(attendu.Key + " : le tableau dit " + dit + " ; le fichier dit " + attendu.Value);
            }
            foreach (var cle in tableau.Keys)
                if (!attendus.ContainsKey(cle))
                    fautes.Add(cle + " : le tableau dit " + tableau[cle] + " ; le fichier n'a pas cette clé");
            return fautes;
        }

        static string TexteDuFichier()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(SonneurTests.CHEMIN_DU_FICHIER);
            Assert.That(fichier, Is.Not.Null, "le fichier du sonneur n'est pas à " + SonneurTests.CHEMIN_DU_FICHIER);
            return fichier.text;
        }

        [Test]
        public void LeTableauDesChiffresDuSonneurEstSonFichier()
        {
            var plan = PlanDuBoss.Lire(TexteDuFichier());
            var tableau = ReglesDuHerosTests.Tableau(SousSectionDesRegles(TITRE_DU_BOSS, TITRE_DES_CHIFFRES));
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les chiffres du sonneur » : le contrôle ne prouve rien");

            var fautes = FautesDesChiffres(tableau, ChiffresAttendus(plan));
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que le fichier du sonneur :\n" + string.Join("\n", fautes));
        }

        // Le rouge : un fichier dont les vies du couplet et du pont sont échangées ne passe pas le tableau.
        [Test]
        public void UnTableauDesChiffresLuPourUnFichierAuxViesEchangeesEstVu()
        {
            string texte = TexteDuFichier();
            Assert.That(texte, Does.Contain("phase couplet vie 300"), "le fichier n'a pas la vie du couplet attendue : le contrôle ne prouve rien");
            Assert.That(texte, Does.Contain("phase pont vie 250"), "le fichier n'a pas la vie du pont attendue : le contrôle ne prouve rien");
            string echange = texte.Replace("phase couplet vie 300", "phase couplet vie 250").Replace("phase pont vie 250", "phase pont vie 300");

            var tableau = ReglesDuHerosTests.Tableau(SousSectionDesRegles(TITRE_DU_BOSS, TITRE_DES_CHIFFRES));
            var fautes = FautesDesChiffres(tableau, ChiffresAttendus(PlanDuBoss.Lire(echange)));
            Assert.That(fautes, Is.Not.Empty, "le tableau passe pour un fichier aux vies échangées : le contrôle ne distingue pas les vies");
        }

        // ------------------------------- les réglages en scène

        // Le tableau des réglages du sonneur en scène dit, ligne par ligne, ce que dit son asset. Une ligne qui manque, qui
        // dit autre chose, ou qui parle d'une attaque ou d'un champ que l'asset n'a pas est une faute.
        [Test]
        public void LeTableauDesReglagesDuSonneurEstEgalALAsset()
        {
            string sousSection = SousSectionDesRegles(TITRE_DU_BOSS, TITRE_DES_REGLAGES);
            var tableau = ReglesDuHerosTests.Tableau(sousSection);
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages du sonneur en scène » : le contrôle ne prouve rien");

            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du sonneur ne sont pas à " + SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset.attaques, Is.Not.Null.And.Not.Empty, "le sonneur n'a aucune attaque : le contrôle ne prouve rien");

            var (nombres, textes) = ReglesDuHerosTests.LignesDuBoss(asset);
            var lignesDeNombres = tableau.Where(l => !ReglesDuHerosTests.LIGNE_DE_TEXTE_DU_BOSS.IsMatch(l.Key)).ToDictionary(l => l.Key, l => l.Value);
            var fautes = ReglesDuHerosTests.Fautes(lignesDeNombres, nombres);
            fautes.AddRange(ReglesDuHerosTests.FautesDesTextes(tableau, textes, ReglesDuHerosTests.LIGNE_DE_TEXTE_DU_BOSS));
            Assert.That(fautes, Is.Empty, "le tableau du sonneur de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Le rouge : le même tableau, comparé à un sonneur dont le battant a les chiffres du glas, est vu.
        [Test]
        public void UnTableauDuSonneurLuPourUneAutreAttaqueEstVu()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionDesRegles(TITRE_DU_BOSS, TITRE_DES_REGLAGES));
            var faux = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES));
            try
            {
                var attaques = (AttaqueDuBossEnScene[])faux.attaques.Clone();
                string nom = attaques[0].nom;
                attaques[0] = attaques[attaques.Length - 1];
                attaques[0].nom = nom;
                faux.attaques = attaques;
                var (nombres, _) = ReglesDuHerosTests.LignesDuBoss(faux);
                var lignesDeNombres = tableau.Where(l => !ReglesDuHerosTests.LIGNE_DE_TEXTE_DU_BOSS.IsMatch(l.Key)).ToDictionary(l => l.Key, l => l.Value);
                Assert.That(ReglesDuHerosTests.Fautes(lignesDeNombres, nombres), Is.Not.Empty, "un battant aux chiffres du glas passe le tableau : le contrôle ne distingue pas les attaques");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(faux);
            }
        }

        // ------------------------------- le morceau

        // Les lignes que le tableau du morceau doit avoir : chaque champ chiffré de `ReglagesDuMorceauEnSections`, chaque
        // fondamentale de chaque section, et les textes (le nom de chaque section et ses trois motifs de tambour).
        public static (List<(string champ, float valeur)> nombres, List<(string champ, string valeur)> textes) LignesDuMorceau(ReglagesDuMorceauEnSections asset)
        {
            var nombres = ReglesDuHerosTests.ChampsChiffres(asset);
            var textes = new List<(string champ, string valeur)>();
            var sections = asset.sections ?? new ReglagesDuMorceauEnSections.Section[0];
            for (int i = 0; i < sections.Length; i++)
            {
                var s = sections[i];
                Assert.That(s, Is.Not.Null, "la section " + i + " du morceau du sonneur est vide");
                string prefixe = "sections[" + i + "].";
                textes.Add((prefixe + "nom", s.nom ?? ""));
                textes.Add((prefixe + "grosseCaisse", s.grosseCaisse ?? ""));
                textes.Add((prefixe + "caisseClaire", s.caisseClaire ?? ""));
                textes.Add((prefixe + "charleston", s.charleston ?? ""));
                var fondamentales = s.fondamentales ?? new float[0];
                for (int j = 0; j < fondamentales.Length; j++)
                    nombres.Add((prefixe + "fondamentales[" + j + "]", fondamentales[j]));
            }
            return (nombres, textes);
        }

        // Les fautes du tableau face aux lignes d'un morceau : les nombres d'un côté, les textes de l'autre.
        static List<string> FautesDuMorceau(Dictionary<string, string> tableau, ReglagesDuMorceauEnSections asset)
        {
            var (nombres, textes) = LignesDuMorceau(asset);
            var lignesDeNombres = tableau.Where(l => !ReglesDuHerosTests.LIGNE_DE_TEXTE_D_UNE_SECTION.IsMatch(l.Key)).ToDictionary(l => l.Key, l => l.Value);
            var fautes = ReglesDuHerosTests.Fautes(lignesDeNombres, nombres);
            fautes.AddRange(ReglesDuHerosTests.FautesDesTextes(tableau, textes, ReglesDuHerosTests.LIGNE_DE_TEXTE_D_UNE_SECTION));
            return fautes;
        }

        static ReglagesDuMorceauEnSections MorceauLivre()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDuSonneurTests.CHEMIN_DU_MORCEAU);
            Assert.That(asset, Is.Not.Null, "le morceau du sonneur n'est pas à " + MorceauDuSonneurTests.CHEMIN_DU_MORCEAU);
            Assert.That(asset.sections, Is.Not.Null.And.Not.Empty, "le morceau du sonneur n'a aucune section : le contrôle ne prouve rien");
            return asset;
        }

        [Test]
        public void LeTableauDuMorceauDuSonneurEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionDesRegles(TITRE_DU_MORCEAU_DU_BOSS, TITRE_DES_REGLAGES_DU_MORCEAU));
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans la sous-section « Les réglages du morceau du sonneur » : le contrôle ne prouve rien");

            var fautes = FautesDuMorceau(tableau, MorceauLivre());
            Assert.That(fautes, Is.Empty, "le tableau du morceau du sonneur de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Le rouge : le même tableau, comparé à un morceau dont les deux premières sections sont échangées, est vu.
        [Test]
        public void UnTableauDuMorceauLuPourDesSectionsEchangeesEstVu()
        {
            var tableau = ReglesDuHerosTests.Tableau(SousSectionDesRegles(TITRE_DU_MORCEAU_DU_BOSS, TITRE_DES_REGLAGES_DU_MORCEAU));
            var faux = UnityEngine.Object.Instantiate(MorceauLivre());
            try
            {
                Assert.That(faux.sections.Length, Is.GreaterThanOrEqualTo(2), "le morceau n'a pas deux sections : le contrôle ne prouve rien");
                var sections = faux.sections.Select(Copie).ToArray();
                (sections[0], sections[1]) = (Copie(faux.sections[1]), Copie(faux.sections[0]));
                faux.sections = sections;
                Assert.That(FautesDuMorceau(tableau, faux), Is.Not.Empty, "des sections échangées passent le tableau : le contrôle ne distingue pas les sections");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(faux);
            }
        }

        // Une nouvelle instance de la section, aux mêmes champs : l'asset n'est jamais altéré.
        static ReglagesDuMorceauEnSections.Section Copie(ReglagesDuMorceauEnSections.Section s) => new ReglagesDuMorceauEnSections.Section
        {
            nom = s.nom,
            grosseCaisse = s.grosseCaisse,
            caisseClaire = s.caisseClaire,
            charleston = s.charleston,
            fondamentales = (float[])s.fondamentales.Clone(),
        };
    }
}
