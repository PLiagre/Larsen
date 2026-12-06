using System.Globalization;
using Larsen.Coeur;

namespace Larsen
{
    // Les mots du butin à l'écran : le nom d'un objet, le nom d'une rareté, l'emplacement et le genre d'arme, les couches et l'effet
    // qu'un objet rend. Ce sont des textes d'écran, pas des réglages : ils ne changent ni les règles ni les chiffres du butin.
    public static class TextesDuButin
    {
        // Ce que dit l'écran d'un emplacement sans objet, ou du sol quand le héros y a laissé rien.
        public const string RIEN = "rien";

        const string COUCHE = "couche";
        const string PLURIEL = "s";
        // Le nombre de couches à partir duquel le mot prend son pluriel.
        const int COUCHES_AU_PLURIEL = 2;
        const string AUCUN_EFFET = "aucun effet";
        const string DEGATS = "dégâts";
        const string DASH = "m de dash";
        const string CRAN = "cran";
        const string D_ULTIME = "d'ultime";
        const string PLUS = "+";
        // Le moins typographique U+2212, pas le trait d'union.
        const string MOINS = "−";
        const string POINT = ".";
        const string VIRGULE = ",";
        const string SEPARATEUR = " · ";
        // Le format d'un nombre d'effet : au plus deux décimales, aucune inutile.
        const string FORMAT_DU_NOMBRE = "0.##";
        // Le nombre de crans à partir duquel le mot prend son pluriel.
        const int CRANS_AU_PLURIEL = 2;
        const string TIRET = "-";
        const string ESPACE = " ";
        const string RARETE_COMMUN = "commun";
        const string RARETE_RARE = "rare";
        const string RARETE_LEGENDAIRE = "légendaire";

        // Le nom d'un objet tel que le joueur le lit : celui de son fichier, ses tirets remplacés par des espaces.
        public static string NomALEcran(Objet objet) => objet.Nom.Replace(TIRET, ESPACE);

        // L'emplacement d'un objet, suivi du genre d'arme pour un objet qui en a un : « arme · estoc » ; l'emplacement seul sinon :
        // « arme », « armure ».
        public static string Emplacement(Objet objet) =>
            objet.Genre != null ? objet.Emplacement + SEPARATEUR + objet.Genre.Nom : objet.Emplacement;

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

        // L'effet d'un objet : « +4 dégâts », « +0,5 m de dash », « −2 crans d'ultime », ou « aucun effet » sans effet.
        public static string Effet(Objet objet) => Effet(objet.Effet, objet.ValeurDEffet);

        // L'effet de ce type et de cette valeur. La valeur s'écrit sans décimale inutile, avec une virgule décimale quelle
        // que soit la langue de la machine ; les crans prennent leur pluriel à partir de 2, comme les couches.
        public static string Effet(TypeDEffet? effet, double valeur)
        {
            if (effet == null) return AUCUN_EFFET;
            string nombre = valeur.ToString(FORMAT_DU_NOMBRE, CultureInfo.InvariantCulture).Replace(POINT, VIRGULE);
            switch (effet.Value)
            {
                case TypeDEffet.Degats: return PLUS + nombre + ESPACE + DEGATS;
                case TypeDEffet.Dash: return PLUS + nombre + ESPACE + DASH;
                default: return MOINS + nombre + ESPACE + CRAN + (valeur >= CRANS_AU_PLURIEL ? PLURIEL : "") + ESPACE + D_ULTIME;
            }
        }

        // Ce qu'un objet porte, pour la carte : ses couches puis son effet, « +0 couche · +4 dégâts » ; rien (nul) porte
        // « +0 couche · aucun effet ».
        public static string CeQuIlPorte(Objet objet) =>
            objet != null ? Couches(objet.Couches) + SEPARATEUR + Effet(objet) : Couches(0) + SEPARATEUR + AUCUN_EFFET;

        // Le nom d'un objet et sa rareté, sur une ligne : « lance a bobine · rare ».
        public static string NomEtRarete(Objet objet) => NomALEcran(objet) + SEPARATEUR + NomDeLaRarete(objet.Rarete);

        // Le mot qui marque un objet que le joueur n'a jamais vu, à l'étal.
        public const string NOUVEAU = "nouveau";

        // La marque d'un objet nouveau, à la suite de son nom et de sa rareté : « · nouveau ».
        public const string MARQUE_NOUVEAU = SEPARATEUR + NOUVEAU;

        // Le nom d'un objet, sa rareté et, s'il est nouveau, sa marque, sur une ligne : « faux a cable · rare · nouveau ».
        public static string NomEtRarete(Objet objet, bool nouveau) => NomEtRarete(objet) + (nouveau ? MARQUE_NOUVEAU : "");
    }
}
