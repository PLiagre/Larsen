using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen
{
    // Les corps à squelette que portent les ennemis du build : pour chaque type que nomme `ReglagesDesModeles.ennemis`, ce
    // que son dossier de Modeles/ donne au jeu. Le nom du dossier, son corps (`<nom>.fbx`, à squelette humanoïde), une
    // animation par geste d'un ennemi (`<nom>@<geste>.fbx`), son calage (`calage.txt`), et la pièce que le corps tient dans
    // sa main droite quand il n'y tient rien et que les réglages des modèles nomment une arme pour son type.
    //   - L'asset ne s'écrit pas à la main : l'éditeur le remplit depuis les dossiers nommés (`CorpsDesEnnemisAuBuild`),
    //     avant chaque build et après chaque import qui touche Modeles/. Changer le dossier d'un type change donc son corps
    //     dans le build, sans code.
    //   - Un type absent n'a pas de corps à squelette : il garde son habit et ses poses.
    //   - `Fautes` dit ce qui empêche un corps de jouer : un type ou un nom vide, un corps absent ou sans squelette
    //     humanoïde, chaque geste sans animation, un calage absent ou faux pour les durées de ses animations
    //     (`CalageDesGestes`, jeu de l'ennemi).
    [CreateAssetMenu(menuName = "Larsen/Corps des ennemis", fileName = "CorpsDesEnnemis")]
    public sealed class CorpsDesEnnemis : ScriptableObject
    {
        // Le corps d'un type d'ennemi, venu de son dossier de Modeles/.
        [Serializable]
        public sealed class CorpsDUnType
        {
            [Tooltip("le type d'ennemi du catalogue")]
            public string type;
            [Tooltip("le nom du dossier de Modeles/ d'où vient ce corps")]
            public string nom;
            [Tooltip("le corps, <nom>.fbx, avec son squelette humanoïde")]
            public GameObject corps;
            [Tooltip("une animation par geste d'un ennemi, <nom>@<geste>.fbx")]
            public List<CorpsDuHeros.Geste> gestes = new List<CorpsDuHeros.Geste>();
            [Tooltip("le calage des gestes, calage.txt")]
            public TextAsset calage;
            [Tooltip("la pièce que le corps tient dans sa main droite quand il n'y tient rien, tenue comme les réglages des modèles le disent pour son type ; vide : aucune")]
            public GameObject arme;

            // L'animation du geste `geste` ; nulle s'il n'en a pas.
            public AnimationClip Animation(string geste)
            {
                foreach (var g in gestes ?? new List<CorpsDuHeros.Geste>())
                    if (g.geste == geste) return g.animation;
                return null;
            }

            // L'animation de chaque geste qui en a une.
            public Dictionary<string, AnimationClip> Animations()
            {
                var animations = new Dictionary<string, AnimationClip>();
                foreach (var g in gestes ?? new List<CorpsDuHeros.Geste>())
                    if (g.animation != null && !string.IsNullOrEmpty(g.geste)) animations[g.geste] = g.animation;
                return animations;
            }

            // La durée de l'animation de chaque geste qui en a une, en secondes.
            public Dictionary<string, float> Durees() => Animations().ToDictionary(p => p.Key, p => p.Value.length);

            // Le calage lu ; nul sans fichier de calage.
            public CalageDesGestes.Calage Calage => calage != null ? CalageDesGestes.LireLeCalage(calage.text) : null;

            // Ce qui empêche ce corps de jouer, une ligne par faute ; vide s'il est bon.
            public List<string> Fautes()
            {
                var fautes = new List<string>();
                if (string.IsNullOrWhiteSpace(type)) fautes.Add("un corps sans type d'ennemi");
                if (string.IsNullOrWhiteSpace(nom)) fautes.Add("nom : « " + nom + " », il faut le nom d'un dossier de Modeles/");
                if (corps == null) fautes.Add("aucun corps (" + nom + ".fbx)");
                else
                {
                    var animateur = corps.GetComponent<Animator>();
                    if (animateur == null || animateur.avatar == null || !animateur.avatar.isValid || !animateur.avatar.isHuman)
                        fautes.Add("le corps « " + corps.name + " » n'a pas d'avatar humanoïde valide : ses gestes ne se jouent pas");
                }
                var durees = new Dictionary<string, float>();
                var manquants = new List<string>();
                foreach (var geste in CalageDesGestes.GESTES_D_UN_ENNEMI)
                {
                    var animation = Animation(geste);
                    if (animation == null) manquants.Add(geste);
                    else durees[geste] = animation.length;
                }
                if (manquants.Count > 0) fautes.Add("il manque les gestes de l'ennemi : " + string.Join(", ", manquants));
                var enTrop = (gestes ?? new List<CorpsDuHeros.Geste>()).Select(g => g.geste).Where(g => !CalageDesGestes.GESTES_D_UN_ENNEMI.Contains(g)).ToList();
                if (enTrop.Count > 0) fautes.Add("des animations ne sont pas des gestes d'un ennemi : " + string.Join(", ", enTrop));
                fautes.AddRange(CalageDesGestes.FautesDuCalage(Calage, durees, CalageDesGestes.ENNEMI));
                return fautes;
            }
        }

        [Tooltip("un corps par type d'ennemi qui mène un squelette")]
        public List<CorpsDUnType> types = new List<CorpsDUnType>();

        // Le corps du type `type` ; nul s'il n'en a pas.
        public CorpsDUnType Trouver(string type)
        {
            if (string.IsNullOrEmpty(type)) return null;
            return types?.FirstOrDefault(t => t != null && t.type == type);
        }

        // Ce qui empêche un corps de jouer, chaque faute précédée de son type ; un type porté deux fois est une faute. Vide
        // si tous sont bons.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            var vus = new HashSet<string>();
            foreach (var t in types ?? new List<CorpsDUnType>())
            {
                if (t == null)
                {
                    fautes.Add("un corps vide");
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(t.type) && !vus.Add(t.type)) fautes.Add(t.type + " : le type a deux corps");
                fautes.AddRange(t.Fautes().Select(f => (string.IsNullOrWhiteSpace(t.type) ? "?" : t.type) + " : " + f));
            }
            return fautes;
        }
    }
}
