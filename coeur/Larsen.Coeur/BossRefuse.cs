using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un fichier de boss que le cœur refuse de lire : sa raison, et la ligne du texte qui la cause, comptée
    /// à partir de 1 (-1 quand aucune ligne n'est en cause).
    /// </summary>
    public sealed class BossRefuse : Exception
    {
        public string Raison { get; }

        public int Ligne { get; }

        public BossRefuse(string raison, int ligne = -1)
            : base(ligne > 0 ? $"boss refusé, ligne {ligne} : {raison}" : $"boss refusé : {raison}")
        {
            Raison = raison;
            Ligne = ligne;
        }
    }
}
