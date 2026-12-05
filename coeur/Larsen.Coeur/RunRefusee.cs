using System;

namespace Larsen.Coeur
{
    /// <summary>
    /// Un fichier de run que le cœur refuse de lire : sa raison, et la ligne du texte qui la cause, comptée
    /// à partir de 1 (-1 quand aucune ligne n'est en cause).
    /// </summary>
    public sealed class RunRefusee : Exception
    {
        public string Raison { get; }

        public int Ligne { get; }

        public RunRefusee(string raison, int ligne = -1)
            : base(ligne > 0 ? $"run refusée, ligne {ligne} : {raison}" : $"run refusée : {raison}")
        {
            Raison = raison;
            Ligne = ligne;
        }
    }
}
