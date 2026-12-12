using System;

namespace Larsen
{
    public enum PhaseDuPassage { Fermeture, Ouverture, Fini }

    // Le passage d'une porte, compté en temps de combat : le voile se ferme en `Fermeture` temps, la salle change au plus
    // noir, puis le voile se lève en `Ouverture` temps. Ce qui le fait avancer lit l'horloge audio et ne lui donne rien
    // pendant que le combat est suspendu : il ne lit ni les images ni l'horloge du système.
    //   - L'opacité du voile monte de 0 à 1 pendant la fermeture, vaut 1 au plus noir, et redescend à 0 pendant
    //     l'ouverture ; 0 le passage fini.
    //   - L'avance qui atteint la fin de la fermeture franchit le plus noir, une seule fois : elle s'y arrête, ce qui la
    //     dépasse est laissé, et l'image qui la lit voit le voile à 1. L'ouverture se compte depuis elle.
    //   - Une fermeture nulle franchit le plus noir à la première avance, même nulle ; une ouverture nulle finit le passage
    //     à l'avance qui suit le plus noir.
    //   - Un passage peut partir d'un voile déjà en partie fermé (une porte franchie pendant que le voile se lève) : sa
    //     fermeture reprend à cette opacité, sans que le voile saute.
    //   - Les temps arrivent en pas que l'horloge audio arrondit à l'échantillon : une fin atteinte à `Tolerance` près (un
    //     échantillon, que l'appelant donne en temps) est atteinte.
    public sealed class PassageDUnePorte
    {
        bool avanceApresLePlusNoir;

        public PassageDUnePorte(double fermeture, double ouverture, double opaciteDeDepart = 0, double tolerance = 0)
        {
            Fermeture = Math.Max(0, fermeture);
            Ouverture = Math.Max(0, ouverture);
            Tolerance = Math.Max(0, tolerance);
            Ecoule = Math.Min(1, Math.Max(0, opaciteDeDepart)) * Fermeture;
        }

        // L'écart, en temps, en deçà duquel une fin est atteinte : l'arrondi de l'horloge audio.
        public double Tolerance { get; }

        // Les temps de la fermeture et de l'ouverture.
        public double Fermeture { get; }
        public double Ouverture { get; }
        // Les temps passés depuis la porte, sans ceux que le plus noir a laissés.
        public double Ecoule { get; private set; }
        // Le plus noir est franchi : la salle a changé.
        public bool AuPlusNoirFranchi { get; private set; }

        public PhaseDuPassage Phase
        {
            get
            {
                if (!AuPlusNoirFranchi) return PhaseDuPassage.Fermeture;
                bool leve = Ouverture > 0 ? Ecoule - Fermeture >= Ouverture - Tolerance : avanceApresLePlusNoir;
                return leve ? PhaseDuPassage.Fini : PhaseDuPassage.Ouverture;
            }
        }

        // L'opacité du voile, de 0 (le jeu se voit) à 1 (le plus noir).
        public double Opacite
        {
            get
            {
                if (!AuPlusNoirFranchi) return Fermeture > 0 ? Math.Min(1, Ecoule / Fermeture) : 1;
                if (Phase == PhaseDuPassage.Fini) return 0;
                return Ouverture > 0 ? Math.Max(0, 1 - (Ecoule - Fermeture) / Ouverture) : 1;
            }
        }

        // Avance le passage de `temps` temps de combat (négatif : rien). Vrai si cette avance franchit le plus noir.
        public bool Avancer(double temps)
        {
            temps = Math.Max(0, temps);
            Ecoule += temps;
            if (AuPlusNoirFranchi)
            {
                avanceApresLePlusNoir = true;
                return false;
            }
            if (Ecoule < Fermeture - Tolerance) return false;
            Ecoule = Fermeture;
            AuPlusNoirFranchi = true;
            return true;
        }
    }
}
