using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Une attaque de l'ennemi, posée sur la carte des temps : son annonce commence sur le temps `Debut` et le coup frappe
    // sur le temps `Frappe`, un nombre entier de temps plus loin, sur un temps du motif de l'ennemi. Ses instants sont
    // ceux de la carte, en secondes du morceau : rien ici ne lit les images. Sa zone est fixée quand l'attaque est
    // décidée, et ne bouge plus.
    //   - La zone est un disque au sol (x, z) de centre `Centre`, ou un couloir droit qui part de `Centre`, dans la
    //     direction `Direction`, long de `Longueur` et large de deux fois `DemiLargeur`.
    //   - Elle se voit à partir de l'instant du début, se remplit en ligne droite jusqu'à l'instant de la frappe, où elle
    //     est pleine.
    //   - Le coup part de l'ennemi à `InstantDuDepart` : une part de temps avant la frappe pour un tir, qui court alors
    //     le long du couloir jusqu'à la frappe ; à l'instant de la frappe sinon.
    //   - Le coup se résout à l'instant de la frappe plus `RetardDeResolution` : la fin de la fenêtre où le geste du
    //     joueur, corrigé de son décalage calibré, est encore sur le temps de la frappe. Le retard n'est jamais
    //     négatif : le coup ne se résout pas avant son temps.
    public readonly struct AttaqueDeLEnnemi
    {
        public long Debut { get; }
        public long Frappe { get; }
        public double InstantDuDebut { get; }
        public double InstantDeLaFrappe { get; }
        public double InstantDuDepart { get; }
        public double RetardDeResolution { get; }
        public FormeDeLaZone Forme { get; }
        public Vector2 Centre { get; }
        public float Rayon { get; }
        // De longueur 1 ; la direction du couloir, et pour un disque celle de l'ennemi vers le héros à la décision.
        public Vector2 Direction { get; }
        public float Longueur { get; }
        public float DemiLargeur { get; }

        public double InstantDeResolution => InstantDeLaFrappe + RetardDeResolution;
        // Le coup part avant de frapper : c'est un tir.
        public bool EstUnTir => InstantDuDepart < InstantDeLaFrappe;

        AttaqueDeLEnnemi(long debut, long frappe, double instantDuDebut, double instantDeLaFrappe, double instantDuDepart, double retard,
            FormeDeLaZone forme, Vector2 centre, float rayon, Vector2 direction, float longueur, float demiLargeur)
        {
            Debut = debut;
            Frappe = frappe;
            InstantDuDebut = instantDuDebut;
            InstantDeLaFrappe = instantDeLaFrappe;
            InstantDuDepart = instantDuDepart;
            RetardDeResolution = retard;
            Forme = forme;
            Centre = centre;
            Rayon = rayon;
            Direction = direction;
            Longueur = longueur;
            DemiLargeur = demiLargeur;
        }

        // Prépare une attaque en disque décidée après `echantillons` joués, qui peut frapper sur n'importe quel temps :
        // l'annonce commence au prochain temps de l'horloge (le temps même, si l'échantillon en cours tombe dessus) et
        // frappe `tempsDAnnonce` temps plus loin. Faux si la carte n'a plus ces deux temps : la liste d'un morceau à
        // tempo variable peut finir avant.
        public static bool Preparer(Horloge horloge, long echantillons, int tempsDAnnonce, double retardDeResolution, Vector2 centre, float rayon, out AttaqueDeLEnnemi attaque)
        {
            if (horloge == null) throw new ArgumentNullException(nameof(horloge));
            if (tempsDAnnonce < 1) throw new ArgumentOutOfRangeException(nameof(tempsDAnnonce), tempsDAnnonce, "une annonce dure au moins un temps");
            attaque = default;
            var debut = horloge.ProchainTemps(echantillons);
            if (!debut.Existe) return false;
            long frappe = debut.Indice + tempsDAnnonce;
            var carte = horloge.Carte;
            if (carte.NombreDeTemps >= 0 && frappe >= carte.NombreDeTemps) return false;
            double instant = carte.InstantDuTemps(frappe);
            attaque = new AttaqueDeLEnnemi(debut.Indice, frappe, debut.Instant, instant, instant, Math.Max(0, retardDeResolution),
                FormeDeLaZone.Disque, centre, rayon, Vector2.up, 0, 0);
            return true;
        }

        // Prépare l'attaque d'un ennemi de réglage `r`, décidée après `echantillons` joués, depuis `ici` vers `direction` (de
        // longueur 1). Elle frappe sur le premier temps de son motif qui laisse à l'annonce ses `tempsDAnnonce` temps
        // entiers ; l'annonce commence ce nombre de temps avant. Sa zone commence, ou a son centre, `avanceeDeLaZone` devant
        // l'ennemi. Faux si le motif est faux, ou si la carte n'a plus ces temps.
        public static bool Preparer(Horloge horloge, long echantillons, ReglagesDeLEnnemi r, double retardDeResolution, Vector2 ici, Vector2 direction, out AttaqueDeLEnnemi attaque)
        {
            if (horloge == null) throw new ArgumentNullException(nameof(horloge));
            if (r == null) throw new ArgumentNullException(nameof(r));
            if (r.tempsDAnnonce < 1) throw new ArgumentOutOfRangeException(nameof(r), r.tempsDAnnonce, "une annonce dure au moins un temps");
            attaque = default;
            var prochain = horloge.ProchainTemps(echantillons);
            if (!prochain.Existe) return false;
            long frappe = MotifDeLEnnemi.ProchaineFrappe(prochain.Indice + r.tempsDAnnonce, r.periodeDuMotif, r.tempsDuMotif);
            if (frappe < 0) return false;
            var carte = horloge.Carte;
            if (carte.NombreDeTemps >= 0 && frappe >= carte.NombreDeTemps) return false;
            long debut = frappe - r.tempsDAnnonce;
            double instantDeLaFrappe = carte.InstantDuTemps(frappe);
            // Le coup part une part du temps qui précède la frappe avant elle : une moitié, c'est le contretemps.
            double avance = Mathf.Clamp01(r.avanceDuDepart) * (instantDeLaFrappe - carte.InstantDuTemps(frappe - 1));
            attaque = new AttaqueDeLEnnemi(debut, frappe, carte.InstantDuTemps(debut), instantDeLaFrappe, instantDeLaFrappe - avance, Math.Max(0, retardDeResolution),
                r.formeDeLaZone, ici + direction * r.avanceeDeLaZone, r.rayonDeLaZone, direction, r.longueurDeLaZone, r.largeurDeLaZone * DEMI);
            return true;
        }

        // Pose une attaque dont le temps du début et celui de la frappe sont déjà décidés (par le combat du boss, que le cœur
        // mène) : son annonce commence au temps `debut`, elle frappe au temps `frappe`, et part `avanceDuDepart` du temps
        // qui précède la frappe avant elle (0 : elle part en frappant ; une moitié : le contretemps). Sa zone a la forme,
        // le centre (le départ d'un couloir), la direction (de longueur 1), le rayon, la longueur et la largeur donnés.
        // Faux si la frappe ne suit pas le début, ou si la carte n'a pas ces temps.
        public static bool Poser(Horloge horloge, long debut, long frappe, float avanceDuDepart, double retardDeResolution,
            FormeDeLaZone forme, Vector2 centre, Vector2 direction, float rayon, float longueur, float largeur, out AttaqueDeLEnnemi attaque)
        {
            if (horloge == null) throw new ArgumentNullException(nameof(horloge));
            attaque = default;
            var carte = horloge.Carte;
            if (debut < 0 || frappe <= debut) return false;
            if (carte.NombreDeTemps >= 0 && frappe >= carte.NombreDeTemps) return false;
            double instantDeLaFrappe = carte.InstantDuTemps(frappe);
            double avance = Mathf.Clamp01(avanceDuDepart) * (instantDeLaFrappe - carte.InstantDuTemps(frappe - 1));
            attaque = new AttaqueDeLEnnemi(debut, frappe, carte.InstantDuTemps(debut), instantDeLaFrappe, instantDeLaFrappe - avance, Math.Max(0, retardDeResolution),
                forme, centre, rayon, direction, longueur, largeur * DEMI);
            return true;
        }

        // La moitié : d'une largeur à la demi-largeur.
        static readonly float DEMI = new Rect(0, 0, 1, 1).center.x;

        // La zone se voit dès l'instant du début.
        public bool Visible(double instant) => instant >= InstantDuDebut;

        // La part remplie de la zone à `instant` : 0 au début et avant, 1 sur le temps de la frappe et après.
        public float PartRemplie(double instant)
        {
            if (instant <= InstantDuDebut) return 0;
            if (instant >= InstantDeLaFrappe) return 1;
            return (float)((instant - InstantDuDebut) / (InstantDeLaFrappe - InstantDuDebut));
        }

        // Le tir est parti de l'ennemi : vrai dès l'instant du départ, pour un tir seulement.
        public bool TirParti(double instant) => EstUnTir && instant >= InstantDuDepart;

        // La part du couloir que le tir a parcourue à `instant` : 0 au départ et avant, 1 sur le temps de la frappe et
        // après ; 0 pour un coup qui n'est pas un tir.
        public float PartDuTir(double instant)
        {
            if (!EstUnTir || instant <= InstantDuDepart) return 0;
            if (instant >= InstantDeLaFrappe) return 1;
            return (float)((instant - InstantDuDepart) / (InstantDeLaFrappe - InstantDuDepart));
        }

        public bool Resolue(double instant) => instant >= InstantDeResolution;

        // Vrai si un corps de `rayonDuCorps` centré en `point` (x, z) touche la zone : à moins d'un rayon du disque ; ou,
        // pour un couloir, à moins d'un rayon de corps de son rectangle, le long de sa direction comme sur ses côtés.
        public bool Touche(Vector2 point, float rayonDuCorps)
        {
            if (Forme == FormeDeLaZone.Disque) return Vector2.Distance(point, Centre) < Rayon + rayonDuCorps;
            var vers = point - Centre;
            float lelong = Vector2.Dot(vers, Direction);
            float decote = Mathf.Abs(vers.x * Direction.y - vers.y * Direction.x);
            return lelong > -rayonDuCorps && lelong < Longueur + rayonDuCorps && decote < DemiLargeur + rayonDuCorps;
        }
    }
}
