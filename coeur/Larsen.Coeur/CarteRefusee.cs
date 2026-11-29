using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Une carte des temps que le cœur refuse de lire : sa raison, et la ligne du texte
    /// qui la cause, comptée à partir de 1 (-1 quand aucune ligne n'est en cause).
    /// </summary>
    public sealed class CarteRefusee : Exception
    {
        public string Raison { get; }

        public int Ligne { get; }

        public CarteRefusee(string raison, int ligne = -1)
            : base(ligne > 0 ? $"carte des temps refusée, ligne {ligne} : {raison}" : $"carte des temps refusée : {raison}")
        {
            Raison = raison;
            Ligne = ligne;
        }
    }
}
