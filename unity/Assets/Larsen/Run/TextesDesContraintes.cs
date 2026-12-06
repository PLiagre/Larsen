using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Larsen.Coeur;

namespace Larsen
{
    // Les mots des contraintes à l'écran : le nom d'une contrainte, son effet chiffré, ce que le butin y gagne, les touches qui
    // la prennent ou la laissent, et la rangée de la pause. Ce sont des textes d'écran, pas des réglages : chaque chiffre est
    // lu dans la contrainte, jamais écrit ici.
    public static class TextesDesContraintes
    {
        const string TIRET = "-";
        const string ESPACE = " ";
        const string POINT = ".";
        const string VIRGULE = ",";
        // Le format d'un nombre d'effet : au plus deux décimales, aucune inutile.
        const string FORMAT_DU_NOMBRE = "0.##";
        // Le nombre de points à partir duquel le mot prend son pluriel, comme les couches et les crans.
        const int POINTS_AU_PLURIEL = 2;
        const string PLURIEL = "s";
        const string FACTEUR = "×";
        const string VIE_DES_ENNEMIS = "vie des ennemis " + FACTEUR;
        const string DEGATS_RECUS = "+{0} point{1} par coup reçu";
        const string SOIN_DE_LA_HALTE = "la halte rend {0} point{1}";
        const string DELAI_DES_VAGUES = "délai des vagues " + FACTEUR;
        const string LIGNE_DU_BUTIN = "butin : {0} sur {1}";
        const string LIGNE_DES_TOUCHES = "{0} : {1}";
        const string PRENDRE = "prendre";
        const string LAISSER = "laisser";
        const string RANGEE_DE_LA_PAUSE = "Contraintes : {0}";
        const string SEPARATEUR = ", ";

        // Le nom d'une contrainte tel que le joueur le lit : celui de son fichier, ses tirets remplacés par des espaces.
        public static string NomALEcran(Contrainte contrainte) => contrainte.Nom.Replace(TIRET, ESPACE);

        // L'effet chiffré d'une contrainte, sa valeur lue dans la donnée, la virgule décimale quelle que soit la langue de la
        // machine : « vie des ennemis ×1,5 », « +1 point par coup reçu », « la halte rend 2 points », « délai des vagues ×0,5 ».
        public static string Effet(Contrainte contrainte)
        {
            string nombre = contrainte.Valeur.ToString(FORMAT_DU_NOMBRE, CultureInfo.InvariantCulture).Replace(POINT, VIRGULE);
            string pluriel = contrainte.Valeur >= POINTS_AU_PLURIEL ? PLURIEL : "";
            switch (contrainte.Effet)
            {
                case EffetDeContrainte.VieDesEnnemis: return VIE_DES_ENNEMIS + nombre;
                case EffetDeContrainte.DegatsRecus: return string.Format(CultureInfo.InvariantCulture, DEGATS_RECUS, nombre, pluriel);
                case EffetDeContrainte.SoinDeLaHalte: return string.Format(CultureInfo.InvariantCulture, SOIN_DE_LA_HALTE, nombre, pluriel);
                default: return DELAI_DES_VAGUES + nombre;
            }
        }

        // Ce que le butin y gagne : « butin : 1 sur 3 », `prises` contraintes sur les `lignesDuButin` du plan ; le compte
        // s'arrête à la dernière ligne, qui fait plafond.
        public static string Butin(int prises, int lignesDuButin) =>
            string.Format(CultureInfo.InvariantCulture, LIGNE_DU_BUTIN, Math.Max(0, Math.Min(prises, lignesDuButin)), lignesDuButin);

        // La ligne des touches : « B | F : prendre » pour une contrainte laissée, « B | F : laisser » pour une prise.
        public static string Touches(string touches, bool prise) =>
            string.Format(LIGNE_DES_TOUCHES, touches, prise ? LAISSER : PRENDRE);

        // Les quatre lignes de la carte d'une pierre, dans l'ordre : son nom, son effet, le butin que les `prises`
        // contraintes prises donnent sur les `lignesDuButin` du plan, les touches.
        public static List<string> Lignes(Contrainte contrainte, bool prise, int prises, int lignesDuButin, string touches) =>
            new List<string> { NomALEcran(contrainte), Effet(contrainte), Butin(prises, lignesDuButin), Touches(touches, prise) };

        // La rangée de la pause : « Contraintes : coups lourds, halte seche », les noms à l'écran dans l'ordre de la liste ;
        // vide sans contrainte.
        public static string RangeeDeLaPause(IEnumerable<Contrainte> contraintes)
        {
            var noms = contraintes.Select(NomALEcran).ToList();
            return noms.Count == 0 ? "" : string.Format(RANGEE_DE_LA_PAUSE, string.Join(SEPARATEUR, noms));
        }
    }
}
