using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Larsen
{
    // Le calage des gestes d'un héros (`calage.txt` de son dossier de Modeles/) : ce que le fichier d'une animation ne dit
    // pas. Le jeu le lit pour caler ses animations sur l'automate ; le contrôle des modèles le lit pour refuser un dossier.
    //   - Une ligne « geste : valeur » par geste, « # » ouvre un commentaire. La valeur dit « boucle » ou « une fois », puis,
    //     séparés par « ; », « cycle <mètres> m », « coup <début> <fin> » ou « garde <levée> <relâchée> », en secondes de
    //     l'animation, la virgule ou le point pour les décimales.
    //   - Les neuf gestes d'un héros (`GESTES_DU_HEROS`) ; `repos` et `course` bouclent, et eux seuls ; `course` dit ses
    //     mètres par cycle ; `attaque`, `speciale` et `ultime` disent leur coup, `parade` sa garde, et aucun autre geste n'a
    //     de repère ; un repère tient dans son animation, et sa fin vient après son début.
    // Lire et juger sont des fonctions pures d'un texte et des durées des animations : aucune ne lit de fichier.
    public static class CalageDesGestes
    {
        public const string FICHIER_DE_CALAGE = "calage.txt";
        // Les gestes d'un héros, dans l'ordre de la règle ; ceux qui bouclent, ceux qui ont un coup, celui qui a une garde,
        // celui qui a ses mètres par cycle.
        public static readonly string[] GESTES_DU_HEROS = { "repos", "course", "attaque", "speciale", "ultime", "dash", "parade", "coup-recu", "chute" };
        public static readonly string[] GESTES_EN_BOUCLE = { "repos", "course" };
        public static readonly string[] GESTES_A_COUP = { "attaque", "speciale", "ultime" };
        public const string GESTE_A_GARDE = "parade";
        public const string GESTE_A_CYCLE = "course";
        public const string COUP = "coup";
        public const string GARDE = "garde";
        // L'écart toléré entre un repère et le bout de son animation, en secondes.
        const float TOLERANCE_DU_REPERE_S = 1e-3f;
        static readonly Regex LIGNE = new Regex(@"^\s*([^:#]+?)\s*:\s*(.*?)\s*$");
        static readonly Regex PARTIE_CYCLE = new Regex(@"^cycle\s+(\S+)\s*m$");
        static readonly Regex PARTIE_REPERE = new Regex(@"^(coup|garde)\s+(\S+)\s+(\S+)$");

        // Ce que le calage dit d'un geste ; -1 veut dire « non dit ».
        public sealed class CalageDUnGeste
        {
            public string geste;
            public bool boucle;
            public float cycle = -1;
            // « coup », « garde », ou nul sans repère.
            public string repere;
            public float debut = -1;
            public float fin = -1;
        }

        // Un calage lu : ses gestes, et les fautes de forme de son texte.
        public sealed class Calage
        {
            public Dictionary<string, CalageDUnGeste> gestes = new Dictionary<string, CalageDUnGeste>();
            public List<string> fautes = new List<string>();
        }

        // Le calage écrit dans `texte` ; un texte nul se lit comme un texte vide.
        public static Calage LireLeCalage(string texte)
        {
            var calage = new Calage();
            foreach (var brute in (texte ?? "").Split('\n'))
            {
                string ligne = brute.Trim();
                if (ligne.Length == 0 || ligne.StartsWith("#")) continue;
                var m = LIGNE.Match(ligne);
                if (!m.Success)
                {
                    calage.fautes.Add("le calage a une ligne sans « geste : valeur » : « " + ligne + " »");
                    continue;
                }
                var geste = new CalageDUnGeste { geste = m.Groups[1].Value };
                if (calage.gestes.ContainsKey(geste.geste))
                {
                    calage.fautes.Add("le calage dit deux fois « " + geste.geste + " »");
                    continue;
                }
                var parties = m.Groups[2].Value.Split(';').Select(p => p.Trim()).ToList();
                if (parties[0] == "boucle") geste.boucle = true;
                else if (parties[0] != "une fois")
                    calage.fautes.Add("le calage de « " + geste.geste + " » ne dit ni « boucle » ni « une fois » : « " + parties[0] + " »");
                foreach (var partie in parties.Skip(1))
                {
                    var cycle = PARTIE_CYCLE.Match(partie);
                    var repere = PARTIE_REPERE.Match(partie);
                    if (cycle.Success && Nombre(cycle.Groups[1].Value, out float metres))
                        geste.cycle = metres;
                    else if (repere.Success && geste.repere == null && Nombre(repere.Groups[2].Value, out float debut) && Nombre(repere.Groups[3].Value, out float fin))
                    {
                        geste.repere = repere.Groups[1].Value;
                        geste.debut = debut;
                        geste.fin = fin;
                    }
                    else
                        calage.fautes.Add("le calage de « " + geste.geste + " » a une partie illisible : « " + partie + " »");
                }
                calage.gestes.Add(geste.geste, geste);
            }
            return calage;
        }

        static bool Nombre(string texte, out float valeur) =>
            float.TryParse(texte.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out valeur) && !float.IsNaN(valeur) && !float.IsInfinity(valeur);

        static string Secondes(float s) => s.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',') + " s";

        // Ce que le calage a de faux pour les gestes d'un héros ; `calage` nul veut dire que le fichier manque. `durees` donne
        // la durée de chaque animation présente, en secondes : un repère d'un geste sans animation n'est pas borné ici, son
        // fichier manquant est déjà une faute.
        public static List<string> FautesDuCalage(Calage calage, IDictionary<string, float> durees)
        {
            if (calage == null) return new List<string> { "aucun calage (" + FICHIER_DE_CALAGE + ") : les boucles, la course et les repères des coups ne sont pas dits" };
            var fautes = new List<string>(calage.fautes);
            foreach (var nom in GESTES_DU_HEROS)
            {
                if (!calage.gestes.TryGetValue(nom, out var geste))
                {
                    fautes.Add("le calage ne dit rien de « " + nom + " »");
                    continue;
                }
                bool doitBoucler = GESTES_EN_BOUCLE.Contains(nom);
                if (geste.boucle != doitBoucler)
                    fautes.Add("« " + nom + " » " + (doitBoucler ? "doit boucler" : "ne boucle pas") + ", le calage dit « " + (geste.boucle ? "boucle" : "une fois") + " »");
                if (nom == GESTE_A_CYCLE && !(geste.cycle > 0))
                    fautes.Add("le calage ne dit pas les mètres que « " + nom + " » parcourt en un cycle");
                string attendu = GESTES_A_COUP.Contains(nom) ? COUP : nom == GESTE_A_GARDE ? GARDE : null;
                if (geste.repere != attendu)
                {
                    fautes.Add(attendu == null
                        ? "« " + nom + " » n'a pas de repère, le calage lui donne « " + geste.repere + " »"
                        : "le calage ne dit pas " + (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " »");
                    continue;
                }
                if (attendu == null) continue;
                string quoi = (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " » (" + Secondes(geste.debut) + " à " + Secondes(geste.fin) + ")";
                if (!(geste.fin > geste.debut))
                    fautes.Add(quoi + " : la fin ne vient pas après le début");
                if (durees != null && durees.TryGetValue(nom, out float duree)
                    && (geste.debut < -TOLERANCE_DU_REPERE_S || geste.fin > duree + TOLERANCE_DU_REPERE_S))
                    fautes.Add(quoi + " sort de son animation (0 à " + Secondes(duree) + ")");
            }
            return fautes;
        }
    }
}
