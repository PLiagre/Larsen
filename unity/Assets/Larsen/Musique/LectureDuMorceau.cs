using System;
using Larsen.Coeur;

namespace Larsen
{
    // La passerelle entre la sortie audio et l'horloge du cœur, sans scène : le morceau part à l'instant `depart` de
    // l'horloge audio, et les échantillons joués depuis se comptent sur elle seule, à la fréquence de la sortie,
    // arrondis à l'échantillon le plus proche (l'horloge audio est un nombre d'échantillons divisé par la fréquence).
    // Avant le départ, aucun échantillon n'est joué : le compte ne descend jamais sous zéro. La fréquence se lit une
    // fois, au départ : l'horloge du cœur et le clip qu'on entend sont faits à celle-là.
    public sealed class LectureDuMorceau
    {
        readonly ISourceAudio source;

        public double Depart { get; }
        public Horloge Horloge { get; }
        public JugeDuTemps Juge { get; }

        public LectureDuMorceau(ISourceAudio source, CarteDesTemps carte, double depart)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            Depart = depart;
            Horloge = new Horloge(carte, source.Frequence);
            Juge = new JugeDuTemps(Horloge);
        }

        public long EchantillonsJoues
        {
            get
            {
                double joues = Math.Round((source.TempsDsp - Depart) * Horloge.Frequence);
                return joues > 0 ? (long)joues : 0;
            }
        }
    }
}
