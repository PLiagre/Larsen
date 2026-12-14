using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen
{
    // Le corps que le héros du build porte : ce que le dossier de Modeles/ que nomme `ReglagesDesModeles.heros` donne au
    // jeu. Son nom, son corps (`<nom>.fbx`, à squelette humanoïde), une animation par geste d'un héros
    // (`<nom>@<geste>.fbx`), son calage (`calage.txt`) et, si le corps ne tient rien dans sa main droite, l'arme qu'il tient
    // comme une pièce à part (`ArmeTenue`).
    //   - L'asset ne s'écrit pas à la main : l'éditeur le remplit depuis le dossier nommé (`CorpsDuHerosAuBuild`), avant
    //     chaque build et après chaque import qui touche ce dossier ou les réglages. Changer `heros` change donc le corps
    //     du build, sans code.
    //   - Il peut porter en plus les gestes facultatifs d'un héros (`CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS`) : chacun
    //     présent est joué par son coup, et son calage est jugé ; absent, son coup joue `attaque`.
    //   - `Fautes` dit ce qui l'empêche de jouer : un nom vide, un corps absent ou sans squelette humanoïde, chaque geste
    //     exigé sans animation, une animation qui n'est pas un geste d'un héros, un calage absent ou faux pour les durées de
    //     ses animations (`CalageDesGestes`).
    [CreateAssetMenu(menuName = "Larsen/Corps du héros", fileName = "CorpsDuHeros")]
    public sealed class CorpsDuHeros : ScriptableObject
    {
        // Une animation et le geste qu'elle joue.
        [Serializable]
        public struct Geste
        {
            public string geste;
            public AnimationClip animation;
        }

        [Tooltip("le nom du dossier de Modeles/ d'où vient ce corps")]
        public string nom;
        [Tooltip("le corps, <nom>.fbx, avec son squelette humanoïde")]
        public GameObject corps;
        [Tooltip("une animation par geste d'un héros, <nom>@<geste>.fbx")]
        public List<Geste> gestes = new List<Geste>();
        [Tooltip("le calage des gestes, calage.txt")]
        public TextAsset calage;
        [Tooltip("l'arme que le corps tient comme une pièce à part, posée sur l'os de sa main droite ; vide si le corps tient la sienne")]
        public GameObject arme;

        // L'animation du geste `geste` ; nulle s'il n'en a pas.
        public AnimationClip Animation(string geste)
        {
            if (gestes == null) return null;
            foreach (var g in gestes)
                if (g.geste == geste) return g.animation;
            return null;
        }

        // L'animation de chaque geste qui en a une.
        public Dictionary<string, AnimationClip> Animations()
        {
            var animations = new Dictionary<string, AnimationClip>();
            foreach (var g in gestes ?? new List<Geste>())
                if (g.animation != null && !string.IsNullOrEmpty(g.geste)) animations[g.geste] = g.animation;
            return animations;
        }

        // La durée de l'animation de chaque geste qui en a une, en secondes.
        public Dictionary<string, float> Durees() => Animations().ToDictionary(p => p.Key, p => p.Value.length);

        // Le calage lu ; nul sans fichier de calage.
        public CalageDesGestes.Calage Calage => calage != null ? CalageDesGestes.LireLeCalage(calage.text) : null;

        // Les gestes facultatifs que ce corps joue : leur animation est là et le calage dit leur coup.
        public HashSet<string> GestesJouables() => CalageDesGestes.GestesJouables(Calage, Durees());

        // Ce qui empêche ce corps de jouer, une ligne par faute ; vide s'il est bon.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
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
            foreach (var geste in CalageDesGestes.GESTES_DU_HEROS)
            {
                var animation = Animation(geste);
                if (animation == null) manquants.Add(geste);
                else durees[geste] = animation.length;
            }
            if (manquants.Count > 0) fautes.Add("il manque les gestes du héros : " + string.Join(", ", manquants));
            foreach (var geste in CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS)
            {
                var animation = Animation(geste);
                if (animation != null) durees[geste] = animation.length;
            }
            var enTrop = (gestes ?? new List<Geste>()).Select(g => g.geste)
                .Where(g => !CalageDesGestes.GESTES_DU_HEROS.Contains(g) && !CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS.Contains(g)).ToList();
            if (enTrop.Count > 0) fautes.Add("des animations ne sont pas des gestes d'un héros : " + string.Join(", ", enTrop));
            fautes.AddRange(CalageDesGestes.FautesDuCalage(Calage, durees));
            return fautes;
        }
    }
}
