using System;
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
    //   - Les gestes facultatifs du héros (`GESTES_FACULTATIFS_DU_HEROS`) : `attaque-2`, `attaque-3` et `coup-de-dash`. Un
    //     dossier peut les porter ou non. Un facultatif dont l'animation est là se cale comme `attaque` : une fois, son coup
    //     par son début et sa fin, un « depuis » permis. Sans son animation, sa ligne de calage n'est pas jugée, et son coup
    //     joue `attaque` (`GesteDuCoup`).
    //   - Un coup dit par son début et sa fin peut dire d'où part son élan, « depuis <instant> » : l'élan joue l'animation
    //     de cet instant jusqu'au début du coup, au lieu de son début. Il tombe entre 0 et le début du coup. `FautesDeLElan`
    //     juge l'élan que ce départ demande aux durées des réglages du héros : il n'est jamais joué à plus de
    //     `vitesseMaximaleDeLElan` fois la vitesse de l'animation.
    //   - Le coup d'un seul instant (l'annonce d'un ennemi) peut dire de même d'où part son annonce, « depuis <instant> » :
    //     l'annonce joue l'animation de cet instant jusqu'à son coup, au lieu de son début. Il tombe entre 0 et l'instant du
    //     coup. `FautesDeLAnnonce` juge la montée que ce départ demande à la durée de l'annonce : elle n'est jamais jouée à
    //     plus de `vitesseMaximaleDeLAnnonce` fois la vitesse de l'animation. Aucun autre geste n'a de « depuis ».
    //   - La marche d'un ennemi avance son cycle de la distance que son corps parcourt : jouée à la vitesse d'approche de
    //     son type, elle ne va jamais à plus de `vitesseMaximaleDeLElan` fois la vitesse de son animation, lue au calage
    //     (ses mètres par cycle) et à sa durée (`FautesDeLaMarche`).
    // Lire et juger sont des fonctions pures d'un texte, des durées des animations et des réglages : aucune ne lit de
    // fichier.
    public static class CalageDesGestes
    {
        public const string FICHIER_DE_CALAGE = "calage.txt";
        // Les gestes d'un héros, dans l'ordre de la règle ; ceux qui bouclent, ceux qui ont un coup, celui qui a une garde,
        // celui qui a ses mètres par cycle.
        public static readonly string[] GESTES_DU_HEROS = { "repos", "course", "attaque", "speciale", "ultime", "dash", "parade", "coup-recu", "chute" };
        public static readonly string[] GESTES_EN_BOUCLE = { "repos", "course" };
        public static readonly string[] GESTES_A_COUP = { "attaque", "speciale", "ultime" };
        // Les gestes que le héros peut porter en plus des neuf : le deuxième et le troisième coup de la suite, et le coup de
        // dash. Le premier coup de la suite joue toujours `attaque`.
        public const string ATTAQUE = "attaque";
        public const string ATTAQUE_2 = "attaque-2";
        public const string ATTAQUE_3 = "attaque-3";
        public const string COUP_DE_DASH = "coup-de-dash";
        public static readonly string[] GESTES_FACULTATIFS_DU_HEROS = { ATTAQUE_2, ATTAQUE_3, COUP_DE_DASH };
        // Le geste qui joue chaque rang de la suite, quand le corps le porte ; un rang au-delà joue `attaque`.
        static readonly string[] GESTES_DES_RANGS = { ATTAQUE, ATTAQUE_2, ATTAQUE_3 };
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
        public const string DEPUIS = "depuis";
        // L'écart toléré entre un repère et le bout de son animation, en secondes.
        const float TOLERANCE_DU_REPERE_S = 1e-3f;
        // La part tolérée au-dessus de la vitesse maximale de l'élan : l'arrondi des flottants, pas un réglage.
        const float TOLERANCE_DE_LA_VITESSE = 1e-4f;
        static readonly Regex LIGNE = new Regex(@"^\s*([^:#]+?)\s*:\s*(.*?)\s*$");
        static readonly Regex PARTIE_CYCLE = new Regex(@"^cycle\s+(\S+)\s*m$");
        static readonly Regex PARTIE_REPERE = new Regex(@"^(coup|garde)\s+(\S+)\s+(\S+)$");
        static readonly Regex PARTIE_INSTANT = new Regex(@"^(coup)\s+(\S+)$");
        static readonly Regex PARTIE_DEPUIS = new Regex(@"^depuis\s+(\S+)$");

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
            // Les gestes que le dossier peut porter en plus : chacun a son coup, par son début et sa fin, comme `attaque`.
            public string[] facultatifs = new string[0];

            public bool Boucle(string geste) => enBoucle.Contains(geste);
            // Vrai si le geste dit son coup par son début et sa fin, et peut dire d'où part son élan.
            public bool ACoup(string geste) => aCoup.Contains(geste) || facultatifs.Contains(geste);
            public bool EstFacultatif(string geste) => facultatifs.Contains(geste);
            // Vrai si le geste peut dire d'où il part (« depuis ») : un coup par son début et sa fin, ou un coup d'un seul
            // instant.
            public bool PeutDireSonDepart(string geste) => ACoup(geste) || aInstant.Contains(geste);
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
            facultatifs = GESTES_FACULTATIFS_DU_HEROS,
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
            // L'instant d'où part l'élan d'un coup, ou l'annonce d'un coup d'un seul instant, quand le calage le dit
            // (`depart`) ; sinon il part du début de l'animation.
            public bool depart;
            public float depuis = -1;

            // L'instant d'où l'élan, ou l'annonce, part : `depuis` s'il est dit, 0 sinon.
            public float DepartDeLElan => depart ? depuis : 0;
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
                    var depuis = PARTIE_DEPUIS.Match(partie);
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
                    else if (depuis.Success && !geste.depart && Nombre(depuis.Groups[1].Value, out float d))
                    {
                        geste.depart = true;
                        geste.depuis = d;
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
        // ici, son fichier manquant est déjà une faute. Un geste facultatif n'est jugé que si son animation est dans
        // `durees` : absent, il n'est pas une faute, et sa ligne de calage n'est pas lue.
        public static List<string> FautesDuCalage(Calage calage, IDictionary<string, float> durees, JeuDeGestes jeu)
        {
            if (calage == null) return new List<string> { "aucun calage (" + FICHIER_DE_CALAGE + ") : " + jeu.ceQueDitLeCalage + " ne sont pas dits" };
            var fautes = new List<string>(calage.fautes);
            foreach (var nom in jeu.gestes) fautes.AddRange(FautesDUnGeste(calage, durees, jeu, nom));
            foreach (var nom in FacultatifsPresents(jeu, durees)) fautes.AddRange(FautesDUnGeste(calage, durees, jeu, nom));
            return fautes;
        }

        // Les gestes facultatifs du jeu `jeu` dont l'animation est dans `durees`, dans l'ordre du jeu.
        public static List<string> FacultatifsPresents(JeuDeGestes jeu, IDictionary<string, float> durees) =>
            durees == null ? new List<string>() : jeu.facultatifs.Where(durees.ContainsKey).ToList();

        // Ce que le calage a de faux pour le geste `nom` du jeu `jeu`, avec la durée de son animation dans `durees` si elle y
        // est.
        public static List<string> FautesDUnGeste(Calage calage, IDictionary<string, float> durees, JeuDeGestes jeu, string nom)
        {
            var fautes = new List<string>();
            if (calage == null) return new List<string> { "aucun calage (" + FICHIER_DE_CALAGE + ") : « " + nom + " » n'est pas dit" };
            if (!calage.gestes.TryGetValue(nom, out var geste))
            {
                fautes.Add("le calage ne dit rien de « " + nom + " »");
                return fautes;
            }
            bool doitBoucler = jeu.Boucle(nom);
            if (geste.boucle != doitBoucler)
                fautes.Add("« " + nom + " » " + (doitBoucler ? "doit boucler" : "ne boucle pas") + ", le calage dit « " + (geste.boucle ? "boucle" : "une fois") + " »");
            if (nom == jeu.aCycle && !(geste.cycle > 0))
                fautes.Add("le calage ne dit pas les mètres que « " + nom + " » parcourt en un cycle");
            if (geste.depart && !jeu.PeutDireSonDepart(nom))
                fautes.Add("« " + nom + " » n'a pas d'élan à caler, le calage lui donne « " + DEPUIS + " »");
            bool aInstant = jeu.aInstant.Contains(nom);
            string attendu = jeu.ACoup(nom) || aInstant ? COUP : nom == jeu.aGarde ? GARDE : null;
            if (geste.repere != attendu)
            {
                fautes.Add(attendu == null
                    ? "« " + nom + " » n'a pas de repère, le calage lui donne « " + geste.repere + " »"
                    : "le calage ne dit pas " + (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " »");
                return fautes;
            }
            if (attendu == null) return fautes;
            if (geste.instant != aInstant)
            {
                fautes.Add(aInstant
                    ? "le coup de « " + nom + " » se dit d'un seul instant, le calage lui donne un début et une fin"
                    : (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " » se dit par son début et sa fin, le calage n'en donne qu'un instant");
                return fautes;
            }
            float duree = 0;
            bool borne = durees != null && durees.TryGetValue(nom, out duree);
            if (aInstant)
            {
                string quoi = "le coup de « " + nom + " » (" + Secondes(geste.debut) + ")";
                if (borne && (geste.debut < -TOLERANCE_DU_REPERE_S || geste.debut > duree + TOLERANCE_DU_REPERE_S))
                    fautes.Add(quoi + " sort de son animation (0 à " + Secondes(duree) + ")");
                if (geste.depart && !(geste.depuis >= -TOLERANCE_DU_REPERE_S && geste.depuis < geste.debut))
                    fautes.Add("l'annonce de « " + nom + " » part de " + Secondes(geste.depuis) + " : il faut entre 0 et l'instant de son coup (" + Secondes(geste.debut) + ")");
                return fautes;
            }
            string quoiEntier = (attendu == COUP ? "le coup" : "la garde") + " de « " + nom + " » (" + Secondes(geste.debut) + " à " + Secondes(geste.fin) + ")";
            if (!(geste.fin > geste.debut))
                fautes.Add(quoiEntier + " : la fin ne vient pas après le début");
            if (borne && (geste.debut < -TOLERANCE_DU_REPERE_S || geste.fin > duree + TOLERANCE_DU_REPERE_S))
                fautes.Add(quoiEntier + " sort de son animation (0 à " + Secondes(duree) + ")");
            if (geste.depart && attendu == COUP && !(geste.depuis >= -TOLERANCE_DU_REPERE_S && geste.depuis < geste.debut))
                fautes.Add("l'élan de « " + nom + " » part de " + Secondes(geste.depuis) + " : il faut entre 0 et le début de son coup (" + Secondes(geste.debut) + ")");
            return fautes;
        }

        // Les gestes facultatifs du héros que le jeu peut jouer : leur animation est dans `durees`, et le calage dit leur coup
        // par son début et sa fin. Les autres coups jouent `attaque`.
        public static HashSet<string> GestesJouables(Calage calage, IDictionary<string, float> durees)
        {
            var jouables = new HashSet<string>();
            if (calage == null || durees == null) return jouables;
            foreach (var nom in GESTES_FACULTATIFS_DU_HEROS)
                if (durees.ContainsKey(nom) && calage.gestes.TryGetValue(nom, out var g) && g.repere == COUP && !g.instant && g.fin > g.debut)
                    jouables.Add(nom);
            return jouables;
        }

        // Le geste qui joue le coup de rang `rang` de la suite, ou le coup de dash (`duDash`) : son geste facultatif s'il est
        // parmi `jouables`, `attaque` sinon. Le premier coup, et un coup d'un genre d'arme (rang 0, hors dash), jouent `attaque`.
        public static string GesteDuCoup(int rang, bool duDash, IEnumerable<string> jouables)
        {
            string geste = duDash ? COUP_DE_DASH : rang >= 0 && rang < GESTES_DES_RANGS.Length ? GESTES_DES_RANGS[rang] : ATTAQUE;
            return geste != ATTAQUE && jouables != null && jouables.Contains(geste) ? geste : ATTAQUE;
        }

        // Le geste qui joue l'attaque `attaque`, figée à sa pression.
        public static string GesteDuCoup(AttaqueDuHeros attaque, IEnumerable<string> jouables) => GesteDuCoup(attaque.rang, attaque.duDash, jouables);

        // L'attaque des réglages `r` que joue le geste facultatif `geste` : le coup de son rang de la suite, ou le coup de
        // dash ; nulle pour un autre geste, ou un rang que la suite n'a pas.
        public static AttaqueDuHeros? CoupDuGeste(ReglagesDuHeros r, string geste)
        {
            if (r == null) return null;
            if (geste == COUP_DE_DASH) return AttaqueDuHeros.DuDash(r);
            int rang = Array.IndexOf(GESTES_DES_RANGS, geste);
            if (rang <= 0 || rang >= AttaqueDuHeros.CoupsDeLaSuite(r)) return null;
            return AttaqueDuHeros.DeLaSuite(r, rang);
        }

        // Un élan que le jeu joue : le geste qui le joue, le coup qu'il arme (nommé dans les fautes) et sa durée en secondes
        // de jeu.
        public struct Elan
        {
            public string geste;
            public string coup;
            public float duree;
        }

        // Les élans que jouent les gestes à coup d'un héros réglé par `r` : chaque coup de la suite et le coup de dash sont
        // armés par leur geste (`GesteDuCoup` : le geste facultatif de `jouables`, `attaque` sinon), `speciale` la spéciale,
        // `ultime` l'ultime.
        public static List<Elan> ElansDuHeros(ReglagesDuHeros r, IEnumerable<string> jouables = null)
        {
            var elans = new List<Elan>();
            if (r == null) return elans;
            for (int i = 0; i < AttaqueDuHeros.CoupsDeLaSuite(r); i++)
                elans.Add(new Elan { geste = GesteDuCoup(i, false, jouables), coup = "le coup " + (i + 1) + " de la suite", duree = AttaqueDuHeros.DeLaSuite(r, i).elan });
            elans.Add(new Elan { geste = GesteDuCoup(0, true, jouables), coup = "le coup de dash", duree = AttaqueDuHeros.DuDash(r).elan });
            elans.Add(new Elan { geste = "speciale", coup = "la spéciale", duree = r.dureeDeLElanDeLaSpeciale });
            elans.Add(new Elan { geste = "ultime", coup = "l'ultime", duree = r.dureeDeLElanDeLUltime });
            return elans;
        }

        // La vitesse à laquelle l'élan de `duree` secondes de jeu joue l'animation de `depart` jusqu'à `debut`, en fois sa
        // vitesse ; l'infini pour un élan nul qui a de l'animation à jouer.
        public static float VitesseDeLElan(float depart, float debut, float duree)
        {
            float aJouer = Math.Max(0, debut - depart);
            if (duree > 0) return aJouer / duree;
            return aJouer > 0 ? float.PositiveInfinity : 0;
        }

        // Ce que l'élan de chaque coup d'un héros a de faux, avec le calage `calage` et les durées de `r` : joué de son départ
        // (`depuis`, ou le début de l'animation) jusqu'au début du coup, il ne va jamais à plus de `vitesseMaximale` fois la
        // vitesse de l'animation. Chaque coup est jugé sur le geste qui le joue (`jouables` : les gestes facultatifs que le
        // corps joue ; sans eux, `attaque` arme chaque coup de la suite et le coup de dash). Une faute par coup trop rapide,
        // qui nomme le geste et le coup. Un calage absent, des réglages absents ou un calage qui ne dit le coup d'aucun geste
        // sont des fautes : rien n'y serait jugé.
        public static List<string> FautesDeLElan(Calage calage, ReglagesDuHeros r, float vitesseMaximale, IEnumerable<string> jouables = null)
        {
            if (calage == null) return new List<string> { "aucun calage : l'élan des coups ne se juge pas" };
            if (r == null) return new List<string> { "aucun réglage du héros : l'élan des coups ne se juge pas" };
            var fautes = new List<string>();
            int juges = 0;
            foreach (var elan in ElansDuHeros(r, jouables))
            {
                if (!calage.gestes.TryGetValue(elan.geste, out var cale) || cale.repere != COUP || cale.instant) continue;
                juges++;
                float vitesse = VitesseDeLElan(cale.DepartDeLElan, cale.debut, elan.duree);
                if (vitesse > vitesseMaximale * (1 + TOLERANCE_DE_LA_VITESSE))
                    fautes.Add("« " + elan.geste + " », " + elan.coup + " : l'élan joue l'animation de " + Secondes(cale.DepartDeLElan) + " à " + Secondes(cale.debut)
                        + " en " + Secondes(elan.duree) + ", à " + Fois(vitesse) + " sa vitesse, au-delà de " + Fois(vitesseMaximale)
                        + " : un « " + DEPUIS + " » plus tard le ramène sous le plafond");
            }
            if (juges == 0) fautes.Add("le calage ne dit le coup d'aucun geste : l'élan des coups ne se juge pas");
            return fautes;
        }

        // La durée, en secondes du morceau, de la montée de l'annonce d'un ennemi au tempo `tempo` : de son début, `tempsDAnnonce`
        // temps avant la frappe, jusqu'au départ du coup, `avanceDuDepart` (de 0 à 1) d'un temps avant la frappe pour un tir.
        // NaN sans tempo ni temps d'annonce : rien ne se mesure.
        public static double DureeDeLaMontee(int tempsDAnnonce, double tempo, float avanceDuDepart = 0)
        {
            if (!(tempo > 0) || tempsDAnnonce < 1) return double.NaN;
            return (tempsDAnnonce - Math.Max(0, Math.Min(1, avanceDuDepart))) * 60.0 / tempo;
        }

        // Ce que l'annonce d'un ennemi a de faux, avec le calage `calage`, une annonce de `tempsDAnnonce` temps au tempo
        // `tempo` (le plus rapide des morceaux où il se bat) et le départ de son coup `avanceDuDepart` d'un temps avant la
        // frappe : jouée de son départ (`depuis`, ou le début de l'animation) jusqu'à l'instant de son coup, en la durée de
        // la montée (`DureeDeLaMontee`), elle ne va jamais à plus de `vitesseMaximale` fois la vitesse de l'animation. La
        // faute nomme l'annonce et dit sa vitesse. Un calage absent, un calage qui ne dit pas le coup de l'annonce, ou une
        // annonce sans tempo ni temps, sont des fautes : rien n'y serait jugé.
        public static List<string> FautesDeLAnnonce(Calage calage, int tempsDAnnonce, double tempo, float vitesseMaximale, float avanceDuDepart = 0)
        {
            if (calage == null) return new List<string> { "aucun calage : l'annonce ne se juge pas" };
            double duree = DureeDeLaMontee(tempsDAnnonce, tempo, avanceDuDepart);
            if (double.IsNaN(duree))
                return new List<string> { "l'annonce de « " + GESTE_A_INSTANT + " » n'a ni tempo ni temps d'annonce (" + tempsDAnnonce + " temps au tempo " + tempo + ") : sa vitesse ne se juge pas" };
            if (!calage.gestes.TryGetValue(GESTE_A_INSTANT, out var cale) || cale.repere != COUP || !cale.instant)
                return new List<string> { "le calage ne dit pas l'instant du coup de « " + GESTE_A_INSTANT + " » : sa vitesse ne se juge pas" };
            float vitesse = VitesseDeLElan(cale.DepartDeLElan, cale.debut, (float)duree);
            if (!(vitesse <= vitesseMaximale * (1 + TOLERANCE_DE_LA_VITESSE)))
                return new List<string> { "« " + GESTE_A_INSTANT + " » : l'annonce joue l'animation de " + Secondes(cale.DepartDeLElan) + " à " + Secondes(cale.debut)
                    + " en " + Secondes((float)duree) + " (" + tempsDAnnonce + " temps au tempo " + tempo.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',') + "), à "
                    + Fois(vitesse) + " sa vitesse, au-delà de " + Fois(vitesseMaximale) + " : un « " + DEPUIS + " » plus tard la ramène sous le plafond" };
            return new List<string>();
        }

        // La vitesse, en fois la sienne, à laquelle une marche joue quand le corps avance de `metresParSeconde` : son
        // animation parcourt `cycle` mètres en `duree` secondes, et la distance parcourue fait avancer son cycle. NaN sans
        // cycle ni durée : rien ne se mesure.
        public static double VitesseDeLaMarche(float metresParSeconde, float cycle, float duree) =>
            cycle > 0 && duree > 0 ? Math.Max(0, metresParSeconde) * duree / cycle : double.NaN;

        // Ce que la marche d'un ennemi a de faux, avec le calage `calage` (ses mètres par cycle), une animation de `duree`
        // secondes et une vitesse d'approche de `vitesseDApproche` m/s : jouée à cette vitesse, elle ne va jamais à plus de
        // `vitesseMaximale` fois la vitesse de son animation. La faute nomme la marche et dit sa vitesse. Un calage absent,
        // une marche sans cycle au calage ou sans durée sont des fautes : rien n'y serait jugé.
        public static List<string> FautesDeLaMarche(Calage calage, float duree, float vitesseDApproche, float vitesseMaximale)
        {
            string marche = GESTE_A_CYCLE_D_UN_ENNEMI;
            if (calage == null) return new List<string> { "aucun calage : la vitesse de « " + marche + " » ne se juge pas" };
            if (!calage.gestes.TryGetValue(marche, out var cale) || !(cale.cycle > 0))
                return new List<string> { "le calage ne dit pas les mètres que « " + marche + " » parcourt en un cycle : sa vitesse ne se juge pas" };
            if (!(duree > 0)) return new List<string> { "« " + marche + " » n'a pas de durée : sa vitesse ne se juge pas" };
            double vitesse = VitesseDeLaMarche(vitesseDApproche, cale.cycle, duree);
            if (!(vitesse <= vitesseMaximale * (1 + TOLERANCE_DE_LA_VITESSE)))
                return new List<string> { "« " + marche + " » : à " + vitesseDApproche.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',') + " m/s, la marche joue ses "
                    + cale.cycle.ToString("0.###", CultureInfo.InvariantCulture).Replace('.', ',') + " m en " + Secondes(duree) + " à " + Fois((float)vitesse)
                    + " sa vitesse, au-delà de " + Fois(vitesseMaximale) + " : il lui faut une marche plus rapide, qui parcourt plus de mètres par seconde" };
            return new List<string>();
        }

        static string Fois(float x) => float.IsInfinity(x) ? "une infinité de fois" : x.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',') + " fois";
    }
}
