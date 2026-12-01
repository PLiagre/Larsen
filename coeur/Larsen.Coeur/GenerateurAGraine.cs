using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Le générateur du hasard du jeu : SplitMix64, à graine donnée. Il ne fait que des opérations entières sur
    /// 64 bits sans signe, dont le débordement est défini : la même graine donne la même suite sous dotnet et sous
    /// Unity, sur toute machine. Il ne lit ni l'horloge du système ni le générateur de la plateforme.
    /// </summary>
    public sealed class GenerateurAGraine
    {
        private const ulong Pas = 0x9E3779B97F4A7C15UL;
        private const ulong PremierMelange = 0xBF58476D1CE4E5B9UL;
        private const ulong SecondMelange = 0x94D049BB133111EBUL;

        private ulong _etat;

        public GenerateurAGraine(ulong graine)
        {
            _etat = graine;
        }

        /// <summary>Le nombre suivant de la suite, sur 64 bits.</summary>
        public ulong Suivant()
        {
            unchecked
            {
                _etat += Pas;
                ulong z = _etat;
                z = (z ^ (z >> 30)) * PremierMelange;
                z = (z ^ (z >> 27)) * SecondMelange;
                return z ^ (z >> 31);
            }
        }

        /// <summary>
        /// Un entier dans [0 ; <paramref name="n"/>), chacun aussi probable que les autres. Les nombres sous le
        /// reste de 2^64 par n sont rejetés : ce qui reste se répartit en tranches entières de n, sans biais.
        /// </summary>
        public long Entier(long n)
        {
            if (n < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(n), n, "l'intervalle a au moins un entier");
            }
            ulong taille = (ulong)n;
            // 2^64 mod n, calculé sans dépasser 64 bits : (2^64 − n) mod n.
            ulong rejet = unchecked(0UL - taille) % taille;
            while (true)
            {
                ulong tire = Suivant();
                if (tire >= rejet)
                {
                    return (long)(tire % taille);
                }
            }
        }
    }
}
