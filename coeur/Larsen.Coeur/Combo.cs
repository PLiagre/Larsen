using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Les règles du combo : la chute sur un coup reçu, l'érosion et le combo le plus haut. Aucun chiffre n'a de
    /// valeur ici : ils viennent des réglages du jeu. Une règle hors de son domaine est refusée à la construction,
    /// jamais corrigée en silence. Le combo n'ouvre aucune couche du morceau : l'intensité du combat les pilote.
    /// </summary>
    public sealed class ReglesDuCombo
    {
        /// <summary>Ce qu'un coup reçu retire au combo, au moins 1.</summary>
        public int Chute { get; }

        /// <summary>Les temps sans geste juste qui passent avant que le combo s'érode, au moins 1.</summary>
        public int TempsAvantLErosion { get; }

        /// <summary>Ce que chaque temps retire au combo une fois le délai passé, au moins 1.</summary>
        public int ErosionParTemps { get; }

        /// <summary>Le combo le plus haut, au moins 1 : un geste juste ne le dépasse pas.</summary>
        public int Maximum { get; }

        public ReglesDuCombo(int chute, int tempsAvantLErosion, int erosionParTemps, int maximum)
        {
            if (chute <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(chute), chute, "un coup reçu fait retomber le combo d'au moins 1");
            }
            if (tempsAvantLErosion <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tempsAvantLErosion), tempsAvantLErosion, "l'érosion attend au moins un temps");
            }
            if (erosionParTemps <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(erosionParTemps), erosionParTemps, "l'érosion retire au moins 1 par temps");
            }
            if (maximum < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maximum), maximum, "le combo le plus haut vaut au moins 1 : un geste juste le fait monter");
            }
            Chute = chute;
            TempsAvantLErosion = tempsAvantLErosion;
            ErosionParTemps = erosionParTemps;
            Maximum = maximum;
        }
    }

    /// <summary>
    /// Le combo du joueur. Il monte d'un par geste sur le temps, sans dépasser
    /// <see cref="ReglesDuCombo.Maximum"/> ; un geste hors du temps ne retire ni
    /// n'ajoute rien. Un coup reçu lui retire la chute, sans descendre sous zéro. Quand
    /// <see cref="ReglesDuCombo.TempsAvantLErosion"/> temps sont passés depuis le temps du dernier geste
    /// juste, chaque temps de plus lui retire <see cref="ReglesDuCombo.ErosionParTemps"/>, sans descendre
    /// sous zéro. Le temps se compte en indices de la carte, lus sur l'horloge audio : l'érosion dépend
    /// du temps atteint, jamais du nombre de lectures, donc ni des images ni de l'horloge du système.
    /// </summary>
    public sealed class Combo
    {
        private readonly ReglesDuCombo _regles;
        // Le temps du dernier geste juste, d'où le délai de l'érosion se compte ; -1 avant le premier.
        private long _reference = -1;
        // Les temps déjà érodés depuis la référence : une lecture répétée ou qui recule n'érode pas deux fois.
        private long _erodes;

        public Combo(ReglesDuCombo regles)
        {
            _regles = regles ?? throw new ArgumentNullException(nameof(regles));
        }

        public ReglesDuCombo Regles => _regles;

        public int Valeur { get; private set; }

        /// <summary>
        /// Un geste sur le temps, rapporté au temps <paramref name="temps"/> de la carte et jugé quand le morceau a
        /// atteint le temps <paramref name="tempsAtteint"/>. Le combo monte d'un, jusqu'à son maximum, et le délai de
        /// l'érosion repart de ce temps, même au maximum.
        /// </summary>
        public void GesteJuste(long temps, long tempsAtteint)
        {
            // L'érosion due au temps atteint passe d'abord : le combo après le geste ne dépend que du temps où il est
            // jugé, pas de ce qu'une lecture a déjà érodé ou non.
            Avancer(tempsAtteint);
            if (Valeur < _regles.Maximum)
            {
                Valeur++;
            }
            // Un geste rapporté à un temps plus ancien que la référence ne la recule pas : les temps déjà érodés
            // depuis elle le restent.
            if (temps > _reference)
            {
                _reference = temps;
                _erodes = 0;
            }
        }

        /// <summary>
        /// Un geste jugé quand le morceau a atteint le temps <paramref name="tempsAtteint"/> : sur le temps, il compte
        /// comme un geste juste ; hors du temps, il ne change rien.
        /// </summary>
        public void Noter(GesteJuge geste, long tempsAtteint)
        {
            if (geste.SurLeTemps)
            {
                GesteJuste(geste.Indice, tempsAtteint);
            }
        }

        /// <summary>
        /// Le morceau a changé, et ses temps repartent : le délai de l'érosion repart entier depuis le temps
        /// <paramref name="temps"/> du nouveau morceau, comme après un geste juste, sans que la valeur change. Les temps
        /// de l'ancien morceau ne comptent plus : une lecture du nouveau, même plus petite que l'ancienne référence,
        /// n'érode que ce que le délai doit depuis <paramref name="temps"/>. Sans geste juste encore, rien ne s'érode,
        /// et rien ne change.
        /// </summary>
        public void RepartirDe(long temps)
        {
            if (_reference < 0)
            {
                return;
            }
            _reference = temps;
            _erodes = 0;
        }

        /// <summary>Un coup reçu : le combo retombe de la chute, sans descendre sous zéro. Le délai de l'érosion ne change pas.</summary>
        public void CoupRecu()
        {
            Valeur = Math.Max(0, Valeur - _regles.Chute);
        }

        /// <summary>
        /// Le morceau a atteint le temps <paramref name="tempsEnCours"/> : l'érosion retire ce que les temps
        /// passés au-delà du délai doivent, et rien de plus. Lire deux fois le même temps, ou un temps plus
        /// ancien, ne retire rien.
        /// </summary>
        public void Avancer(long tempsEnCours)
        {
            if (_reference < 0)
            {
                return;
            }
            long dus = tempsEnCours - _reference - _regles.TempsAvantLErosion;
            if (dus <= _erodes)
            {
                return;
            }
            long retire = (dus - _erodes) * _regles.ErosionParTemps;
            _erodes = dus;
            Valeur = retire >= Valeur ? 0 : Valeur - (int)retire;
        }

        /// <summary>
        /// Les temps qui restent, au temps <paramref name="tempsEnCours"/> de la carte lu sur l'horloge audio, avant
        /// que l'érosion retire son premier pas : <see cref="ReglesDuCombo.TempsAvantLErosion"/> juste après un geste
        /// juste, 0 au temps où le délai s'achève et au-delà. Elle rend 0 aussi quand rien ne s'érode, avant le premier
        /// geste juste ou quand le combo est à zéro. Lecture pure : elle ne change ni le combo ni l'érosion déjà
        /// prise, donc la lire, la répéter ou la lire à un temps plus ancien ne change rien à la suite.
        /// </summary>
        public int TempsAvantLErosionRestants(long tempsEnCours)
        {
            if (_reference < 0 || Valeur == 0)
            {
                return 0;
            }
            long restants = _reference + _regles.TempsAvantLErosion - tempsEnCours;
            // Un geste rapporté à un temps pas encore atteint place la référence plus loin que le temps lu : le
            // délai ne dépasse pas sa durée entière.
            return (int)Math.Max(0, Math.Min(restants, _regles.TempsAvantLErosion));
        }
    }
}
