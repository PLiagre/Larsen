using UnityEngine;

namespace Larsen
{
    // Le morceau que jouent les salles, lu dans `Resources` (`Musique/Resources/MorceauDesSalles.asset`) : la scène n'en
    // porte rien. Vide, la synthèse joue. La commande d'éditeur qui fait entrer un morceau déposé le nomme ici.
    public sealed class MorceauDesSalles : ScriptableObject
    {
        public const string NOM_RESSOURCE = "MorceauDesSalles";

        [Tooltip("le morceau déposé que jouent les salles ; vide, la synthèse joue")]
        public MorceauDepose morceau;

        // La donnée livrée ; nulle si elle manque.
        public static MorceauDesSalles Livre() => Resources.Load<MorceauDesSalles>(NOM_RESSOURCE);

        // Le morceau déposé que la donnée livrée nomme ; nul quand elle manque ou qu'elle est vide.
        public static MorceauDepose MorceauLivre()
        {
            var livre = Livre();
            return livre != null ? livre.morceau : null;
        }
    }
}
