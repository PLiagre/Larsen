using UnityEngine;

namespace Larsen
{
    // Ce que le jeu lit de la sortie audio : l'horloge du mixeur, en secondes (les échantillons déjà mixés divisés
    // par la fréquence), et la fréquence de sortie, en échantillons par seconde. Le temps du morceau ne se lit que
    // là : jamais sur les images ni sur l'horloge du système. Un test lui substitue une horloge audio simulée.
    public interface ISourceAudio
    {
        double TempsDsp { get; }
        int Frequence { get; }
    }

    // La sortie audio d'Unity : `AudioSettings.dspTime` avance d'un tampon de mixage entier à la fois.
    public sealed class SourceAudioDuJeu : ISourceAudio
    {
        public double TempsDsp => AudioSettings.dspTime;
        public int Frequence => AudioSettings.outputSampleRate;
    }
}
