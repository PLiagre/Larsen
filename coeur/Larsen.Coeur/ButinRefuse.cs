using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un fichier d'objets que le cœur refuse de lire : sa raison, et la ligne du texte qui la cause, comptée
    /// à partir de 1 (-1 quand aucune ligne n'est en cause).
    /// </summary>
    public sealed class ButinRefuse : Exception
    {
        public string Raison { get; }

        public int Ligne { get; }

        public ButinRefuse(string raison, int ligne = -1)
            : base(ligne > 0 ? $"objets refusés, ligne {ligne} : {raison}" : $"objets refusés : {raison}")
        {
            Raison = raison;
            Ligne = ligne;
        }
    }
}
