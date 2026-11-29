namespace Larsen.Coeur
{
    /// <summary>
    /// Un temps du morceau : son indice dans la carte, compté depuis 0, et son instant en secondes.
    /// L'absence de temps se déclare par l'indice -1 et l'instant -1.
    /// </summary>
    public readonly struct TempsDuMorceau
    {
        public static readonly TempsDuMorceau Aucun = new TempsDuMorceau(-1, -1);

        public long Indice { get; }

        public double Instant { get; }

        public bool Existe => Indice >= 0;

        public TempsDuMorceau(long indice, double instant)
        {
            Indice = indice;
            Instant = instant;
        }

        public override string ToString() => Existe ? $"temps {Indice} à {Instant} s" : "aucun temps";
    }
}
