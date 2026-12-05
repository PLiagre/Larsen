using System;
using System.Collections.Generic;
using System.Globalization;

namespace Larsen.Coeur
{
    /// <summary>
    /// L'épreuve du boss : un récit de combat jugé contre le plan, qui seul donne la référence (les phases et leur
    /// ordre, leur vie (endurcie par le facteur de vie d'une contrainte), leur cycle, leur partition, l'annonce de chaque attaque). Un récit est faux quand une frappe
    /// tombe hors de la partition de sa phase ; quand une annonce n'a pas ses temps entiers ; quand un coup frappe sans
    /// avoir été annoncé ; quand un coup frappe moins de son annonce après l'entrée de sa phase, la fin d'un
    /// étourdissement ou une reprise ; quand une annonce commence pendant que le boss est suspendu, chancelle ou est
    /// tombé ; quand une phase est sautée ou hors d'ordre ; quand une part vidée hors du final ne demande pas la
    /// section suivante, ou la demande deux fois ; quand des dégâts mordent pendant que le boss chancelle, ou ne
    /// suivent pas sa part ; quand il tombe ailleurs qu'au final ; quand une phase passe sans aucun coup frappé. Un
    /// récit vide n'est jamais accepté.
    /// </summary>
    public static class EpreuveDuBoss
    {
        private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

        /// <summary>Les fautes du récit <paramref name="recit"/> contre le plan ; aucune pour un récit juste.</summary>
        public static IReadOnlyList<string> Verifier(PlanDuBoss plan, RecitDuBoss recit) => Verifier(plan, recit, 1m);

        /// <summary>
        /// Les fautes du récit <paramref name="recit"/> d'un combat dont chaque phase part avec la vie de son plan fois
        /// <paramref name="facteurDeVie"/> (1 ou plus), arrondie au point supérieur : cette vie endurcie est la référence
        /// des points d'une phase.
        /// </summary>
        public static IReadOnlyList<string> Verifier(PlanDuBoss plan, RecitDuBoss recit, decimal facteurDeVie)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }
            if (recit == null)
            {
                throw new ArgumentNullException(nameof(recit));
            }
            // Le calcul lève lui-même sur un facteur sous 1.
            ChiffresDesContraintes.VieEndurcie(0, facteurDeVie);
            var fautes = new List<string>();
            if (recit.Evenements.Count == 0)
            {
                fautes.Add("le récit est vide : il ne prouve rien");
                return fautes;
            }

            int phase = -1;
            long debutDuCycle = 0;
            int part = 0;
            int frappesDeLaPhase = 0;
            bool chancelle = false;
            bool tombe = false;
            bool suspendu = false;
            int demandes = 0;
            // Les bornes : aucun coup ne frappe moins de son annonce après elles.
            long entree = long.MinValue;
            long finDeLEtourdissement = long.MinValue;
            long reprise = long.MinValue;
            var annonces = new List<(string attaque, long frappe)>();
            // Après une part vidée ou une suspension, les abandons suivent ; ensuite, plus aucun coup annoncé.
            string? doitAbandonner = null;

            foreach (EvenementDuBoss e in recit.Evenements)
            {
                string temps = $"temps {e.Temps.ToString(Invariante)}";
                if (doitAbandonner != null && e.Sorte != SorteDEvenementDuBoss.CoupAbandonne)
                {
                    if (annonces.Count > 0)
                    {
                        fautes.Add($"{temps} : {doitAbandonner}, le boss garde des coups annoncés");
                    }
                    doitAbandonner = null;
                }
                if (tombe)
                {
                    fautes.Add($"{temps} : un événement après la chute ({e.Sorte})");
                    continue;
                }
                switch (e.Sorte)
                {
                    case SorteDEvenementDuBoss.PhaseEntree:
                    {
                        if (phase >= 0 && frappesDeLaPhase == 0)
                        {
                            fautes.Add($"{temps} : la phase {plan.Phases[phase].Section} passe sans aucun coup frappé");
                        }
                        if (e.Phase != phase + 1 || e.Phase >= plan.Phases.Count || e.Section != plan.Phases[e.Phase].Section)
                        {
                            string attendue = phase + 1 < plan.Phases.Count ? plan.Phases[phase + 1].Section : "aucune";
                            fautes.Add($"{temps} : la phase {e.Section} est sautée ou hors d'ordre : la suivante est {attendue}");
                        }
                        if (phase >= 0 && (!chancelle || demandes == 0))
                        {
                            fautes.Add($"{temps} : la phase {e.Section} entre sans que la section ait été demandée");
                        }
                        int rang = Math.Min(Math.Max(e.Phase, 0), plan.Phases.Count - 1);
                        int vieDeLaPhase = ChiffresDesContraintes.VieEndurcie(plan.Phases[rang].Vie, facteurDeVie);
                        if (e.Points != vieDeLaPhase)
                        {
                            fautes.Add($"{temps} : la phase {e.Section} entre avec {e.Points} points, son plan en donne {vieDeLaPhase}");
                        }
                        if (e.DebutDeLaMesure > e.Temps)
                        {
                            fautes.Add($"{temps} : la phase {e.Section} entre avant le début de sa mesure, au temps {e.DebutDeLaMesure}");
                        }
                        phase = rang;
                        debutDuCycle = e.DebutDeLaMesure;
                        part = vieDeLaPhase;
                        frappesDeLaPhase = 0;
                        chancelle = false;
                        demandes = 0;
                        entree = e.Temps;
                        if (annonces.Count > 0)
                        {
                            fautes.Add($"{temps} : la phase {e.Section} entre avec des coups encore annoncés");
                            annonces.Clear();
                        }
                        break;
                    }
                    case SorteDEvenementDuBoss.CoupAnnonce:
                    {
                        if (phase < 0)
                        {
                            fautes.Add($"{temps} : {e.Attaque} s'annonce avant la première phase");
                            break;
                        }
                        if (suspendu || chancelle)
                        {
                            fautes.Add($"{temps} : {e.Attaque} s'annonce pendant que le boss {(suspendu ? "est suspendu" : "chancelle")}");
                        }
                        int annonce = Annonce(plan, e.Attaque);
                        if (annonce < 0)
                        {
                            fautes.Add($"{temps} : l'attaque {e.Attaque} n'est pas dans le plan");
                            break;
                        }
                        if (e.Frappe - e.Temps != annonce)
                        {
                            fautes.Add($"{temps} : {e.Attaque} s'annonce {e.Frappe - e.Temps} temps avant sa frappe du temps {e.Frappe}, au lieu de {annonce} temps entiers");
                        }
                        annonces.Add((e.Attaque!, e.Frappe));
                        break;
                    }
                    case SorteDEvenementDuBoss.CoupFrappe:
                    {
                        if (phase < 0)
                        {
                            fautes.Add($"{temps} : {e.Attaque} frappe avant la première phase");
                            break;
                        }
                        frappesDeLaPhase++;
                        int annonce = Annonce(plan, e.Attaque);
                        if (annonce < 0)
                        {
                            fautes.Add($"{temps} : l'attaque {e.Attaque} n'est pas dans le plan");
                            break;
                        }
                        if (!annonces.Remove((e.Attaque!, e.Temps)))
                        {
                            fautes.Add($"{temps} : {e.Attaque} frappe sans avoir été annoncé pour ce temps");
                        }
                        if (e.Temps - e.DebutDeLAnnonce != annonce)
                        {
                            fautes.Add($"{temps} : {e.Attaque} frappe {e.Temps - e.DebutDeLAnnonce} temps après son annonce, au lieu de {annonce}");
                        }
                        if (!SurLaPartition(plan.Phases[phase], debutDuCycle, e.Attaque!, e.Temps))
                        {
                            fautes.Add($"{temps} : {e.Attaque} frappe hors de la partition de la phase {plan.Phases[phase].Section}");
                        }
                        if (e.Temps - entree < annonce)
                        {
                            fautes.Add($"{temps} : {e.Attaque} frappe {e.Temps - entree} temps après l'entrée de la phase, moins que son annonce de {annonce}");
                        }
                        if (finDeLEtourdissement != long.MinValue && e.Temps - finDeLEtourdissement < annonce)
                        {
                            fautes.Add($"{temps} : {e.Attaque} frappe {e.Temps - finDeLEtourdissement} temps après la fin de l'étourdissement, moins que son annonce de {annonce}");
                        }
                        if (reprise != long.MinValue && e.Temps - reprise < annonce)
                        {
                            fautes.Add($"{temps} : {e.Attaque} frappe {e.Temps - reprise} temps après la reprise, moins que son annonce de {annonce}");
                        }
                        break;
                    }
                    case SorteDEvenementDuBoss.CoupAbandonne:
                        if (!annonces.Remove((e.Attaque!, e.Frappe)))
                        {
                            fautes.Add($"{temps} : {e.Attaque} est abandonné sans avoir été annoncé pour le temps {e.Frappe}");
                        }
                        break;
                    case SorteDEvenementDuBoss.Renvoi:
                        if (phase < 0 || chancelle)
                        {
                            fautes.Add($"{temps} : un renvoi pendant que le boss {(phase < 0 ? "n'est entré dans aucune phase" : "chancelle")}");
                        }
                        break;
                    case SorteDEvenementDuBoss.Degats:
                        if (phase < 0 || chancelle)
                        {
                            fautes.Add($"{temps} : {e.Points} points mordent pendant que le boss {(phase < 0 ? "n'est entré dans aucune phase" : "chancelle")}");
                            break;
                        }
                        if (e.Points < 1 || e.Points > part || e.Reste != part - e.Points)
                        {
                            fautes.Add($"{temps} : {e.Points} points sur une part de {part} en laissent {e.Reste}");
                        }
                        part = Math.Max(part - e.Points, 0);
                        break;
                    case SorteDEvenementDuBoss.Etourdi:
                        finDeLEtourdissement = Math.Max(finDeLEtourdissement, e.FinDeLEtourdissement);
                        if (e.FinDeLEtourdissement - e.Temps != plan.Etourdissement)
                        {
                            fautes.Add($"{temps} : étourdi jusqu'au temps {e.FinDeLEtourdissement}, au lieu de {plan.Etourdissement} temps");
                        }
                        if (annonces.Count > 0)
                        {
                            fautes.Add($"{temps} : étourdi, le boss garde des coups annoncés");
                        }
                        break;
                    case SorteDEvenementDuBoss.PartVidee:
                        if (phase < 0 || part != 0 || chancelle)
                        {
                            fautes.Add($"{temps} : la part {e.Section} est dite vide alors qu'il lui reste {part} points");
                        }
                        doitAbandonner = "la part vidée";
                        if (phase >= 0 && phase < plan.Phases.Count - 1)
                        {
                            chancelle = true;
                        }
                        break;
                    case SorteDEvenementDuBoss.SectionDemandee:
                        if (!chancelle)
                        {
                            fautes.Add($"{temps} : la section {e.Section} est demandée sans part vidée");
                        }
                        else if (++demandes > 1)
                        {
                            fautes.Add($"{temps} : la section {e.Section} est demandée une deuxième fois");
                        }
                        if (phase + 1 < plan.Phases.Count && e.Section != plan.Phases[phase + 1].Section)
                        {
                            fautes.Add($"{temps} : la section {e.Section} est demandée, la suivante est {plan.Phases[phase + 1].Section}");
                        }
                        break;
                    case SorteDEvenementDuBoss.Suspendu:
                        suspendu = true;
                        doitAbandonner = "suspendu";
                        break;
                    case SorteDEvenementDuBoss.Repris:
                        suspendu = false;
                        reprise = e.Temps;
                        break;
                    case SorteDEvenementDuBoss.Tombe:
                        if (phase != plan.Phases.Count - 1 || part != 0)
                        {
                            fautes.Add($"{temps} : le boss tombe hors du final, ou avant que sa part soit vide");
                        }
                        if (frappesDeLaPhase == 0 && phase >= 0)
                        {
                            fautes.Add($"{temps} : la phase {plan.Phases[phase].Section} passe sans aucun coup frappé");
                        }
                        tombe = true;
                        break;
                }
            }

            if (doitAbandonner != null && annonces.Count > 0)
            {
                fautes.Add($"{doitAbandonner}, le boss garde des coups annoncés");
            }
            if (phase < 0)
            {
                fautes.Add("le boss n'est entré dans aucune phase");
            }
            else if (chancelle && demandes == 0)
            {
                fautes.Add($"la part {plan.Phases[phase].Section} est vide et la section suivante n'a pas été demandée");
            }
            return fautes;
        }

        // Le temps est de la partition : un coup de cette attaque tombe à ce temps du cycle, compté depuis son début.
        private static bool SurLaPartition(PhaseDuBoss phase, long debutDuCycle, string attaque, long temps)
        {
            long dansLeCycle = temps - debutDuCycle;
            if (dansLeCycle < 0)
            {
                return false;
            }
            foreach (CoupDuBoss coup in phase.Coups)
            {
                if (coup.Attaque == attaque && dansLeCycle % phase.Cycle == coup.Temps)
                {
                    return true;
                }
            }
            return false;
        }

        private static int Annonce(PlanDuBoss plan, string? attaque)
        {
            foreach (AttaqueDuBoss a in plan.Attaques)
            {
                if (a.Nom == attaque)
                {
                    return a.Annonce;
                }
            }
            return -1;
        }
    }
}
