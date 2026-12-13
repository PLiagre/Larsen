using UnityEngine;

namespace Larsen
{
    // La porte d'une salle : un pan de mur, fermé tant que la salle n'est pas nettoyée. Ouverte, elle n'arrête plus
    // personne, et elle s'efface : d'un coup (`Ouvrir()`), ou en un temps réglé, en s'enfonçant dans le sol
    // (`Ouvrir(horloge, temps)`). Son corps s'éteint toujours à l'image de l'ouverture, sans attendre l'effet. Pendant
    // l'effacement, ses rendus restent allumés et `Avancer`, appelée à chaque image, la descend d'une part de sa hauteur ;
    // l'effacement se lit sur l'horloge audio, jamais sur les images, et finit en éteignant tous ses rendus et en la
    // reposant à sa position de départ. Sans morceau qui joue, elle s'efface d'un coup. La salle remise à son départ la
    // referme, entière et à sa place. Son axe z va vers l'extérieur de la salle : le héros l'a franchie quand il est passé
    // au-delà de sa face extérieure, dans sa largeur.
    public sealed class Porte : MonoBehaviour
    {
        // La moitié du cube de la porte, dans son propre repère : ses faces sont à cette distance de son milieu.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public bool Ouverte { get; private set; }

        // Vrai quand un modèle posé sous la porte la montre à la place de son pan de mur : fermée, son propre rendu reste
        // éteint et seuls ceux de ses enfants reviennent. Son corps ne change pas.
        public bool FormeSimpleCachee { get; set; }

        // Vrai tant que la porte s'efface en s'enfonçant ; elle s'éteint alors à la fin de l'effacement.
        public bool EnEffacement { get; private set; }

        // La part de l'effacement faite, de 0 à 1 ; 1 hors effacement.
        public float PartDeLEffacement { get; private set; } = 1;

        HorlogeDuMorceau horlogeDeLEffacement;
        double instantDeDepart;
        double dureeDeLEffacement;
        Vector3 positionDeDepart;
        float hauteur;

        // Ouvre la porte d'un coup : son corps et tous ses rendus, ceux de ses enfants compris, s'éteignent. Déjà ouverte,
        // rien ne change.
        public void Ouvrir()
        {
            Ouverte = true;
            FinirLEffacement();
            foreach (var corps in GetComponents<Collider>()) corps.enabled = false;
            foreach (var rendu in GetComponentsInChildren<Renderer>(true)) rendu.enabled = false;
        }

        // Ouvre la porte : son corps s'éteint tout de suite, mais ses rendus restent allumés et elle s'enfonce dans le sol
        // pendant `temps` temps du morceau, lus sur `horloge`, avant de s'éteindre. Sa durée est celle des `temps` temps qui
        // suivent le temps en cours sur la carte des temps du morceau, à tempo constant comme variable. Sans morceau qui
        // joue, sans temps, ou au bout d'une carte qui n'a plus de temps, elle s'efface d'un coup. Déjà ouverte, rien ne
        // change : l'effacement en cours ne repart pas.
        public void Ouvrir(HorlogeDuMorceau horloge, int temps)
        {
            if (Ouverte) return;
            double duree = horloge != null && horloge.Commence && temps > 0 ? DureeDesTemps(horloge, temps) : 0;
            if (!(duree > 0))
            {
                Ouvrir();
                return;
            }
            Ouverte = true;
            foreach (var corps in GetComponents<Collider>()) corps.enabled = false;

            horlogeDeLEffacement = horloge;
            instantDeDepart = horloge.Horloge.Instant(horloge.EchantillonsJoues);
            dureeDeLEffacement = duree;
            positionDeDepart = transform.position;
            hauteur = HauteurVisible();
            PartDeLEffacement = 0;
            EnEffacement = true;
        }

        // Fait avancer l'effacement jusqu'à l'instant de l'horloge audio : la porte s'enfonce de sa hauteur multipliée par
        // la part faite, le long de l'axe vertical du monde. Finie, ou l'horloge à l'arrêt, elle éteint ses rendus et
        // reprend sa position. Hors effacement, rien ne se passe ; appelée deux fois à la même image, elle donne le même
        // résultat.
        public void Avancer()
        {
            if (!EnEffacement) return;
            if (horlogeDeLEffacement == null || !horlogeDeLEffacement.Commence)
            {
                FinirLEffacement();
                EteindreLesRendus();
                return;
            }
            double instant = horlogeDeLEffacement.Horloge.Instant(horlogeDeLEffacement.EchantillonsJoues);
            double part = (instant - instantDeDepart) / dureeDeLEffacement;
            if (part >= 1)
            {
                FinirLEffacement();
                EteindreLesRendus();
                return;
            }
            PartDeLEffacement = Mathf.Clamp01((float)part);
            transform.position = positionDeDepart + Vector3.down * (hauteur * PartDeLEffacement);
        }

        void Update() => Avancer();

        // Referme la porte : l'effacement en cours est coupé et elle reprend sa position ; son corps et ses rendus
        // reviennent, sauf son propre rendu quand sa forme simple est cachée. Déjà fermée, rien ne change.
        public void Fermer()
        {
            FinirLEffacement();
            Ouverte = false;
            foreach (var corps in GetComponents<Collider>()) corps.enabled = true;
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                rendu.enabled = !(FormeSimpleCachee && rendu.gameObject == gameObject);
        }

        // Vrai si la porte est ouverte et que `position` est passée au-delà de sa face extérieure, dans sa largeur.
        public bool Franchie(Vector3 position)
        {
            if (!Ouverte) return false;
            var ici = transform.InverseTransformPoint(position);
            return ici.z > MOITIE && Mathf.Abs(ici.x) <= MOITIE;
        }

        // Coupe l'effacement s'il court et rend la porte à sa position de départ ; sans effacement, ne bouge rien.
        void FinirLEffacement()
        {
            if (!EnEffacement) return;
            EnEffacement = false;
            PartDeLEffacement = 1;
            horlogeDeLEffacement = null;
            transform.position = positionDeDepart;
        }

        void EteindreLesRendus()
        {
            foreach (var rendu in GetComponentsInChildren<Renderer>(true)) rendu.enabled = false;
        }

        // La durée, en secondes, des `temps` temps qui suivent le temps en cours sur la carte des temps du morceau : de
        // l'instant du temps en cours (le premier, avant lui) à celui du temps `temps` plus loin. Une carte à liste qui n'a
        // plus assez de temps s'arrête à son dernier ; 0 si elle n'en a plus aucun après le temps en cours.
        internal static double DureeDesTemps(HorlogeDuMorceau horloge, int temps)
        {
            var carte = horloge.Horloge.Carte;
            long debut = System.Math.Max(0, horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues));
            long fin = debut + temps;
            if (!carte.EstConstante) fin = System.Math.Min(fin, carte.NombreDeTemps - 1);
            if (fin <= debut) return 0;
            return carte.InstantDuTemps(fin) - carte.InstantDuTemps(debut);
        }

        // La hauteur de la porte dans le monde : la plus haute des bornes de son rendu et de ceux de ses enfants.
        float HauteurVisible()
        {
            float haute = 0;
            foreach (var rendu in GetComponentsInChildren<Renderer>(true))
                haute = Mathf.Max(haute, rendu.bounds.size.y);
            return haute;
        }
    }
}
