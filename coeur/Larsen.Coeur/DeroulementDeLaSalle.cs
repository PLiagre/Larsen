using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>Ce qui a fait partir une vague.</summary>
    public enum CauseDuDepart
    {
        /// <summary>Ses temps sont passés depuis le départ de la vague précédente.</summary>
        Temps,

        /// <summary>Il restait assez peu d'ennemis.</summary>
        EnnemisRestants,
    }

    /// <summary>Le départ d'une vague : son rang dans la salle (à partir de 0), le temps du morceau où elle part, et ce qui l'a fait partir.</summary>
    public readonly struct DepartDeVague
    {
        public int Indice { get; }

        public Vague Vague { get; }

        public long Temps { get; }

        public CauseDuDepart Cause { get; }

        public DepartDeVague(int indice, Vague vague, long temps, CauseDuDepart cause)
        {
            Indice = indice;
            Vague = vague;
            Temps = temps;
            Cause = cause;
        }
    }

    /// <summary>
    /// Le déroulement d'une salle : il dit quelles vagues partent, et sur quel temps. Le temps se compte
    /// en indices de la carte, lus sur l'horloge audio : jamais en images ni sur l'horloge du système.
    /// <list type="bullet">
    /// <item>La salle s'ouvre sur un temps (<see cref="Ouvrir"/>) ; avant, rien ne part.</item>
    /// <item>Une vague part la première des deux fois où ses temps sont passés depuis le départ de la
    /// précédente (depuis l'ouverture pour la première), ou où il reste assez peu d'ennemis.</item>
    /// <item>Sous la contrainte du délai des vagues, les temps de chaque vague sauf la première sont
    /// multipliés par <see cref="FacteurDeDelai"/> et arrondis au temps supérieur (jamais sous 1, 0 reste 0) ;
    /// la première garde les siens, et le seuil d'ennemis restants ne change pas. Sans facteur, il vaut 1.</item>
    /// <item>Partie par ses temps, elle garde le temps où elle devait partir, même lue en retard : le
    /// délai de la suivante se compte depuis lui. Partie par les ennemis restants, elle part au temps lu.</item>
    /// <item>Les ennemis d'une vague qui part comptent aussitôt parmi les restants.</item>
    /// <item>La salle est finie quand toutes ses vagues sont parties et qu'il ne reste aucun ennemi.</item>
    /// </list>
    /// </summary>
    public sealed class DeroulementDeLaSalle
    {
        private readonly Salle _salle;
        private long _tempsLu = -1;

        public Salle Salle => _salle;

        public bool Ouverte { get; private set; }

        /// <summary>Le temps du morceau où la salle s'est ouverte ; -1 tant qu'elle est fermée.</summary>
        public long TempsDOuverture { get; private set; } = -1;

        /// <summary>Le nombre de vagues déjà parties.</summary>
        public int VaguesParties { get; private set; }

        /// <summary>Le temps du départ de la dernière vague partie ; -1 tant qu'aucune n'est partie.</summary>
        public long TempsDuDernierDepart { get; private set; } = -1;

        /// <summary>
        /// Le temps du morceau où la prochaine vague doit partir par ses temps : le temps dû de la
        /// précédente (l'ouverture pour la première) plus son délai. -1 si la salle est fermée, si toutes
        /// les vagues sont parties, ou si la prochaine ne part pas par ses temps.
        /// </summary>
        public long TempsDuProchainDepart => EcheanceDeLaProchaine();

        public bool ToutesLesVaguesSontParties => VaguesParties >= _salle.Vagues.Count;

        // Le temps où la prochaine vague est due par ses temps, compté depuis le départ de la précédente
        // (l'ouverture pour la première) ; -1 quand il n'y en a pas.
        private long EcheanceDeLaProchaine()
        {
            if (!Ouverte || ToutesLesVaguesSontParties)
            {
                return -1;
            }
            Vague vague = _salle.Vagues[VaguesParties];
            return vague.TempsApres >= 0 ? ReferenceDeLaProchaine() + DelaiDeLaProchaine(vague) : -1;
        }

        // Le délai de la vague : plein pour la première, pressé par le facteur pour les autres.
        private int DelaiDeLaProchaine(Vague vague) => VaguesParties == 0 ? vague.TempsApres : ChiffresDesContraintes.DelaiPresse(vague.TempsApres, FacteurDeDelai);

        private long ReferenceDeLaProchaine() => VaguesParties == 0 ? TempsDOuverture : TempsDuDernierDepart;

        /// <summary>Le facteur qui presse le délai de chaque vague sauf la première ; 1 sans contrainte.</summary>
        public decimal FacteurDeDelai { get; }

        public DeroulementDeLaSalle(Salle salle) : this(salle, 1m)
        {
        }

        /// <summary>
        /// Une salle dont chaque vague sauf la première attend son délai fois <paramref name="facteurDeDelai"/>
        /// (plus grand que 0, au plus 1), arrondi au temps supérieur ; un facteur hors de ces bornes est refusé.
        /// </summary>
        public DeroulementDeLaSalle(Salle salle, decimal facteurDeDelai)
        {
            _salle = salle ?? throw new ArgumentNullException(nameof(salle));
            // Le calcul lève lui-même sur un facteur hors de ]0, 1] : le refus vient du constructeur, pas du premier temps lu.
            ChiffresDesContraintes.DelaiPresse(0, facteurDeDelai);
            FacteurDeDelai = facteurDeDelai;
        }

        /// <summary>Ouvre la salle au temps <paramref name="temps"/> : les temps de la première vague se comptent depuis lui. Une salle ne s'ouvre qu'une fois.</summary>
        public void Ouvrir(long temps)
        {
            if (temps < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(temps), temps, "une salle s'ouvre sur un temps du morceau, positif ou nul");
            }
            if (Ouverte)
            {
                throw new InvalidOperationException($"la salle est déjà ouverte, depuis le temps {TempsDOuverture}");
            }
            Ouverte = true;
            TempsDOuverture = temps;
            _tempsLu = temps;
        }

        /// <summary>
        /// Le morceau a atteint le temps <paramref name="temps"/>, et il reste
        /// <paramref name="ennemisRestants"/> ennemis en vie : rend les vagues qui partent, dans leur
        /// ordre. Relire le même temps, ou un temps plus ancien, ne fait rien partir de plus.
        /// </summary>
        public IReadOnlyList<DepartDeVague> Avancer(long temps, int ennemisRestants)
        {
            if (ennemisRestants < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ennemisRestants), ennemisRestants, "le nombre d'ennemis restants est positif ou nul");
            }
            if (!Ouverte)
            {
                return Array.Empty<DepartDeVague>();
            }
            if (temps > _tempsLu)
            {
                _tempsLu = temps;
            }

            List<DepartDeVague>? departs = null;
            int restants = ennemisRestants;
            while (!ToutesLesVaguesSontParties)
            {
                Vague vague = _salle.Vagues[VaguesParties];
                long reference = ReferenceDeLaProchaine();
                long echeance = EcheanceDeLaProchaine();
                DepartDeVague depart;
                if (echeance >= 0 && echeance <= _tempsLu)
                {
                    depart = new DepartDeVague(VaguesParties, vague, echeance, CauseDuDepart.Temps);
                }
                else if (vague.EnnemisRestants >= 0 && restants <= vague.EnnemisRestants)
                {
                    depart = new DepartDeVague(VaguesParties, vague, Math.Max(reference, _tempsLu), CauseDuDepart.EnnemisRestants);
                }
                else
                {
                    break;
                }
                departs ??= new List<DepartDeVague>();
                departs.Add(depart);
                VaguesParties++;
                TempsDuDernierDepart = depart.Temps;
                restants += vague.Ennemis.Count;
            }
            return departs ?? (IReadOnlyList<DepartDeVague>)Array.Empty<DepartDeVague>();
        }

        /// <summary>Vrai quand la salle est ouverte, que toutes ses vagues sont parties et qu'il ne reste aucun ennemi.</summary>
        public bool Finie(int ennemisRestants)
        {
            if (ennemisRestants < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(ennemisRestants), ennemisRestants, "le nombre d'ennemis restants est positif ou nul");
            }
            return Ouverte && ToutesLesVaguesSontParties && ennemisRestants == 0;
        }
    }
}
