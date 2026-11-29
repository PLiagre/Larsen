using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// L'horloge du morceau. Son entrée unique est le nombre d'échantillons déjà joués par la sortie
    /// audio : le temps du jeu se lit là, jamais sur les images ni sur l'horloge du système.
    /// Elle dit le temps en cours, le prochain temps, et l'écart d'un instant au temps le plus proche.
    /// </summary>
    public sealed class Horloge
    {
        public CarteDesTemps Carte { get; }

        /// <summary>La fréquence d'échantillonnage de la sortie audio, en échantillons par seconde.</summary>
        public int Frequence { get; }

        public Horloge(CarteDesTemps carte, int frequence)
        {
            if (frequence <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(frequence), frequence, "une fréquence d'échantillonnage est positive");
            }
            Carte = carte ?? throw new ArgumentNullException(nameof(carte));
            Frequence = frequence;
        }

        /// <summary>
        /// L'instant en secondes après <paramref name="echantillons"/> échantillons joués. La division
        /// d'un entier exact par un autre est arrondie une seule fois : cinq minutes à 48 kHz sont
        /// 300 s tout rond.
        /// </summary>
        public double Instant(long echantillons)
        {
            if (echantillons < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(echantillons), echantillons, "un nombre d'échantillons joués est positif ou nul");
            }
            return (double)echantillons / Frequence;
        }

        /// <summary>L'indice du dernier temps atteint, ou -1 avant le premier. Pile sur un temps, c'est ce temps.</summary>
        public long TempsEnCours(long echantillons) => Carte.DernierTempsAtteint(Instant(echantillons));

        /// <summary>
        /// Le premier temps qui n'est pas encore passé : pile sur un temps, c'est lui, puisqu'il tombe
        /// dans l'échantillon en cours. <see cref="TempsDuMorceau.Aucun"/> après le dernier temps d'une liste.
        /// </summary>
        public TempsDuMorceau ProchainTemps(long echantillons)
        {
            double instant = Instant(echantillons);
            long k = Carte.DernierTempsAtteint(instant);
            if (k >= 0 && Carte.InstantDuTemps(k) == instant)
            {
                return new TempsDuMorceau(k, instant);
            }
            return Temps(k + 1);
        }

        /// <summary>
        /// Le temps le plus proche de l'instant, entre le temps en cours et le suivant ; à égale
        /// distance, le temps en cours. Avant le premier temps, c'est le premier.
        /// </summary>
        public TempsDuMorceau TempsLePlusProche(long echantillons) => TempsLePlusProcheDeLInstant(Instant(echantillons));

        /// <summary>
        /// Le temps le plus proche d'un instant en secondes, qui peut tomber avant le début du morceau :
        /// le jugement d'un geste y cherche le temps de l'instant corrigé du décalage calibré.
        /// À égale distance, le temps passé ; avant le premier temps, le premier.
        /// </summary>
        public TempsDuMorceau TempsLePlusProcheDeLInstant(double instant)
        {
            long k = Carte.DernierTempsAtteint(instant);
            if (k < 0)
            {
                return Temps(0);
            }
            TempsDuMorceau passe = Temps(k);
            TempsDuMorceau suivant = Temps(k + 1);
            if (!suivant.Existe || instant - passe.Instant <= suivant.Instant - instant)
            {
                return passe;
            }
            return suivant;
        }

        /// <summary>
        /// L'écart signé, en millisecondes, entre l'instant et le temps le plus proche : positif quand
        /// l'instant vient après le temps, négatif quand il le précède.
        /// </summary>
        public double EcartAuTempsLePlusProche(long echantillons)
        {
            return (Instant(echantillons) - TempsLePlusProche(echantillons).Instant) * 1000.0;
        }

        private TempsDuMorceau Temps(long indice)
        {
            long nombre = Carte.NombreDeTemps;
            if (nombre >= 0 && indice >= nombre)
            {
                return TempsDuMorceau.Aucun;
            }
            return new TempsDuMorceau(indice, Carte.InstantDuTemps(indice));
        }
    }
}
