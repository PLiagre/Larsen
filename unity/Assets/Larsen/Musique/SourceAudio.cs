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

    // Une sortie audio qui dit la taille de ses tampons de mixage, en échantillons : le fil audio peut avoir mixé
    // jusque-là au-delà de ce que l'horloge audio annonce. Une source qui ne le dit pas prend celle de la sortie d'Unity.
    public interface ITamponDeMixage
    {
        int Tampon { get; }
    }

    // La sortie audio d'Unity : `AudioSettings.dspTime` avance d'un tampon de mixage entier à la fois.
    public sealed class SourceAudioDuJeu : ISourceAudio, ITamponDeMixage
    {
        public double TempsDsp => AudioSettings.dspTime;
        public int Frequence => AudioSettings.outputSampleRate;
        public int Tampon => TamponDeLaSortie();

        // La taille des tampons de mixage de la sortie d'Unity, en échantillons.
        public static int TamponDeLaSortie()
        {
            AudioSettings.GetDSPBufferSize(out int longueur, out _);
            return longueur;
        }
    }
}
