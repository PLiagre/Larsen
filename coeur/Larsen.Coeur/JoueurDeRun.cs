using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un joueur simulé, qui joue une run jusqu'à sa fin sur sa propre graine : il nettoie chaque salle, équipe ce
    /// qu'elle donne (et une fois sur quatre reprend l'ancien), prend une porte au hasard, et à chaque halte tente
    /// d'acheter chaque objet de l'étal une fois sur deux, puis reprend un achat une fois sur quatre. Sans chute, il
    /// bat toujours le boss et ne meurt jamais ; avec une chute d'une chance sur k, il tombe dans chaque salle et face
    /// au boss une fois sur k. Ses choix ne sortent que de son générateur, et ses chutes d'un second, dérivé de sa
    /// graine et consommé seulement quand la chute est donnée : ses choix restent ceux d'un joueur qui ne tombe pas.
    /// Même graine de run et même graine de joueur, même récit. Il joue la run dans le lieu où elle est partie, celui que
    /// l'état du départ a choisi, et ne le change pas.
    /// </summary>
    public sealed class JoueurDeRun
    {
        // Ce qui distingue la graine des chutes de celle des choix.
        private const ulong GraineDesChutes = 0x5DEECE66DUL;

        private readonly GenerateurAGraine _hasard;
        private readonly GenerateurAGraine _chutes;

        /// <summary>Une chance sur combien de tomber dans une salle ou face au boss ; 0 : le joueur ne tombe jamais.</summary>
        public int ChuteSur { get; }

        public JoueurDeRun(ulong graine) : this(graine, 0)
        {
        }

        /// <summary>Un joueur qui tombe une fois sur <paramref name="chuteSur"/> dans chaque salle et face au boss ; 0 : jamais.</summary>
        public JoueurDeRun(ulong graine, int chuteSur)
        {
            if (chuteSur < 0 || chuteSur == 1)
            {
                throw new ArgumentOutOfRangeException(nameof(chuteSur), chuteSur, "une chance sur 2 ou plus, ou 0 pour ne jamais tomber : sur 1, la run ne passerait jamais sa première salle");
            }
            _hasard = new GenerateurAGraine(graine);
            _chutes = new GenerateurAGraine(graine ^ GraineDesChutes);
            ChuteSur = chuteSur;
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
                        if (Tombe())
                        {
                            run.Mourir();
                        }
                        else
                        {
                            run.Nettoyer();
                        }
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
                        if (Tombe())
                        {
                            run.Mourir();
                        }
                        else
                        {
                            run.VaincreLeBoss();
                        }
                        break;
                }
            }
            return run.Recit;
        }

        // Le second générateur ne sert qu'avec une chute : sans elle, il n'est jamais lu.
        private bool Tombe() => ChuteSur > 0 && _chutes.Entier(ChuteSur) == 0;
    }
}
