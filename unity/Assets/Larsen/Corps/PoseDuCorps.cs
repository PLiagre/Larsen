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

        // La pose du héros dans l'état `etat`, `temps` secondes de jeu après y être entré, sans arme, au premier coup
        // de la suite : le geste de l'état, à sa part.
        public static PoseDuCorps DuHeros(EtatDuHeros etat, float temps, ReglagesDuHeros heros, ReglagesDesCorps corps) =>
            DuHeros(etat, temps, heros, corps, AttaqueDuHeros.DeLaSuite(heros, 0));

        // La pose du héros dans l'état `etat`, `temps` secondes de jeu après y être entré, l'attaque en cours étant `attaque`
        // (son genre choisit le geste, ses durées sont celles des phases) : le geste de l'état, à sa part.
        public static PoseDuCorps DuHeros(EtatDuHeros etat, float temps, ReglagesDuHeros heros, ReglagesDesCorps corps, AttaqueDuHeros attaque) =>
            GesteDeLEtat(etat, corps, attaque).pleine * PartDuHeros(etat, temps, heros, corps, attaque);

        // Le geste que le héros fait dans l'état `etat`, sans arme.
        public static GesteDuCorps GesteDeLEtat(EtatDuHeros etat, ReglagesDesCorps corps) => GesteDeLEtat(etat, corps, default);

        // Le geste que le héros fait dans l'état `etat` : l'attaque (le geste du genre de `attaque`, celui de l'attaque sans
        // arme sinon), la spéciale, l'ultime, le dash ou la parade, toutes phases comprises ; aucun quand il est libre.
        public static GesteDuCorps GesteDeLEtat(EtatDuHeros etat, ReglagesDesCorps corps, AttaqueDuHeros attaque)
        {
            switch (etat)
            {
                case EtatDuHeros.Elan:
                case EtatDuHeros.Coup:
                case EtatDuHeros.Recuperation:
                    return corps.GesteDeLAttaque(attaque.genre);
                case EtatDuHeros.ElanDeLaSpeciale:
                case EtatDuHeros.CoupDeLaSpeciale:
                case EtatDuHeros.RecuperationDeLaSpeciale:
                    return corps.speciale;
                case EtatDuHeros.ElanDeLUltime:
                case EtatDuHeros.CoupDeLUltime:
                case EtatDuHeros.RecuperationDeLUltime:
                    return corps.ultime;
                case EtatDuHeros.Dash:
                    return corps.dash;
                case EtatDuHeros.Parade:
                case EtatDuHeros.RecuperationDeLaParade:
                    return corps.parade;
                default:
                    return default;
            }
        }

        // La part du geste de l'état `etat`, `temps` secondes de jeu après y être entré, telle que l'automate la tient :
        //   - l'attaque, la spéciale et l'ultime montent vers leur plein depuis la pression, en la durée de leur geste, à
        //     travers leur élan et leur coup ; leur récupération rend le repos en sa durée ;
        //   - le dash monte en la durée de son geste et redescend de même avant sa fin ;
        //   - la parade monte en la durée de son geste ; sa récupération rend le repos en sa durée ;
        //   - libre, 0.
        // Les durées des états sont celles de `heros` ; les montées, celles de `corps`. Sans arme, au premier coup de la suite.
        public static float PartDuHeros(EtatDuHeros etat, float temps, ReglagesDuHeros heros, ReglagesDesCorps corps) =>
            PartDuHeros(etat, temps, heros, corps, AttaqueDuHeros.DeLaSuite(heros, 0));

        // La même part, l'attaque en cours étant `attaque` : ses phases durent ce qu'elle dit. La masse se dresse puis
        // s'abat, sa part allant de 0 à −1 puis de −1 à 1 (`PartDeLaMasse`) ; les autres armes suivent la loi de l'attaque.
        public static float PartDuHeros(EtatDuHeros etat, float temps, ReglagesDuHeros heros, ReglagesDesCorps corps, AttaqueDuHeros attaque)
        {
            float montee = GesteDeLEtat(etat, corps, attaque).duree;
            bool masse = attaque.genre != null && attaque.genre.Nom == ReglagesDesCorps.MASSE && corps.AUnGeste(attaque.genre);
            if (masse && (etat == EtatDuHeros.Elan || etat == EtatDuHeros.Coup || etat == EtatDuHeros.Recuperation))
                return PartDeLaMasse(etat, temps, attaque, montee);
            switch (etat)
            {
                case EtatDuHeros.Elan:
                case EtatDuHeros.ElanDeLaSpeciale:
                case EtatDuHeros.ElanDeLUltime:
                case EtatDuHeros.Parade:
                    return Montee(temps, montee);
                case EtatDuHeros.Coup:
                    return Montee(attaque.elan + temps, montee);
                case EtatDuHeros.Recuperation:
                    return Montee(attaque.elan + attaque.coup, montee) * Reste(temps, attaque.recuperation);
                case EtatDuHeros.CoupDeLaSpeciale:
                    return Montee(heros.dureeDeLElanDeLaSpeciale + temps, montee);
                case EtatDuHeros.RecuperationDeLaSpeciale:
                    return Montee(heros.dureeDeLElanDeLaSpeciale + heros.dureeDuCoupDeLaSpeciale, montee) * Reste(temps, heros.dureeDeLaRecuperationDeLaSpeciale);
                case EtatDuHeros.CoupDeLUltime:
                    return Montee(heros.dureeDeLElanDeLUltime + temps, montee);
                case EtatDuHeros.RecuperationDeLUltime:
                    return Montee(heros.dureeDeLElanDeLUltime + heros.dureeDuCoupDeLUltime, montee) * Reste(temps, heros.dureeDeLaRecuperationDeLUltime);
                case EtatDuHeros.Dash:
                    return Mathf.Min(Montee(temps, montee), Montee(heros.dureeDuDash - temps, montee));
                case EtatDuHeros.RecuperationDeLaParade:
                    return Montee(heros.dureeDeLaParade, montee) * Reste(temps, heros.dureeDeLaRecuperationDeLaParade);
                default:
                    return 0;
            }
        }

        // La part de la masse, dont la pose pleine est celle qui s'abat :
        //   - pendant l'élan, elle va de 0 vers −1 en la durée de son geste (`montee`) : le héros se dresse, à l'opposé de la
        //     pose qui s'abat ;
        //   - pendant le coup, elle passe en ligne droite de là où l'élan l'a laissée à 1, en la durée du coup : il s'abat ;
        //   - pendant la récupération, elle rend le repos en la durée de la récupération.
        static float PartDeLaMasse(EtatDuHeros etat, float temps, AttaqueDuHeros attaque, float montee)
        {
            float dresse = -Montee(attaque.elan, montee);
            switch (etat)
            {
                case EtatDuHeros.Elan:
                    return -Montee(temps, montee);
                case EtatDuHeros.Coup:
                    return dresse + (1 - dresse) * Montee(temps, attaque.coup);
                default:
                    return Reste(temps, attaque.recuperation);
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

        // La chute d'un ennemi vers `sens`, une direction au sol dans le repère de son corps (x à sa droite, y devant lui),
        // à la part `part` : la pose `chute`, réglée pour une chute droit devant, bascule vers `sens`. Sa bascule (penché
        // devant et sur le côté) tourne avec lui, son avancée suit sa part vers l'avant ; l'élévation, la rotation et
        // l'écrasement ne changent pas. Sans sens, il tombe en arrière.
        public static PoseDuCorps ChuteVers(PoseDuCorps chute, Vector2 sens, float part)
        {
            var d = sens == Vector2.zero ? Vector2.down : sens.normalized;
            // La bascule réglée, vue du dessus : vers l'avant (+y) par l'inclinaison, vers la droite (+x) par le roulis négatif.
            var bascule = new Vector2(-chute.roulis, chute.inclinaison);
            var droite = new Vector2(d.y, -d.x);
            var tournee = bascule.y * d + bascule.x * droite;
            return new PoseDuCorps
            {
                avancee = chute.avancee * d.y,
                elevation = chute.elevation,
                inclinaison = tournee.y,
                roulis = -tournee.x,
                rotation = chute.rotation,
                ecrasement = chute.ecrasement,
            } * Mathf.Clamp01(part);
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
