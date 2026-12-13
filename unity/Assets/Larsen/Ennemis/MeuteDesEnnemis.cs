using System;
using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les ennemis d'un même type dans une salle, à plusieurs autour du héros, sans scène ni image : la salle en tient une
    // par type qui règle `ecartAutourDuHeros` et `annoncesEnsemble`, et la donne à chaque ennemi de ce type qu'elle fait
    // entrer. Sans meute, un ennemi va seul droit sur le héros, comme avant.
    //   - Les places sont sur un anneau autour du héros, de rayon `porteeDeDeclenchement` : leur nombre est le plus grand
    //     qui garde deux places voisines écartées d'au moins `ecartAutourDuHeros` (`NombreDePlaces`), à angles égaux. Les
    //     places suivent le héros ; leur angle, lui, est fixe.
    //   - Le premier ennemi qui prend une place fixe l'angle de l'anneau dans son axe vers le héros : seul, il marche droit
    //     sur lui. Les suivants prennent la place libre la plus proche d'eux. Un ennemi garde sa place jusqu'à sa chute
    //     (`Quitter`) ; quand plus personne n'en tient, l'angle se fixera de nouveau au prochain.
    //   - Sans place libre, un ennemi attend sur un anneau plus large, de la portée plus l'écart, dans son axe ; il prend
    //     une place dès qu'une se libère.
    //   - Un ennemi n'annonce son coup qu'arrivé à sa place, et tant que moins de `annoncesEnsemble` ennemis de la meute
    //     sont en annonce (`PeutAnnoncer`). Refusé, il tourne (`Tourner`) : quand la place suivante est libre, il la prend
    //     en gardant la sienne, et y passe à `vitesseEnTournant` ; arrivé (`Arriver`), il rend l'ancienne. Distancé de plus
    //     d'un écart de sa place par un héros qui fuit, il passe à sa vitesse d'approche.
    // Tous les chiffres viennent du réglage du type ; les distances sont en mètres, dans le plan du sol (x, z).
    public sealed class MeuteDesEnnemis
    {
        sealed class Membre
        {
            public int place = -1;
            public int passage = -1;
        }

        // Un ennemi à moins de ceci de son but, en mètres, y est : l'arrondi des flottants d'une position relue (l'epsilon
        // des vecteurs de Unity), pas un réglage du jeu.
        const float DEJA_AU_BUT_M = Vector2.kEpsilon;

        readonly ReglagesDeLEnnemi reglage;
        readonly Ennemi[] occupants;
        readonly Dictionary<Ennemi, Membre> membres = new Dictionary<Ennemi, Membre>();
        readonly float pasAngulaire;
        bool angleFixe;
        float angle;

        // Le nombre de places autour du héros.
        public int Places => occupants.Length;
        // Le rayon de l'anneau des places : la portée de déclenchement du type.
        public float Rayon => reglage.porteeDeDeclenchement;
        // L'écart voulu entre deux places voisines.
        public float Ecart => reglage.ecartAutourDuHeros;
        // Le nombre d'ennemis de la meute qui annoncent leur coup.
        public int Annonces
        {
            get
            {
                int n = 0;
                foreach (var membre in membres.Keys)
                    if (membre.Etat == EtatDeLEnnemi.Annonce) n++;
                return n;
            }
        }

        // Vrai si le réglage fait aller ce type à plusieurs : un écart et un nombre d'annonces réglés.
        public static bool VaAPlusieurs(ReglagesDeLEnnemi r) => r != null && r.ecartAutourDuHeros > 0 && r.annoncesEnsemble > 0 && r.porteeDeDeclenchement > 0;

        // Le plus grand nombre de places à angles égaux sur un anneau de `rayon` qui garde deux places voisines écartées
        // d'au moins `ecart` : la corde de deux places voisines, 2 r sin(π / k), vaut au moins l'écart quand
        // k ≤ π / asin(écart / 2 r). Une place seule quand l'écart dépasse le diamètre.
        public static int NombreDePlaces(float rayon, float ecart)
        {
            if (!(rayon > 0) || !(ecart > 0) || ecart >= rayon + rayon) return 1;
            int places = Math.Max(1, (int)Math.Floor(Math.PI / Math.Asin(ecart / (rayon + rayon))));
            // Un quotient entier rendu un rien sous lui par l'arrondi : la place de plus garde encore l'écart, elle compte.
            if ((rayon + rayon) * Math.Sin(Math.PI / (places + 1)) >= ecart) places++;
            return places;
        }

        public MeuteDesEnnemis(ReglagesDeLEnnemi reglage)
        {
            if (!VaAPlusieurs(reglage)) throw new ArgumentException("le type ne règle ni son écart autour du héros, ni ses annonces ensemble", nameof(reglage));
            this.reglage = reglage;
            occupants = new Ennemi[NombreDePlaces(reglage.porteeDeDeclenchement, reglage.ecartAutourDuHeros)];
            pasAngulaire = (float)(Math.PI + Math.PI) / occupants.Length;
        }

        // Le point de la place `indice` autour du héros en `heros`.
        public Vector2 Point(int indice, Vector2 heros)
        {
            float a = angle + indice * pasAngulaire;
            return heros + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rayon;
        }

        // La place de `ennemi`, -1 sans place ; et la place où il passe en tournant, -1 hors d'un passage.
        public int PlaceDe(Ennemi ennemi) => membres.TryGetValue(ennemi, out var m) ? m.place : -1;
        public int PassageDe(Ennemi ennemi) => membres.TryGetValue(ennemi, out var m) ? m.passage : -1;

        // Vrai si `ennemi`, en `ici`, est à sa place autour du héros en `heros`, à `tolerance` près, sans passer vers une autre.
        public bool EnPlace(Ennemi ennemi, Vector2 ici, Vector2 heros, float tolerance)
        {
            if (!membres.TryGetValue(ennemi, out var m) || m.place < 0 || m.passage >= 0) return false;
            return Vector2.Distance(ici, Point(m.place, heros)) <= tolerance;
        }

        // Le point que `ennemi`, en `ici`, vise autour du héros en `heros`, et la vitesse à laquelle il y va : la place où il
        // passe en tournant, à `vitesseEnTournant` ; sinon sa place, à sa vitesse d'approche ; sans place libre, l'anneau
        // d'attente dans son axe. `saPlace` est vrai quand le point est une place qu'il tient : arrivé, il peut y décider.
        public Vector2 But(Ennemi ennemi, Vector2 ici, Vector2 heros, out float vitesse, out bool saPlace)
        {
            if (!membres.TryGetValue(ennemi, out var m)) membres[ennemi] = m = new Membre();
            if (m.place < 0) Prendre(ennemi, m, ici, heros);
            saPlace = m.place >= 0;
            if (m.passage >= 0)
            {
                // Distancé par un héros qui fuit (plus d'un écart de sa place), il rattrape à sa vitesse d'approche.
                vitesse = Vector2.Distance(ici, Point(m.place, heros)) > Ecart ? reglage.vitesseDApproche : reglage.vitesseEnTournant;
                return Point(m.passage, heros);
            }
            vitesse = reglage.vitesseDApproche;
            if (m.place >= 0) return Point(m.place, heros);
            var axe = ici - heros;
            if (axe == Vector2.zero) axe = Vector2.up;
            return heros + axe.normalized * (Rayon + Ecart);
        }

        // Il prend une place : la première fixe l'angle de l'anneau dans son axe, les suivantes sont la libre la plus proche.
        void Prendre(Ennemi ennemi, Membre m, Vector2 ici, Vector2 heros)
        {
            if (!angleFixe)
            {
                var axe = ici - heros;
                // Posé sur le héros, il n'a pas d'axe : l'anneau prend le nord.
                if (axe == Vector2.zero) axe = Vector2.up;
                angle = Mathf.Atan2(axe.y, axe.x);
                angleFixe = true;
            }
            int choisie = -1;
            float plusPres = float.PositiveInfinity;
            for (int i = 0; i < occupants.Length; i++)
            {
                if (occupants[i] != null) continue;
                float d = Vector2.Distance(ici, Point(i, heros));
                if (d < plusPres)
                {
                    plusPres = d;
                    choisie = i;
                }
            }
            if (choisie < 0) return;
            occupants[choisie] = ennemi;
            m.place = choisie;
        }

        // Arrivé au point qu'il visait : un passage finit, il rend sa place d'avant et tient la nouvelle.
        public void Arriver(Ennemi ennemi)
        {
            if (!membres.TryGetValue(ennemi, out var m) || m.passage < 0) return;
            if (m.place >= 0 && occupants[m.place] == ennemi) occupants[m.place] = null;
            m.place = m.passage;
            m.passage = -1;
        }

        // Vrai si `ennemi` peut annoncer son coup : à sa place, hors d'un passage, et moins de `annoncesEnsemble` ennemis de
        // la meute en annonce.
        public bool PeutAnnoncer(Ennemi ennemi) =>
            membres.TryGetValue(ennemi, out var m) && m.place >= 0 && m.passage < 0 && Annonces < reglage.annoncesEnsemble;

        // Refusé à sa place, il tourne : la place suivante, libre, devient celle où il passe, et il garde la sienne jusqu'à
        // y être.
        public void Tourner(Ennemi ennemi)
        {
            if (!membres.TryGetValue(ennemi, out var m) || m.place < 0 || m.passage >= 0 || occupants.Length <= 1) return;
            int suivante = (m.place + 1) % occupants.Length;
            if (occupants[suivante] != null) return;
            occupants[suivante] = ennemi;
            m.passage = suivante;
        }

        // Il quitte la meute (il est tombé) : ses places se libèrent ; sans plus aucune place tenue, l'angle de l'anneau se
        // fixera de nouveau.
        public void Quitter(Ennemi ennemi)
        {
            if (!membres.Remove(ennemi)) return;
            bool tenues = false;
            for (int i = 0; i < occupants.Length; i++)
            {
                if (occupants[i] == ennemi) occupants[i] = null;
                tenues |= occupants[i] != null;
            }
            if (!tenues) angleFixe = false;
        }

        // Le pas qui mène de `ici` vers `but`, autour du héros en `heros`, d'au plus `pas` mètres : la distance au héros va
        // vers celle du but pendant que l'angle autour de lui va vers le sien, par le plus court, les deux dans la même
        // part du chemin. Le pas ne passe donc jamais plus près du héros que le but ni que le point de départ. `arrive` est
        // vrai quand le pas atteint le but : il le rend exactement.
        public static Vector2 PasAutourDuHeros(Vector2 ici, Vector2 heros, Vector2 but, float pas, out bool arrive)
        {
            var depuis = ici - heros;
            var vers = but - heros;
            float rIci = depuis.magnitude;
            float rBut = vers.magnitude;
            if (rIci < Vector2.kEpsilon || rBut < Vector2.kEpsilon)
            {
                var droit = but - ici;
                arrive = droit.magnitude <= pas;
                return arrive ? droit : droit.normalized * pas;
            }
            float aIci = Mathf.Atan2(depuis.y, depuis.x);
            float ecartAngulaire = Mathf.DeltaAngle(aIci * Mathf.Rad2Deg, Mathf.Atan2(vers.y, vers.x) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float radial = rBut - rIci;
            float arc = ecartAngulaire * Mathf.Max(rIci, rBut);
            float chemin = Mathf.Sqrt(radial * radial + arc * arc);
            // Posé sur son but à l'arrondi près des flottants, il y est, même d'un pas nul.
            if (chemin <= pas + DEJA_AU_BUT_M)
            {
                arrive = true;
                return but - ici;
            }
            arrive = false;
            float part = pas / chemin;
            float r = rIci + radial * part;
            float a = aIci + ecartAngulaire * part;
            return heros + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r - ici;
        }
    }
}
