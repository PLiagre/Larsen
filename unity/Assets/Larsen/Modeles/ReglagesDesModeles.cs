using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Larsen
{
    // Les réglages du chemin des modèles : la marge du saut de pose d'une boucle, la cadence à laquelle une animation
    // est lue pour la mesurer, le nom du dossier de Modeles/ que le héros porte, les fondus du héros sur son squelette
    // avec la marge de leur saut de pose, ce dont un fondu réduit au moins le saut d'une coupe sèche qui se voit, la vitesse maximale de l'élan de ses coups, l'arme qu'il tient comme une pièce à
    // part (sa longueur, son plafond, sa prise et son angle sur l'os de la main droite), les fondus des ennemis sur le leur
    // avec la marge de leur saut de pose et la vitesse maximale de leur annonce, la vitesse maximale d'un geste joué d'un
    // seul tenant (le dash, le coup reçu) et la durée du coup reçu du héros et d'un ennemi, sous un plafond commun, le dossier de Modeles/ que nomme chaque
    // type d'ennemi du catalogue (un type absent de la liste n'en exige pas), l'arme que ce type tient comme une pièce à
    // part et l'éclaircissement de son corps (une part, sous le plafond commun `partMaximaleDEclaircissement`, et un ton
    // froid, que le contrôle des modèles juge hors de la famille du danger), et celui que la veilleuse de la halte porte.
    // Aucun n'a de valeur dans le code : ils vivent dans `ReglagesDesModeles.asset`.
    [CreateAssetMenu(menuName = "Larsen/Réglages des modèles", fileName = "ReglagesDesModeles")]
    public sealed class ReglagesDesModeles : ScriptableObject
    {
        // Un type d'ennemi du catalogue, le dossier de Modeles/ qui porte son corps et ses gestes, et l'arme que ce type tient
        // comme une pièce à part quand son corps ne tient rien dans sa main droite : la clé de cette pièce au catalogue du
        // Studio (la lame d'essai tant qu'elle n'y est pas), sa longueur, sa prise et son angle sur l'os de la main droite.
        // Sans clé, le type ne reçoit aucune pièce. Son corps posé est éclairci : son ton est tiré vers `tonDEclaircissement`
        // pour la part `partDEclaircissement` (`EclaircissementDuCorps`), 0 pour un corps qui se lit tel qu'il est livré.
        [Serializable]
        public sealed class DossierDUnType
        {
            [Tooltip("le type d'ennemi du catalogue (contact, tireur, lourd…)")]
            public string type;
            [Tooltip("le nom du dossier de Modeles/ : il doit porter les sept gestes d'un ennemi et leur calage")]
            public string dossier;
            [Tooltip("la clé, au catalogue du Studio, de l'arme que ce type tient quand son corps ne tient rien dans sa main droite (arme:…) ; la lame d'essai tant que le Studio ne l'a pas livrée ; vide : aucune pièce")]
            public string arme;
            [Tooltip("mètres : de la main à la pointe, la longueur de l'arme tenue, au-dessus de 0 quand une arme est nommée")]
            public float longueurDeLArme;
            [Tooltip("mètres : la place de la poignée de l'arme tenue dans le repère de l'os de la main droite")]
            public Vector3 priseDeLArme;
            [Tooltip("degrés : la rotation de l'arme tenue dans le repère de l'os de la main droite (angles d'Euler), sa lame suivant son axe avant")]
            public Vector3 angleDeLArme;
            [Tooltip("part du ton du corps tirée vers tonDEclaircissement, de 0 (le ton livré) à partMaximaleDEclaircissement")]
            public float partDEclaircissement;
            [Tooltip("le ton froid (un os pâle, un gris bleuté) vers lequel le corps est éclairci ; jamais de la famille du danger")]
            public Color tonDEclaircissement = Color.white;

            // Vrai si ce type nomme une arme à tenir.
            public bool NommeUneArme => !string.IsNullOrWhiteSpace(arme);

            // La tenue de son arme.
            public ArmeTenue.Tenue Tenue => new ArmeTenue.Tenue { longueur = longueurDeLArme, prise = priseDeLArme, angle = angleDeLArme };
        }

        [Tooltip("fois : entre la dernière et la première image d'une boucle, le plus grand écart d'un os ne dépasse pas cette marge fois le plus grand écart entre deux images voisines, au moins 1")]
        public float margeDuSautDePose;
        [Tooltip("images par seconde : la cadence à laquelle une animation est lue pour mesurer son saut de pose, au-dessus de 0")]
        public int imagesParSecondeDeLaMesure;
        [Tooltip("le nom du dossier de Modeles/ que le héros porte : ce dossier doit porter les neuf gestes d'un héros et leur calage")]
        public string heros;
        [Tooltip("secondes de jeu : le fondu d'un geste vers une action (l'attaque, la spéciale, l'ultime, le dash, la parade, la chute), au-dessus de 0 ; plus court que l'élan le plus court, pour qu'une action se lise hors du fondu")]
        public float fonduVersUnGeste;
        [Tooltip("secondes de jeu : le fondu d'un geste vers le repos ou la course, et la montée et la descente du coup reçu du héros, au-dessus de 0")]
        public float fonduVersLeRepos;
        [Tooltip("fois : pendant un fondu, aucun os ne tourne en une image de plus que cette marge fois le plus grand écart entre deux images voisines des deux animations, au moins 1")]
        public float margeDuFondu;
        [Tooltip("fois : sur chaque passage où la coupe sèche se voit (au-delà d'une fois la référence), le fondu livré réduit le saut de la coupe sèche d'au moins ce facteur, au-dessus de 1")]
        public float reductionDuFondu;
        [Tooltip("secondes de jeu : le fondu d'un ennemi vers l'annonce, la projection ou la chute, et la montée de son coup reçu, au-dessus de 0")]
        public float fonduDUnEnnemiVersUnGeste;
        [Tooltip("secondes de jeu : le fondu d'un ennemi vers ses boucles, le repos, la marche ou l'étourdi, et la descente de son coup reçu, au-dessus de 0")]
        public float fonduDUnEnnemiVersUneBoucle;
        [Tooltip("fois : pendant un fondu d'un ennemi, aucun os ne tourne en une image de plus que cette marge fois le plus grand écart entre deux images voisines des deux animations, au moins 1")]
        public float margeDuFonduDUnEnnemi;
        [Tooltip("fois : l'élan d'un coup du héros ne joue jamais son animation à plus de cette vitesse ; un élan plus court part plus tard dans l'animation, au moins 1")]
        public float vitesseMaximaleDeLElan;
        [Tooltip("fois : la montée de l'annonce d'un ennemi, de son départ à l'instant de son coup, ne joue jamais son animation à plus de cette vitesse ; une annonce plus courte part plus tard dans l'animation, au moins 1")]
        public float vitesseMaximaleDeLAnnonce;
        [Tooltip("fois : un geste joué d'un seul tenant en une durée de jeu (le dash du héros, le coup reçu du héros et d'un ennemi) ne joue jamais sa portion de clip à plus de cette vitesse, au moins 1")]
        public float vitesseMaximaleDUnGeste;
        [Tooltip("secondes de jeu : la durée du coup reçu du héros, par-dessus le geste en cours, au-dessus de 0 et au plus dureeMaximaleDuCoupRecu")]
        public float dureeDuCoupRecu;
        [Tooltip("secondes du morceau : la durée du coup reçu d'un ennemi, par-dessus le geste en cours, au-dessus de 0 et au plus dureeMaximaleDuCoupRecu")]
        public float dureeDuCoupRecuDUnEnnemi;
        [Tooltip("secondes : le plafond commun de dureeDuCoupRecu et dureeDuCoupRecuDUnEnnemi, au-dessus de 0")]
        public float dureeMaximaleDuCoupRecu;
        [Tooltip("mètres : de la main à la pointe, la longueur de l'arme que le héros tient comme une pièce à part, au-dessus de 0 et au plus longueurMaximaleDeLArme")]
        public float longueurDeLArme;
        [Tooltip("mètres : le plafond de longueurDeLArme, au-dessus de 0 ; jamais plus que la portée du premier coup de la suite")]
        public float longueurMaximaleDeLArme;
        [Tooltip("mètres : la place de la poignée de l'arme tenue dans le repère de l'os de la main droite")]
        public Vector3 priseDeLArme;
        [Tooltip("degrés : la rotation de l'arme tenue dans le repère de l'os de la main droite (angles d'Euler), sa lame suivant son axe avant")]
        public Vector3 angleDeLArme;
        [Tooltip("le plafond de la part d'éclaircissement du corps de chaque type d'ennemi, au-dessus de 0 et au plus 1")]
        public float partMaximaleDEclaircissement;
        [Tooltip("pour chaque type d'ennemi qui a un corps à squelette, le dossier de Modeles/ qui le porte ; un type absent n'en exige pas")]
        public List<DossierDUnType> ennemis = new List<DossierDUnType>();
        [Tooltip("le nom du dossier de Modeles/ que la veilleuse de la halte porte : ce dossier doit porter son repos, et lui seul, et son calage")]
        public string veilleuse;

        // Le dossier que nomme le type `type` ; nul s'il n'en nomme pas.
        public string DossierDuType(string type) => ennemis?.FirstOrDefault(e => e != null && e.type == type)?.dossier;

        // Ce que les réglages disent du type `type` ; nul s'ils n'en disent rien.
        public DossierDUnType DuType(string type) => ennemis?.FirstOrDefault(e => e != null && e.type == type);

        // Vrai si `dossier` est nommé pour un type d'ennemi.
        public bool EstLeDossierDUnEnnemi(string dossier) =>
            !string.IsNullOrWhiteSpace(dossier) && ennemis != null && ennemis.Any(e => e != null && e.dossier == dossier);

        // Ce qui rend ces réglages faux, une ligne par champ fautif ; vide s'ils sont bons.
        public List<string> Fautes()
        {
            var fautes = new List<string>();
            if (!(margeDuSautDePose >= 1)) fautes.Add("margeDuSautDePose : " + margeDuSautDePose + ", il faut au moins 1");
            if (imagesParSecondeDeLaMesure <= 0) fautes.Add("imagesParSecondeDeLaMesure : " + imagesParSecondeDeLaMesure + ", il faut plus de 0");
            if (string.IsNullOrWhiteSpace(heros)) fautes.Add("heros : « " + heros + " », il faut le nom d'un dossier de Modeles/");
            if (!(fonduVersUnGeste > 0)) fautes.Add("fonduVersUnGeste : " + fonduVersUnGeste + " s, il faut plus de 0");
            if (!(fonduVersLeRepos > 0)) fautes.Add("fonduVersLeRepos : " + fonduVersLeRepos + " s, il faut plus de 0");
            if (!(margeDuFondu >= 1)) fautes.Add("margeDuFondu : " + margeDuFondu + ", il faut au moins 1");
            if (!(reductionDuFondu > 1)) fautes.Add("reductionDuFondu : " + reductionDuFondu + ", il faut plus de 1");
            if (!(fonduDUnEnnemiVersUnGeste > 0)) fautes.Add("fonduDUnEnnemiVersUnGeste : " + fonduDUnEnnemiVersUnGeste + " s, il faut plus de 0");
            if (!(fonduDUnEnnemiVersUneBoucle > 0)) fautes.Add("fonduDUnEnnemiVersUneBoucle : " + fonduDUnEnnemiVersUneBoucle + " s, il faut plus de 0");
            if (!(margeDuFonduDUnEnnemi >= 1)) fautes.Add("margeDuFonduDUnEnnemi : " + margeDuFonduDUnEnnemi + ", il faut au moins 1");
            if (!(vitesseMaximaleDeLElan >= 1)) fautes.Add("vitesseMaximaleDeLElan : " + vitesseMaximaleDeLElan + ", il faut au moins 1");
            if (!(vitesseMaximaleDeLAnnonce >= 1)) fautes.Add("vitesseMaximaleDeLAnnonce : " + vitesseMaximaleDeLAnnonce + ", il faut au moins 1");
            if (!(vitesseMaximaleDUnGeste >= 1)) fautes.Add("vitesseMaximaleDUnGeste : " + vitesseMaximaleDUnGeste + ", il faut au moins 1");
            if (!(dureeMaximaleDuCoupRecu > 0)) fautes.Add("dureeMaximaleDuCoupRecu : " + dureeMaximaleDuCoupRecu + " s, il faut plus de 0");
            if (!(dureeDuCoupRecu > 0)) fautes.Add("dureeDuCoupRecu : " + dureeDuCoupRecu + " s, il faut plus de 0");
            else if (dureeDuCoupRecu > dureeMaximaleDuCoupRecu) fautes.Add("dureeDuCoupRecu : " + dureeDuCoupRecu + " s, au-delà de dureeMaximaleDuCoupRecu (" + dureeMaximaleDuCoupRecu + " s)");
            if (!(dureeDuCoupRecuDUnEnnemi > 0)) fautes.Add("dureeDuCoupRecuDUnEnnemi : " + dureeDuCoupRecuDUnEnnemi + " s, il faut plus de 0");
            else if (dureeDuCoupRecuDUnEnnemi > dureeMaximaleDuCoupRecu)
                fautes.Add("dureeDuCoupRecuDUnEnnemi : " + dureeDuCoupRecuDUnEnnemi + " s, au-delà de dureeMaximaleDuCoupRecu (" + dureeMaximaleDuCoupRecu + " s)");
            if (!(longueurMaximaleDeLArme > 0)) fautes.Add("longueurMaximaleDeLArme : " + longueurMaximaleDeLArme + " m, il faut plus de 0");
            if (!(longueurDeLArme > 0)) fautes.Add("longueurDeLArme : " + longueurDeLArme + " m, il faut plus de 0");
            else if (longueurDeLArme > longueurMaximaleDeLArme) fautes.Add("longueurDeLArme : " + longueurDeLArme + " m, au-delà de longueurMaximaleDeLArme (" + longueurMaximaleDeLArme + " m)");
            if (!EstFini(priseDeLArme)) fautes.Add("priseDeLArme : " + priseDeLArme + ", il faut une place finie");
            if (!EstFini(angleDeLArme)) fautes.Add("angleDeLArme : " + angleDeLArme + ", il faut des angles finis");
            if (!(partMaximaleDEclaircissement > 0 && partMaximaleDEclaircissement <= 1))
                fautes.Add("partMaximaleDEclaircissement : " + partMaximaleDEclaircissement + ", il faut plus de 0 et au plus 1");
            var types = new HashSet<string>();
            foreach (var e in ennemis ?? new List<DossierDUnType>())
            {
                if (e == null || string.IsNullOrWhiteSpace(e.type)) fautes.Add("ennemis : un dossier sans type d'ennemi");
                else if (!types.Add(e.type)) fautes.Add("ennemis : le type « " + e.type + " » est nommé deux fois");
                if (e != null && string.IsNullOrWhiteSpace(e.dossier)) fautes.Add("ennemis : le type « " + e.type + " » ne nomme pas de dossier de Modeles/");
                if (e != null && !(e.partDEclaircissement >= 0))
                    fautes.Add("ennemis : le type « " + e.type + " » : partDEclaircissement : " + e.partDEclaircissement + ", il faut au moins 0");
                else if (e != null && e.partDEclaircissement > partMaximaleDEclaircissement)
                    fautes.Add("ennemis : le type « " + e.type + " » : partDEclaircissement : " + e.partDEclaircissement + ", au-delà de partMaximaleDEclaircissement (" + partMaximaleDEclaircissement + ")");
                if (e == null || !e.NommeUneArme) continue;
                if (!(e.longueurDeLArme > 0)) fautes.Add("ennemis : le type « " + e.type + " » : longueurDeLArme : " + e.longueurDeLArme + " m, il faut plus de 0");
                if (!EstFini(e.priseDeLArme)) fautes.Add("ennemis : le type « " + e.type + " » : priseDeLArme : " + e.priseDeLArme + ", il faut une place finie");
                if (!EstFini(e.angleDeLArme)) fautes.Add("ennemis : le type « " + e.type + " » : angleDeLArme : " + e.angleDeLArme + ", il faut des angles finis");
            }
            if (string.IsNullOrWhiteSpace(veilleuse)) fautes.Add("veilleuse : « " + veilleuse + " », il faut le nom d'un dossier de Modeles/");
            else if (veilleuse == heros || EstLeDossierDUnEnnemi(veilleuse)) fautes.Add("veilleuse : « " + veilleuse + " » est déjà le dossier du héros ou d'un ennemi");
            return fautes;
        }

        static bool EstFini(Vector3 v) => !float.IsNaN(v.x + v.y + v.z) && !float.IsInfinity(v.x + v.y + v.z);
    }
}
