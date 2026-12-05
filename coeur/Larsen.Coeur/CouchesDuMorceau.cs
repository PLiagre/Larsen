using System;
using System.Collections.Generic;
using System.Linq;

namespace Larsen.Coeur
{
    /// <summary>Un changement du plan des couches : à partir de cet échantillon du morceau, autant de couches s'entendent.</summary>
    public readonly struct ChangementDeCouches : IEquatable<ChangementDeCouches>
    {
        public long Echantillon { get; }

        public int Couches { get; }

        public ChangementDeCouches(long echantillon, int couches)
        {
            Echantillon = echantillon;
            Couches = couches;
        }

        public bool Equals(ChangementDeCouches autre) => Echantillon == autre.Echantillon && Couches == autre.Couches;

        public override bool Equals(object? autre) => autre is ChangementDeCouches c && Equals(c);

        public override int GetHashCode() => HashCode.Combine(Echantillon, Couches);

        public override string ToString() => $"{Couches} couches à l'échantillon {Echantillon}";
    }

    /// <summary>
    /// Le plan des couches du morceau. Les couches sont rangées dans l'ordre où elles s'ouvrent : la
    /// couche c (à partir de 0) s'entend quand plus de c couches sont ouvertes. Une mesure fait
    /// <see cref="TempsParMesure"/> temps de la carte, la première commence au temps 0, et une couche ne
    /// change d'état qu'au premier échantillon d'une mesure : celui dont l'instant atteint le premier temps
    /// de la mesure, sur l'horloge du morceau.
    ///   - Le jeu demande un nombre de couches (<see cref="Vouloir"/>) d'après l'échantillon qu'il lit sur
    ///     l'horloge audio. Le fil audio a peut-être déjà mixé jusqu'à <see cref="Marge"/> échantillons plus
    ///     loin : la demande s'entend au premier début de mesure strictement après ce point, et ce qui a pu
    ///     être mixé n'est jamais réécrit, même si la lecture recule.
    ///   - Une demande plus récente remplace celle qui n'a pas encore pu être mixée.
    ///   - Le fil audio applique le gain de chaque couche à ses tampons (<see cref="Appliquer"/>) : 1 pour une
    ///     couche ouverte, 0 pour une fermée, avec une rampe de <see cref="Rampe"/> échantillons qui part du
    ///     premier échantillon de la mesure, pour que le son n'en claque pas.
    /// Le plan lui-même, ses états et sa lecture sans verrou par le fil audio, est celui de <see cref="PlanALaMesure"/>.
    /// </summary>
    public sealed class CouchesDuMorceau
    {
        private readonly PlanALaMesure _plan;

        public Horloge Horloge => _plan.Horloge;

        public int TempsParMesure => _plan.TempsParMesure;

        public int NombreDeCouches { get; }

        /// <summary>En échantillons : ce que le fil audio a pu mixer au-delà de l'échantillon que le jeu lit.</summary>
        public long Marge => _plan.Marge;

        /// <summary>En échantillons : la durée du passage d'un gain à l'autre ; 0 ou 1 le fait d'un coup.</summary>
        public long Rampe => _plan.Rampe;

        public CouchesDuMorceau(Horloge horloge, int tempsParMesure, int nombreDeCouches, int couchesDeDepart, long marge, long rampe)
        {
            if (horloge == null)
            {
                throw new ArgumentNullException(nameof(horloge));
            }
            if (tempsParMesure <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tempsParMesure), tempsParMesure, "une mesure fait au moins un temps");
            }
            if (nombreDeCouches <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(nombreDeCouches), nombreDeCouches, "le morceau a au moins une couche");
            }
            if (couchesDeDepart < 0 || couchesDeDepart > nombreDeCouches)
            {
                throw new ArgumentOutOfRangeException(nameof(couchesDeDepart), couchesDeDepart, $"entre 0 et {nombreDeCouches} couches");
            }
            NombreDeCouches = nombreDeCouches;
            // La couche c s'entend quand plus de c couches sont ouvertes.
            _plan = new PlanALaMesure(horloge, tempsParMesure, couchesDeDepart, marge, rampe, (couches, couche) => couches > couche);
        }

        /// <summary>Les couches de la dernière demande : celles qui s'entendent, ou qui s'entendront au début de la mesure programmée.</summary>
        public int CouchesVoulues => _plan.Voulue;

        /// <summary>Les changements du plan, dans l'ordre des échantillons, ceux à venir compris.</summary>
        public IReadOnlyList<ChangementDeCouches> Changements => _plan.Changements().Select(c => new ChangementDeCouches(c.Echantillon, c.Valeur)).ToList();

        /// <summary>
        /// Le premier échantillon de la mesure <paramref name="mesure"/> : le premier dont l'instant atteint son
        /// premier temps, comme l'horloge le compte. -1 quand la carte n'a pas ce temps.
        /// </summary>
        public long PremierEchantillonDeLaMesure(long mesure) => _plan.PremierEchantillonDeLaMesure(mesure);

        /// <summary>
        /// La mesure où une demande faite en lisant <paramref name="echantillonLu"/> sur l'horloge audio
        /// s'entendrait : la première qui commence strictement après l'échantillon lu plus la marge, et après ce
        /// que le fil audio a pu mixer d'après les lectures passées. -1 quand la carte n'a plus de mesure. Lecture
        /// pure : elle ne change pas le plan.
        /// </summary>
        public long ProchaineMesure(long echantillonLu) => _plan.ProchaineMesure(echantillonLu);

        /// <summary>
        /// Le jeu, qui lit <paramref name="echantillonLu"/> sur l'horloge audio, demande
        /// <paramref name="couches"/> couches. Rend l'échantillon où elles s'entendront, ou -1 si rien n'est
        /// programmé : elles s'entendent déjà, ou la carte n'a plus de mesure.
        /// </summary>
        public long Vouloir(int couches, long echantillonLu)
        {
            if (couches < 0 || couches > NombreDeCouches)
            {
                throw new ArgumentOutOfRangeException(nameof(couches), couches, $"entre 0 et {NombreDeCouches} couches");
            }
            return _plan.Vouloir(couches, echantillonLu);
        }

        /// <summary>Les couches qui s'entendent à l'échantillon <paramref name="echantillon"/> du morceau.</summary>
        public int CouchesEntendues(long echantillon) => _plan.ValeurA(echantillon);

        /// <summary>Le gain de la couche <paramref name="couche"/> à l'échantillon <paramref name="echantillon"/>, rampe comprise.</summary>
        public float Gain(int couche, long echantillon)
        {
            VerifierLaCouche(couche);
            return _plan.Gain(couche, echantillon);
        }

        /// <summary>
        /// Applique le gain de la couche <paramref name="couche"/> au tampon <paramref name="donnees"/> : des
        /// trames de <paramref name="canaux"/> canaux entrelacés, dont la première joue l'échantillon
        /// <paramref name="premierEchantillon"/> du morceau, négatif avant son départ. Chaque canal d'une trame
        /// est multiplié par le même gain.
        /// </summary>
        public void Appliquer(float[] donnees, int canaux, long premierEchantillon, int couche)
        {
            PlanALaMesure.VerifierLeTampon(donnees, canaux);
            VerifierLaCouche(couche);
            _plan.Appliquer(donnees, canaux, premierEchantillon, couche);
        }

        private void VerifierLaCouche(int couche)
        {
            if (couche < 0 || couche >= NombreDeCouches)
            {
                throw new ArgumentOutOfRangeException(nameof(couche), couche, $"le morceau a {NombreDeCouches} couches, de 0 à {NombreDeCouches - 1}");
            }
        }
    }
}
