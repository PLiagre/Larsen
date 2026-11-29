using System;

namespace Larsen
{
    // Le temps du morceau que le combat a vécu : les temps atteints, sans ceux qui sont passés combat suspendu (la pause
    // ouverte, le héros tombé). Le combo et la salle le lisent : une pause ne fait ni fondre l'un ni entrer une vague de
    // l'autre.
    //   - Tant que le combat est suspendu, le temps de combat reste celui du début de la suspension.
    //   - À la reprise, les temps passés entre-temps sont retirés pour de bon : `Suspendus` en garde le compte.
    // La suspension se lit à chaque appel, donc à l'image près : au temps près.
    public sealed class TempsDeCombat
    {
        long debutDeLaSuspension = -1;

        // Les temps du morceau passés combat suspendu, depuis le début.
        public long Suspendus { get; private set; }

        // Le temps de combat quand le morceau atteint le temps `atteint`, le combat étant `suspendu` ou non.
        public long Lire(long atteint, bool suspendu)
        {
            if (suspendu && debutDeLaSuspension < 0) debutDeLaSuspension = atteint;
            if (debutDeLaSuspension < 0) return atteint - Suspendus;
            if (suspendu) return debutDeLaSuspension - Suspendus;
            Suspendus += Math.Max(0, atteint - debutDeLaSuspension);
            debutDeLaSuspension = -1;
            return atteint - Suspendus;
        }
    }
}
