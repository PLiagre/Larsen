using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// Ce qui fait monter l'intensité du combat : un coup du héros qui touche une cible (chaque cible compte), un coup
    /// ennemi bloqué ou renvoyé, un ennemi qui tombe, un coup que le héros reçoit. Le tempo n'y entre pas : sur le
    /// temps ou hors du temps, un coup compte pareil.
    /// </summary>
    public enum EvenementDuCombat
    {
        CibleTouchee,
        CoupBloque,
        CoupRenvoye,
        EnnemiTombe,
        CoupRecu,
    }

    /// <summary>
    /// Les règles de l'intensité : les seuils qui ouvrent les couches du morceau, le maximum, le gain de chaque événement,
    /// le délai avant la retombée et ce qu'elle retire par temps. Aucun chiffre n'a de valeur ici : ils viennent des
    /// réglages du jeu. Une règle hors de son domaine est refusée à la construction, jamais corrigée en silence.
    /// </summary>
    public sealed class ReglesDeLIntensite
    {
        private readonly int[] _seuils;
        private readonly int[] _gains;

        /// <summary>
        /// L'intensité qu'il faut atteindre pour ouvrir chaque couche, dans l'ordre : le premier vaut 0 (la première
        /// couche joue toujours), et chacun dépasse le précédent.
        /// </summary>
        public IReadOnlyList<int> Seuils => _seuils;

        /// <summary>L'intensité la plus haute, au moins le dernier seuil : aucun événement ne la dépasse.</summary>
        public int Maximum { get; }

        /// <summary>Les temps sans événement qui passent avant que l'intensité retombe, au moins 1.</summary>
        public int TempsAvantLaRetombee { get; }

        /// <summary>Ce que chaque temps retire une fois le délai passé, au moins 1.</summary>
        public int RetombeeParTemps { get; }

        public ReglesDeLIntensite(IReadOnlyList<int> seuils, int maximum, int parCibleTouchee, int parCoupBloque, int parCoupRenvoye,
            int parEnnemiTombe, int parCoupRecu, int tempsAvantLaRetombee, int retombeeParTemps)
        {
            if (seuils == null)
            {
                throw new ArgumentNullException(nameof(seuils));
            }
            if (seuils.Count == 0)
            {
                throw new ArgumentException("aucun seuil : aucune couche ne s'ouvre", nameof(seuils));
            }
            _seuils = new int[seuils.Count];
            for (int i = 0; i < seuils.Count; i++)
            {
                _seuils[i] = seuils[i];
            }
            if (_seuils[0] != 0)
            {
                throw new ArgumentException($"le premier seuil vaut {_seuils[0]} : il vaut 0, la première couche joue toujours", nameof(seuils));
            }
            for (int i = 1; i < _seuils.Length; i++)
            {
                if (_seuils[i] <= _seuils[i - 1])
                {
                    throw new ArgumentException($"le seuil {i} ({_seuils[i]}) ne dépasse pas le précédent ({_seuils[i - 1]}) : les couches s'ouvrent dans l'ordre", nameof(seuils));
                }
            }
            int dernier = _seuils[_seuils.Length - 1];
            if (maximum < dernier)
            {
                throw new ArgumentOutOfRangeException(nameof(maximum), maximum, $"l'intensité la plus haute est sous le dernier seuil ({dernier}) : sa couche ne s'ouvrirait jamais");
            }
            // Dans l'ordre des événements du combat.
            _gains = new[] { parCibleTouchee, parCoupBloque, parCoupRenvoye, parEnnemiTombe, parCoupRecu };
            for (int e = 0; e < _gains.Length; e++)
            {
                if (_gains[e] < 0)
                {
                    throw new ArgumentOutOfRangeException(NomDuGain((EvenementDuCombat)e), _gains[e], $"un {(EvenementDuCombat)e} ne fait jamais baisser l'intensité : son gain est positif ou nul");
                }
            }
            if (tempsAvantLaRetombee <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tempsAvantLaRetombee), tempsAvantLaRetombee, "la retombée attend au moins un temps");
            }
            if (retombeeParTemps <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(retombeeParTemps), retombeeParTemps, "la retombée retire au moins 1 par temps");
            }
            Maximum = maximum;
            TempsAvantLaRetombee = tempsAvantLaRetombee;
            RetombeeParTemps = retombeeParTemps;
        }

        /// <summary>Ce que <paramref name="evenement"/> ajoute à l'intensité, positif ou nul.</summary>
        public int Gain(EvenementDuCombat evenement) => _gains[(int)evenement];

        private static string NomDuGain(EvenementDuCombat evenement) => "par" + evenement;
    }

    /// <summary>
    /// L'intensité du combat, de 0 au maximum. Chaque événement la fait monter de son gain, sans dépasser le maximum.
    /// Quand <see cref="ReglesDeLIntensite.TempsAvantLaRetombee"/> temps sont passés depuis le dernier événement, chaque
    /// temps de plus lui retire <see cref="ReglesDeLIntensite.RetombeeParTemps"/>, sans descendre sous zéro. Le temps se
    /// compte en indices de la carte, lus sur l'horloge audio : la retombée dépend du temps atteint, jamais du nombre de
    /// lectures, donc ni des images ni de l'horloge du système. Les couches ouvertes sont les seuils atteints. La salle
    /// nettoyée la ramène d'un coup à zéro (<see cref="Retomber"/>).
    /// </summary>
    public sealed class Intensite
    {
        private readonly ReglesDeLIntensite _regles;
        // Le temps du dernier événement, d'où le délai de la retombée se compte ; -1 avant le premier.
        private long _reference = -1;
        // Les temps déjà retombés depuis la référence : une lecture répétée ou qui recule ne retire pas deux fois.
        private long _retombes;

        public Intensite(ReglesDeLIntensite regles)
        {
            _regles = regles ?? throw new ArgumentNullException(nameof(regles));
        }

        public ReglesDeLIntensite Regles => _regles;

        public int Valeur { get; private set; }

        /// <summary>
        /// Un événement du combat, tombé quand le morceau a atteint le temps <paramref name="tempsAtteint"/>. La retombée
        /// due à ce temps passe d'abord, puis le gain s'ajoute, jusqu'au maximum ; le délai repart de ce temps. Un
        /// événement rapporté à un temps plus ancien que le dernier ne recule pas le délai.
        /// </summary>
        public void Noter(EvenementDuCombat evenement, long tempsAtteint)
        {
            Avancer(tempsAtteint);
            Valeur = Math.Min(_regles.Maximum, Valeur + _regles.Gain(evenement));
            if (tempsAtteint >= _reference)
            {
                _reference = tempsAtteint;
                _retombes = 0;
            }
        }

        /// <summary>
        /// Le morceau a atteint le temps <paramref name="tempsEnCours"/> : la retombée retire ce que les temps passés
        /// au-delà du délai doivent, et rien de plus. Lire deux fois le même temps, ou un temps plus ancien, ne retire
        /// rien.
        /// </summary>
        public void Avancer(long tempsEnCours)
        {
            if (_reference < 0)
            {
                return;
            }
            long dus = tempsEnCours - _reference - _regles.TempsAvantLaRetombee;
            if (dus <= _retombes)
            {
                return;
            }
            long retire = (dus - _retombes) * _regles.RetombeeParTemps;
            _retombes = dus;
            Valeur = retire >= Valeur ? 0 : Valeur - (int)retire;
        }

        /// <summary>
        /// Le morceau a changé, et ses temps repartent : le délai de la retombée repart entier depuis le temps
        /// <paramref name="temps"/> du nouveau morceau, sans que la valeur change. Sans événement encore, rien ne change.
        /// </summary>
        public void RepartirDe(long temps)
        {
            if (_reference < 0)
            {
                return;
            }
            _reference = temps;
            _retombes = 0;
        }

        /// <summary>
        /// La salle est nettoyée : l'intensité retombe à zéro tout de suite, sans changer les règles. Les lectures
        /// suivantes ne retirent rien de plus ; l'événement suivant la fait remonter de son gain, et le délai de la
        /// retombée repart de son temps.
        /// </summary>
        public void Retomber()
        {
            Valeur = 0;
            _reference = -1;
            _retombes = 0;
        }

        /// <summary>
        /// Les couches ouvertes : le nombre de seuils que l'intensité atteint, au moins 1 (le premier vaut 0), borné aux
        /// <paramref name="nombreDeCouches"/> couches du morceau, au moins 1.
        /// </summary>
        public int CouchesOuvertes(int nombreDeCouches)
        {
            if (nombreDeCouches < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(nombreDeCouches), nombreDeCouches, "le morceau a au moins une couche");
            }
            int atteints = 0;
            while (atteints < _regles.Seuils.Count && _regles.Seuils[atteints] <= Valeur)
            {
                atteints++;
            }
            return Math.Min(atteints, nombreDeCouches);
        }
    }
}
