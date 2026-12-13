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
        [Tooltip("la taille : elle multiplie la boîte de la clé ; au-dessus de 0")]
        public float taille;
    }

    // Le décor d'une salle : son nom (celui de son fichier, ou `halte`, `boss`) et ses places.
    [Serializable]
    public sealed class DecorDUneSalle
    {
        [Tooltip("le nom du fichier de la salle (serie-1-salle-1 …), ou halte, boss")]
        public string salle;
        public PlaceDuDecor[] places;
    }

    // La boîte d'une clé à taille 1 (son côté, en x, sa hauteur, et son épaisseur, en z, dans le repère de sa place), et la
    // matière de sa forme simple quand le Studio n'a pas encore son modèle.
    [Serializable]
    public sealed class GabaritDUneCle
    {
        public string cle;
        [Tooltip("m : le côté de la boîte à taille 1, en x ; la longueur d'un tronçon de muret")]
        public float cote;
        [Tooltip("m : la hauteur de la boîte à taille 1")]
        public float hauteur;
        [Tooltip("m : l'épaisseur de la boîte à taille 1, en z ; égale au côté pour une clé posée sur une place")]
        public float epaisseur;
        [Tooltip("la matière de la forme simple de la clé, dans la palette du lieu")]
        public Material matiere;

        // La boîte de la clé à la taille `taille` : côté × hauteur × épaisseur.
        public Vector3 Boite(float taille) => new Vector3(cote, hauteur, epaisseur) * taille;
    }

    // Un bord d'un enclos : nord (z +), est (x +), sud (z −), ouest (x −), depuis le pivot de la salle.
    public enum BordDeLEnclos { Nord, Est, Sud, Ouest }

    // L'enclos d'une salle : la matière de son sol, posée sur le sol de la scène tant que son décor l'est, et la taille des
    // tronçons de muret qui habillent chacun de ses quatre bords. La taille multiplie la boîte de `decor:muret`. Le sud et
    // l'ouest sont du côté de la caméra.
    [Serializable]
    public sealed class EnclosDUneSalle
    {
        [Tooltip("le nom du fichier de la salle (serie-1-salle-1 …)")]
        public string salle;
        [Tooltip("la matière du sol de l'enclos, distincte du champ de neige")]
        public Material matiereDuSol;
        [Tooltip("la taille des murets du bord nord")]
        public float tailleNord;
        [Tooltip("la taille des murets du bord est")]
        public float tailleEst;
        [Tooltip("la taille des murets du bord sud, du côté de la caméra")]
        public float tailleSud;
        [Tooltip("la taille des murets du bord ouest, du côté de la caméra")]
        public float tailleOuest;
    }

    // Le décor des salles : pour chaque fichier de salle de la run, pour la halte et le boss, la liste de ses places ; la
    // salle dont le décor est posé avant le cercle ; l'enclos des salles qui en ont un ; la boîte et la matière de chaque
    // clé ; le plafond de décors, de feux et de murets par salle, et la hauteur d'un muret ; la lumière d'un feu ; l'écart
    // de clarté entre le sol d'un enclos et le champ. Aucun chiffre n'a de valeur dans le code : ils vivent dans
    // `DecorDesSalles.asset`. `Fautes` dit ce qui empêche la donnée d'être jouée.
    [CreateAssetMenu(menuName = "Larsen/Décor des salles", fileName = "DecorDesSalles")]
    public sealed class DecorDesSalles : ScriptableObject
    {
        public const string HALTE = "halte";
        public const string BOSS = "boss";
        // Les salles qui ne sont pas des fichiers de la run, et qui ont aussi leur décor.
        public static readonly string[] SALLES_HORS_DE_LA_RUN = { HALTE, BOSS };

        [Header("Les salles")]
        [Tooltip("le décor de chaque salle : un par fichier de la run, plus halte et boss")]
        public DecorDUneSalle[] salles;
        [Tooltip("le fichier de salle de la run dont le décor est posé avant le cercle : le départ et cette salle sont le même endroit")]
        public string salleDuDepart;
        [Tooltip("l'enclos des salles qui en ont un : la matière du sol et la taille des murets de chaque bord")]
        public EnclosDUneSalle[] enclos;

        [Header("Les clés")]
        [Tooltip("la boîte et la matière de la forme simple de chaque clé")]
        public GabaritDUneCle[] gabarits;

        [Header("Les plafonds")]
        [Tooltip("le plus de décors posés dans une salle ; au-delà, les places suivantes ne se posent pas. Les murets n'y comptent pas")]
        public int decorsParSalleAuPlus;
        [Tooltip("le plus de feux posés dans une salle : au plus le nombre de lumières qu'un objet reçoit dans le pipeline de rendu")]
        public int feuxParSalleAuPlus;
        [Tooltip("le plus de tronçons de muret posés dans une salle ; au-delà, les suivants ne se posent pas")]
        public int muretsAuPlus;
        [Tooltip("m : la plus grande hauteur d'un muret du côté de la caméra (sud et ouest)")]
        public float hauteurDUnMuretCoteCameraAuPlus;
        [Tooltip("m : la plus grande hauteur d'un muret des autres bords (nord et est)")]
        public float hauteurDUnMuretAuPlus;

        [Header("Le sol d'un enclos")]
        [Tooltip("le plus petit rapport de clarté (WCAG), mesuré sur l'image, entre le sol d'un enclos et le champ de neige")]
        public float contrasteDuSol;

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

        // L'enclos de la salle `nom` ; nul si elle n'en a pas.
        public EnclosDUneSalle EnclosDe(string nom)
        {
            if (nom == null || enclos == null) return null;
            foreach (var e in enclos)
                if (e != null && e.salle == nom) return e;
            return null;
        }

        // La plus grande hauteur permise à un muret du bord `bord` : `hauteurDUnMuretCoteCameraAuPlus` au sud et à l'ouest,
        // du côté de la caméra, `hauteurDUnMuretAuPlus` ailleurs.
        public float HauteurDUnMuretAuPlus(BordDeLEnclos bord) =>
            bord == BordDeLEnclos.Sud || bord == BordDeLEnclos.Ouest ? hauteurDUnMuretCoteCameraAuPlus : hauteurDUnMuretAuPlus;

        // Ce qui empêche le décor d'être joué, une phrase par faute : chaque salle de `fichiersDesSalles`, la halte et le boss
        // sans décor ; deux décors pour une même salle ; une salle du départ qui n'est pas un fichier de la run ; une clé sans
        // gabarit ou que le décor ne connaît pas (`FormesDuDecor.CLES`) ; un muret posé sur une place ; un gabarit sans côté,
        // hauteur, épaisseur ou matière ; une taille qui n'est pas au-dessus de 0 ; un plafond dépassé ; deux salles au même
        // arrangement, quel que soit l'ordre de leurs places ; un plafond, une hauteur de muret, une lumière ou l'écart de
        // clarté du sol non réglés ; un plafond de feux au-delà de `lumieresParObjet`, les lumières qu'un objet reçoit ; un
        // enclos sur une salle sans décor, deux enclos pour une salle, un enclos sans matière du sol, sans gabarit de muret,
        // avec une taille qui n'est pas au-dessus de 0 ou qui fait passer un muret au-dessus de la hauteur permise à son
        // bord. Une fonction pure.
        public List<string> Fautes(IEnumerable<string> fichiersDesSalles, int lumieresParObjet)
        {
            var fautes = new List<string>();
            if (decorsParSalleAuPlus <= 0) fautes.Add("decorsParSalleAuPlus n'est pas réglé : aucune salle n'aurait de décor");
            if (feuxParSalleAuPlus <= 0) fautes.Add("feuxParSalleAuPlus n'est pas réglé : aucune salle n'aurait de feu");
            if (feuxParSalleAuPlus > lumieresParObjet)
                fautes.Add("feuxParSalleAuPlus (" + feuxParSalleAuPlus + ") dépasse les " + lumieresParObjet + " lumières qu'un objet reçoit : un feu n'éclairerait pas le sol");
            if (muretsAuPlus <= 0) fautes.Add("muretsAuPlus n'est pas réglé : aucun enclos n'aurait de muret");
            if (!(hauteurDUnMuretCoteCameraAuPlus > 0)) fautes.Add("hauteurDUnMuretCoteCameraAuPlus n'est pas réglée");
            if (!(hauteurDUnMuretAuPlus > 0)) fautes.Add("hauteurDUnMuretAuPlus n'est pas réglée");
            if (!(contrasteDuSol > 1)) fautes.Add("contrasteDuSol n'est pas réglé au-dessus de 1 : le sol d'un enclos pourrait se confondre avec le champ");
            if (!(porteeDUnFeu > 0)) fautes.Add("porteeDUnFeu n'est pas réglée");
            if (!(intensiteDUnFeu > 0)) fautes.Add("intensiteDUnFeu n'est pas réglée");
            if (!(hauteurDeLaLumiereDUnFeu > 0)) fautes.Add("hauteurDeLaLumiereDUnFeu n'est pas réglée");

            var connues = new HashSet<string>();
            foreach (var gabarit in gabarits ?? new GabaritDUneCle[0])
            {
                if (gabarit == null) continue;
                if (!FormesDuDecor.CLES.Contains(gabarit.cle)) fautes.Add("le gabarit de « " + gabarit.cle + " » ne vise aucune clé du décor");
                if (!connues.Add(gabarit.cle)) fautes.Add("la clé « " + gabarit.cle + " » a deux gabarits");
                if (!(gabarit.cote > 0) || !(gabarit.hauteur > 0) || !(gabarit.epaisseur > 0)) fautes.Add("le gabarit de « " + gabarit.cle + " » n'a pas de côté, de hauteur ou d'épaisseur au-dessus de 0");
                if (gabarit.matiere == null) fautes.Add("le gabarit de « " + gabarit.cle + " » n'a pas de matière pour sa forme simple");
            }

            var fichiers = new List<string>(fichiersDesSalles ?? new string[0]);
            var noms = new List<string>(fichiers);
            noms.AddRange(SALLES_HORS_DE_LA_RUN);
            foreach (string nom in noms)
                if (DecorDe(nom) == null) fautes.Add("la salle « " + nom + " » n'a pas de décor");
            if (string.IsNullOrEmpty(salleDuDepart)) fautes.Add("salleDuDepart n'est pas réglée : aucun décor ne serait posé avant le cercle");
            else if (!fichiers.Contains(salleDuDepart)) fautes.Add("la salle du départ « " + salleDuDepart + " » n'est pas un fichier de la run");

            var gabaritDuMuret = GabaritDe(FormesDuDecor.CLE_MURET);
            var enclosVus = new HashSet<string>();
            foreach (var e in enclos ?? new EnclosDUneSalle[0])
            {
                if (e == null) continue;
                string nom = e.salle;
                if (!enclosVus.Add(nom ?? "")) fautes.Add("la salle « " + nom + " » a deux enclos");
                if (DecorDe(nom) == null) fautes.Add("l'enclos de « " + nom + " » vise une salle sans décor");
                if (e.matiereDuSol == null) fautes.Add("l'enclos de « " + nom + " » n'a pas de matière du sol");
                if (gabaritDuMuret == null) fautes.Add("l'enclos de « " + nom + " » n'a pas de gabarit de « " + FormesDuDecor.CLE_MURET + " » pour ses murets");
                foreach (BordDeLEnclos bord in BORDS)
                {
                    float taille = TailleDuBord(e, bord);
                    if (!(taille > 0))
                    {
                        fautes.Add("l'enclos de « " + nom + " » a une taille qui n'est pas au-dessus de 0 au bord " + bord + " (" + taille + ")");
                        continue;
                    }
                    if (gabaritDuMuret == null) continue;
                    float hauteur = gabaritDuMuret.hauteur * taille;
                    float plafond = HauteurDUnMuretAuPlus(bord);
                    if (hauteur > plafond + TOLERANCE_DE_HAUTEUR_M)
                        fautes.Add("l'enclos de « " + nom + " » a des murets de " + hauteur.ToString("0.00", CultureInfo.InvariantCulture) + " m au bord " + bord
                            + ", au-dessus des " + plafond.ToString("0.00", CultureInfo.InvariantCulture) + " m permis à ce bord");
                }
            }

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
                    if (place.cle == FormesDuDecor.CLE_MURET) fautes.Add("la salle « " + nom + " » pose un muret sur une place, au rang " + i + " : les murets habillent les bords de son enclos");
                    else if (!connues.Contains(place.cle)) fautes.Add("la salle « " + nom + " » pose une clé inconnue, « " + place.cle + " », au rang " + i);
                    if (!(place.taille > 0)) fautes.Add("la salle « " + nom + " » a une taille qui n'est pas au-dessus de 0 (" + place.taille + "), au rang " + i);
                }
                string arrangement = Arrangement(places);
                if (arrangements.TryGetValue(arrangement, out string autre)) fautes.Add("les salles « " + autre + " » et « " + nom + " » ont le même arrangement");
                else arrangements[arrangement] = nom;
            }
            return fautes;
        }

        // Les quatre bords d'un enclos, dans l'ordre de ses tailles.
        public static readonly BordDeLEnclos[] BORDS = { BordDeLEnclos.Nord, BordDeLEnclos.Est, BordDeLEnclos.Sud, BordDeLEnclos.Ouest };

        // L'écart sous lequel deux hauteurs de muret sont égales : un muret à taille 1 vaut exactement le plafond.
        const float TOLERANCE_DE_HAUTEUR_M = 1e-4f;

        // La taille des murets du bord `bord` de l'enclos `e`.
        public static float TailleDuBord(EnclosDUneSalle e, BordDeLEnclos bord)
        {
            switch (bord)
            {
                case BordDeLEnclos.Nord: return e.tailleNord;
                case BordDeLEnclos.Est: return e.tailleEst;
                case BordDeLEnclos.Sud: return e.tailleSud;
                default: return e.tailleOuest;
            }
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
