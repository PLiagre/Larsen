using System;
using System.Collections.Generic;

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
    /// Le jeu demande depuis un seul fil ; le fil audio lit le plan sans verrou : un état ne change plus une
    /// fois fait, et le plan se remplace d'un seul coup.
    /// Les états ne sont jamais élagués : un de plus par changement, au plus un par mesure, soit quelques
    /// centaines par heure de morceau. La lecture part du plus récent, donc elle ne s'allonge pas avec eux ;
    /// les garder laisse une lecture qui recule (un recalage) retrouver ce qui a été entendu.
    /// </summary>
    public sealed class CouchesDuMorceau
    {
        // Un état du plan : les couches entendues à partir d'un échantillon, et l'état d'avant. L'état de départ
        // vaut depuis toujours, avant même le premier échantillon du morceau.
        private sealed class Etat
        {
            public readonly long Depuis;
            public readonly int Couches;
            public readonly Etat? Precedent;

            public Etat(long depuis, int couches, Etat? precedent)
            {
                Depuis = depuis;
                Couches = couches;
                Precedent = precedent;
            }
        }

        private volatile Etat _tete;
        // Le plus loin que le fil audio a pu mixer, d'après toutes les lectures du jeu.
        private long _mixeJusqua = -1;

        public Horloge Horloge { get; }

        public int TempsParMesure { get; }

        public int NombreDeCouches { get; }

        /// <summary>En échantillons : ce que le fil audio a pu mixer au-delà de l'échantillon que le jeu lit.</summary>
        public long Marge { get; }

        /// <summary>En échantillons : la durée du passage d'un gain à l'autre ; 0 ou 1 le fait d'un coup.</summary>
        public long Rampe { get; }

        public CouchesDuMorceau(Horloge horloge, int tempsParMesure, int nombreDeCouches, int couchesDeDepart, long marge, long rampe)
        {
            Horloge = horloge ?? throw new ArgumentNullException(nameof(horloge));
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
            if (marge < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(marge), marge, "une marge est positive ou nulle");
            }
            if (rampe < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(rampe), rampe, "une rampe est positive ou nulle");
            }
            TempsParMesure = tempsParMesure;
            NombreDeCouches = nombreDeCouches;
            Marge = marge;
            Rampe = rampe;
            _tete = new Etat(long.MinValue, couchesDeDepart, null);
        }

        /// <summary>Les couches de la dernière demande : celles qui s'entendent, ou qui s'entendront au début de la mesure programmée.</summary>
        public int CouchesVoulues => _tete.Couches;

        /// <summary>Les changements du plan, dans l'ordre des échantillons, ceux à venir compris.</summary>
        public IReadOnlyList<ChangementDeCouches> Changements
        {
            get
            {
                var changements = new List<ChangementDeCouches>();
                for (Etat? etat = _tete; etat?.Precedent != null; etat = etat.Precedent)
                {
                    changements.Add(new ChangementDeCouches(etat.Depuis, etat.Couches));
                }
                changements.Reverse();
                return changements;
            }
        }

        /// <summary>
        /// Le premier échantillon de la mesure <paramref name="mesure"/> : le premier dont l'instant atteint son
        /// premier temps, comme l'horloge le compte. -1 quand la carte n'a pas ce temps.
        /// </summary>
        public long PremierEchantillonDeLaMesure(long mesure)
        {
            if (mesure < 0 || mesure > long.MaxValue / TempsParMesure)
            {
                throw new ArgumentOutOfRangeException(nameof(mesure), mesure, "une mesure a un indice positif ou nul");
            }
            long temps = mesure * TempsParMesure;
            long nombre = Horloge.Carte.NombreDeTemps;
            if (nombre >= 0 && temps >= nombre)
            {
                return -1;
            }
            // L'estimation se corrige sur l'horloge, qui fait foi : un arrondi ne décale pas le début d'un échantillon.
            double estime = Math.Ceiling(Horloge.Carte.InstantDuTemps(temps) * Horloge.Frequence);
            long echantillon = estime > 0 ? (long)estime : 0;
            while (echantillon > 0 && Horloge.TempsEnCours(echantillon - 1) >= temps)
            {
                echantillon--;
            }
            while (Horloge.TempsEnCours(echantillon) < temps)
            {
                echantillon++;
            }
            return echantillon;
        }

        /// <summary>
        /// La mesure où une demande faite en lisant <paramref name="echantillonLu"/> sur l'horloge audio
        /// s'entendrait : la première qui commence strictement après l'échantillon lu plus la marge, et après ce
        /// que le fil audio a pu mixer d'après les lectures passées. -1 quand la carte n'a plus de mesure. Lecture
        /// pure : elle ne change pas le plan.
        /// </summary>
        public long ProchaineMesure(long echantillonLu)
        {
            if (echantillonLu < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(echantillonLu), echantillonLu, "un échantillon lu est positif ou nul");
            }
            long mesure = MesureApres(Math.Max(_mixeJusqua, MixeApres(echantillonLu)));
            return PremierEchantillonDeLaMesure(mesure) < 0 ? -1 : mesure;
        }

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
            if (echantillonLu < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(echantillonLu), echantillonLu, "un échantillon lu est positif ou nul");
            }
            long mixe = MixeApres(echantillonLu);
            if (mixe > _mixeJusqua)
            {
                _mixeJusqua = mixe;
            }

            // Ce qui n'a pas pu être mixé s'efface ; le reste est acquis.
            Etat tete = _tete;
            while (tete.Depuis > _mixeJusqua)
            {
                tete = tete.Precedent!;
            }
            long depuis = -1;
            if (tete.Couches != couches)
            {
                depuis = ProchainDebutDeMesure(_mixeJusqua);
                if (depuis >= 0)
                {
                    tete = new Etat(depuis, couches, tete);
                }
            }
            _tete = tete;
            return depuis;
        }

        /// <summary>Les couches qui s'entendent à l'échantillon <paramref name="echantillon"/> du morceau.</summary>
        public int CouchesEntendues(long echantillon) => EtatA(_tete, echantillon).Couches;

        /// <summary>Le gain de la couche <paramref name="couche"/> à l'échantillon <paramref name="echantillon"/>, rampe comprise.</summary>
        public float Gain(int couche, long echantillon)
        {
            VerifierLaCouche(couche);
            return GainDans(_tete, couche, echantillon, Rampe);
        }

        /// <summary>
        /// Applique le gain de la couche <paramref name="couche"/> au tampon <paramref name="donnees"/> : des
        /// trames de <paramref name="canaux"/> canaux entrelacés, dont la première joue l'échantillon
        /// <paramref name="premierEchantillon"/> du morceau, négatif avant son départ. Chaque canal d'une trame
        /// est multiplié par le même gain.
        /// </summary>
        public void Appliquer(float[] donnees, int canaux, long premierEchantillon, int couche)
        {
            if (donnees == null)
            {
                throw new ArgumentNullException(nameof(donnees));
            }
            if (canaux <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(canaux), canaux, "un tampon a au moins un canal");
            }
            if (donnees.Length % canaux != 0)
            {
                throw new ArgumentException($"{donnees.Length} valeurs ne font pas des trames entières de {canaux} canaux", nameof(donnees));
            }
            VerifierLaCouche(couche);
            // Le plan se lit une fois : une demande du jeu pendant ce tampon ne le coupe pas en deux.
            Etat tete = _tete;
            int trames = donnees.Length / canaux;
            for (int t = 0; t < trames; t++)
            {
                float gain = GainDans(tete, couche, premierEchantillon + t, Rampe);
                if (gain == 1f)
                {
                    continue;
                }
                for (int k = t * canaux; k < (t + 1) * canaux; k++)
                {
                    donnees[k] *= gain;
                }
            }
        }

        // Le premier début de mesure strictement après l'échantillon. -1 quand la carte n'a plus de mesure.
        private long ProchainDebutDeMesure(long echantillon) => PremierEchantillonDeLaMesure(MesureApres(echantillon));

        // La mesure qui commence strictement après l'échantillon : celle qui suit la mesure en cours, ou la mesure 0
        // avant le premier temps.
        private long MesureApres(long echantillon)
        {
            long temps = Horloge.TempsEnCours(echantillon);
            return temps < 0 ? 0 : temps / TempsParMesure + 1;
        }

        // Le plus loin que le fil audio a pu mixer quand le jeu lit cet échantillon.
        private long MixeApres(long echantillonLu) => echantillonLu > long.MaxValue - Marge ? long.MaxValue : echantillonLu + Marge;

        private static Etat EtatA(Etat tete, long echantillon)
        {
            Etat etat = tete;
            while (etat.Depuis > echantillon)
            {
                etat = etat.Precedent!;
            }
            return etat;
        }

        // Le gain d'une couche dans le plan qui commence à `tete` : celui de l'état en cours une fois la rampe
        // finie ; pendant la rampe, il va en ligne droite du gain d'avant le changement à celui de l'état.
        private static float GainDans(Etat tete, int couche, long echantillon, long rampe)
        {
            Etat etat = EtatA(tete, echantillon);
            float cible = etat.Couches > couche ? 1f : 0f;
            if (etat.Precedent == null || rampe <= 1)
            {
                return cible;
            }
            long avancee = echantillon - etat.Depuis + 1;
            if (avancee >= rampe)
            {
                return cible;
            }
            float avant = GainDans(etat.Precedent, couche, etat.Depuis - 1, rampe);
            return (float)(avant + (cible - avant) * ((double)avancee / rampe));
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
