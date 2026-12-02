using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Le cuivre du héros. Il ne descend jamais sous zéro : une dépense que la bourse ne couvre pas est refusée
    /// et ne change rien, et aucun montant n'est négatif.
    /// </summary>
    public sealed class Bourse
    {
        /// <summary>Le cuivre que le héros porte, positif ou nul ; 0 à la création.</summary>
        public int Cuivre { get; private set; }

        /// <summary>
        /// Ajoute <paramref name="cuivre"/> à la bourse. Un montant négatif est refusé, et un total qui dépasse
        /// la capacité d'un entier aussi : la bourse ne change alors pas.
        /// </summary>
        public void Ajouter(int cuivre)
        {
            if (cuivre < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cuivre), cuivre, "un montant ajouté est positif ou nul");
            }
            Cuivre = checked(Cuivre + cuivre);
        }

        /// <summary>
        /// Retire <paramref name="cuivre"/> de la bourse et rend vrai. Sans assez de cuivre, rend faux et ne
        /// change rien ; dépenser tout ce qu'on a laisse 0. Un montant négatif est refusé.
        /// </summary>
        public bool Depenser(int cuivre)
        {
            if (cuivre < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(cuivre), cuivre, "un montant dépensé est positif ou nul");
            }
            if (cuivre > Cuivre)
            {
                return false;
            }
            Cuivre -= cuivre;
            return true;
        }

        /// <summary>Remet la bourse à 0.</summary>
        public void Vider()
        {
            Cuivre = 0;
        }
    }
}
