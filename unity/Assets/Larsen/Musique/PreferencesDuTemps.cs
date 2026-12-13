using System;
using System.IO;
using UnityEngine;

namespace Larsen
{
    // Ce que le joueur règle du temps et de l'écran : la demi-fenêtre du jugement et le décalage de son matériel, en
    // millisecondes, le battement au sol, caché ou affiché, et les chiffres des dégâts, affichés ou cachés. Les valeurs de
    // départ, les bornes et les crans viennent de `ReglagesDuTemps` ; le battement est caché au départ, les chiffres
    // affichés. Une valeur réglée est toujours ramenée dans ses bornes, et la fenêtre sur un cran : un fichier abîmé ou
    // une main qui insiste ne sortent jamais de ce que les réglages permettent.
    // Elles s'enregistrent en JSON à `Chemin` ; sans chemin, elles ne s'enregistrent pas. Un fichier écrit avant que le
    // battement ou les chiffres s'y enregistrent n'a pas leur clé : il se lit, et chacun y vaut faux, la valeur que
    // JsonUtility donne à un booléen absent. Le battement y est donc caché ; les chiffres s'enregistrent par leur
    // contraire (`chiffresCaches`), pour qu'un fichier sans la clé les garde affichés.
    public sealed class PreferencesDuTemps
    {
        const string NOM_DU_FICHIER = "temps.json";

        [Serializable]
        sealed class Fichier
        {
            public float demiFenetre;
            public float decalage;
            public bool battementAuSol;
            public bool chiffresCaches;
        }

        readonly ReglagesDuTemps reglages;

        public string Chemin { get; }
        public float DemiFenetreMs { get; private set; }
        public float DecalageMs { get; private set; }
        // Vrai quand l'anneau du temps bat au sol sur chaque temps ; faux, il ne se montre qu'à l'éclat d'un geste juste.
        public bool BattementAuSol { get; set; }
        // Vrai quand les dégâts portés et reçus s'écrivent en chiffres à l'écran ; faux, aucun chiffre n'est fabriqué.
        public bool ChiffresAffiches { get; set; } = true;
        // Vrai quand `Lire` a trouvé le fichier et l'a lu ; faux sans chemin, sans fichier, ou quand il est vide ou abîmé :
        // un fichier qui ne se lit pas compte comme un fichier absent.
        public bool FichierLu { get; private set; }

        public static string CheminDuJoueur => Path.Combine(Application.persistentDataPath, NOM_DU_FICHIER);

        // Les valeurs de départ des réglages, enregistrées à `chemin` (null : nulle part).
        public PreferencesDuTemps(ReglagesDuTemps reglages, string chemin)
        {
            this.reglages = reglages ?? throw new ArgumentNullException(nameof(reglages));
            Chemin = chemin;
            ReglerLaFenetre(reglages.demiFenetreDeDepart);
            ReglerLeDecalage(reglages.decalageDeDepart);
        }

        // Les préférences enregistrées à `chemin`, ou celles de départ si le fichier manque ou ne se lit pas ; `FichierLu` dit
        // lequel des deux.
        public static PreferencesDuTemps Lire(ReglagesDuTemps reglages, string chemin)
        {
            var preferences = new PreferencesDuTemps(reglages, chemin);
            if (chemin == null || !File.Exists(chemin)) return preferences;
            try
            {
                var lu = JsonUtility.FromJson<Fichier>(File.ReadAllText(chemin));
                if (lu == null) throw new FormatException("le fichier est vide");
                preferences.ReglerLaFenetre(lu.demiFenetre);
                preferences.ReglerLeDecalage(lu.decalage);
                preferences.BattementAuSol = lu.battementAuSol;
                preferences.ChiffresAffiches = !lu.chiffresCaches;
                preferences.FichierLu = true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("PRÉFÉRENCES : " + chemin + " ne se lit pas, les réglages de départ servent : " + e.Message);
                return new PreferencesDuTemps(reglages, chemin);
            }
            return preferences;
        }

        // La demi-fenêtre la plus proche de `ms` sur un cran, dans ses bornes.
        public void ReglerLaFenetre(float ms)
        {
            if (float.IsNaN(ms) || float.IsInfinity(ms)) return;
            float min = reglages.demiFenetreMin, pas = reglages.pasDeLaFenetre;
            float crans = Mathf.Round((Mathf.Clamp(ms, min, reglages.demiFenetreMax) - min) / pas);
            DemiFenetreMs = Mathf.Min(min + crans * pas, reglages.demiFenetreMax);
        }

        // Élargit la fenêtre de `crans` crans (rétrécit si négatif), sans sortir de ses bornes.
        public void ElargirLaFenetre(int crans) => ReglerLaFenetre(DemiFenetreMs + crans * reglages.pasDeLaFenetre);

        // Le décalage du matériel, borné de part et d'autre par `decalageMax`.
        public void ReglerLeDecalage(float ms)
        {
            if (float.IsNaN(ms) || float.IsInfinity(ms)) return;
            DecalageMs = Mathf.Clamp(ms, -reglages.decalageMax, reglages.decalageMax);
        }

        // Déplace le décalage de `crans` crans de `pasDuDecalage` (vers l'avance si négatif), depuis sa valeur ramenée sur
        // un cran, sans sortir de ses bornes. Un cran non réglé ne déplace rien.
        public void DecalerLeDecalage(int crans)
        {
            float pas = reglages.pasDuDecalage;
            if (!(pas > 0)) return;
            ReglerLeDecalage((Mathf.Round(DecalageMs / pas) + crans) * pas);
        }

        public void Enregistrer()
        {
            if (Chemin == null) return;
            string dossier = Path.GetDirectoryName(Chemin);
            if (!string.IsNullOrEmpty(dossier)) Directory.CreateDirectory(dossier);
            File.WriteAllText(Chemin, JsonUtility.ToJson(new Fichier { demiFenetre = DemiFenetreMs, decalage = DecalageMs, battementAuSol = BattementAuSol, chiffresCaches = !ChiffresAffiches }));
        }
    }
}
