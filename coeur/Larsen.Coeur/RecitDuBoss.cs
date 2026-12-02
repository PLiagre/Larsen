using System;
using System.Collections.Generic;
using System.Globalization;

namespace Larsen.Coeur
{
    /// <summary>Ce qui arrive au boss, à un temps du morceau.</summary>
    public enum SorteDEvenementDuBoss
    {
        /// <summary>Le boss entre dans une phase : sa section s'entend, sa part de vie est pleine.</summary>
        PhaseEntree,
        /// <summary>Une attaque commence son annonce ; elle frappera au temps de <see cref="EvenementDuBoss.Frappe"/>.</summary>
        CoupAnnonce,
        /// <summary>Une attaque annoncée frappe.</summary>
        CoupFrappe,
        /// <summary>Une attaque annoncée est perdue avant sa frappe.</summary>
        CoupAbandonne,
        /// <summary>Un coup du héros est renvoyé au boss.</summary>
        Renvoi,
        /// <summary>Des points mordent sur la part de la phase entendue.</summary>
        Degats,
        /// <summary>Le boss est étourdi jusqu'au temps de <see cref="EvenementDuBoss.FinDeLEtourdissement"/>.</summary>
        Etourdi,
        /// <summary>La part de la phase est vide : hors du final, le boss chancelle.</summary>
        PartVidee,
        /// <summary>La section de la phase suivante est demandée au morceau.</summary>
        SectionDemandee,
        /// <summary>Le combat est suspendu : la pause, le héros tombé.</summary>
        Suspendu,
        /// <summary>Le combat reprend.</summary>
        Repris,
        /// <summary>La part du final est vide : le boss tombe.</summary>
        Tombe,
    }

    /// <summary>
    /// Un événement du combat du boss, au temps <see cref="Temps"/> du morceau. Un champ sans objet pour sa sorte vaut
    /// -1, ou <c>null</c> pour un nom.
    /// </summary>
    public sealed class EvenementDuBoss
    {
        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        public long Temps { get; }

        public SorteDEvenementDuBoss Sorte { get; }

        /// <summary>Le rang de la phase en cours, à partir de 0 ; -1 avant la première.</summary>
        public int Phase { get; }

        /// <summary>La section de la phase entrée, de la part vidée, ou celle qui est demandée.</summary>
        public string? Section { get; }

        /// <summary>L'attaque d'un coup annoncé, frappé ou abandonné.</summary>
        public string? Attaque { get; }

        /// <summary>Le temps où l'annonce du coup a commencé.</summary>
        public long DebutDeLAnnonce { get; }

        /// <summary>Le temps où le coup frappe, ou devait frapper.</summary>
        public long Frappe { get; }

        /// <summary>Le premier temps de la mesure où la section de la phase entrée a commencé : le temps 0 de son cycle.</summary>
        public long DebutDeLaMesure { get; }

        /// <summary>Le premier temps où le boss étourdi peut de nouveau commencer une annonce.</summary>
        public long FinDeLEtourdissement { get; }

        /// <summary>Les points retirés par des dégâts, ou la vie de la phase entrée.</summary>
        public int Points { get; }

        /// <summary>Ce qui reste de la part après des dégâts.</summary>
        public int Reste { get; }

        private EvenementDuBoss(
            long temps, SorteDEvenementDuBoss sorte, int phase, string? section = null, string? attaque = null, long debutDeLAnnonce = -1,
            long frappe = -1, long debutDeLaMesure = -1, long finDeLEtourdissement = -1, int points = -1, int reste = -1)
        {
            Temps = temps;
            Sorte = sorte;
            Phase = phase;
            Section = section;
            Attaque = attaque;
            DebutDeLAnnonce = debutDeLAnnonce;
            Frappe = frappe;
            DebutDeLaMesure = debutDeLaMesure;
            FinDeLEtourdissement = finDeLEtourdissement;
            Points = points;
            Reste = reste;
        }

        public static EvenementDuBoss PhaseEntree(long temps, int phase, string section, long debutDeLaMesure, int vie) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.PhaseEntree, phase, section: section, debutDeLaMesure: debutDeLaMesure, points: vie);

        public static EvenementDuBoss CoupAnnonce(long temps, int phase, string attaque, long frappe) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.CoupAnnonce, phase, attaque: attaque, debutDeLAnnonce: temps, frappe: frappe);

        public static EvenementDuBoss CoupFrappe(long temps, int phase, string attaque, long debutDeLAnnonce) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.CoupFrappe, phase, attaque: attaque, debutDeLAnnonce: debutDeLAnnonce, frappe: temps);

        public static EvenementDuBoss CoupAbandonne(long temps, int phase, string attaque, long debutDeLAnnonce, long frappe) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.CoupAbandonne, phase, attaque: attaque, debutDeLAnnonce: debutDeLAnnonce, frappe: frappe);

        public static EvenementDuBoss Renvoi(long temps, int phase) => new EvenementDuBoss(temps, SorteDEvenementDuBoss.Renvoi, phase);

        public static EvenementDuBoss Degats(long temps, int phase, int points, int reste) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.Degats, phase, points: points, reste: reste);

        public static EvenementDuBoss Etourdi(long temps, int phase, long fin) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.Etourdi, phase, finDeLEtourdissement: fin);

        public static EvenementDuBoss PartVidee(long temps, int phase, string section) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.PartVidee, phase, section: section);

        public static EvenementDuBoss SectionDemandee(long temps, int phase, string section) =>
            new EvenementDuBoss(temps, SorteDEvenementDuBoss.SectionDemandee, phase, section: section);

        public static EvenementDuBoss Suspendu(long temps, int phase) => new EvenementDuBoss(temps, SorteDEvenementDuBoss.Suspendu, phase);

        public static EvenementDuBoss Repris(long temps, int phase) => new EvenementDuBoss(temps, SorteDEvenementDuBoss.Repris, phase);

        public static EvenementDuBoss Tombe(long temps, int phase) => new EvenementDuBoss(temps, SorteDEvenementDuBoss.Tombe, phase);

        /// <summary>L'événement en une ligne, son temps en tête.</summary>
        public override string ToString()
        {
            string temps = $"temps {Temps.ToString(Invariante),5} : ";
            switch (Sorte)
            {
                case SorteDEvenementDuBoss.PhaseEntree:
                    return temps + $"phase {(Phase + 1).ToString(Invariante)}, {Section}, entrée ; sa mesure commence au temps {DebutDeLaMesure.ToString(Invariante)} ; {Points.ToString(Invariante)} points";
                case SorteDEvenementDuBoss.CoupAnnonce:
                    return temps + $"« {Attaque} » s'annonce, frappe au temps {Frappe.ToString(Invariante)}";
                case SorteDEvenementDuBoss.CoupFrappe:
                    return temps + $"« {Attaque} » frappe, annoncée au temps {DebutDeLAnnonce.ToString(Invariante)}";
                case SorteDEvenementDuBoss.CoupAbandonne:
                    return temps + $"« {Attaque} » abandonnée, annoncée au temps {DebutDeLAnnonce.ToString(Invariante)}, devait frapper au temps {Frappe.ToString(Invariante)}";
                case SorteDEvenementDuBoss.Renvoi:
                    return temps + "un coup renvoyé";
                case SorteDEvenementDuBoss.Degats:
                    return temps + $"{Points.ToString(Invariante)} points, il en reste {Reste.ToString(Invariante)} à la part";
                case SorteDEvenementDuBoss.Etourdi:
                    return temps + $"étourdi ; la prochaine annonce au plus tôt au temps {FinDeLEtourdissement.ToString(Invariante)}";
                case SorteDEvenementDuBoss.PartVidee:
                    return temps + $"la part {Section} est vide";
                case SorteDEvenementDuBoss.SectionDemandee:
                    return temps + $"le boss chancelle ; section {Section} demandée";
                case SorteDEvenementDuBoss.Suspendu:
                    return temps + "combat suspendu";
                case SorteDEvenementDuBoss.Repris:
                    return temps + $"combat repris ; la prochaine annonce au plus tôt au temps {(Temps + 1).ToString(Invariante)}";
                case SorteDEvenementDuBoss.Tombe:
                    return temps + "le boss tombe";
                default:
                    throw new InvalidOperationException($"sorte inconnue : {Sorte}");
            }
        }
    }

    /// <summary>Le récit du combat du boss : ses événements, dans l'ordre où ils sont arrivés.</summary>
    public sealed class RecitDuBoss
    {
        private readonly List<EvenementDuBoss> _evenements;

        public RecitDuBoss()
        {
            _evenements = new List<EvenementDuBoss>();
        }

        /// <summary>Un récit écrit d'avance, pour que l'épreuve puisse juger un récit faussé.</summary>
        public RecitDuBoss(IEnumerable<EvenementDuBoss> evenements)
        {
            _evenements = new List<EvenementDuBoss>(evenements ?? throw new ArgumentNullException(nameof(evenements)));
        }

        public IReadOnlyList<EvenementDuBoss> Evenements => _evenements;

        internal void Ajouter(EvenementDuBoss evenement) => _evenements.Add(evenement);

        /// <summary>Le récit, un événement par ligne.</summary>
        public IEnumerable<string> Lignes()
        {
            foreach (EvenementDuBoss evenement in _evenements)
            {
                yield return evenement.ToString();
            }
        }
    }
}
