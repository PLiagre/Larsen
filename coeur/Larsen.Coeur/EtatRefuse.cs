using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un état du joueur que le cœur refuse de lire : sa raison, et la ligne du texte qui la cause, comptée
    /// à partir de 1 (-1 quand aucune ligne n'est en cause).
    /// </summary>
    public sealed class EtatRefuse : Exception
    {
        public string Raison { get; }

        public int Ligne { get; }

        public EtatRefuse(string raison, int ligne = -1)
            : base(ligne > 0 ? $"état refusé, ligne {ligne} : {raison}" : $"état refusé : {raison}")
        {
            Raison = raison;
            Ligne = ligne;
        }
    }
}
