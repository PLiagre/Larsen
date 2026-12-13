using UnityEngine;

namespace Larsen
{
    // La traînée de lame d'un coup de l'attaque, menée par l'automate (le coup figé à la pression), jamais par un os.
    //   - Pendant la fenêtre du coup, la pointe va de l'angle et du rayon de départ du coup à son angle et son rayon
    //     d'arrivée (`Pointe`), au fil de la part de la fenêtre passée ; la traînée couvre le chemin parcouru depuis le
    //     départ. L'angle se compte depuis la droite du héros (0), devant lui à 90, à sa gauche à 180.
    //   - Elle reste où le héros frappait : son origine (ses pieds) et son regard sont ceux de la fenêtre du coup.
    //   - À la fin de la fenêtre, la pointe est à son arrivée ; un coup coupé (le dash, la parade, l'ultime) la laisse où
    //     elle en était. Puis elle s'éteint en ligne droite en sa durée d'extinction, en temps de l'image. Un nouveau coup la
    //     remplace.
    // Elle ne change rien à ce que fait le héros.
    public sealed class TraineeDeLame
    {
        int numero = -1;
        // Le temps de l'image passé depuis la fin de la fenêtre ; -1 hors d'une traînée qui s'éteint.
        float depuisLaFin = -1;
        bool dansLaFenetre;

        // Le coup dont la traînée est dessinée, figé à sa pression.
        public AttaqueDuHeros Coup { get; private set; }
        // La part du chemin de la pointe parcourue : de 0 au début de la fenêtre à 1 à sa fin.
        public float Part { get; private set; }
        // De 1, pendant la fenêtre, à 0, éteinte.
        public float Extinction { get; private set; }
        // Les pieds du héros et son regard (x vers x, y vers z) pendant la fenêtre du coup.
        public Vector3 Origine { get; private set; }
        public Vector2 Regard { get; private set; } = Vector2.up;
        public bool Visible => Part > 0 && Extinction > 0;

        // La pointe du coup `coup` à la part `s` de son chemin, dans le repère du héros (x à sa droite, z devant lui), au sol ;
        // son rayon ne dépasse jamais `rayonMaximal`.
        public static Vector3 Pointe(AttaqueDuHeros coup, float s, float rayonMaximal)
        {
            float angle = Mathf.Lerp(coup.angleDeDepartDeLaLame, coup.angleDArriveeDeLaLame, s) * Mathf.Deg2Rad;
            float rayon = Mathf.Min(Mathf.Lerp(coup.rayonDeDepartDeLaLame, coup.rayonDArriveeDeLaLame, s), rayonMaximal);
            return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * rayon;
        }

        // Une image : l'automate `automate` vient d'avancer, ses pieds sont en `pieds`, `dt` secondes de l'image ont passé ;
        // la traînée s'éteint en `dureeDExtinction`.
        public void Suivre(Heros automate, Vector3 pieds, float dureeDExtinction, float dt)
        {
            if (automate.Etat == EtatDuHeros.Coup)
            {
                var coup = automate.AttaqueEnCours;
                Coup = coup;
                numero = automate.NumeroDAttaque;
                Part = coup.coup > 0 ? Mathf.Clamp01(automate.TempsDansLEtat / coup.coup) : 1;
                Origine = pieds;
                Regard = automate.Regard;
                Extinction = 1;
                depuisLaFin = 0;
                dansLaFenetre = true;
                return;
            }
            // La fenêtre vient de finir d'elle-même : la pointe est arrivée. Coupée, elle reste où elle en était.
            if (dansLaFenetre && automate.Etat == EtatDuHeros.Recuperation && automate.NumeroDAttaque == numero) Part = 1;
            dansLaFenetre = false;
            if (depuisLaFin < 0)
            {
                Extinction = 0;
                return;
            }
            depuisLaFin += dt;
            Extinction = dureeDExtinction > 0 ? Mathf.Clamp01(1 - depuisLaFin / dureeDExtinction) : 0;
            if (Extinction > 0) return;
            depuisLaFin = -1;
            Part = 0;
        }

        // Éteint la traînée tout de suite.
        public void Effacer()
        {
            numero = -1;
            depuisLaFin = -1;
            dansLaFenetre = false;
            Part = 0;
            Extinction = 0;
        }
    }
}
