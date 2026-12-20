using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Larsen
{
    // Remplit `Modeles/CorpsDuHeros.asset` depuis le dossier de Modeles/ que nomme `ReglagesDesModeles.heros` : son nom, son
    // corps `<nom>.fbx`, l'animation de chaque geste d'un héros `<nom>@<geste>.fbx`, son calage `calage.txt`, et l'arme
    // qu'il tient comme une pièce à part quand son corps ne tient rien dans sa main droite (`ControleDesModeles.ArmeAPoser`).
    // L'asset n'est jamais écrit à la main, et il n'est réécrit que s'il diffère de ce que le dossier donne.
    //   - Les gestes facultatifs (`attaque-2`, `attaque-3`, `coup-de-dash`) que le dossier porte n'entrent que sans faute
    //     (`ControleDesModeles.FautesDUnGesteFacultatif`) : un geste facultatif fautif est écarté, dit au journal, et son
    //     coup joue `attaque`. Il ne fait pas échouer le build.
    //   - Avant chaque build : un corps du héros fautif (un geste ou un calage qui manque, un calage faux, une main droite
    //     vide sans pièce, un élan au-delà de son plafond, une arme plus longue que la portée du premier coup) fait échouer
    //     le build, avec ses fautes.
    //   - Après chaque import, suppression ou déplacement sous Modeles/, à l'image suivante de l'éditeur, hors du jeu.
    //   - Par le menu « Larsen/Remplir le corps du héros », ou sans écran :
    //     Unity -batchmode -projectPath unity -executeMethod Larsen.CorpsDuHerosAuBuild.Commande -logFile <journal>
    //     qui sort 0 si le corps est sans faute, 1 sinon.
    // Changer `heros` change donc le corps du build, sans code.
    public static class CorpsDuHerosAuBuild
    {
        public const string CHEMIN = ImportDesModeles.DOSSIER + "/CorpsDuHeros.asset";

        // Le chemin d'asset de chaque fichier du dossier `nom`.
        public static string DossierDe(string nom) => ImportDesModeles.DOSSIER + "/" + nom;
        public static string CheminDuCorps(string nom) => DossierDe(nom) + "/" + nom + ".fbx";
        public static string CheminDuGeste(string nom, string geste) => DossierDe(nom) + "/" + nom + "@" + geste + ".fbx";
        public static string CheminDuCalage(string nom) => DossierDe(nom) + "/" + CalageDesGestes.FICHIER_DE_CALAGE;

        // Le corps que le dossier `nom` donne, sans l'enregistrer : son nom, son corps, ses neuf gestes, chaque geste
        // facultatif sans faute, son calage et l'arme à poser. Chaque geste facultatif écarté s'ajoute à `ecartes`, avec ses
        // fautes. L'appelant détruit le corps rendu.
        public static CorpsDuHeros CorpsDuDossier(string nom, List<string> ecartes = null)
        {
            var corps = ScriptableObject.CreateInstance<CorpsDuHeros>();
            corps.hideFlags = HideFlags.DontSave;
            corps.nom = nom;
            corps.corps = AssetDatabase.LoadAssetAtPath<GameObject>(CheminDuCorps(nom));
            corps.gestes = new List<CorpsDuHeros.Geste>();
            foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
            {
                var animation = ControleDesModeles.AnimationDe(CheminDuGeste(nom, geste));
                if (animation != null) corps.gestes.Add(new CorpsDuHeros.Geste { geste = geste, animation = animation });
            }
            foreach (var paire in ControleDesModeles.FautesDesGestesFacultatifs(DossierDe(nom)))
            {
                if (paire.Value.Count > 0)
                {
                    ecartes?.Add("« " + paire.Key + " » est écarté, le coup qu'il joue garde « " + CalageDesGestes.ATTAQUE + " » : " + string.Join(" ; ", paire.Value));
                    continue;
                }
                corps.gestes.Add(new CorpsDuHeros.Geste { geste = paire.Key, animation = ControleDesModeles.AnimationDe(CheminDuGeste(nom, paire.Key)) });
            }
            corps.calage = AssetDatabase.LoadAssetAtPath<TextAsset>(CheminDuCalage(nom));
            corps.arme = ControleDesModeles.ArmeAPoser(corps.corps);
            return corps;
        }

        // Chaque écart entre `corps` et le dossier `nom` : le nom, le corps, l'animation de chaque geste (les neuf, et chaque
        // geste facultatif sans faute, ni plus ni moins) et le calage doivent venir de ce dossier, chacun de son fichier. Vide
        // si le corps porte ce dossier.
        public static List<string> Ecarts(CorpsDuHeros corps, string nom)
        {
            if (corps == null) return new List<string> { "aucun corps du héros (" + CHEMIN + ")" };
            var attendu = CorpsDuDossier(nom);
            try
            {
                return Ecarts(corps, nom, attendu);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(attendu);
            }
        }

        static List<string> Ecarts(CorpsDuHeros corps, string nom, CorpsDuHeros attendu)
        {
            var ecarts = new List<string>();
            if (corps.nom != nom) ecarts.Add("le corps du héros porte « " + corps.nom + " », les réglages des modèles nomment « " + nom + " »");
            Comparer(ecarts, "le corps", corps.corps, CheminDuCorps(nom));
            foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
                Comparer(ecarts, "« " + geste + " »", corps.Animation(geste), CheminDuGeste(nom, geste));
            foreach (var geste in CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS)
            {
                var voulue = attendu.Animation(geste);
                Comparer(ecarts, "« " + geste + " »", corps.Animation(geste), voulue != null ? AssetDatabase.GetAssetPath(voulue) : null);
            }
            Comparer(ecarts, "le calage", corps.calage, CheminDuCalage(nom));
            Comparer(ecarts, "l'arme tenue", corps.arme, attendu.arme != null ? AssetDatabase.GetAssetPath(attendu.arme) : null);
            return ecarts;
        }

        static void Comparer(List<string> ecarts, string quoi, UnityEngine.Object objet, string attendu)
        {
            string chemin = objet != null ? AssetDatabase.GetAssetPath(objet) : null;
            if (chemin != attendu) ecarts.Add(quoi + " vient de « " + (chemin ?? "rien") + " », il faut « " + (attendu ?? "rien") + " »");
        }

        // Remplit l'asset depuis le dossier nommé par les réglages, le crée s'il manque, et ne l'enregistre que s'il a
        // changé. Chaque geste facultatif écarté est dit au journal. Rend ce qui empêche le corps de jouer : ses écarts au
        // dossier puis ses fautes ; vide s'il est bon.
        public static List<string> Remplir()
        {
            var reglages = ControleDesModeles.Reglages();
            if (reglages == null || string.IsNullOrWhiteSpace(reglages.heros))
                return new List<string> { "les réglages des modèles (" + ControleDesModeles.CHEMIN_DES_REGLAGES + ") ne nomment pas le dossier du héros" };
            string nom = reglages.heros;

            var ecartes = new List<string>();
            var voulu = CorpsDuDossier(nom, ecartes);
            try
            {
                foreach (var ecarte in ecartes) Debug.LogWarning("MODELES : le corps du héros « " + nom + " » : " + ecarte);

                var corps = AssetDatabase.LoadAssetAtPath<CorpsDuHeros>(CHEMIN);
                bool nouveau = corps == null;
                if (nouveau) corps = ScriptableObject.CreateInstance<CorpsDuHeros>();

                bool change = nouveau || corps.nom != voulu.nom || corps.corps != voulu.corps || corps.calage != voulu.calage || corps.arme != voulu.arme
                    || corps.gestes == null || !corps.gestes.Select(g => (g.geste, g.animation)).SequenceEqual(voulu.gestes.Select(g => (g.geste, g.animation)));
                if (change)
                {
                    corps.nom = voulu.nom;
                    corps.corps = voulu.corps;
                    corps.gestes = voulu.gestes.ToList();
                    corps.calage = voulu.calage;
                    corps.arme = voulu.arme;
                    if (nouveau) AssetDatabase.CreateAsset(corps, CHEMIN);
                    EditorUtility.SetDirty(corps);
                    AssetDatabase.SaveAssetIfDirty(corps);
                    Debug.Log("MODELES : le corps du héros porte maintenant « " + nom + " » (" + CHEMIN + ")");
                }

                var fautes = Ecarts(corps, nom, voulu);
                fautes.AddRange(corps.Fautes());
                fautes.AddRange(FautesDuJeu(corps, reglages));
                return fautes;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(voulu);
            }
        }

        // Ce que le corps `corps` a de faux face au jeu, avec les réglages des modèles `modeles` : une main droite vide sans
        // pièce à poser, l'élan d'un coup au-delà de son plafond avec les durées du héros (chaque coup sur le geste que le
        // corps lui fait jouer), un geste joué d'un seul tenant dont la portion du clip, jouée en sa durée de jeu, va
        // au-delà de la vitesse maximale d'un geste, une arme tenue plus longue que la portée du premier coup.
        public static List<string> FautesDuJeu(CorpsDuHeros corps, ReglagesDesModeles modeles)
        {
            var fautes = new List<string>();
            if (corps == null) return fautes;
            fautes.AddRange(ControleDesModeles.FautesDeLaMain(corps.corps, corps.arme));
            var heros = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(ControleDesModeles.CHEMIN_DES_REGLAGES_DU_HEROS);
            if (heros == null)
            {
                fautes.Add("les réglages du héros (" + ControleDesModeles.CHEMIN_DES_REGLAGES_DU_HEROS + ") manquent : l'élan des coups ne se juge pas");
                return fautes;
            }
            var calage = corps.Calage;
            if (calage != null && modeles != null)
            {
                fautes.AddRange(CalageDesGestes.FautesDeLElan(calage, heros, modeles.vitesseMaximaleDeLElan, corps.GestesJouables()));
                fautes.AddRange(CalageDesGestes.FautesDeLaVitesseDUnGeste(calage, corps.Durees(), CalageDesGestes.DureesDeJeuDuHeros(heros, modeles), modeles.vitesseMaximaleDUnGeste));
            }
            fautes.AddRange(ControleDesModeles.FautesDeLaLongueurDeLArme(modeles, heros));
            return fautes;
        }

        [MenuItem("Larsen/Remplir le corps du héros")]
        static void DepuisLeMenu()
        {
            var fautes = Remplir();
            if (fautes.Count == 0) Debug.Log("MODELES : le corps du héros est sans faute");
            else Debug.LogError("MODELES : le corps du héros a des fautes :\n" + string.Join("\n", fautes));
        }

        // La commande sans écran : remplit l'asset, dit ses fautes au journal, sort 0 s'il n'en a pas, 1 sinon.
        public static void Commande()
        {
            var fautes = Remplir();
            foreach (var faute in fautes) Debug.LogError("MODELES : " + faute);
            if (fautes.Count == 0) Debug.Log("MODELES : le corps du héros est sans faute");
            EditorApplication.Exit(fautes.Count == 0 ? 0 : 1);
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
                if (fautes.Count > 0) Debug.LogWarning("MODELES : le corps du héros a des fautes :\n" + string.Join("\n", fautes));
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

        // Avant chaque build : le corps du héros est rempli, et ses fautes font échouer le build.
        sealed class AvantLeBuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => 0;

            public void OnPreprocessBuild(BuildReport report)
            {
                var fautes = Remplir();
                if (fautes.Count > 0)
                    throw new BuildFailedException("le corps du héros (" + CHEMIN + ") ne joue pas :\n" + string.Join("\n", fautes));
            }
        }
    }
}
