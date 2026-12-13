using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Le corps que la veilleuse de la halte porte : ce que le dossier de Modeles/ que nomme `ReglagesDesModeles.veilleuse`
    // donne au jeu. Son nom, son corps (`<nom>.fbx`, à squelette humanoïde), son seul geste, le repos (`<nom>@repos.fbx`),
    // et son calage (`calage.txt`).
    //   - L'asset ne s'écrit pas à la main : l'éditeur le remplit depuis le dossier nommé (`CorpsDeLaVeilleuseAuBuild`),
    //     avant chaque build et après chaque import qui touche Modeles/. Changer `veilleuse` change donc son corps dans le
    //     build, sans code : le corps de Meshy remplacera celui d'essai ainsi.
    //   - `Fautes` dit ce qui l'empêche de jouer : un nom vide, un corps absent ou sans squelette humanoïde, un repos absent,
    //     un calage absent ou faux pour la durée de son repos (`CalageDesGestes`, jeu de la veilleuse).
    [CreateAssetMenu(menuName = "Larsen/Corps de la veilleuse", fileName = "CorpsDeLaVeilleuse")]
    public sealed class CorpsDeLaVeilleuse : ScriptableObject
    {
        [Tooltip("le nom du dossier de Modeles/ d'où vient ce corps")]
        public string nom;
        [Tooltip("le corps, <nom>.fbx, avec son squelette humanoïde")]
        public GameObject corps;
        [Tooltip("son seul geste, le repos, <nom>@repos.fbx, qui boucle")]
        public AnimationClip repos;
        [Tooltip("le calage des gestes, calage.txt")]
        public TextAsset calage;

        // L'animation de chaque geste qui en a une : le repos, s'il est là.
        public Dictionary<string, AnimationClip> Animations()
        {
            var animations = new Dictionary<string, AnimationClip>();
            if (repos != null) animations[CalageDesGestes.REPOS] = repos;
            return animations;
        }

        // Le calage lu ; nul sans fichier de calage.
        public CalageDesGestes.Calage Calage => calage != null ? CalageDesGestes.LireLeCalage(calage.text) : null;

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
                    fautes.Add("le corps « " + corps.name + " » n'a pas d'avatar humanoïde valide : son repos ne se joue pas");
            }
            var durees = new Dictionary<string, float>();
            if (repos == null) fautes.Add("il manque les gestes de la veilleuse : " + CalageDesGestes.REPOS);
            else durees[CalageDesGestes.REPOS] = repos.length;
            fautes.AddRange(CalageDesGestes.FautesDuCalage(Calage, durees, CalageDesGestes.VEILLEUSE));
            return fautes;
        }
    }
}
