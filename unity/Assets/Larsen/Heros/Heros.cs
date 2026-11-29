using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    public enum EtatDuHeros { Libre, Elan, Coup, Recuperation, Dash, Parade, RecuperationDeLaParade }

    public enum ActionDuHeros { Attaque, Dash, Parade }

    // L'automate du héros, sans scène ni image : il reçoit le stick (`Diriger`), les pressions (`Presser`) et le
    // temps qui passe (`Avancer`), et rend le déplacement de chaque pas dans le plan du sol (x, z).
    //
    // Une pression change l'état dans l'appel même : l'action part à l'image où le bouton est pressé, sans
    // attendre un pas de temps ni la musique. Une pression refusée ne relance rien.
    //   - L'attaque part de Libre, de la récupération ou du dash (qu'elle coupe) : élan, coup, récupération,
    //     puis Libre. Le héros reste planté pendant l'élan et le coup ; il ne touche que pendant le coup, chaque
    //     cible une fois par attaque. Une attaque pendant l'élan, le coup, la parade ou sa récupération est refusée.
    //   - Le dash part de tout état sauf d'un dash : il coupe l'attaque, qui ne touche plus personne, et la parade.
    //     Sa direction
    //     se fige à la pression (le stick, sinon le regard) ; il parcourt sa distance en sa durée, et le héros
    //     traverse les corps pendant ce temps seulement.
    //   - La parade part de Libre et de l'attaque, à toutes ses phases (elle la coupe, comme le dash, et l'attaque
    //     coupée ne touche plus personne). Elle est refusée pendant un dash, pendant la parade et pendant sa
    //     récupération. Le héros reste planté pendant la parade, qui
    //     bloque (`Bloque`) le temps de sa durée ; vient ensuite la récupération de la parade, qui ne bloque plus : le
    //     héros y marche et le dash y part, mais l'attaque et une nouvelle parade attendent sa fin. Un mouvement ne
    //     l'abrège pas : la parade ne se répète pas sans pause.
    //   - Un mouvement pendant la récupération de l'attaque rend la main aussitôt.
    // Le temps qui dépasse une phase passe à la suivante : un long pas ne fait durer aucune phase. Toutes les
    // durées viennent du réglage.
    public sealed class Heros
    {
        readonly ReglagesDuHeros reglage;
        readonly HashSet<object> touchees = new HashSet<object>();
        Vector2 direction;
        Vector2 directionDuDash;

        public EtatDuHeros Etat { get; private set; } = EtatDuHeros.Libre;
        // Le temps passé dans l'état, en secondes de jeu.
        public float TempsDansLEtat { get; private set; }
        // Où le héros regarde, de longueur 1 : là que part son coup.
        public Vector2 Regard { get; private set; } = Vector2.up;
        // Compte les attaques parties : chacune a ses cibles touchées.
        public int NumeroDAttaque { get; private set; }

        public bool FenetreDuCoupOuverte => Etat == EtatDuHeros.Coup;
        public bool TraverseLesCorps => Etat == EtatDuHeros.Dash;
        // La parade bloque pendant sa durée, pas pendant sa récupération.
        public bool Bloque => Etat == EtatDuHeros.Parade;

        public Heros(ReglagesDuHeros reglage)
        {
            this.reglage = reglage;
        }

        // Le stick, ramené dans le cercle unité.
        public void Diriger(Vector2 stick)
        {
            direction = Vector2.ClampMagnitude(stick, 1f);
            if (Etat == EtatDuHeros.Recuperation && Bouge) Entrer(EtatDuHeros.Libre);
            if ((Etat == EtatDuHeros.Libre || Etat == EtatDuHeros.RecuperationDeLaParade) && Bouge) Regard = direction.normalized;
        }

        // `visee` : un point visé (la souris), qui l'emporte sur le stick pour l'attaque ; zéro sinon.
        public bool Presser(ActionDuHeros action, Vector2 visee = default)
        {
            if (action == ActionDuHeros.Attaque)
            {
                if (Etat == EtatDuHeros.Elan || Etat == EtatDuHeros.Coup || EnParade) return false;
                if (visee.sqrMagnitude > 0) Regard = visee.normalized;
                else if (Bouge) Regard = direction.normalized;
                NumeroDAttaque++;
                touchees.Clear();
                Entrer(EtatDuHeros.Elan);
                return true;
            }
            if (action == ActionDuHeros.Parade)
            {
                if (Etat == EtatDuHeros.Dash || EnParade) return false;
                if (Bouge) Regard = direction.normalized;
                Entrer(EtatDuHeros.Parade);
                return true;
            }
            if (Etat == EtatDuHeros.Dash) return false;
            directionDuDash = Bouge ? direction.normalized : Regard;
            Regard = directionDuDash;
            Entrer(EtatDuHeros.Dash);
            return true;
        }

        // Fait passer `dt` secondes de jeu ; rend le déplacement du héros pendant ce pas.
        public Vector2 Avancer(float dt)
        {
            var deplacement = Vector2.zero;
            while (dt > 0)
            {
                switch (Etat)
                {
                    case EtatDuHeros.Libre:
                        deplacement += direction * (reglage.vitesseDeMarche * dt);
                        TempsDansLEtat += dt;
                        dt = 0;
                        break;
                    case EtatDuHeros.Elan:
                        dt = Ecouler(dt, reglage.dureeDeLElan, EtatDuHeros.Coup);
                        break;
                    case EtatDuHeros.Coup:
                        dt = Ecouler(dt, reglage.dureeDuCoup, EtatDuHeros.Recuperation);
                        break;
                    case EtatDuHeros.Recuperation:
                        dt = Ecouler(dt, reglage.dureeDeLaRecuperation, EtatDuHeros.Libre);
                        break;
                    case EtatDuHeros.Dash:
                        float pas = Mathf.Min(dt, reglage.dureeDuDash - TempsDansLEtat);
                        if (pas > 0) deplacement += directionDuDash * (reglage.distanceDuDash / reglage.dureeDuDash * pas);
                        dt = Ecouler(dt, reglage.dureeDuDash, EtatDuHeros.Libre);
                        break;
                    case EtatDuHeros.Parade:
                        dt = Ecouler(dt, reglage.dureeDeLaParade, EtatDuHeros.RecuperationDeLaParade);
                        break;
                    case EtatDuHeros.RecuperationDeLaParade:
                        float marche = Mathf.Min(dt, reglage.dureeDeLaRecuperationDeLaParade - TempsDansLEtat);
                        if (marche > 0) deplacement += direction * (reglage.vitesseDeMarche * marche);
                        dt = Ecouler(dt, reglage.dureeDeLaRecuperationDeLaParade, EtatDuHeros.Libre);
                        break;
                }
            }
            return deplacement;
        }

        // Vrai si le coup touche `cible` maintenant : la fenêtre du coup est ouverte, et cette attaque ne l'a pas
        // encore touchée.
        public bool Toucher(object cible) => FenetreDuCoupOuverte && touchees.Add(cible);

        public bool ADejaTouche(object cible) => touchees.Contains(cible);

        bool Bouge => direction.sqrMagnitude > 0;

        bool EnParade => Etat == EtatDuHeros.Parade || Etat == EtatDuHeros.RecuperationDeLaParade;

        // Passe `dt` dans une phase de `duree` ; rend ce qui dépasse, la phase finie, et entre dans `suivant`.
        float Ecouler(float dt, float duree, EtatDuHeros suivant)
        {
            float reste = duree - TempsDansLEtat;
            if (dt < reste)
            {
                TempsDansLEtat += dt;
                return 0;
            }
            Entrer(suivant);
            return dt - Mathf.Max(reste, 0);
        }

        void Entrer(EtatDuHeros etat)
        {
            if (etat == EtatDuHeros.Recuperation && Bouge) etat = EtatDuHeros.Libre;
            if (etat == EtatDuHeros.Libre && Bouge) Regard = direction.normalized;
            Etat = etat;
            TempsDansLEtat = 0;
        }
    }
}
