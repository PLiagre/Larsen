using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les fichiers complets, gardés hors du build : le fichier de run à deux lieux (la fonderie, puis les Orgues et le
    // sonneur) et le fichier d'objets à genres (l'estoc, la masse). La scène joue les fichiers du jeu ; les groupes qui
    // montrent le code gelé (« lieux », « orgues », « sonneur », « armes ») les reprennent au début de leur premier scénario,
    // hors d'une run, par les mêmes chemins que le jeu : l'équipement relit le butin, et la run se relit sur les deux.
    static class FichiersComplets
    {
        internal const string CHEMIN_DE_LA_RUN = "Assets/Larsen/Run/RunDesDeuxLieux.txt";
        internal const string CHEMIN_DES_OBJETS = "Assets/Larsen/Butin/ObjetsAGenres.txt";

        // Fait relire à l'équipement et à la run de la scène les fichiers complets. Échoue si l'un manque, si la run est
        // partie, ou si l'un est refusé.
        internal static void Reprendre()
        {
            var run = Retrouver<ControleDeLaRun>();
            var equipement = run.equipement;
            if (equipement == null) throw new InvalidOperationException("la run de la scène n'a pas d'équipement");
            var objets = Charger(CHEMIN_DES_OBJETS);
            var fichierDeRun = Charger(CHEMIN_DE_LA_RUN);
            if (run.Partie) throw new InvalidOperationException("la run est partie : les fichiers complets se reprennent avant toute entrée");
            if (!equipement.UtiliserLeFichierDObjets(objets)) throw new InvalidOperationException("l'équipement ne reprend pas le fichier d'objets à genres : " + equipement.Refus);
            if (!run.UtiliserLeFichierDeRun(fichierDeRun)) throw new InvalidOperationException("la run ne reprend pas le fichier de run complet : " + run.Refus);
            if (run.Plan.Lieux.Count < 2) throw new InvalidOperationException("le fichier de run repris n'a pas deux lieux");
            if (equipement.Butin.Genres.Count == 0) throw new InvalidOperationException("le fichier d'objets repris n'a pas de genre");
        }

        static TextAsset Charger(string chemin)
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(chemin);
            if (fichier == null) throw new InvalidOperationException("le fichier complet n'est pas à " + chemin);
            return fichier;
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
