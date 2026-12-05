using System;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Larsen
{
    // Le lecteur d'une animation sur un modèle : on lui donne l'instant, il pose le squelette. Il ne lit aucune horloge,
    // et rien ne le fait avancer seul : son graphe est en mise à jour manuelle, et chaque pose est l'évaluation de
    // l'animation à l'instant donné. Le même instant donne donc la même pose, quelle que soit la cadence de celui qui
    // le mène.
    //   - Une boucle se lit modulo sa durée, un instant négatif compris ; une animation qui ne boucle pas s'arrête à sa
    //     première et à sa dernière image.
    //   - La racine ne bouge pas : l'animation pose le corps, elle ne le déplace pas.
    //   - `Dispose` détruit le graphe ; un lecteur détruit refuse de poser.
    public sealed class LecteurDuModele : IDisposable
    {
        readonly Animator animateur;
        readonly bool enBoucle;
        PlayableGraph graphe;
        AnimationClipPlayable lecture;
        bool detruit;

        public LecteurDuModele(Animator animateur, AnimationClip clip, bool enBoucle)
        {
            if (animateur == null) throw new ArgumentNullException(nameof(animateur));
            if (clip == null) throw new ArgumentNullException(nameof(clip));
            this.animateur = animateur;
            this.enBoucle = enBoucle;
            Clip = clip;
            animateur.applyRootMotion = false;
            animateur.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graphe = PlayableGraph.Create("Lecteur de " + animateur.name);
            graphe.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            lecture = AnimationClipPlayable.Create(graphe, clip);
            lecture.SetApplyFootIK(false);
            var sortie = AnimationPlayableOutput.Create(graphe, "Pose", animateur);
            sortie.SetSourcePlayable(lecture);
        }

        public AnimationClip Clip { get; }
        public bool EnBoucle => enBoucle;
        // La durée de l'animation, en secondes.
        public double Duree => Clip.length;

        // L'instant de l'animation que `instant` désigne : modulo la durée pour une boucle, borné sinon.
        public double InstantDansLAnimation(double instant)
        {
            double duree = Duree;
            if (duree <= 0) return 0;
            if (!enBoucle) return Math.Max(0, Math.Min(duree, instant));
            double reste = instant % duree;
            return reste < 0 ? reste + duree : reste;
        }

        // Pose le squelette à `instant`, en secondes depuis le début de l'animation.
        public void Poser(double instant)
        {
            if (detruit) throw new ObjectDisposedException(nameof(LecteurDuModele));
            lecture.SetTime(InstantDansLAnimation(instant));
            graphe.Evaluate(0f);
        }

        public void Dispose()
        {
            if (detruit) return;
            detruit = true;
            if (graphe.IsValid()) graphe.Destroy();
        }
    }
}
