using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le battement de l'ambiance : la part dont la lumière et la lueur du décor montent sur le temps du morceau.
    //   - Il se lit sur l'horloge audio, à l'échantillon joué, sans le décalage calibré du joueur : comme l'anneau, il
    //     bat sur ce que le morceau joue. Il a la forme du battement de l'anneau (`AnneauDuTemps.Battement`) : sommet
    //     pile sur le temps, retour au repos en `dureeDuBattement` d'un temps.
    //   - Le premier temps de la mesure porte `accentDeLaMesure` en plus ; la mesure se compte depuis le premier temps
    //     du morceau qui joue, avec les temps par mesure de ce morceau.
    //   - Le résultat ne dépasse jamais `amplitudeMaximale`, accent compris.
    //   - Sans morceau qui joue, ou avant son premier échantillon, il vaut 0.
    //   - Il ne garde rien d'une image à l'autre : il lit l'horloge du morceau en cours à chaque appel, et suit donc le
    //     changement de morceau dès le premier temps du nouveau, à son tempo.
    // Tous les chiffres viennent de `ReglagesDeLAmbiance`.
    public static class BattementDeLAmbiance
    {
        // Le battement du morceau qui joue, à l'échantillon que l'horloge audio dit joué.
        public static float Amplitude(HorlogeDuMorceau morceau, ReglagesDeLAmbiance reglages)
        {
            if (morceau == null || reglages == null || !morceau.Commence) return 0;
            return Amplitude(morceau.Horloge, morceau.EchantillonsJoues, TempsParMesure(morceau), reglages);
        }

        // Les temps d'une mesure du morceau qui joue : ceux du morceau en sections, sinon ceux des couches du morceau des
        // salles ; 0 quand le morceau n'en dit rien, et le battement n'a alors pas d'accent.
        public static int TempsParMesure(HorlogeDuMorceau morceau)
        {
            if (morceau == null) return 0;
            if (morceau.ReglagesEnSections != null) return morceau.ReglagesEnSections.tempsParMesure;
            return morceau.couches != null ? morceau.couches.tempsParMesure : 0;
        }

        // Le battement sur l'horloge `h` après `echantillons` échantillons joués, avec `tempsParMesure` temps par mesure.
        public static float Amplitude(Horloge h, long echantillons, int tempsParMesure, ReglagesDeLAmbiance reglages)
        {
            if (h == null || reglages == null || echantillons < 0 || !(reglages.amplitudeMaximale > 0)) return 0;
            float forme = AnneauDuTemps.Battement(h, echantillons, reglages.dureeDuBattement);
            if (!(forme > 0)) return 0;
            float amplitude = reglages.amplitudeDuBattement;
            if (tempsParMesure > 0 && h.TempsEnCours(echantillons) % tempsParMesure == 0) amplitude *= 1 + reglages.accentDeLaMesure;
            float battement = amplitude * forme;
            if (!(battement > 0)) return 0;
            return Mathf.Min(battement, reglages.amplitudeMaximale);
        }
    }
}
