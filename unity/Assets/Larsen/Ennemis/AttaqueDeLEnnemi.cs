using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Une attaque de l'ennemi, posée sur la carte des temps : son annonce commence sur le temps `Debut` et le coup frappe
    // sur le temps `Frappe`, un nombre entier de temps plus loin. Ses instants sont ceux de la carte, en secondes du
    // morceau : rien ici ne lit les images. Sa zone est un disque au sol (x, z), fixé quand l'attaque est décidée.
    //   - La zone se voit à partir de l'instant du début, se remplit en ligne droite jusqu'à l'instant de la frappe,
    //     où elle est pleine.
    //   - Le coup se résout à l'instant de la frappe plus `RetardDeResolution` : la fin de la fenêtre où le geste du
    //     joueur, corrigé de son décalage calibré, est encore sur le temps de la frappe. Le retard n'est jamais
    //     négatif : le coup ne se résout pas avant son temps.
    public readonly struct AttaqueDeLEnnemi
    {
        public long Debut { get; }
        public long Frappe { get; }
        public double InstantDuDebut { get; }
        public double InstantDeLaFrappe { get; }
        public double RetardDeResolution { get; }
        public Vector2 Centre { get; }
        public float Rayon { get; }

        public double InstantDeResolution => InstantDeLaFrappe + RetardDeResolution;

        AttaqueDeLEnnemi(long debut, long frappe, double instantDuDebut, double instantDeLaFrappe, double retard, Vector2 centre, float rayon)
        {
            Debut = debut;
            Frappe = frappe;
            InstantDuDebut = instantDuDebut;
            InstantDeLaFrappe = instantDeLaFrappe;
            RetardDeResolution = retard;
            Centre = centre;
            Rayon = rayon;
        }

        // Prépare l'attaque décidée après `echantillons` joués : l'annonce commence au prochain temps de l'horloge (le
        // temps même, si l'échantillon en cours tombe dessus) et frappe `tempsDAnnonce` temps plus loin. Faux si la carte
        // n'a plus ces deux temps : la liste d'un morceau à tempo variable peut finir avant.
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
            attaque = new AttaqueDeLEnnemi(debut.Indice, frappe, debut.Instant, carte.InstantDuTemps(frappe), Math.Max(0, retardDeResolution), centre, rayon);
            return true;
        }

        // La zone se voit dès l'instant du début.
        public bool Visible(double instant) => instant >= InstantDuDebut;

        // La part remplie de la zone à `instant` : 0 au début et avant, 1 sur le temps de la frappe et après.
        public float PartRemplie(double instant)
        {
            if (instant <= InstantDuDebut) return 0;
            if (instant >= InstantDeLaFrappe) return 1;
            return (float)((instant - InstantDuDebut) / (InstantDeLaFrappe - InstantDuDebut));
        }

        public bool Resolue(double instant) => instant >= InstantDeResolution;

        // Vrai si un corps de `rayonDuCorps` centré en `point` (x, z) touche la zone.
        public bool Touche(Vector2 point, float rayonDuCorps) => Vector2.Distance(point, Centre) < Rayon + rayonDuCorps;
    }
}
