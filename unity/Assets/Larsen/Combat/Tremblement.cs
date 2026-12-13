using UnityEngine;

namespace Larsen
{
    // Le tremblement de la caméra après un coup : un décalage dans le plan de l'écran qui s'éteint en ligne droite, de
    // `amplitude` à 0 en `duree`, à `frequence` tours par seconde.
    //   - Dirigé (un coup porté, déclenché avec le sens du coup à l'écran) : il oscille sur l'axe de ce sens, d'un cosinus de
    //     phase nulle ; son premier écart va dans le sens du coup, de toute l'amplitude.
    //   - Sans sens (un coup reçu, bloqué ou renvoyé) : il tourne dans le plan de l'écran.
    // Le premier pas après un déclenchement rend l'écart de l'instant 0 : l'image du coup cogne, quelle que soit la cadence ;
    // chaque pas rend l'écart du début de son temps. Il est le même à coup égal (aucun hasard), et un nouveau coup le relance
    // sans l'additionner.
    public sealed class Tremblement
    {
        static readonly float TOUR = Mathf.PI + Mathf.PI;

        float amplitude, duree, frequence, temps;
        Vector2 sens;

        public bool EnCours => temps < duree;
        public Vector2 Decalage { get; private set; }
        // L'amplitude, la durée et la fréquence du dernier tremblement déclenché ; 0 avant le premier.
        public float Amplitude => amplitude;
        public float Duree => duree;
        public float Frequence => frequence;
        // Le sens à l'écran du dernier tremblement déclenché, de longueur 1 ; nul pour un tremblement sans sens.
        public Vector2 Sens => sens;
        public bool Dirige => sens != Vector2.zero;

        // Déclenche un tremblement ; `sensALEcran` (x vers la droite de l'écran, y vers le haut), non nul, le dirige.
        public void Declencher(float amplitude, float duree, float frequence, Vector2 sensALEcran = default)
        {
            this.amplitude = amplitude;
            this.duree = duree;
            this.frequence = frequence;
            sens = sensALEcran == Vector2.zero ? Vector2.zero : sensALEcran.normalized;
            temps = 0;
        }

        // Rend le décalage de la caméra au début de ce pas, puis fait passer `dt` secondes.
        public Vector2 Avancer(float dt)
        {
            if (!EnCours)
            {
                Decalage = Vector2.zero;
                return Decalage;
            }
            float force = amplitude * (1 - temps / duree);
            float angle = TOUR * frequence * temps;
            Decalage = Dirige ? sens * (Mathf.Cos(angle) * force) : new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * force;
            temps += dt;
            return Decalage;
        }
    }
}
