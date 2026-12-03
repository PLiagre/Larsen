using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un joueur simulé, qui joue une run jusqu'à sa fin sur sa propre graine : il nettoie chaque salle, équipe ce
    /// qu'elle donne (et une fois sur quatre reprend l'ancien), prend une porte au hasard, et à chaque halte tente
    /// d'acheter chaque objet de l'étal une fois sur deux, puis reprend un achat une fois sur quatre. Il bat toujours
    /// le boss, et ne meurt jamais. Ses choix ne sortent que de son générateur : même graine de run et même graine de
    /// joueur, même récit.
    /// </summary>
    public sealed class JoueurDeRun
    {
        private readonly GenerateurAGraine _hasard;

        public JoueurDeRun(ulong graine)
        {
            _hasard = new GenerateurAGraine(graine);
        }

        /// <summary>
        /// Joue la run de graine <paramref name="graine"/> avec le joueur de graine complémentaire (ses bits
        /// inversés) : ses choix ne suivent pas la même suite que le hasard de la run.
        /// </summary>
        public static RecitDeRun Jouer(PlanDeRun plan, Butin butin, ulong graine) => new JoueurDeRun(~graine).Jouer(new Run(plan, butin, graine));

        /// <summary>Joue de même la run de graine <paramref name="graine"/> d'un joueur dans l'état <paramref name="etat"/>.</summary>
        public static RecitDeRun Jouer(PlanDeRun plan, Butin butin, ulong graine, EtatDuJoueur etat) => new JoueurDeRun(~graine).Jouer(new Run(plan, butin, graine, etat));

        /// <summary>Joue <paramref name="run"/> jusqu'à sa fin et rend son récit.</summary>
        public RecitDeRun Jouer(Run run)
        {
            if (run == null)
            {
                throw new ArgumentNullException(nameof(run));
            }
            while (run.Etat != EtatDeRun.Finie && run.Etat != EtatDeRun.Morte)
            {
                switch (run.Etat)
                {
                    case EtatDeRun.EnSalle:
                        run.Nettoyer();
                        break;
                    case EtatDeRun.SurLeSeuil:
                        if (run.EchangerSurLeSeuil() && _hasard.Entier(4) == 0)
                        {
                            run.EchangerSurLeSeuil();
                        }
                        run.Prendre((int)_hasard.Entier(run.Portes.Count));
                        break;
                    case EtatDeRun.ALaHalte:
                        foreach (string emplacement in run.Butin.Emplacements)
                        {
                            if (_hasard.Entier(2) == 0 && run.Acheter(emplacement) && _hasard.Entier(4) == 0)
                            {
                                run.Reprendre(emplacement);
                            }
                        }
                        run.Prendre((int)_hasard.Entier(run.Portes.Count));
                        break;
                    case EtatDeRun.AuBoss:
                        run.VaincreLeBoss();
                        break;
                }
            }
            return run.Recit;
        }
    }
}
