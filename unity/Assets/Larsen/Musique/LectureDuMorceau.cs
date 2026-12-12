using System;
using Larsen.Coeur;

namespace Larsen
{
    // La passerelle entre la sortie audio et l'horloge du cœur, sans scène : le morceau part à l'instant `Depart` de
    // l'horloge audio, et les échantillons joués depuis se comptent sur elle seule, à la fréquence de la sortie,
    // arrondis à l'échantillon le plus proche (l'horloge audio est un nombre d'échantillons divisé par la fréquence).
    // Avant le départ, aucun échantillon n'est joué : le compte ne descend jamais sous zéro, et le morceau n'a pas
    // commencé. La fréquence se lit une fois, au départ : l'horloge du cœur et le clip qu'on entend sont faits à
    // celle-là.
    // Le départ se recale sur la musique entendue (`Recaler`) : si la source s'est arrêtée pendant que l'horloge
    // audio avançait (une pause du jeu), l'horloge reprend là où la musique reprend. Le clip peut jouer à une autre
    // fréquence que la sortie (un morceau déposé) : sa position se ramène alors à celle de l'horloge.
    public sealed class LectureDuMorceau
    {
        readonly ISourceAudio source;

        public double Depart { get; private set; }
        public Horloge Horloge { get; }
        public JugeDuTemps Juge { get; }

        public LectureDuMorceau(ISourceAudio source, CarteDesTemps carte, double depart)
        {
            this.source = source ?? throw new ArgumentNullException(nameof(source));
            Depart = depart;
            Horloge = new Horloge(carte, source.Frequence);
            Juge = new JugeDuTemps(Horloge);
        }

        // Vrai quand l'horloge audio a atteint le départ : avant, rien ne joue, et aucun geste ne se juge.
        public bool Commence => source.TempsDsp >= Depart;

        public long EchantillonsJoues
        {
            get
            {
                double joues = Math.Round((source.TempsDsp - Depart) * Horloge.Frequence);
                return joues > 0 ? (long)joues : 0;
            }
        }

        // Recale le départ sur la musique entendue. `position` est l'échantillon que la source joue dans sa boucle de
        // `longueur` échantillons. L'écart entre la position que l'horloge annonce et celle-là se ramène dans une
        // demi-boucle de part et d'autre : la boucle fait un nombre entier de temps, et décaler d'une boucle entière ne
        // change aucun temps. Au-delà de `seuil` échantillons, le départ se déplace de l'écart, et l'horloge annonce de
        // nouveau la position entendue. Rend l'écart rattrapé, en échantillons : positif quand l'horloge était en
        // avance sur la musique ; 0 si rien n'a bougé.
        public long Recaler(long position, long longueur, long seuil) => Recaler(position, longueur, Horloge.Frequence, seuil);

        // Le même recalage pour un clip qui joue à `frequenceDuClip` (un morceau déposé garde la fréquence de ses pistes,
        // quelle que soit celle de la sortie) : `position` et `longueur` sont en échantillons du clip. La position que
        // l'horloge annonce se ramène à la fréquence du clip, l'écart s'y mesure dans une demi-boucle de part et d'autre,
        // puis se ramène à la fréquence de l'horloge, arrondi à l'échantillon : c'est lui que le seuil juge et que le
        // départ rattrape.
        public long Recaler(long position, long longueur, int frequenceDuClip, long seuil)
        {
            if (!Commence || longueur <= 0 || frequenceDuClip <= 0) return 0;
            double annoncee = (double)EchantillonsJoues * frequenceDuClip / Horloge.Frequence;
            double ecartDuClip = (annoncee - position) % longueur;
            if (ecartDuClip > longueur - ecartDuClip) ecartDuClip -= longueur;
            else if (-ecartDuClip >= longueur + ecartDuClip) ecartDuClip += longueur;
            long ecart = (long)Math.Round(ecartDuClip * Horloge.Frequence / frequenceDuClip);
            if (Math.Abs(ecart) <= seuil) return 0;
            Depart += (double)ecart / Horloge.Frequence;
            return ecart;
        }
    }
}
