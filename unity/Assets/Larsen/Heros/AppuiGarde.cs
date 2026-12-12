using UnityEngine;

namespace Larsen
{
    // La pression gardée du héros, sans scène ni image : une pression que l'état du héros a refusée, gardée le temps de la
    // fenêtre pour partir à la première image où elle le peut. Elle garde l'action, la visée, le geste tel qu'il a été jugé
    // à la pression, le morceau qui jouait alors, et son âge en secondes de l'image (jamais celles de l'arrêt sur image).
    // Un seul appui est gardé : le dernier pressé remplace l'autre. Au-delà de la fenêtre, il est perdu.
    public sealed class AppuiGarde
    {
        // Vrai tant qu'une pression attend.
        public bool Garde { get; private set; }
        public ActionDuHeros Action { get; private set; }
        // La visée de la pression, dans le plan du sol ; zéro sans visée à la souris.
        public Vector2 Visee { get; private set; }
        // Le geste jugé à la pression : son bonus et sa charge sont ceux de cet instant, pas de celui où il part.
        public GesteDuHeros Geste { get; private set; }
        // Le numéro du morceau qui jouait à la pression.
        public int Morceau { get; private set; }
        // Les secondes passées depuis la pression.
        public float Age { get; private set; }

        // Garde la pression `action`, à la place de celle qui attendait.
        public void Garder(ActionDuHeros action, Vector2 visee, GesteDuHeros geste, int morceau)
        {
            Garde = true;
            Action = action;
            Visee = visee;
            Geste = geste;
            Morceau = morceau;
            Age = 0;
        }

        // Fait vieillir la pression de `dt` secondes ; au-delà de `fenetre`, elle est perdue.
        public void Vieillir(float dt, float fenetre)
        {
            if (!Garde) return;
            if (dt > 0) Age += dt;
            if (Age > fenetre) Effacer();
        }

        public void Effacer() => Garde = false;
    }
}
