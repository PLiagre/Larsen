using Larsen.Coeur;

namespace Larsen
{
    // Un geste du héros qui vient de partir, jugé à sa pression : l'action, et s'il tombe sur le temps. `Juge` est faux
    // quand aucun morceau ne joue : le geste n'a alors pas été jugé, et il n'est pas sur le temps. Le jugement ne
    // change rien au geste, qui est déjà parti.
    public readonly struct GesteDuHeros
    {
        public ActionDuHeros Action { get; }
        public bool Juge { get; }
        public GesteJuge Jugement { get; }
        public bool SurLeTemps => Juge && Jugement.SurLeTemps;

        public GesteDuHeros(ActionDuHeros action, bool juge, GesteJuge jugement)
        {
            Action = action;
            Juge = juge;
            Jugement = jugement;
        }
    }
}
