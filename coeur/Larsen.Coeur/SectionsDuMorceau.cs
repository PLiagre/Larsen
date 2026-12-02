using System;
using System.Collections.Generic;
using System.Linq;

namespace Larsen.Coeur
{
    /// <summary>Un changement du plan des sections : à partir de cet échantillon du morceau, cette section s'entend.</summary>
    public readonly struct ChangementDeSection : IEquatable<ChangementDeSection>
    {
        public long Echantillon { get; }

        public int Section { get; }

        public ChangementDeSection(long echantillon, int section)
        {
            Echantillon = echantillon;
            Section = section;
        }

        public bool Equals(ChangementDeSection autre) => Echantillon == autre.Echantillon && Section == autre.Section;

        public override bool Equals(object? autre) => autre is ChangementDeSection c && Equals(c);

        public override int GetHashCode() => HashCode.Combine(Echantillon, Section);

        public override string ToString() => $"la section {Section} à l'échantillon {Echantillon}";
    }

    /// <summary>
    /// Le plan des sections d'un morceau en sections : une seule section s'entend à la fois, et elle ne change qu'au
    /// premier échantillon d'une mesure, celui dont l'instant atteint le premier temps de la mesure sur l'horloge du
    /// morceau. Une mesure fait <see cref="TempsParMesure"/> temps de la carte, la première commence au temps 0.
    ///   - Le jeu demande une section (<see cref="Vouloir"/>) d'après l'échantillon qu'il lit sur l'horloge audio. Le fil
    ///     audio a peut-être déjà mixé jusqu'à <see cref="Marge"/> échantillons plus loin : la section s'entend au premier
    ///     début de mesure strictement après ce point, donc au plus une mesure plus la marge après la lecture, et ce qui a
    ///     pu être mixé n'est jamais réécrit, même si la lecture recule.
    ///   - Une demande plus récente remplace celle qui n'a pas encore pu être mixée.
    ///   - Le fil audio applique à chaque source le gain de sa section (<see cref="Appliquer"/>) : 1 pour la section
    ///     entendue, 0 pour les autres, avec une rampe de <see cref="Rampe"/> échantillons qui part du premier échantillon
    ///     de la mesure, pour que le passage ne claque pas. Aucune source ne s'arrête : une section se tait par son gain.
    /// Le plan lui-même, ses états et sa lecture sans verrou par le fil audio, est celui de <see cref="PlanALaMesure"/>.
    /// </summary>
    public sealed class SectionsDuMorceau
    {
        private readonly PlanALaMesure _plan;

        public Horloge Horloge => _plan.Horloge;

        public int TempsParMesure => _plan.TempsParMesure;

        public int NombreDeSections { get; }

        /// <summary>En échantillons : ce que le fil audio a pu mixer au-delà de l'échantillon que le jeu lit.</summary>
        public long Marge => _plan.Marge;

        /// <summary>En échantillons : la durée du passage d'un gain à l'autre ; 0 ou 1 le fait d'un coup.</summary>
        public long Rampe => _plan.Rampe;

        public SectionsDuMorceau(Horloge horloge, int tempsParMesure, int nombreDeSections, int sectionDeDepart, long marge, long rampe)
        {
            if (horloge == null)
            {
                throw new ArgumentNullException(nameof(horloge));
            }
            if (tempsParMesure <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(tempsParMesure), tempsParMesure, "une mesure fait au moins un temps");
            }
            if (nombreDeSections <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(nombreDeSections), nombreDeSections, "le morceau a au moins une section");
            }
            if (sectionDeDepart < 0 || sectionDeDepart >= nombreDeSections)
            {
                throw new ArgumentOutOfRangeException(nameof(sectionDeDepart), sectionDeDepart, $"le morceau a {nombreDeSections} sections, de 0 à {nombreDeSections - 1}");
            }
            NombreDeSections = nombreDeSections;
            // Une source s'entend quand sa section est celle du plan.
            _plan = new PlanALaMesure(horloge, tempsParMesure, sectionDeDepart, marge, rampe, (entendue, section) => entendue == section);
        }

        /// <summary>La section de la dernière demande : celle qui s'entend, ou qui s'entendra au début de la mesure programmée.</summary>
        public int SectionVoulue => _plan.Voulue;

        /// <summary>Les changements du plan, dans l'ordre des échantillons, ceux à venir compris.</summary>
        public IReadOnlyList<ChangementDeSection> Changements => _plan.Changements().Select(c => new ChangementDeSection(c.Echantillon, c.Valeur)).ToList();

        /// <summary>
        /// Le premier échantillon de la mesure <paramref name="mesure"/> : le premier dont l'instant atteint son premier
        /// temps, comme l'horloge le compte. -1 quand la carte n'a pas ce temps.
        /// </summary>
        public long PremierEchantillonDeLaMesure(long mesure) => _plan.PremierEchantillonDeLaMesure(mesure);

        /// <summary>
        /// La mesure où une demande faite en lisant <paramref name="echantillonLu"/> sur l'horloge audio s'entendrait ;
        /// -1 quand la carte n'a plus de mesure. Lecture pure : elle ne change pas le plan.
        /// </summary>
        public long ProchaineMesure(long echantillonLu) => _plan.ProchaineMesure(echantillonLu);

        /// <summary>
        /// Le jeu, qui lit <paramref name="echantillonLu"/> sur l'horloge audio, demande la section
        /// <paramref name="section"/>. Rend l'échantillon où elle s'entendra, ou -1 si rien n'est programmé : elle
        /// s'entend déjà, ou la carte n'a plus de mesure.
        /// </summary>
        public long Vouloir(int section, long echantillonLu)
        {
            VerifierLaSection(section);
            return _plan.Vouloir(section, echantillonLu);
        }

        /// <summary>La section qui s'entend à l'échantillon <paramref name="echantillon"/> du morceau.</summary>
        public int SectionEntendue(long echantillon) => _plan.ValeurA(echantillon);

        /// <summary>Le gain des sources de la section <paramref name="section"/> à l'échantillon <paramref name="echantillon"/>, rampe comprise.</summary>
        public float Gain(int section, long echantillon)
        {
            VerifierLaSection(section);
            return _plan.Gain(section, echantillon);
        }

        /// <summary>
        /// Applique le gain de la section <paramref name="section"/> au tampon <paramref name="donnees"/> : des trames de
        /// <paramref name="canaux"/> canaux entrelacés, dont la première joue l'échantillon
        /// <paramref name="premierEchantillon"/> du morceau, négatif avant son départ. Chaque canal d'une trame est
        /// multiplié par le même gain.
        /// </summary>
        public void Appliquer(float[] donnees, int canaux, long premierEchantillon, int section)
        {
            PlanALaMesure.VerifierLeTampon(donnees, canaux);
            VerifierLaSection(section);
            _plan.Appliquer(donnees, canaux, premierEchantillon, section);
        }

        private void VerifierLaSection(int section)
        {
            if (section < 0 || section >= NombreDeSections)
            {
                throw new ArgumentOutOfRangeException(nameof(section), section, $"le morceau a {NombreDeSections} sections, de 0 à {NombreDeSections - 1}");
            }
        }
    }
}
