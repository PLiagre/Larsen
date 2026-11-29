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

        public bool ToutesLesVaguesSontParties => VaguesParties >= _salle.Vagues.Count;

        public DeroulementDeLaSalle(Salle salle)
        {
            _salle = salle ?? throw new ArgumentNullException(nameof(salle));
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
                long reference = VaguesParties == 0 ? TempsDOuverture : TempsDuDernierDepart;
                long echeance = vague.TempsApres >= 0 ? reference + vague.TempsApres : long.MaxValue;
                DepartDeVague depart;
                if (echeance <= _tempsLu)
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
