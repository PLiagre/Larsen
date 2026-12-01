using System.Globalization;
using Larsen.Coeur;

namespace Larsen
{
    // Les mots du butin à l'écran : le nom d'un objet, le nom d'une rareté, les couches qu'un objet rend. Ce sont des textes
    // d'écran, pas des réglages : ils ne changent ni les règles ni les chiffres du butin.
    public static class TextesDuButin
    {
        // Ce que dit l'écran d'un emplacement sans objet, ou du sol quand le héros y a laissé rien.
        public const string RIEN = "rien";

        const string COUCHE = "couche";
        const string PLURIEL = "s";
        // Le nombre de couches à partir duquel le mot prend son pluriel.
        const int COUCHES_AU_PLURIEL = 2;
        const string TIRET = "-";
        const string ESPACE = " ";
        const string RARETE_COMMUN = "commun";
        const string RARETE_RARE = "rare";
        const string RARETE_LEGENDAIRE = "légendaire";

        // Le nom d'un objet tel que le joueur le lit : celui de son fichier, ses tirets remplacés par des espaces.
        public static string NomALEcran(Objet objet) => objet.Nom.Replace(TIRET, ESPACE);

        // Le nom d'une rareté en français, accents compris : le fichier écrit « legendaire », l'écran « légendaire ».
        public static string NomDeLaRarete(Rarete rarete)
        {
            switch (rarete)
            {
                case Rarete.Commun: return RARETE_COMMUN;
                case Rarete.Rare: return RARETE_RARE;
                default: return RARETE_LEGENDAIRE;
            }
        }

        // Les couches qu'un objet rend : « +0 couche », « +1 couche », « +2 couches » ; le mot prend son pluriel à partir de 2.
        public static string Couches(int n) =>
            "+" + n.ToString(CultureInfo.InvariantCulture) + ESPACE + COUCHE + (n >= COUCHES_AU_PLURIEL ? PLURIEL : "");
    }
}
