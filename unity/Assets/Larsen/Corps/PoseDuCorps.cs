using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // La pose d'un habit : un mouvement du corps entier, autour de ses pieds, jamais du corps qui touche. Aucun modèle n'a
    // de squelette : l'habit avance, monte, penche, roule, tourne sur lui-même et s'écrase. Une pose se lit dans le repère
    // du corps, les pieds à l'origine, y vers le haut et z devant lui ; la pose nulle est le repos.
    //   - Un point de l'habit est écrasé (à volume gardé), puis penché, roulé et tourné autour des pieds, puis déplacé.
    //   - Le débord d'une pose est la plus grande distance dont elle sort de son cylindre un point de l'enveloppe du corps :
    //     ses pieds, sa taille et sa tête, au centre et aux quatre points de leur cercle. Tourner sur soi ne déborde pas.
    //   - L'écart d'une pose est le plus grand déplacement de ces mêmes points : il dit si l'habit a quitté son repos.
    //   - `Borner` ramène une pose qui déborde au-delà du plafond vers le repos, par dichotomie sur sa part, jusqu'à tenir.
    // Les gestes se lisent ici sans scène ni image : le héros sur son automate, en secondes de jeu ; les ennemis et le boss
    // sur leur annonce, en instants de l'horloge audio. Aucun chiffre n'y est écrit : ils viennent des réglages.
    [Serializable]
    public struct PoseDuCorps
    {
        [Tooltip("m : l'habit avance devant le corps ; il recule si c'est négatif")]
        public float avancee;
        [Tooltip("m : l'habit monte ; il s'enfonce si c'est négatif")]
        public float elevation;
        [Tooltip("degrés : l'habit penche en avant autour de ses pieds ; en arrière si c'est négatif")]
        public float inclinaison;
        [Tooltip("degrés : l'habit penche sur le côté autour de ses pieds")]
        public float roulis;
        [Tooltip("degrés : l'habit tourne sur lui-même, autour de l'axe du corps")]
        public float rotation;
        [Tooltip("part de la hauteur : l'habit s'écrase si c'est positif, s'étire si c'est négatif, à volume gardé ; sous 1")]
        public float ecrasement;

        public static PoseDuCorps Repos => default;

        // La moitié : d'une hauteur à sa mi-hauteur, d'un intervalle à son milieu.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;
        // Les hauteurs de l'enveloppe, en part de la hauteur du corps : les pieds, la taille, la tête.
        static readonly float[] HAUTEURS = { 0, MOITIE, 1 };
        // Les points de chaque hauteur : son centre, et les quatre points de son cercle.
        static readonly Vector3[] DIRECTIONS = { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };

        public static PoseDuCorps operator *(PoseDuCorps p, float part) => new PoseDuCorps
        {
            avancee = p.avancee * part,
            elevation = p.elevation * part,
            inclinaison = p.inclinaison * part,
            roulis = p.roulis * part,
            rotation = p.rotation * part,
            ecrasement = p.ecrasement * part,
        };

        public static PoseDuCorps operator +(PoseDuCorps a, PoseDuCorps b) => new PoseDuCorps
        {
            avancee = a.avancee + b.avancee,
            elevation = a.elevation + b.elevation,
            inclinaison = a.inclinaison + b.inclinaison,
            roulis = a.roulis + b.roulis,
            rotation = a.rotation + b.rotation,
            ecrasement = a.ecrasement + b.ecrasement,
        };

        // Le déplacement des pieds, dans le repère du corps.
        public Vector3 Deplacement => new Vector3(0, elevation, avancee);
        // Penché, roulé, puis tourné sur lui-même.
        public Quaternion Tournure => Quaternion.Euler(inclinaison, rotation, roulis);
        // L'écrasement à volume gardé : la hauteur se multiplie par 1 − écrasement, la largeur par sa racine inverse. Une
        // hauteur nulle ou négative est tenue au plus petit flottant : un tel habit déborde, et la borne le ramène.
        public Vector3 Echelle
        {
            get
            {
                float haut = Mathf.Max(1 - ecrasement, Mathf.Epsilon);
                float large = 1 / Mathf.Sqrt(haut);
                return new Vector3(large, haut, large);
            }
        }

        // Le point `point` du repère des pieds, porté par la pose.
        public Vector3 Appliquer(Vector3 point) => Deplacement + Tournure * Vector3.Scale(Echelle, point);

        // Le plus grand déplacement d'un point de l'enveloppe d'un corps de `hauteur` et de `rayon` : 0 au repos.
        public static float Ecart(PoseDuCorps pose, float hauteur, float rayon)
        {
            float ecart = 0;
            foreach (var point in Enveloppe(hauteur, rayon))
                ecart = Mathf.Max(ecart, Vector3.Distance(pose.Appliquer(point), point));
            return ecart;
        }

        // La plus grande distance dont la pose sort un point de l'enveloppe du cylindre du corps (son rayon, du sol à sa
        // hauteur) : 0 au repos, et pour un corps qui tourne sur lui-même.
        public static float Debord(PoseDuCorps pose, float hauteur, float rayon)
        {
            float debord = 0;
            foreach (var point in Enveloppe(hauteur, rayon))
            {
                var porte = pose.Appliquer(point);
                float aCote = Mathf.Max(0, new Vector2(porte.x, porte.z).magnitude - rayon);
                float auDessus = Mathf.Max(0, Mathf.Max(-porte.y, porte.y - hauteur));
                debord = Mathf.Max(debord, new Vector2(aCote, auDessus).magnitude);
            }
            return debord;
        }

        // La pose elle-même si elle ne déborde pas au-delà de `debordMaximal` ; sinon la plus grande part d'elle qui tient,
        // cherchée par `iterations` dichotomies entre le repos (qui tient toujours) et la pose entière.
        public static PoseDuCorps Borner(PoseDuCorps pose, float hauteur, float rayon, float debordMaximal, int iterations)
        {
            if (!(Debord(pose, hauteur, rayon) > debordMaximal)) return pose;
            float tient = 0;
            float deborde = 1;
            for (int i = 0; i < iterations; i++)
            {
                float milieu = (tient + deborde) * MOITIE;
                if (Debord(pose * milieu, hauteur, rayon) > debordMaximal) deborde = milieu;
                else tient = milieu;
            }
            return pose * tient;
        }

        static System.Collections.Generic.IEnumerable<Vector3> Enveloppe(float hauteur, float rayon)
        {
            foreach (var part in HAUTEURS)
                foreach (var direction in DIRECTIONS)
                    yield return Vector3.up * (hauteur * part) + direction * rayon;
        }

        // La part d'une montée de `duree` au bout de `temps` : de 0 à 1 en ligne droite, 1 ensuite ; 1 tout de suite pour
        // une durée nulle.
        public static float Montee(float temps, float duree) => duree > 0 ? Mathf.Clamp01(temps / duree) : 1;

        // Ce qui reste d'une descente de `duree` au bout de `temps` : de 1 à 0.
        public static float Reste(float temps, float duree) => 1 - Montee(temps, duree);

        // Une bosse de `duree` : 0 au départ, 1 à mi-chemin, 0 au bout et au-delà.
        public static float Bosse(float temps, float duree) =>
            duree > 0 && temps > 0 && temps < duree ? Mathf.Sin(Mathf.PI * temps / duree) : 0;

        // La pose du héros dans l'état `etat`, `temps` secondes de jeu après y être entré, telle que son automate la tient :
        //   - l'attaque, la spéciale et l'ultime montent vers leur plein depuis la pression, en la durée de leur geste, à
        //     travers leur élan et leur coup ; leur récupération rend le repos en sa durée ;
        //   - le dash monte en la durée de son geste et redescend de même avant sa fin ;
        //   - la parade monte en la durée de son geste ; sa récupération rend le repos en sa durée ;
        //   - libre, le héros est au repos.
        // Les durées des états sont celles de `heros` ; les amplitudes et les montées, celles de `corps`.
        public static PoseDuCorps DuHeros(EtatDuHeros etat, float temps, ReglagesDuHeros heros, ReglagesDesCorps corps)
        {
            switch (etat)
            {
                case EtatDuHeros.Elan:
                    return Arme(corps.attaque, temps);
                case EtatDuHeros.Coup:
                    return Arme(corps.attaque, heros.dureeDeLElan + temps);
                case EtatDuHeros.Recuperation:
                    return Arme(corps.attaque, heros.dureeDeLElan + heros.dureeDuCoup) * Reste(temps, heros.dureeDeLaRecuperation);
                case EtatDuHeros.ElanDeLaSpeciale:
                    return Arme(corps.speciale, temps);
                case EtatDuHeros.CoupDeLaSpeciale:
                    return Arme(corps.speciale, heros.dureeDeLElanDeLaSpeciale + temps);
                case EtatDuHeros.RecuperationDeLaSpeciale:
                    return Arme(corps.speciale, heros.dureeDeLElanDeLaSpeciale + heros.dureeDuCoupDeLaSpeciale) * Reste(temps, heros.dureeDeLaRecuperationDeLaSpeciale);
                case EtatDuHeros.ElanDeLUltime:
                    return Arme(corps.ultime, temps);
                case EtatDuHeros.CoupDeLUltime:
                    return Arme(corps.ultime, heros.dureeDeLElanDeLUltime + temps);
                case EtatDuHeros.RecuperationDeLUltime:
                    return Arme(corps.ultime, heros.dureeDeLElanDeLUltime + heros.dureeDuCoupDeLUltime) * Reste(temps, heros.dureeDeLaRecuperationDeLUltime);
                case EtatDuHeros.Dash:
                    return corps.dash.pleine * Mathf.Min(Montee(temps, corps.dash.duree), Montee(heros.dureeDuDash - temps, corps.dash.duree));
                case EtatDuHeros.Parade:
                    return Arme(corps.parade, temps);
                case EtatDuHeros.RecuperationDeLaParade:
                    return Arme(corps.parade, heros.dureeDeLaParade) * Reste(temps, heros.dureeDeLaRecuperationDeLaParade);
                default:
                    return Repos;
            }
        }

        // Le geste `geste`, `temps` secondes après son départ : sa montée vers le plein.
        static PoseDuCorps Arme(GesteDuCorps geste, float temps) => geste.pleine * Montee(temps, geste.duree);

        // Le recul du héros touché, `depuis` secondes de jeu après le coup reçu : une bosse de la durée de son geste.
        public static PoseDuCorps CoupRecu(float depuis, ReglagesDesCorps corps) => corps.coupRecu.pleine * Bosse(depuis, corps.coupRecu.duree);

        // Le héros qui s'effondre, `depuis` secondes de jeu après sa chute : il monte vers le plein en la durée de son
        // geste, et y reste.
        public static PoseDuCorps Chute(float depuis, ReglagesDesCorps corps) => Arme(corps.chute, depuis);

        // La part de la pose d'annonce de `attaque` à l'instant audio `instant` : 0 jusqu'au début de l'annonce, puis en
        // ligne droite jusqu'à 1 à l'instant de la frappe, comme le remplissage de sa zone ; après la frappe, ce qui reste
        // de la détente de `dureeDeLaDetente` secondes du morceau.
        public static float PartDeLAnnonce(AttaqueDeLEnnemi attaque, double instant, double dureeDeLaDetente)
        {
            if (instant < attaque.InstantDeLaFrappe) return attaque.PartRemplie(instant);
            return dureeDeLaDetente > 0 ? (float)Math.Max(0, 1 - (instant - attaque.InstantDeLaFrappe) / dureeDeLaDetente) : 0;
        }

        // La pose d'annonce de `attaque` à l'instant audio `instant`, avec les gestes de son type : la pose armée, à la part
        // de l'annonce ; le recul en entier dès que le tir part (le contretemps), pour un tir seulement ; après la frappe,
        // la pose pleine se détend jusqu'au repos en `dureeDeLaDetente` secondes du morceau.
        public static PoseDuCorps DeLAnnonce(AttaqueDeLEnnemi attaque, double instant, GestesDUnEnnemi gestes, double dureeDeLaDetente)
        {
            float part = PartDeLAnnonce(attaque, instant, dureeDeLaDetente);
            if (instant < attaque.InstantDeLaFrappe) return gestes.armee * part + (attaque.TirParti(instant) ? gestes.recul : Repos);
            return (gestes.armee + (attaque.EstUnTir ? gestes.recul : Repos)) * part;
        }

        // Le vacillement de l'étourdi, `depuis` secondes du morceau après le début de l'étourdissement : la pose
        // `vacillement` va et vient en une période de `periode` secondes, de son plein à son opposé.
        public static PoseDuCorps Vaciller(PoseDuCorps vacillement, double depuis, double periode)
        {
            if (!(periode > 0) || !(depuis > 0)) return Repos;
            return vacillement * (float)Math.Sin((Math.PI + Math.PI) * depuis / periode);
        }

        // La durée, en secondes du morceau, de `nombre` temps comptés sur le temps `temps` de la carte. Au-delà de la
        // dernière mesure d'une liste, c'est la durée de son dernier temps ; 0 si la liste n'en a pas deux.
        public static double DureeDesTemps(CarteDesTemps carte, long temps, float nombre)
        {
            long debut = Math.Max(0, temps);
            long suivant = debut + 1;
            long nombreDeTemps = carte.NombreDeTemps;
            if (nombreDeTemps >= 0 && suivant >= nombreDeTemps)
            {
                suivant = nombreDeTemps - 1;
                debut = suivant - 1;
            }
            if (debut < 0) return 0;
            return nombre * (carte.InstantDuTemps(suivant) - carte.InstantDuTemps(debut));
        }
    }
}
