using System;
using System.Collections;
using Larsen.Coeur;

namespace Larsen.Captures
{
    // Joue, sur l'horloge audio figée des captures, le passage qu'une porte franchie lance (`ControleDeLaRun.EnPassage`) : le
    // passage n'avance que des échantillons que l'horloge a joués, et une horloge figée n'en joue aucun, il ne finirait jamais.
    // L'aide donne donc à la source figée un quart de temps du morceau qui joue par image, et s'arrête à l'image où le passage
    // en est là :
    //   - `JusquAuPlusNoir` : la porte est prise, le voile est à l'opacité 1 ;
    //   - `JusquAuVoileLeve` : le passage est fini, le voile est à l'opacité 0.
    // À la porte du boss, le morceau change en route et part un délai plus loin : le quart de temps se lit chaque image sur
    // l'horloge en cours, et l'aide continue d'avancer pendant ce délai pour que le morceau parte.
    //   - Elle se joue après l'image où le héros a franchi la porte. Elle échoue si aucun passage n'est en cours, sauf pour la
    //     porte de la fin, que la run prend tout de suite sans voile (l'aide ne fait alors rien), et si la salle n'a pas changé
    //     quand la fermeture du voile est finie.
    //   - Elle échoue aussi si l'arrêt n'est pas atteint en `IMAGES_MAX` images.
    //   - Elle pose le temps par `poserLeTemps`, avec la valeur absolue de l'horloge audio : le scénario y écrit sa source
    //     figée, et relit ensuite `source.TempsDsp` pour tenir son temps. L'horloge ne recule jamais.
    static class PassageDesCaptures
    {
        // Le plus d'images qu'un passage peut durer avant que l'aide le dise bloqué : bien plus que la fermeture, l'ouverture et
        // le délai du départ d'un morceau, à un quart de temps par image.
        internal const int IMAGES_MAX = 240;
        // Les pas d'horloge d'un temps du morceau.
        internal const int PAS_PAR_TEMPS = 4;

        // Joue le passage jusqu'à l'image où la porte est prise et le voile au plus noir.
        internal static IEnumerable JusquAuPlusNoir(ControleDeLaRun run, HorlogeDuMorceau horloge, Action<double> poserLeTemps) =>
            Jouer(run, horloge, poserLeTemps, false);

        // Joue le passage jusqu'à l'image où le voile est levé et le passage fini.
        internal static IEnumerable JusquAuVoileLeve(ControleDeLaRun run, HorlogeDuMorceau horloge, Action<double> poserLeTemps) =>
            Jouer(run, horloge, poserLeTemps, true);

        // Donne à l'horloge un quart de temps du morceau qui joue, et laisse passer une image.
        internal static IEnumerable UnQuartDeTemps(HorlogeDuMorceau horloge, Action<double> poserLeTemps)
        {
            Avancer(horloge, poserLeTemps);
            yield return null;
        }

        static void Avancer(HorlogeDuMorceau horloge, Action<double> poserLeTemps)
        {
            if (horloge == null || poserLeTemps == null) throw new ArgumentNullException(horloge == null ? nameof(horloge) : nameof(poserLeTemps));
            if (horloge.Source == null || horloge.Horloge == null) throw new InvalidOperationException("aucun morceau ne joue : l'horloge figée n'a rien à avancer");
            poserLeTemps(horloge.Source.TempsDsp + 60.0 / horloge.Horloge.Carte.Tempo / PAS_PAR_TEMPS);
        }

        static IEnumerable Jouer(ControleDeLaRun run, HorlogeDuMorceau horloge, Action<double> poserLeTemps, bool jusquAuVoileLeve)
        {
            if (run == null) throw new ArgumentNullException(nameof(run));
            if (!run.EnPassage)
            {
                // La porte de la fin est prise à l'image même, sans voile : rien à jouer.
                if (run.Run != null && run.Run.Etat == EtatDeRun.Finie) yield break;
                throw new InvalidOperationException("aucun passage n'est en cours : le héros posé au-delà d'une porte ouverte ne lance pas le voile (état de la run : "
                    + (run.Run != null ? run.Run.Etat.ToString() : "aucune run") + ")");
            }

            // La porte est déjà prise si le voile a passé sa fermeture avant l'appel ; sinon l'événement de la run le dit.
            bool prise = run.PhaseDuPassage != PhaseDuPassage.Fermeture;
            Action laPorteEstPrise = () => prise = true;
            run.UnePorteEstPassee += laPorteEstPrise;
            try
            {
                for (int images = 0; ; images++)
                {
                    bool fini = !run.EnPassage;
                    if (!prise && (fini || run.PhaseDuPassage != PhaseDuPassage.Fermeture))
                        throw new InvalidOperationException("la fermeture du voile est finie et la salle n'a pas changé : la run n'a pas pris la porte au plus noir");
                    if (prise && (jusquAuVoileLeve ? fini : run.OpaciteDuVoile >= 1f)) yield break;
                    if (fini) throw new InvalidOperationException("le passage a fini sans que le voile soit au plus noir à une image jouée");
                    if (images >= IMAGES_MAX)
                        throw new InvalidOperationException("le passage n'est pas " + (jusquAuVoileLeve ? "fini" : "au plus noir") + " après " + IMAGES_MAX + " images : phase "
                            + run.PhaseDuPassage + ", opacité " + run.OpaciteDuVoile);
                    Avancer(horloge, poserLeTemps);
                    yield return null;
                }
            }
            finally
            {
                run.UnePorteEstPassee -= laPorteEstPrise;
            }
        }
    }
}
