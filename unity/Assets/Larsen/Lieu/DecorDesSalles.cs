using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Larsen
{
    // Une place du décor d'une salle : la clé du modèle au catalogue du Studio, sa place au sol (x, z, en mètres, depuis le
    // pivot de la salle), son angle autour de la verticale (en degrés) et sa taille, qui multiplie la boîte de sa clé.
    [Serializable]
    public sealed class PlaceDuDecor
    {
        [Tooltip("la clé du modèle au catalogue du Studio (decor:tertre, decor:feu-funeraire, decor:pilier-ampli)")]
        public string cle;
        [Tooltip("m : x du sol, depuis le pivot de la salle")]
        public float x;
        [Tooltip("m : z du sol, depuis le pivot de la salle")]
        public float z;
        [Tooltip("degrés : l'angle autour de la verticale")]
        public float angle;
        [Tooltip("la taille : elle multiplie le côté et la hauteur de la boîte de la clé ; au-dessus de 0")]
        public float taille;
    }

    // Le décor d'une salle : son nom (celui de son fichier, ou `depart`, `halte`, `boss`) et ses places.
    [Serializable]
    public sealed class DecorDUneSalle
    {
        [Tooltip("le nom du fichier de la salle (serie-1-salle-1 …), ou depart, halte, boss")]
        public string salle;
        public PlaceDuDecor[] places;
    }

    // La boîte d'une clé à taille 1, et la matière de sa forme simple quand le Studio n'a pas encore son modèle.
    [Serializable]
    public sealed class GabaritDUneCle
    {
        public string cle;
        [Tooltip("m : le côté de la boîte à taille 1")]
        public float cote;
        [Tooltip("m : la hauteur de la boîte à taille 1")]
        public float hauteur;
        [Tooltip("la matière de la forme simple de la clé, dans la palette du lieu")]
        public Material matiere;
    }

    // Le décor des salles : pour chaque fichier de salle de la run, pour le départ, la halte et le boss, la liste de ses
    // places ; la boîte et la matière de chaque clé ; le plafond de décors et de feux par salle ; la lumière d'un feu.
    // Aucun chiffre n'a de valeur dans le code : ils vivent dans `DecorDesSalles.asset`. `Fautes` dit ce qui empêche la
    // donnée d'être jouée.
    [CreateAssetMenu(menuName = "Larsen/Décor des salles", fileName = "DecorDesSalles")]
    public sealed class DecorDesSalles : ScriptableObject
    {
        public const string DEPART = "depart";
        public const string HALTE = "halte";
        public const string BOSS = "boss";
        // Les salles qui ne sont pas des fichiers de la run, et qui ont aussi leur décor.
        public static readonly string[] SALLES_HORS_DE_LA_RUN = { DEPART, HALTE, BOSS };

        [Header("Les salles")]
        [Tooltip("le décor de chaque salle : un par fichier de la run, plus depart, halte et boss")]
        public DecorDUneSalle[] salles;

        [Header("Les clés")]
        [Tooltip("la boîte et la matière de la forme simple de chaque clé")]
        public GabaritDUneCle[] gabarits;

        [Header("Les plafonds")]
        [Tooltip("le plus de décors posés dans une salle ; au-delà, les places suivantes ne se posent pas")]
        public int decorsParSalleAuPlus;
        [Tooltip("le plus de feux posés dans une salle : au plus le nombre de lumières qu'un objet reçoit dans le pipeline de rendu")]
        public int feuxParSalleAuPlus;

        [Header("La lumière d'un feu")]
        [Tooltip("m : la portée de la lumière d'un feu")]
        public float porteeDUnFeu;
        [Tooltip("l'intensité de la lumière d'un feu")]
        public float intensiteDUnFeu;
        [Tooltip("m : la hauteur de la lumière au-dessus du sol")]
        public float hauteurDeLaLumiereDUnFeu;

        // Le décor de la salle `nom` ; nul s'il n'en a pas.
        public DecorDUneSalle DecorDe(string nom)
        {
            if (nom == null || salles == null) return null;
            foreach (var decor in salles)
                if (decor != null && decor.salle == nom) return decor;
            return null;
        }

        // Le gabarit de la clé `cle` ; nul s'il n'en a pas.
        public GabaritDUneCle GabaritDe(string cle)
        {
            if (cle == null || gabarits == null) return null;
            foreach (var gabarit in gabarits)
                if (gabarit != null && gabarit.cle == cle) return gabarit;
            return null;
        }

        // Ce qui empêche le décor d'être joué, une phrase par faute : chaque salle de `fichiersDesSalles`, le départ, la halte
        // et le boss sans décor ; deux décors pour une même salle ; une clé sans gabarit ou que le décor ne connaît pas
        // (`FormesDuDecor.CLES`) ; un gabarit sans côté, hauteur ou matière ; une taille qui n'est pas au-dessus de 0 ; un
        // plafond dépassé ; deux salles au même arrangement, quel que soit l'ordre de leurs places ; un plafond ou une
        // lumière non réglés ; un plafond de feux au-delà de `lumieresParObjet`, les lumières qu'un objet reçoit. Une
        // fonction pure.
        public List<string> Fautes(IEnumerable<string> fichiersDesSalles, int lumieresParObjet)
        {
            var fautes = new List<string>();
            if (decorsParSalleAuPlus <= 0) fautes.Add("decorsParSalleAuPlus n'est pas réglé : aucune salle n'aurait de décor");
            if (feuxParSalleAuPlus <= 0) fautes.Add("feuxParSalleAuPlus n'est pas réglé : aucune salle n'aurait de feu");
            if (feuxParSalleAuPlus > lumieresParObjet)
                fautes.Add("feuxParSalleAuPlus (" + feuxParSalleAuPlus + ") dépasse les " + lumieresParObjet + " lumières qu'un objet reçoit : un feu n'éclairerait pas le sol");
            if (!(porteeDUnFeu > 0)) fautes.Add("porteeDUnFeu n'est pas réglée");
            if (!(intensiteDUnFeu > 0)) fautes.Add("intensiteDUnFeu n'est pas réglée");
            if (!(hauteurDeLaLumiereDUnFeu > 0)) fautes.Add("hauteurDeLaLumiereDUnFeu n'est pas réglée");

            var connues = new HashSet<string>();
            foreach (var gabarit in gabarits ?? new GabaritDUneCle[0])
            {
                if (gabarit == null) continue;
                if (!FormesDuDecor.CLES.Contains(gabarit.cle)) fautes.Add("le gabarit de « " + gabarit.cle + " » ne vise aucune clé du décor");
                if (!connues.Add(gabarit.cle)) fautes.Add("la clé « " + gabarit.cle + " » a deux gabarits");
                if (!(gabarit.cote > 0) || !(gabarit.hauteur > 0)) fautes.Add("le gabarit de « " + gabarit.cle + " » n'a pas de côté ou de hauteur au-dessus de 0");
                if (gabarit.matiere == null) fautes.Add("le gabarit de « " + gabarit.cle + " » n'a pas de matière pour sa forme simple");
            }

            var noms = new List<string>(fichiersDesSalles ?? new string[0]);
            noms.AddRange(SALLES_HORS_DE_LA_RUN);
            foreach (string nom in noms)
                if (DecorDe(nom) == null) fautes.Add("la salle « " + nom + " » n'a pas de décor");

            var vues = new HashSet<string>();
            var arrangements = new Dictionary<string, string>();
            foreach (var decor in salles ?? new DecorDUneSalle[0])
            {
                if (decor == null) continue;
                string nom = decor.salle;
                if (!vues.Add(nom)) fautes.Add("la salle « " + nom + " » a deux décors");
                var places = decor.places ?? new PlaceDuDecor[0];
                if (places.Length == 0) fautes.Add("la salle « " + nom + " » a un décor sans place");
                if (places.Length > decorsParSalleAuPlus) fautes.Add("la salle « " + nom + " » a " + places.Length + " décors, au-delà de decorsParSalleAuPlus (" + decorsParSalleAuPlus + ")");
                int feux = places.Count(p => p != null && p.cle == FormesDuDecor.CLE_FEU);
                if (feux > feuxParSalleAuPlus) fautes.Add("la salle « " + nom + " » a " + feux + " feux, au-delà de feuxParSalleAuPlus (" + feuxParSalleAuPlus + ")");
                for (int i = 0; i < places.Length; i++)
                {
                    var place = places[i];
                    if (place == null)
                    {
                        fautes.Add("la salle « " + nom + " » a une place vide, au rang " + i);
                        continue;
                    }
                    if (!connues.Contains(place.cle)) fautes.Add("la salle « " + nom + " » pose une clé inconnue, « " + place.cle + " », au rang " + i);
                    if (!(place.taille > 0)) fautes.Add("la salle « " + nom + " » a une taille qui n'est pas au-dessus de 0 (" + place.taille + "), au rang " + i);
                }
                string arrangement = Arrangement(places);
                if (arrangements.TryGetValue(arrangement, out string autre)) fautes.Add("les salles « " + autre + " » et « " + nom + " » ont le même arrangement");
                else arrangements[arrangement] = nom;
            }
            return fautes;
        }

        // L'arrangement d'une liste de places, sans leur ordre : chaque place écrite au centimètre et au dixième de degré,
        // triées.
        static string Arrangement(IEnumerable<PlaceDuDecor> places)
        {
            var ecrites = places.Where(p => p != null).Select(p => string.Join(" ", p.cle,
                p.x.ToString("0.00", CultureInfo.InvariantCulture), p.z.ToString("0.00", CultureInfo.InvariantCulture),
                p.angle.ToString("0.0", CultureInfo.InvariantCulture), p.taille.ToString("0.00", CultureInfo.InvariantCulture))).ToList();
            ecrites.Sort(StringComparer.Ordinal);
            return string.Join("|", ecrites);
        }
    }
}
