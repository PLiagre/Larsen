using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Larsen
{
    // Remplit `Modeles/CorpsDesEnnemis.asset` depuis les dossiers de Modeles/ que nomme `ReglagesDesModeles.ennemis`, un
    // corps par type : le nom du dossier, son corps `<nom>.fbx`, l'animation de chaque geste d'un ennemi `<nom>@<geste>.fbx`,
    // son calage `calage.txt`, et la pièce que son type tient quand le corps ne tient rien dans sa main droite
    // (`ControleDesModeles.ArmeAPoserDUnEnnemi`). L'asset n'est jamais écrit à la main, et il n'est réécrit que s'il diffère de ce que les
    // dossiers donnent.
    //   - Avant chaque build : un corps d'ennemi fautif (un geste ou un calage qui manque, un calage faux, un corps sans
    //     squelette humanoïde), ou des réglages des modèles fautifs (une part d'éclaircissement hors de ses bornes, un ton
    //     d'éclaircissement de la famille du danger), fait échouer le build, avec ses fautes.
    //   - Après chaque import, suppression ou déplacement sous Modeles/, à l'image suivante de l'éditeur, hors du jeu.
    //   - Par le menu « Larsen/Remplir les corps des ennemis », ou sans écran :
    //     Unity -batchmode -projectPath unity -executeMethod Larsen.CorpsDesEnnemisAuBuild.Commande -logFile <journal>
    //     qui sort 0 si les corps sont sans faute, 1 sinon.
    // Changer le dossier d'un type change donc le corps de ce type dans le build, sans code.
    public static class CorpsDesEnnemisAuBuild
    {
        public const string CHEMIN = ImportDesModeles.DOSSIER + "/CorpsDesEnnemis.asset";

        // Le corps d'un type tel que son dossier `nom` le donne, lu dans la base d'assets, avec la pièce que les réglages des
        // modèles livrés font tenir à ce type (`ControleDesModeles.ArmeAPoserDUnEnnemi`).
        public static CorpsDesEnnemis.CorpsDUnType Lire(string type, string nom)
        {
            var corps = new CorpsDesEnnemis.CorpsDUnType
            {
                type = type,
                nom = nom,
                corps = AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuHerosAuBuild.CheminDuCorps(nom)),
                calage = AssetDatabase.LoadAssetAtPath<TextAsset>(CorpsDuHerosAuBuild.CheminDuCalage(nom)),
            };
            corps.arme = ControleDesModeles.ArmeAPoserDUnEnnemi(corps.corps, ControleDesModeles.Reglages()?.DuType(type));
            foreach (var geste in CalageDesGestes.GESTES_D_UN_ENNEMI)
            {
                var animation = ControleDesModeles.AnimationDe(CorpsDuHerosAuBuild.CheminDuGeste(nom, geste));
                if (animation != null) corps.gestes.Add(new CorpsDuHeros.Geste { geste = geste, animation = animation });
            }
            return corps;
        }

        // Les corps que les réglages nomment, dans leur ordre ; un type sans dossier nommé n'en a pas.
        public static List<CorpsDesEnnemis.CorpsDUnType> Construire(ReglagesDesModeles reglages)
        {
            var corps = new List<CorpsDesEnnemis.CorpsDUnType>();
            foreach (var e in reglages?.ennemis ?? new List<ReglagesDesModeles.DossierDUnType>())
                if (e != null && !string.IsNullOrWhiteSpace(e.type) && !string.IsNullOrWhiteSpace(e.dossier))
                    corps.Add(Lire(e.type, e.dossier));
            return corps;
        }

        // Chaque écart entre l'asset et les dossiers que les réglages nomment : un type en trop ou qui manque, et pour
        // chacun le nom, le corps, l'animation de chaque geste et le calage, chacun venu de son fichier. Vide si l'asset
        // porte ces dossiers.
        public static List<string> Ecarts(CorpsDesEnnemis corps, ReglagesDesModeles reglages)
        {
            if (corps == null) return new List<string> { "aucun corps des ennemis (" + CHEMIN + ")" };
            var ecarts = new List<string>();
            var nommes = (reglages?.ennemis ?? new List<ReglagesDesModeles.DossierDUnType>()).Where(e => e != null && !string.IsNullOrWhiteSpace(e.type)).ToList();
            foreach (var t in corps.types ?? new List<CorpsDesEnnemis.CorpsDUnType>())
                if (t != null && nommes.All(e => e.type != t.type)) ecarts.Add(t.type + " : les réglages des modèles ne nomment pas ce type");
            foreach (var e in nommes)
            {
                var t = corps.Trouver(e.type);
                if (t == null)
                {
                    ecarts.Add(e.type + " : aucun corps, les réglages des modèles nomment « " + e.dossier + " »");
                    continue;
                }
                if (t.nom != e.dossier) ecarts.Add(e.type + " : le corps porte « " + t.nom + " », les réglages des modèles nomment « " + e.dossier + " »");
                Comparer(ecarts, e.type + " : le corps", t.corps, CorpsDuHerosAuBuild.CheminDuCorps(e.dossier));
                foreach (var geste in CalageDesGestes.GESTES_D_UN_ENNEMI)
                    Comparer(ecarts, e.type + " : « " + geste + " »", t.Animation(geste), CorpsDuHerosAuBuild.CheminDuGeste(e.dossier, geste));
                Comparer(ecarts, e.type + " : le calage", t.calage, CorpsDuHerosAuBuild.CheminDuCalage(e.dossier));
                var arme = ControleDesModeles.ArmeAPoserDUnEnnemi(AssetDatabase.LoadAssetAtPath<GameObject>(CorpsDuHerosAuBuild.CheminDuCorps(e.dossier)), e);
                Comparer(ecarts, e.type + " : l'arme tenue", t.arme, arme != null ? AssetDatabase.GetAssetPath(arme) : null);
            }
            return ecarts;
        }

        static void Comparer(List<string> ecarts, string quoi, UnityEngine.Object objet, string attendu)
        {
            string chemin = objet != null ? AssetDatabase.GetAssetPath(objet) : null;
            if (chemin != attendu) ecarts.Add(quoi + " vient de « " + (chemin ?? "rien") + " », il faut « " + attendu + " »");
        }

        static bool Pareil(CorpsDesEnnemis.CorpsDUnType a, CorpsDesEnnemis.CorpsDUnType b) =>
            a != null && b != null && a.type == b.type && a.nom == b.nom && a.corps == b.corps && a.calage == b.calage && a.arme == b.arme
            && a.gestes != null && a.gestes.Select(g => (g.geste, g.animation)).SequenceEqual(b.gestes.Select(g => (g.geste, g.animation)));

        // Ce qui empêche les corps de jouer : les réglages absents, les écarts de l'asset aux dossiers, ses fautes, la
        // vitesse de chaque geste joué d'un seul tenant (sa portion du clip, jouée en sa durée de jeu, ne va pas au-delà de
        // `vitesseMaximaleDUnGeste`), puis celles des réglages des modèles (leurs chiffres et les tons d'éclaircissement,
        // `ControleDesModeles.FautesDesReglages`) ; vide s'ils sont bons.
        public static List<string> Fautes(CorpsDesEnnemis corps, ReglagesDesModeles reglages)
        {
            if (reglages == null) return new List<string> { "aucun réglage des modèles (" + ControleDesModeles.CHEMIN_DES_REGLAGES + ")" };
            var fautes = Ecarts(corps, reglages);
            if (corps != null)
            {
                fautes.AddRange(corps.Fautes());
                var dureesDeJeu = CalageDesGestes.DureesDeJeuDUnEnnemi(reglages);
                foreach (var t in corps.types ?? new List<CorpsDesEnnemis.CorpsDUnType>())
                {
                    if (t == null || t.Calage == null) continue;
                    fautes.AddRange(CalageDesGestes.FautesDeLaVitesseDUnGeste(t.Calage, t.Durees(), dureesDeJeu, reglages.vitesseMaximaleDUnGeste)
                        .Select(f => t.type + " : " + f));
                }
            }
            fautes.AddRange(ControleDesModeles.FautesDesReglages(reglages).Select(f => "réglages des modèles : " + f));
            return fautes;
        }

        // Le code de sortie de la commande : 0 sans faute, 1 sinon.
        public static int CodeDeSortie(ICollection<string> fautes) => fautes == null || fautes.Count == 0 ? 0 : 1;

        // Remplit l'asset depuis les dossiers nommés par les réglages, le crée s'il manque, et ne l'enregistre que s'il a
        // changé. Rend ses fautes ; vide s'il est bon.
        public static List<string> Remplir()
        {
            var reglages = ControleDesModeles.Reglages();
            if (reglages == null) return Fautes(null, null);

            var corps = AssetDatabase.LoadAssetAtPath<CorpsDesEnnemis>(CHEMIN);
            bool nouveau = corps == null;
            if (nouveau) corps = ScriptableObject.CreateInstance<CorpsDesEnnemis>();

            var attendus = Construire(reglages);
            var actuels = corps.types ?? new List<CorpsDesEnnemis.CorpsDUnType>();
            bool change = nouveau || actuels.Count != attendus.Count || attendus.Where((t, i) => !Pareil(actuels[i], t)).Any();
            if (change)
            {
                corps.types = attendus;
                if (nouveau) AssetDatabase.CreateAsset(corps, CHEMIN);
                EditorUtility.SetDirty(corps);
                AssetDatabase.SaveAssetIfDirty(corps);
                Debug.Log("MODELES : les corps des ennemis portent maintenant « "
                    + string.Join(", ", attendus.Select(t => t.type + " = " + t.nom)) + " » (" + CHEMIN + ")");
            }
            return Fautes(corps, reglages);
        }

        [MenuItem("Larsen/Remplir les corps des ennemis")]
        static void DepuisLeMenu()
        {
            var fautes = Remplir();
            if (fautes.Count == 0) Debug.Log("MODELES : les corps des ennemis sont sans faute");
            else Debug.LogError("MODELES : les corps des ennemis ont des fautes :\n" + string.Join("\n", fautes));
        }

        // La commande sans écran : remplit l'asset, dit ses fautes au journal, sort 0 s'il n'en a pas, 1 sinon.
        public static void Commande()
        {
            var fautes = Remplir();
            foreach (var faute in fautes) Debug.LogError("MODELES : " + faute);
            if (fautes.Count == 0) Debug.Log("MODELES : les corps des ennemis sont sans faute");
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
                if (fautes.Count > 0) Debug.LogWarning("MODELES : les corps des ennemis ont des fautes :\n" + string.Join("\n", fautes));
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

        // Avant chaque build : les corps des ennemis sont remplis, et leurs fautes font échouer le build.
        sealed class AvantLeBuild : IPreprocessBuildWithReport
        {
            public int callbackOrder => 0;

            public void OnPreprocessBuild(BuildReport report)
            {
                var fautes = Remplir();
                if (fautes.Count > 0)
                    throw new BuildFailedException("les corps des ennemis (" + CHEMIN + ") ne jouent pas :\n" + string.Join("\n", fautes));
            }
        }
    }
}
