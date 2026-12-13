using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Larsen
{
    // Le calage des gestes d'un personnage (`calage.txt` de son dossier de Modeles/) : ce que le fichier d'une animation ne
    // dit pas. Le jeu le lit pour caler les animations du héros sur son automate ; le contrôle des modèles le lit pour
    // refuser un dossier.
    //   - Une ligne « geste : valeur » par geste, « # » ouvre un commentaire. La valeur dit « boucle » ou « une fois », puis,
    //     séparés par « ; », « cycle <mètres> m », « coup <début> <fin> », « coup <instant> » ou « garde <levée> <relâchée> »,
    //     en secondes de l'animation, la virgule ou le point pour les décimales.
    //   - Un jeu de gestes (`JeuDeGestes`) dit ce que le calage doit dire. Le héros (`HEROS`) : ses neuf gestes ; `repos` et
    //     `course` bouclent, et eux seuls ; `course` dit ses mètres par cycle ; `attaque`, `speciale` et `ultime` disent
    //     leur coup par son début et sa fin, `parade` sa garde. Un ennemi (`ENNEMI`) : ses sept gestes ; `repos`, `marche`
    //     et `etourdi` bouclent, et eux seuls ; `marche` dit ses mètres par cycle ; `annonce` dit l'instant de son coup. La
    //     veilleuse de la halte (`VEILLEUSE`) : son seul geste, `repos`, qui boucle, sans cycle ni repère ; son jeu est
    //     exclusif : son dossier ne porte aucun autre geste.
    //     Aucun autre geste n'a de repère ; un repère tient dans son animation, et une fin vient après son début.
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
        // Les gestes d'un ennemi, dans l'ordre de la règle ; ceux qui bouclent, celui qui a ses mètres par cycle, celui
        // dont le coup se dit d'un seul instant.
        public static readonly string[] GESTES_D_UN_ENNEMI = { "repos", "marche", "annonce", "coup-recu", "projection", "chute", "etourdi" };
        public static readonly string[] GESTES_EN_BOUCLE_D_UN_ENNEMI = { "repos", "marche", "etourdi" };
        public const string GESTE_A_CYCLE_D_UN_ENNEMI = "marche";
        public const string GESTE_A_INSTANT = "annonce";
        // Le seul geste de la veilleuse, qui boucle.
        public const string REPOS = "repos";
        public static readonly string[] GESTES_DE_LA_VEILLEUSE = { REPOS };
        public const string COUP = "coup";
        public const string GARDE = "garde";
        // L'écart toléré entre un repère et le bout de son animation, en secondes.
        const float TOLERANCE_DU_REPERE_S = 1e-3f;
        static readonly Regex LIGNE = new Regex(@"^\s*([^:#]+?)\s*:\s*(.*?)\s*$");
        static readonly Regex PARTIE_CYCLE = new Regex(@"^cycle\s+(\S+)\s*m$");
        static readonly Regex PARTIE_REPERE = new Regex(@"^(coup|garde)\s+(\S+)\s+(\S+)$");
        static readonly Regex PARTIE_INSTANT = new Regex(@"^(coup)\s+(\S+)$");

        // Ce qu'un calage doit dire des gestes d'un personnage : lesquels, ceux qui bouclent, celui qui a ses mètres par
        // cycle, ceux dont le coup a un début et une fin, celui qui a une garde, ceux dont le coup est un seul instant.
        public sealed class JeuDeGestes
        {
            // « du héros », « de l'ennemi » : ce que nomment les fautes.
            public string qui;
            // Ce que le calage dit, nommé quand il manque.
            public string ceQueDitLeCalage;
            public string[] gestes;
            public string[] enBoucle;
            public string aCycle;
            public string[] aCoup = new string[0];
            public string aGarde;
            public string[] aInstant = new string[0];
            // Vrai si le dossier ne porte que ces gestes : un autre `<nom>@<geste>.fbx` est une faute.
            public bool exclusif;

            public bool Boucle(string geste) => enBoucle.Contains(geste);
            // Les gestes qui ont un instant de coup : le début du coup, ou l'instant seul.
            public IEnumerable<string> GestesAuRepereDuCoup => aCoup.Concat(aInstant);
        }

        public static readonly JeuDeGestes HEROS = new JeuDeGestes
        {
            qui = "du héros",
            ceQueDitLeCalage = "les boucles, la course et les repères des coups",
            gestes = GESTES_DU_HEROS,
            enBoucle = GESTES_EN_BOUCLE,
            aCycle = GESTE_A_CYCLE,
            aCoup = GESTES_A_COUP,
            aGarde = GESTE_A_GARDE,
        };

        public static readonly JeuDeGestes ENNEMI = new JeuDeGestes
        {
            qui = "de l'ennemi",
            ceQueDitLeCalage = "les boucles, la marche et l'instant du coup de l'annonce",
            gestes = GESTES_D_UN_ENNEMI,
            enBoucle = GESTES_EN_BOUCLE_D_UN_ENNEMI,
            aCycle = GESTE_A_CYCLE_D_UN_ENNEMI,
            aInstant = new[] { GESTE_A_INSTANT },
        };

        public static readonly JeuDeGestes VEILLEUSE = new JeuDeGestes
        {
            qui = "de la veilleuse",
            ceQueDitLeCalage = "la boucle du repos",
            gestes = GESTES_DE_LA_VEILLEUSE,
            enBoucle = GESTES_DE_LA_VEILLEUSE,
            exclusif = true,
        };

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
            // Le repère est un seul instant (`debut`), sans fin.
            public bool instant;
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
                    var instant = PARTIE_INSTANT.Match(partie);
                    if (cycle.Success && Nombre(cycle.Groups[1].Value, out float metres))
                        geste.cycle = metres;
                    else if (repere.Success && geste.repere == null && Nombre(repere.Groups[2].Value, out float debut) && Nombre(repere.Groups[3].Value, out float fin))
                    {
                        geste.repere = repere.Groups[1].Value;
                        geste.debut = debut;
                        geste.fin = fin;
                    }
                    else if (instant.Success && geste.repere == null && Nombre(instant.Groups[2].Value, out float a))
                    {
                        geste.repere = instant.Groups[1].Value;
                        geste.debut = a;
                        geste.instant = true;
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

        public static string Secondes(float s) => s.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',') + " s";

        // Ce que le calage a de faux pour les gestes d'un héros.
        public static List<string> FautesDuCalage(Calage calage, IDictionary<string, float> durees) => FautesDuCalage(calage, durees, HEROS);

        // Ce que le calage a de faux pour les gestes du jeu `jeu` ; `calage` nul veut dire que le fichier manque. `durees`
        // donne la durée de chaque animation présente, en secondes : un repère d'un geste sans animation n'est pas borné
        // ici, son fichier manquant est déjà une faute.
        public static List<string> FautesDuCalage(Calage calage, IDictionary<string, float> durees, JeuDeGestes jeu)
        {
            if (calage == null) return new List<string> { "aucun calage (" + FICHIER_DE_CALAGE + ") : " + jeu.ceQueDitLeCalage + " ne sont pas dits" };
            var fautes = new List<string>(calage.fautes);
            foreach (var nom in jeu.gestes)
            {
                if (!calage.gestes.TryGetValue(nom, out var geste))
                {
                    fautes.Add("le calage ne dit rien de « " + nom + " »");
                    continue;
                }
                bool doitBoucler = jeu.Boucle(nom);
                if (geste.boucle != doitBoucler)
                    fautes.Add("« " + nom + " » " + (doitBoucler ? "doit boucler" : "ne boucle pas") + ", le calage dit « " + (geste.boucle ? "boucle" : "une fois") + " »");
                if (nom == jeu.aCycle && !(geste.cycle > 0))
                    fautes.Add("le calage ne dit pas les mètres que « " + nom + " » parcourt en un cycle");
                bool aInstant = jeu.aInstant.Contains(nom);
                string attendu = jeu.aCoup.Contains(nom) || aInstant ? COUP : nom == jeu.aGarde ? GARDE : null;
                if (geste.repere != attendu)
                {
                    fautes.Add(attendu == null
                        ? "« " + nom + " » n'a pas de repère, le calage lui donne « " + geste.repere + " »"
                        : "le calage ne dit pas " + (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " »");
                    continue;
                }
                if (attendu == null) continue;
                if (geste.instant != aInstant)
                {
                    fautes.Add(aInstant
                        ? "le coup de « " + nom + " » se dit d'un seul instant, le calage lui donne un début et une fin"
                        : (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " » se dit par son début et sa fin, le calage n'en donne qu'un instant");
                    continue;
                }
                float duree = 0;
                bool borne = durees != null && durees.TryGetValue(nom, out duree);
                if (aInstant)
                {
                    string quoi = "le coup de « " + nom + " » (" + Secondes(geste.debut) + ")";
                    if (borne && (geste.debut < -TOLERANCE_DU_REPERE_S || geste.debut > duree + TOLERANCE_DU_REPERE_S))
                        fautes.Add(quoi + " sort de son animation (0 à " + Secondes(duree) + ")");
                    continue;
                }
                string quoiEntier = (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " » (" + Secondes(geste.debut) + " à " + Secondes(geste.fin) + ")";
                if (!(geste.fin > geste.debut))
                    fautes.Add(quoiEntier + " : la fin ne vient pas après le début");
                if (borne && (geste.debut < -TOLERANCE_DU_REPERE_S || geste.fin > duree + TOLERANCE_DU_REPERE_S))
                    fautes.Add(quoiEntier + " sort de son animation (0 à " + Secondes(duree) + ")");
            }
            return fautes;
        }
    }
}
