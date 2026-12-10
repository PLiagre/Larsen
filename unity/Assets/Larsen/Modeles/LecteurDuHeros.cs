using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Larsen
{
    // Le lecteur du héros sur son squelette : il pose ce que l'animation du héros (`AnimationDuHeros`) rend, et rien
    // d'autre. Son graphe est en mise à jour manuelle, comme celui de `LecteurDuModele` : il ne lit aucune horloge, et
    // chaque pose est l'évaluation des animations aux instants donnés.
    //   - Un mélangeur à `AnimationDuHeros.PLACES_MAX` places porte le geste en cours et les places figées d'un fondu,
    //     chacune à son instant et à son poids ; une place qui change de geste prend l'animation de ce geste.
    //   - Une couche par-dessus porte le coup reçu, à son poids : l'animation en cours et celle qu'il remplace.
    //   - La racine ne bouge pas : l'animation pose le corps, elle ne le déplace pas.
    //   - `Dispose` détruit le graphe ; un lecteur détruit refuse de poser.
    public sealed class LecteurDuHeros : IDisposable
    {
        readonly Animator animateur;
        readonly IReadOnlyDictionary<string, AnimationClip> animations;
        PlayableGraph graphe;
        AnimationMixerPlayable gestes;
        AnimationMixerPlayable coupsRecus;
        AnimationLayerMixerPlayable couches;
        readonly AnimationClipPlayable[] lectures = new AnimationClipPlayable[AnimationDuHeros.PLACES_MAX];
        readonly AnimationClip[] lues = new AnimationClip[AnimationDuHeros.PLACES_MAX];
        AnimationClipPlayable coupRecu;
        AnimationClipPlayable coupRecuRemplace;
        bool detruit;

        public LecteurDuHeros(Animator animateur, IReadOnlyDictionary<string, AnimationClip> animations)
        {
            if (animateur == null) throw new ArgumentNullException(nameof(animateur));
            this.animateur = animateur;
            this.animations = animations ?? throw new ArgumentNullException(nameof(animations));
            animateur.applyRootMotion = false;
            animateur.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            graphe = PlayableGraph.Create("Lecteur du héros " + animateur.name);
            graphe.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            gestes = AnimationMixerPlayable.Create(graphe, AnimationDuHeros.PLACES_MAX);
            coupsRecus = AnimationMixerPlayable.Create(graphe, 2);
            couches = AnimationLayerMixerPlayable.Create(graphe, 2);
            graphe.Connect(gestes, 0, couches, 0);
            graphe.Connect(coupsRecus, 0, couches, 1);
            couches.SetInputWeight(0, 1);
            couches.SetInputWeight(1, 0);
            if (animations.TryGetValue(AnimationDuHeros.COUP_RECU, out var clip) && clip != null)
            {
                coupRecu = Lecture(clip);
                coupRecuRemplace = Lecture(clip);
                graphe.Connect(coupRecu, 0, coupsRecus, 0);
                graphe.Connect(coupRecuRemplace, 0, coupsRecus, 1);
            }
            var sortie = AnimationPlayableOutput.Create(graphe, "Pose", animateur);
            sortie.SetSourcePlayable(couches);
        }

        public Animator Animateur => animateur;

        AnimationClipPlayable Lecture(AnimationClip clip)
        {
            var lecture = AnimationClipPlayable.Create(graphe, clip);
            lecture.SetApplyFootIK(false);
            lecture.SetApplyPlayableIK(false);
            return lecture;
        }

        // Pose le squelette d'après `animation` : ses places, puis la couche du coup reçu.
        public void Poser(AnimationDuHeros animation)
        {
            if (detruit) throw new ObjectDisposedException(nameof(LecteurDuHeros));
            if (animation == null) throw new ArgumentNullException(nameof(animation));
            var places = animation.Places;
            for (int i = 0; i < AnimationDuHeros.PLACES_MAX; i++)
            {
                if (i >= places.Count || !animations.TryGetValue(places[i].geste, out var clip) || clip == null)
                {
                    gestes.SetInputWeight(i, 0);
                    continue;
                }
                if (lues[i] != clip)
                {
                    if (lectures[i].IsValid())
                    {
                        gestes.DisconnectInput(i);
                        lectures[i].Destroy();
                    }
                    lectures[i] = Lecture(clip);
                    graphe.Connect(lectures[i], 0, gestes, i);
                    lues[i] = clip;
                }
                lectures[i].SetTime(places[i].instant);
                gestes.SetInputWeight(i, places[i].poids);
            }

            float poids = coupRecu.IsValid() ? animation.PoidsDuCoupRecu : 0;
            couches.SetInputWeight(1, poids);
            if (poids > 0)
            {
                float remplace = animation.PartDuCoupRecuRemplace;
                coupRecu.SetTime(animation.InstantDuCoupRecu);
                coupRecuRemplace.SetTime(animation.InstantDuCoupRecuRemplace);
                coupsRecus.SetInputWeight(0, 1 - remplace);
                coupsRecus.SetInputWeight(1, remplace);
            }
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
