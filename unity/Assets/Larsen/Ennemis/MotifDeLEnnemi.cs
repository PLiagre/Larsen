using System;

namespace Larsen
{
    // Le motif rythmique d'un type d'ennemi, écrit en temps du morceau : un cycle de `periode` temps, et les temps de
    // ce cycle où son coup peut frapper. Le temps `k` de la carte est du motif quand son rang dans le cycle (`k` modulo
    // la période) est l'un des temps du motif.
    //   - le contact, période 1, temps 0 : il peut frapper sur chaque temps ;
    //   - un temps sur deux : période 2, un seul temps.
    // Un motif est faux quand sa période est inférieure à 1, quand il n'a aucun temps, ou quand l'un de ses temps sort
    // du cycle : il ne frappe alors jamais, et `Faute` dit pourquoi.
    public static class MotifDeLEnnemi
    {
        // Ce qui rend le motif faux ; nul s'il est juste.
        public static string Faute(int periode, int[] temps)
        {
            if (periode < 1) return "la période du motif vaut " + periode + " : il lui faut au moins un temps";
            if (temps == null || temps.Length == 0) return "le motif est vide : il ne frappe sur aucun temps";
            foreach (int t in temps)
                if (t < 0 || t >= periode) return "le temps " + t + " du motif sort de son cycle de " + periode + " temps";
            return null;
        }

        // Vrai si le temps `indice` de la carte est du motif ; faux pour un motif faux.
        public static bool Contient(long indice, int periode, int[] temps)
        {
            if (indice < 0 || Faute(periode, temps) != null) return false;
            long rang = indice % periode;
            return Array.IndexOf(temps, (int)rang) >= 0;
        }

        // Le premier temps du motif à partir de `auPlusTot` ; -1 pour un motif faux, qui n'en a aucun.
        public static long ProchaineFrappe(long auPlusTot, int periode, int[] temps)
        {
            if (Faute(periode, temps) != null) return -1;
            long indice = Math.Max(0, auPlusTot);
            while (!Contient(indice, periode, temps)) indice++;
            return indice;
        }
    }
}
