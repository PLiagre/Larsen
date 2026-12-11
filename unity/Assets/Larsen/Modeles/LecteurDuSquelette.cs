using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Larsen
{
    // Ce qu'une animation sur un squelette rend au lecteur à chaque image : les places à poser (un geste, l'instant de son
    // animation, son poids ; leurs poids font 1), et la couche du coup reçu par-dessus. L'animation du héros
    // (`AnimationDuHeros`) et celle d'un ennemi (`AnimationDeLEnnemi`) la rendent.
    public interface IAnimationDuSquelette
    {
        IReadOnlyList<AnimationDuHeros.Place> Places { get; }
        // La couche du coup reçu : son poids (0 quand il ne joue pas), l'instant de son animation, l'instant figé de celui
        // qu'il remplace et la part de ce dernier dans la couche.
        float PoidsDuCoupRecu { get; }
        double InstantDuCoupRecu { get; }
        double InstantDuCoupRecuRemplace { get; }
        float PartDuCoupRecuRemplace { get; }
    }

    // Le lecteur d'un corps à squelette, celui du héros comme celui d'un ennemi : il pose ce que son animation
    // (`IAnimationDuSquelette`) rend, et rien d'autre. Son graphe est en mise à jour manuelle, comme celui de
    // `LecteurDuModele` : il ne lit aucune horloge, et chaque pose est l'évaluation des animations aux instants donnés.
    //   - Chaque entrée (les places : le geste en cours et les places figées d'un fondu, `AnimationDuHeros.PLACES_MAX` au
    //     plus ; puis le coup reçu par-dessus et celui qu'il remplace) est lue seule, à son instant : la rotation locale de
    //     chaque os humain, et la place du bassin.
    //   - Les entrées se mêlent ensuite à leurs poids, os par os : les rotations en moyenne de quaternions, chacun ramené du
    //     côté de celui de la première entrée (la place la plus ancienne, figée pendant tout le fondu, qui ne change donc
    //     pas de côté en cours de route) ; la place du bassin en moyenne. Le mélangeur d'Unity, qui mêle sans ramener du
    //     même côté, ferait partir de travers le corps d'une animation qui a fait un tour entier sur elle-même.
    //   - La racine ne bouge pas : l'animation pose le corps, elle ne le déplace pas.
    //   - `Dispose` détruit le graphe ; un lecteur détruit refuse de poser.
    public sealed class LecteurDuSquelette : IDisposable
    {
        // Les entrées : les places, puis le coup reçu et celui qu'il remplace.
        const int COUP_RECU = AnimationDuHeros.PLACES_MAX;
        const int COUP_RECU_REMPLACE = AnimationDuHeros.PLACES_MAX + 1;
        const int ENTREES = AnimationDuHeros.PLACES_MAX + 2;

        readonly Animator animateur;
        readonly IReadOnlyDictionary<string, AnimationClip> animations;
        readonly Transform[] os;
        readonly Transform bassin;
        PlayableGraph graphe;
        AnimationMixerPlayable lecture;
        readonly AnimationClipPlayable[] lectures = new AnimationClipPlayable[ENTREES];
        readonly AnimationClip[] lues = new AnimationClip[ENTREES];
        // Le poids de chaque entrée, la rotation de chaque os et la place du bassin qu'elle donne lue seule.
        readonly float[] poids = new float[ENTREES];
        readonly Quaternion[][] rotations = new Quaternion[ENTREES][];
        readonly Vector3[] bassins = new Vector3[ENTREES];
        bool detruit;

        public LecteurDuSquelette(Animator animateur, IReadOnlyDictionary<string, AnimationClip> animations)
        {
            if (animateur == null) throw new ArgumentNullException(nameof(animateur));
            if (!animateur.isHuman) throw new ArgumentException("le corps n'a pas d'avatar humanoïde", nameof(animateur));
            this.animateur = animateur;
            this.animations = animations ?? throw new ArgumentNullException(nameof(animations));
            animateur.applyRootMotion = false;
            animateur.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var liste = new List<Transform>();
            for (var unOs = HumanBodyBones.Hips; unOs < HumanBodyBones.LastBone; unOs++)
            {
                var t = animateur.GetBoneTransform(unOs);
                if (t != null) liste.Add(t);
            }
            os = liste.ToArray();
            bassin = animateur.GetBoneTransform(HumanBodyBones.Hips);
            for (int i = 0; i < ENTREES; i++) rotations[i] = new Quaternion[os.Length];

            graphe = PlayableGraph.Create("Lecteur du squelette " + animateur.name);
            graphe.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            lecture = AnimationMixerPlayable.Create(graphe, ENTREES);
            var sortie = AnimationPlayableOutput.Create(graphe, "Pose", animateur);
            sortie.SetSourcePlayable(lecture);
        }

        public Animator Animateur => animateur;

        // L'entrée `i` joue `clip` à `instant` : une nouvelle lecture si elle jouait une autre animation.
        void Brancher(int i, AnimationClip clip, double instant)
        {
            if (lues[i] != clip)
            {
                if (lectures[i].IsValid())
                {
                    lecture.DisconnectInput(i);
                    lectures[i].Destroy();
                }
                lectures[i] = AnimationClipPlayable.Create(graphe, clip);
                lectures[i].SetApplyFootIK(false);
                lectures[i].SetApplyPlayableIK(false);
                graphe.Connect(lectures[i], 0, lecture, i);
                lues[i] = clip;
            }
            lectures[i].SetTime(instant);
        }

        // Pose le squelette d'après `animation` : ses places, puis le coup reçu par-dessus.
        public void Poser(IAnimationDuSquelette animation)
        {
            if (detruit) throw new ObjectDisposedException(nameof(LecteurDuSquelette));
            if (animation == null) throw new ArgumentNullException(nameof(animation));
            for (int k = 0; k < ENTREES; k++) poids[k] = 0;

            float dessus = animation.PoidsDuCoupRecu;
            if (!(dessus > 0) || !animations.TryGetValue(AnimationDuHeros.COUP_RECU, out var coup) || coup == null)
            {
                dessus = 0;
                coup = null;
            }
            var places = animation.Places;
            for (int i = 0; i < AnimationDuHeros.PLACES_MAX && i < places.Count; i++)
            {
                if (places[i].poids <= 0 || !animations.TryGetValue(places[i].geste, out var clip) || clip == null) continue;
                Brancher(i, clip, places[i].instant);
                poids[i] = places[i].poids * (1 - dessus);
            }
            if (coup != null)
            {
                float remplace = animation.PartDuCoupRecuRemplace;
                Brancher(COUP_RECU, coup, animation.InstantDuCoupRecu);
                Brancher(COUP_RECU_REMPLACE, coup, animation.InstantDuCoupRecuRemplace);
                poids[COUP_RECU] = dessus * (1 - remplace);
                poids[COUP_RECU_REMPLACE] = dessus * remplace;
            }

            // Chaque entrée, lue seule.
            int premiere = -1;
            float total = 0;
            for (int i = 0; i < ENTREES; i++)
            {
                if (poids[i] <= 0) continue;
                if (premiere < 0) premiere = i;
                total += poids[i];
                for (int k = 0; k < ENTREES; k++) lecture.SetInputWeight(k, k == i ? 1 : 0);
                graphe.Evaluate(0f);
                for (int b = 0; b < os.Length; b++) rotations[i][b] = os[b].localRotation;
                bassins[i] = bassin != null ? bassin.localPosition : Vector3.zero;
            }
            if (premiere < 0) return;

            // Les entrées mêlées, os par os.
            for (int b = 0; b < os.Length; b++)
            {
                var reference = rotations[premiere][b];
                var somme = Vector4.zero;
                for (int i = 0; i < ENTREES; i++)
                {
                    if (poids[i] <= 0) continue;
                    var q = rotations[i][b];
                    float signe = Quaternion.Dot(q, reference) < 0 ? -1 : 1;
                    somme += new Vector4(q.x, q.y, q.z, q.w) * (signe * poids[i] / total);
                }
                var o = somme.normalized;
                os[b].localRotation = o.sqrMagnitude > 0 ? new Quaternion(o.x, o.y, o.z, o.w) : reference;
            }
            if (bassin == null) return;
            var place = Vector3.zero;
            for (int i = 0; i < ENTREES; i++)
                if (poids[i] > 0) place += bassins[i] * (poids[i] / total);
            bassin.localPosition = place;
        }

        public void Dispose()
        {
            if (detruit) return;
            detruit = true;
            if (graphe.IsValid()) graphe.Destroy();
        }
    }
}
