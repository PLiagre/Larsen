using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Le banc du boss : un morceau et un joueur simulés, qui mènent le combat du cœur temps par temps jusqu'à la chute.
    ///   - Le morceau joue les sections dans l'ordre du plan, en mesures de <c>tempsParMesure</c> temps. Une section
    ///     tourne en boucle, de <see cref="MesuresParSection"/> mesures en <see cref="MesuresParSection"/> mesures,
    ///     tant que rien n'est demandé ; une section demandée s'entend au premier début de mesure strictement après la
    ///     demande.
    ///   - Le joueur renvoie une frappe sur <see cref="RenvoiUneFrappeSur"/>, et ouvre une pause de
    ///     <see cref="DureeDeLaPause"/> temps quand la phase a duré <see cref="PremierePause"/> temps, puis tous les
    ///     <see cref="PeriodeDesPauses"/> temps ; pendant la pause il ne fait rien. Il blesse à chaque temps.
    /// Le banc n'a pas de hasard : le même plan donne le même récit.
    /// </summary>
    public static class JoueurDuBoss
    {
        /// <summary>Les points du coup du joueur simulé à chaque temps, dans les 10 à 15 d'un coup du héros.</summary>
        public const int DegatsParTemps = 12;

        public const int RenvoiUneFrappeSur = 4;

        public const int PremierePause = 6;

        /// <summary>Un nombre premier, pour que les pauses tombent à tous les temps des cycles au fil d'une longue phase.</summary>
        public const int PeriodeDesPauses = 37;

        public const int DureeDeLaPause = 3;

        /// <summary>La longueur d'une section avant qu'elle reprenne, en mesures.</summary>
        public const int MesuresParSection = 5;

        // Un combat que rien ne fait tomber en tant de temps est une faute du banc.
        private const long TempsAuPlus = 10_000_000;

        /// <summary>Le combat de démonstration : le joueur blesse de <see cref="DegatsParTemps"/> points à chaque temps.</summary>
        public static RecitDuBoss Jouer(PlanDuBoss plan, int tempsParMesure) => Jouer(plan, tempsParMesure, 1m);

        /// <summary>Le même combat contre un boss dont chaque phase part avec sa vie fois <paramref name="facteurDeVie"/> (1 ou plus).</summary>
        public static RecitDuBoss Jouer(PlanDuBoss plan, int tempsParMesure, decimal facteurDeVie) => Mener(plan, tempsParMesure, 0, DegatsParTemps, facteurDeVie);

        /// <summary>
        /// Le combat de longue haleine : dans chaque phase, le joueur ne blesse pas pendant <paramref name="cycles"/> cycles
        /// (il renvoie et fait ses pauses), puis frappe de <paramref name="coup"/> points à chaque temps jusqu'à la phase
        /// suivante.
        /// </summary>
        public static RecitDuBoss JouerLongtemps(PlanDuBoss plan, int tempsParMesure, int cycles, int coup)
        {
            if (cycles < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cycles), cycles, "un nombre de cycles est positif ou nul");
            }
            return Mener(plan, tempsParMesure, cycles, coup, 1m);
        }

        private static RecitDuBoss Mener(PlanDuBoss plan, int tempsParMesure, int cyclesSansBlesser, int coup, decimal facteurDeVie)
        {
            if (plan == null)
            {
                throw new ArgumentNullException(nameof(plan));
            }
            if (tempsParMesure < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(tempsParMesure), tempsParMesure, "une mesure fait au moins un temps");
            }
            if (coup < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(coup), coup, "le joueur blesse d'au moins un point");
            }

            var combat = new CombatDuBoss(plan, facteurDeVie);
            int section = 0;
            long debutDeLaSection = 0;
            long changement = -1;
            int phase = -1;
            long entree = 0;
            long finDeLaPause = -1;
            int frappes = 0;
            int lus = 0;
            for (long t = 0; !combat.Tombe; t++)
            {
                if (t > TempsAuPlus)
                {
                    throw new InvalidOperationException($"le boss n'est pas tombé en {TempsAuPlus} temps");
                }

                // Le morceau : la section demandée au début de sa mesure, sinon la section qui tourne.
                if (t == changement)
                {
                    section++;
                    debutDeLaSection = t;
                    changement = -1;
                }
                else if (t - debutDeLaSection == (long)MesuresParSection * tempsParMesure)
                {
                    debutDeLaSection = t;
                }
                combat.Avancer(t, plan.Phases[section].Section, debutDeLaSection);
                if (combat.Phase != phase)
                {
                    phase = combat.Phase;
                    entree = t;
                }

                // Le joueur : la pause, puis le renvoi d'une frappe sur quatre, puis son coup.
                bool frappe = false;
                for (; lus < combat.Recit.Evenements.Count; lus++)
                {
                    frappe |= combat.Recit.Evenements[lus].Sorte == SorteDEvenementDuBoss.CoupFrappe;
                }
                if (t == finDeLaPause)
                {
                    combat.Reprendre(t);
                }
                if (phase >= 0 && !combat.Suspendu && (t - entree) % PeriodeDesPauses == PremierePause)
                {
                    combat.Suspendre(t);
                    finDeLaPause = t + DureeDeLaPause;
                }
                if (!combat.Suspendu)
                {
                    if (frappe && ++frappes % RenvoiUneFrappeSur == 0)
                    {
                        combat.Renvoyer(t);
                    }
                    if (phase >= 0 && t - entree >= (long)cyclesSansBlesser * plan.Phases[phase].Cycle)
                    {
                        combat.Blesser(t, coup);
                    }
                }

                if (combat.SectionDemandee != null && changement < 0)
                {
                    changement = (t / tempsParMesure + 1) * tempsParMesure;
                }
            }
            return combat.Recit;
        }
    }
}
