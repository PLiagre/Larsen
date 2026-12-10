using UnityEngine;

namespace Larsen
{
    // Le tremblement de la caméra après un coup porté : un décalage dans le plan de l'écran qui tourne à
    // `frequence` tours par seconde et s'éteint en ligne droite, de `amplitude` à 0 en `duree`. Il est le même à
    // coup égal (aucun hasard), et un nouveau coup le relance sans l'additionner.
    public sealed class Tremblement
    {
        static readonly float TOUR = Mathf.PI + Mathf.PI;

        float amplitude, duree, frequence, temps;

        public bool EnCours => temps < duree;
        public Vector2 Decalage { get; private set; }
        // L'amplitude, la durée et la fréquence du dernier tremblement déclenché ; 0 avant le premier.
        public float Amplitude => amplitude;
        public float Duree => duree;
        public float Frequence => frequence;

        public void Declencher(float amplitude, float duree, float frequence)
        {
            this.amplitude = amplitude;
            this.duree = duree;
            this.frequence = frequence;
            temps = 0;
        }

        // Fait passer `dt` secondes ; rend le décalage de la caméra à ce moment.
        public Vector2 Avancer(float dt)
        {
            temps += dt;
            if (!EnCours)
            {
                Decalage = Vector2.zero;
                return Decalage;
            }
            float force = amplitude * (1 - temps / duree);
            float angle = TOUR * frequence * temps;
            Decalage = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * force;
            return Decalage;
        }
    }
}
