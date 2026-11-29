using UnityEngine;

namespace Larsen
{
    // Ce que le morceau fait d'une source qui joue l'une de ses couches : la programmer sur l'horloge audio, en boucle, à
    // l'instant du départ ; l'arrêter ; dire si elle joue, et l'échantillon qu'elle joue dans son clip. Un test lui
    // substitue une sortie simulée.
    public interface ISortieDuMorceau
    {
        void Programmer(AudioClip clip, double depart);
        void Arreter();
        bool Joue { get; }
        long Position { get; }
    }

    // Une source d'Unity : le clip part en boucle à l'instant `depart` de l'horloge audio (`PlayScheduled`), et ne
    // s'arrête que quand on l'arrête.
    public sealed class SortieAudio : ISortieDuMorceau
    {
        readonly AudioSource audio;

        public SortieAudio(AudioSource audio)
        {
            this.audio = audio;
        }

        public void Programmer(AudioClip clip, double depart)
        {
            audio.clip = clip;
            audio.loop = true;
            audio.playOnAwake = false;
            audio.PlayScheduled(depart);
        }

        public void Arreter()
        {
            if (audio != null) audio.Stop();
        }

        public bool Joue => audio != null && audio.isPlaying;
        public long Position => audio != null ? audio.timeSamples : 0;
    }
}
