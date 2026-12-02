using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // La forme d'une attaque du boss en scène, sous le nom que le fichier de boss lui donne : la zone qu'elle frappe, ce
    // qu'elle retire au héros, et sa note. Quand elle frappe, et combien de temps elle s'annonce, c'est le fichier de boss
    // qui le dit, jamais elle. Un champ à 0 est sans objet pour sa forme : un couloir n'a pas de rayon, un disque n'a ni
    // longueur ni largeur, un coup qui ne part pas en avance n'a pas de trait.
    [Serializable]
    public struct AttaqueDuBossEnScene
    {
        [Tooltip("le nom de l'attaque dans le fichier de boss : frappe, salve, onde")]
        public string nom;
        [Tooltip("la forme de la zone frappée : un disque, ou un couloir droit vers le héros")]
        public FormeDeLaZone formeDeLaZone;
        [Tooltip("m : le rayon de la zone, pour un disque")]
        public float rayonDeLaZone;
        [Tooltip("m : la zone commence (couloir) ou a son centre (disque) à cette distance devant le boss, vers le héros ; 0 : centrée sur lui")]
        public float avanceeDeLaZone;
        [Tooltip("m : la longueur de la zone, pour un couloir")]
        public float longueurDeLaZone;
        [Tooltip("m : la largeur de la zone, pour un couloir")]
        public float largeurDeLaZone;
        [Tooltip("part d'un temps : le coup part du boss (son trait se voit et s'entend) cette part de temps avant de frapper ; 0 : il part en frappant")]
        public float avanceDuDepart;
        [Tooltip("points de vie que le héros perd s'il est touché")]
        public int degatsDuCoup;
        [Tooltip("Hz : la note de l'attaque, quand sa zone apparaît et quand son trait part")]
        public float frequenceDuSon;
        [Tooltip("le partiel sonne à la fréquence multipliée par ce rapport")]
        public float rapportDuPartielDuSon;
        [Tooltip("s")]
        public float dureeDuSon;
        [Tooltip("part de la pleine échelle")]
        public float volumeDuSon;

        // La recette que le cœur fabrique en son.
        public RecetteDuSonDeReussite RecetteDuSon() => new RecetteDuSonDeReussite
        {
            Frequence = frequenceDuSon,
            RapportDuPartiel = rapportDuPartielDuSon,
            Duree = dureeDuSon,
            Volume = volumeDuSon,
        };
    }

    // Les chiffres du boss en scène : son nom, sa marche, son corps et sa silhouette, la forme de ses trois attaques, le
    // dessin de ses zones et de sa barre. Ce qui se joue sur les temps (ses phases, ses coups, leur annonce, le renvoi,
    // l'étourdissement) vit dans le fichier de boss, que le cœur lit. Aucun chiffre n'a de valeur dans le code ; les
    // distances sont en mètres, les vitesses en mètres par seconde de jeu, les tailles de la barre en pixels de
    // référence de l'écran.
    [CreateAssetMenu(menuName = "Larsen/Réglages du boss", fileName = "ReglagesDuBoss")]
    public sealed class ReglagesDuBoss : ScriptableObject
    {
        [Header("Le type")]
        [Tooltip("le nom du boss au catalogue des ennemis : celui par lequel le Studio l'habille")]
        public string type;
        [Tooltip("le nom que l'écran de mort lui donne, avec son article : « le boss »")]
        public string nomALEcran;

        [Header("La marche")]
        [Tooltip("m/s : le boss marche droit sur le héros tant qu'aucune attaque n'est annoncée et qu'il ne chancelle pas")]
        public float vitesseDeMarche;

        [Header("Les attaques")]
        [Tooltip("une forme par attaque du fichier de boss, sous son nom")]
        public AttaqueDuBossEnScene[] attaques;

        [Header("Vie")]
        [Tooltip("s : le boss touché s'éclaire en blanc")]
        public float dureeDeLEclair;
        [Tooltip("degrés : quand sa part est vidée, le boss chancelle et penche de cet angle")]
        public float inclinaisonDuChancellement;
        [Tooltip("part d'un temps : le temps qu'il met à pencher, lu sur l'horloge audio")]
        public float tempsDeLInclinaison;

        [Header("La zone au sol")]
        [Tooltip("m : au-dessus du sol, pour ne pas s'y confondre")]
        public float hauteurDeLaZone;
        [Tooltip("m : la largeur du contour d'une zone")]
        public float epaisseurDuContour;
        [Tooltip("segments : en combien de pans un cercle d'une zone est découpé")]
        public int segmentsDeLaZone;
        [Tooltip("m : le rayon du trait qui court le long d'un couloir, du départ du coup à sa frappe")]
        public float rayonDuTrait;

        [Header("La silhouette")]
        [Tooltip("m : le rayon du corps, celui que le coup du héros touche et que les bords arrêtent")]
        public float rayonDuCorps;
        [Tooltip("m : la hauteur du corps, au moins deux fois son rayon")]
        public float hauteurDuCorps;
        [Tooltip("les formes simples qui dessinent le boss ; aucune silhouette d'ennemi ne s'y confond")]
        public PartieDeSilhouette[] silhouette;

        [Header("La barre")]
        [Tooltip("px : la largeur de la barre, ses quatre parts et leurs écarts compris")]
        public float largeurDeLaBarre;
        [Tooltip("px : la hauteur de la barre")]
        public float hauteurDeLaBarre;
        [Tooltip("px : du bas de l'écran au bas de la barre")]
        public float margeDeLaBarre;
        [Tooltip("px : l'écart entre deux parts")]
        public float ecartEntreLesParts;
        [Tooltip("la part entendue, ce qui lui reste : froide, jamais celle du danger")]
        public Color couleurDeLaPart;
        [Tooltip("le fond d'une part, ce qui en est perdu : froid et sombre")]
        public Color couleurDuFondDeLaPart;
        [Tooltip("une part vidée, ou une part qui attend sa phase : froide et éteinte")]
        public Color couleurDUnePartEteinte;

        // La forme de l'attaque `nom` ; faux si le boss ne sait pas la dessiner.
        public bool Attaque(string nom, out AttaqueDuBossEnScene attaque)
        {
            foreach (var a in attaques ?? Array.Empty<AttaqueDuBossEnScene>())
            {
                if (a.nom != nom) continue;
                attaque = a;
                return true;
            }
            attaque = default;
            return false;
        }

        // Les noms des attaques que le boss sait dessiner, dans l'ordre des réglages : le cœur refuse un fichier de boss qui
        // en joue une autre.
        public List<string> NomsDesAttaques()
        {
            var noms = new List<string>();
            foreach (var a in attaques ?? Array.Empty<AttaqueDuBossEnScene>())
                if (!string.IsNullOrEmpty(a.nom)) noms.Add(a.nom);
            return noms;
        }

        // Ce qui manque au boss pour être fabriqué et joué ; vide s'il est complet.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (string.IsNullOrEmpty(type)) fautes.Add("le boss n'a pas de type");
            if (string.IsNullOrEmpty(nomALEcran)) fautes.Add("le boss n'a pas de nom à l'écran");
            if (!(vitesseDeMarche > 0)) fautes.Add("le boss ne marche pas");
            if (!(rayonDuCorps > 0) || hauteurDuCorps < rayonDuCorps + rayonDuCorps) fautes.Add("le corps du boss n'a pas de mesures (un rayon, et une hauteur d'au moins deux rayons)");
            if (silhouette == null || silhouette.Length == 0) fautes.Add("la silhouette du boss est vide");
            if (attaques == null || attaques.Length == 0)
            {
                fautes.Add("le boss n'a aucune attaque");
                return fautes;
            }
            var vues = new HashSet<string>();
            for (int i = 0; i < attaques.Length; i++)
            {
                var a = attaques[i];
                string nom = string.IsNullOrEmpty(a.nom) ? "(sans nom, rang " + i + ")" : a.nom;
                if (string.IsNullOrEmpty(a.nom)) fautes.Add("l'attaque de rang " + i + " du boss n'a pas de nom");
                else if (!vues.Add(a.nom)) fautes.Add("deux attaques du boss s'appellent « " + a.nom + " »");
                bool disque = a.formeDeLaZone == FormeDeLaZone.Disque;
                if (disque && !(a.rayonDeLaZone > 0)) fautes.Add("l'attaque " + nom + " du boss : sa zone en disque n'a pas de rayon");
                if (!disque && (!(a.longueurDeLaZone > 0) || !(a.largeurDeLaZone > 0))) fautes.Add("l'attaque " + nom + " du boss : sa zone en couloir n'a pas de longueur ou de largeur");
                if (a.degatsDuCoup < 1) fautes.Add("l'attaque " + nom + " du boss ne retire rien au héros");
                if (!(a.dureeDuSon > 0) || !(a.frequenceDuSon > 0)) fautes.Add("l'attaque " + nom + " du boss n'a pas de note");
            }
            return fautes;
        }
    }
}
