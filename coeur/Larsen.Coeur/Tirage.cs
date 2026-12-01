using System;
using System.Collections.Generic;

namespace Larsen.Coeur
{
    /// <summary>
    /// Le tirage du butin, à graine donnée. Un tirage choisit une rareté selon les poids du fichier d'objets, puis
    /// un objet de cette rareté qui n'est pas porté, chacun aussi probable ; s'il n'en reste aucun, il prend la
    /// rareté d'en dessous. Le premier tirage d'une tentative est au moins rare : une rareté tirée plus basse
    /// monte à rare, et il ne descend pas sous rare. Quand aucun objet ne convient, il ne rend rien
    /// (<c>null</c>) : l'absence est déclarée, jamais remplacée par un autre objet. Tout le hasard sort du
    /// <see cref="GenerateurAGraine"/> : même graine, même suite d'objets pour la même suite d'équipements.
    /// </summary>
    public sealed class Tirage
    {
        private readonly GenerateurAGraine _generateur;
        private readonly long _sommeDesPoids;

        public Butin Butin { get; }

        /// <summary>Vrai tant que la tentative n'a pas fait son premier tirage, qui est au moins rare.</summary>
        public bool PremierTirage { get; private set; } = true;

        public Tirage(Butin butin, ulong graine) : this(butin, graine, true)
        {
        }

        /// <summary>
        /// Un tirage à graine donnée qui reprend une tentative déjà commencée : avec
        /// <paramref name="premierTirage"/> faux, son premier objet suit les poids bruts, sans plancher. Le jeu tire
        /// ainsi chaque objet sur une graine neuve sans redonner le plancher « au moins rare » à un tirage qui n'est
        /// pas le premier de la tentative.
        /// </summary>
        public Tirage(Butin butin, ulong graine, bool premierTirage)
        {
            Butin = butin ?? throw new ArgumentNullException(nameof(butin));
            PremierTirage = premierTirage;
            _generateur = new GenerateurAGraine(graine);
            for (int r = 0; r <= (int)Rarete.Legendaire; r++)
            {
                _sommeDesPoids += butin.Poids((Rarete)r);
            }
        }

        /// <summary>Une tentative commence : son premier tirage sera au moins rare.</summary>
        public void NouvelleTentative()
        {
            PremierTirage = true;
        }

        /// <summary>
        /// Tire un objet qui n'est pas dans <paramref name="equipement"/>, ou rend <c>null</c> si aucun objet libre
        /// n'a la rareté tirée ni une rareté d'en dessous permise. L'équipement porte des objets de ce butin.
        /// </summary>
        public Objet? Tirer(Equipement equipement)
        {
            if (equipement == null)
            {
                throw new ArgumentNullException(nameof(equipement));
            }
            if (!ReferenceEquals(equipement.Butin, Butin))
            {
                throw new ArgumentException("l'équipement porte les objets d'un autre butin", nameof(equipement));
            }
            Rarete plancher = PremierTirage ? Rarete.Rare : Rarete.Commun;
            PremierTirage = false;

            Rarete tiree = TirerUneRarete();
            if (tiree < plancher)
            {
                tiree = plancher;
            }
            var libres = new List<Objet>();
            for (int r = (int)tiree; r >= (int)plancher; r--)
            {
                foreach (Objet objet in Butin.Objets)
                {
                    if ((int)objet.Rarete == r && !equipement.Contient(objet))
                    {
                        libres.Add(objet);
                    }
                }
                if (libres.Count > 0)
                {
                    return libres[(int)_generateur.Entier(libres.Count)];
                }
            }
            return null;
        }

        // Une rareté selon les poids entiers du fichier : un entier sous leur somme, puis la rareté dont la tranche
        // le contient. Une rareté de poids nul n'a pas de tranche.
        private Rarete TirerUneRarete()
        {
            long tire = _generateur.Entier(_sommeDesPoids);
            for (int r = 0; r < (int)Rarete.Legendaire; r++)
            {
                tire -= Butin.Poids((Rarete)r);
                if (tire < 0)
                {
                    return (Rarete)r;
                }
            }
            return Rarete.Legendaire;
        }
    }
}
