using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Larsen
{
    // Remplit `Modeles/CorpsDeLaVeilleuse.asset` depuis le dossier de Modeles/ que nomme `ReglagesDesModeles.veilleuse` : son
    // nom, son corps `<nom>.fbx`, son repos `<nom>@repos.fbx` et son calage `calage.txt`. L'asset n'est jamais écrit à la
    // main, et il n'est réécrit que s'il diffère de ce que le dossier donne.
    //   - Avant chaque build : un corps de la veilleuse fautif (un repos ou un calage qui manque, un calage faux, un corps
    //     sans squelette humanoïde) fait échouer le build, avec ses fautes.
    //   - Après chaque import, suppression ou déplacement sous Modeles/, à l'image suivante de l'éditeur, hors du jeu.
    //   - Par le menu « Larsen/Remplir le corps de la veilleuse », ou sans écran :
    //     Unity -batchmode -projectPath unity -executeMethod Larsen.CorpsDeLaVeilleuseAuBuild.Commande -logFile <journal>
    //     qui sort 0 si le corps est sans faute, 1 sinon.
    // Changer `veilleuse` change donc son corps dans le build, sans code.
    public static class CorpsDeLaVeilleuseAuBuild
    {
        public const string CHEMIN = ImportDesModeles.DOSSIER + "/CorpsDeLaVeilleuse.asset";

        // Chaque écart entre `corps` et le dossier `nom` : le nom, le corps, le repos et le calage doivent venir de ce
        // dossier, chacun de son fichier. Vide si le corps porte ce dossier.
        public static List<string> Ecarts(CorpsDeLaVeilleuse corps, string nom)
        {
            if (corps == null) return new List<string> { "aucun corps de la veilleuse (" + CHEMIN + ")" };
            var ecarts = new List<string>();
            if (corps.nom != nom) ecarts.Add("le corps de la veilleuse porte « " + corps.nom + " », les réglages des modèles nomment « " + nom + " »");
            Comparer(ecarts, "le corps", corps.corps, CorpsDuHerosAuBuild.CheminDuCorps(nom));
            Comparer(ecarts, "« " + CalageDesGestes.REPOS + " »", corps.repos, CorpsDuHerosAuBuild.CheminDuGeste(nom, CalageDesGestes.REPOS));
            Comparer(ecarts, "le calage", corps.calage, CorpsDuHerosAuBuild.CheminDuCalage(nom));
            return ecarts;
        }

        static void Comparer(List<string> ecarts, string quoi, UnityEngine.Object objet, string attendu)
        {
            string chemin = objet != null ? AssetDatabase.GetAssetPath(objet) : null;
            if (chemin != attendu) ecarts.Add(quoi + " vient de « " + (chemin ?? "rien") + " », il faut « " + attendu + " »");
        }

        // Ce qui empêche le corps de jouer : les réglages qui ne nomment pas le dossier, les écarts de l'asset au dossier,
        // puis ses fautes ; vide s'il est bon.
        public static List<string> Fautes(CorpsDeLaVeilleuse corps, ReglagesDesModeles reglages)
        {
            if (reglages == null || string.IsNullOrWhiteSpace(reglages.veilleuse))
                return new List<string> { "les réglages des modèles (" + ControleDesModeles.CHEMIN_DES_REGLAGES + ") ne nomment pas le dossier de la veilleuse" };
            var fautes = Ecarts(corps, reglages.veilleuse);
            if (corps != null) fautes.AddRange(corps.Fautes());
            return fautes;
        }

        // Le code de sortie de la commande : 0 sans faute, 1 sinon.
        public static int CodeDeSortie(ICollection<string> fautes) => fautes == null || fautes.Count == 0 ? 0 : 1;

        // Remplit l'asset depuis le dossier nommé par les réglages, le crée s'il manque, et ne l'enregistre que s'il a
        // changé. Rend ses fautes ; vide s'il est bon.
        public static List<string> Remplir()
        {
            var reglages = ControleDesModeles.Reglages();
            if (reglages == null || string.IsNullOrWhiteSpace(reglages.veilleuse)) return Fautes(null, reglages);
            string nom = reglages.veilleuse;

            var corps = AssetDatabase.LoadAssetAtPath<CorpsDeLaVeilleuse>(CHEMIN);
            bool nouveau = corps == null;
            if (nouveau) corps = ScriptableObject.CreateInstance<CorpsDeLaVeilleuse>();

            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuHerosAuBuild.CheminDuCorps(nom));
            var repos = ControleDesModeles.AnimationDe(CorpsDuHerosAuBuild.CheminDuGeste(nom, CalageDesGestes.REPOS));
            var calage = AssetDatabase.LoadAssetAtPath<TextAsset>(CorpsDuHerosAuBuild.CheminDuCalage(nom));

            bool change = nouveau || corps.nom != nom || corps.corps != modele || corps.repos != repos || corps.calage != calage;
            if (change)
            {
                corps.nom = nom;
                corps.corps = modele;
                corps.repos = repos;
                corps.calage = calage;
                if (nouveau) AssetDatabase.CreateAsset(corps, CHEMIN);
                EditorUtility.SetDirty(corps);
                AssetDatabase.SaveAssetIfDirty(corps);
                Debug.Log("MODELES : le corps de la veilleuse porte maintenant « " + nom + " » (" + CHEMIN + ")");
            }
            return Fautes(corps, reglages);
        }

        [MenuItem("Larsen/Remplir le corps de la veilleuse")]
        static void DepuisLeMenu()
        {
            var fautes = Remplir();
            if (fautes.Count == 0) Debug.Log("MODELES : le corps de la veilleuse est sans faute");
            else Debug.LogError("MODELES : le corps de la veilleuse a des fautes :\n" + string.Join("\n", fautes));
        }

        // La commande sans écran : remplit l'asset, dit ses fautes au journal, sort 0 s'il n'en a pas, 1 sinon.
        public static void Commande()
        {
            var fautes = Remplir();
            foreach (var faute in fautes) Debug.LogError("MODELES : " + faute);
            if (fautes.Count == 0) Debug.Log("MODELES : le corps de la veilleuse est sans faute");
            EditorApplication.Exit(CodeDeSortie(fautes));
        }

        static bool programme;

        // Remplit l'asset à l'image suivante de l'éditeur, une fois, hors du jeu.
        static void Programmer()
        {
            if (programme) return;
            programme = true;
            EditorApplication.delayCall += () =>
            {
                programme = false;
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                var fautes = Remplir();
                if (fautes.Count > 0) Debug.LogWarning("MODELES : le corps de la veilleuse a des fautes :\n" + string.Join("\n", fautes));
            };
        }

        // Un import, une suppression ou un déplacement sous Modeles/ (hors l'asset lui-même) fait remplir l'asset.
        sealed class Suivi : AssetPostprocessor
        {
            static void OnPostprocessAllAssets(string[] importes, string[] supprimes, string[] deplaces, string[] depuis)
            {
                if (importes.Concat(supprimes).Concat(deplaces).Concat(depuis).Any(Touche)) Programmer();
            }

            static bool Touche(string chemin) =>
                chemin != null && chemin != CHEMIN && chemin.Replace('\\', '/').StartsWith(ImportDesModeles.DOSSIER + "/", StringComparison.Ordinal);
        }

        // Avant chaque build : le corps de la veilleuse est rempli, et ses fautes font échouer le build.
        sealed class AvantLeBuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => 0;

            public void OnPreprocessBuild(BuildReport report)
            {
                var fautes = Remplir();
                if (fautes.Count > 0)
                    throw new BuildFailedException("le corps de la veilleuse (" + CHEMIN + ") ne joue pas :\n" + string.Join("\n", fautes));
            }
        }
    }
}
