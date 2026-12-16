using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Larsen
{
    // La mesure de la cadence d'images, prise sans écran sur le PC :
    //   Unity -batchmode -projectPath unity -executeMethod Larsen.MesureDeLaCadence.Mesurer -larsenReleve <fichier>
    //         [-larsenAffichage <chemin d'un asset ReglagesDeLAffichage>] [-larsenCorpsDuContact <dossier de Modeles/>]
    // `-larsenCorpsDuContact` fait porter au type contact le corps d'un autre dossier, en mémoire, sans rien enregistrer :
    // deux mesures prises l'une après l'autre comparent deux corps. Le relevé dit le corps de chaque type.
    // Sans `-quit` : la mesure entre en Play, et c'est elle qui rend la main.
    //   - Le nombre de corps se lit dans les douze fichiers de salle de la run : le plus grand nombre d'ennemis qu'une
    //     salle peut avoir en vie ensemble, plus le héros (`CorpsDeLaRun`).
    //   - La première scène du build s'ouvre et entre en Play. La synchronisation verticale et le plafond d'images sont
    //     coupés. Un corps de moins que le compte est un ennemi du jeu, fabriqué par le catalogue des ennemis de la salle,
    //     des types qui mènent un corps à squelette, chacun à son tour : il est posé sur un arc autour du héros, du côté où
    //     la caméra du jeu voit le sol le plus loin, dans son champ, sur son vrai corps, que son vrai lecteur pose à
    //     chaque image (`GestesDeLEnnemi`), avec sa zone au sol ; sa place suit le héros. Le dernier corps est le héros de
    //     la scène, sur son propre squelette, qu'il mène lui-même. La caméra du jeu rend à chaque image dans une cible de
    //     1600 × 900.
    //   - Le héros de la scène porte le dossier que `ReglagesDesModeles.heros` nomme (`CorpsDuHeros.nom`, `FauteDuHeros`) et
    //     mène son squelette : sinon la mesure ne commence pas (code 2), avec son message au journal. Le relevé dit ce
    //     héros (`LigneDuHeros`) : son dossier, et « lame tenue » quand la main droite de son corps posé tient la pièce que
    //     le jeu lui pose, « son arme » quand le corps tient la sienne. Un corps qui doit recevoir une lame sans la tenir
    //     ne se mesure pas non plus.
    //   - Les ennemis jouent leurs gestes : à chaque image, la mesure mène leur automate sur l'horloge audio, vers le héros,
    //     et leur corps suit son pas. Ils marchent, annoncent et frappent, mais aucun de leurs coups n'est résolu : rien ne
    //     touche le héros. Les coups du héros les touchent comme en jeu ; un ennemi tombé, son temps à terre passé, est
    //     reposé frais à sa place, et un ennemi repoussé au-delà de l'arc, sa glissade finie, y est ramené. La
    //     mesure échoue si un ennemi ne mène pas son squelette ou sort du champ.
    //   - Le héros joue ses gestes pendant la mesure, par ses vraies commandes (`Commander`) : à chaque temps du morceau
    //     de la scène, lu sur son horloge audio, une action, dans l'ordre attaque, spéciale, dash, parade, ultime (la
    //     jauge de l'ultime se charge à plein avant sa pression). Une action refusée ne fait rien. Il reste où il est,
    //     sans stick ; le cercle de départ de la salle se retire pour qu'aucun ennemi n'entre, et la mesure échoue si la
    //     salle se lance ou si le héros est touché.
    //   - Le décor est posé avant la chauffe : le poseur de la scène reçoit la salle du décor la plus chargée (celle qui a un
    //     enclos d'abord, puis le plus de places, puis le plus de feux, puis la première dans l'ordre de la donnée) en
    //     `SalleImposee`, et pose son décor tout de suite. La mesure échoue si la scène n'a pas de poseur, si aucun décor,
    //     aucun feu ou, pour une salle à enclos, aucun muret n'est posé, ou si le décor n'est plus posé à la fin : ses
    //     lumières et ses murets comptent dans ce que la caméra rend.
    //   - La neige est vérifiée avant la chauffe : la scène porte une seule `NeigeQuiTombe`, que son réveil a appliquée et
    //     préchauffée, aux flocons vivants. La mesure ne commence pas (code 2) sans neige, avec plusieurs, sans flocons ou
    //     sans flocon vivant, et elle échoue si la neige a disparu ou n'a plus de flocon vivant à la fin : ses particules
    //     comptent dans ce que la caméra rend.
    //   - Les éclats se comptent pendant le relevé : les éclats que la réserve du héros a émis (la différence de son compte
    //     entre le début et la fin du relevé), le plus d'éclats vivants ensemble à une image, et les éclatements (un ennemi
    //     tombé dont l'automate éclate, compté une fois, avant qu'il soit reposé). La mesure échoue (`JugerLesEclats`) si
    //     le héros n'a émis aucun éclat ou si aucun ennemi n'a éclaté : les éclats ne comptaient pas dans ce que la caméra
    //     rend. Seuls les ennemis d'un type qui éclate en tombant éclatent ; ceux de la mesure ne visent pas le héros (leur
    //     contrôle ne joue pas lui-même) : à l'image où leur automate éclate, la mesure leur fait verser leurs éclats
    //     d'éclatement dans la réserve du héros, comme en jeu.
    //   - Les chiffres des dégâts se comptent pendant le relevé, affichés de force dans les préférences lues (en mémoire,
    //     sans rien enregistrer ; la fenêtre et le retard du jugement restent ceux du joueur) : les chiffres que le héros a écrits (la différence de `Poses` entre le début et la fin du relevé) et le
    //     plus de chiffres montrés ensemble à une image. La mesure échoue (`JugerLesChiffres`) si le héros n'a écrit aucun
    //     chiffre : leurs textes ne comptaient pas dans ce que la caméra rend.
    //   - Après la chauffe, la durée de chaque image est relevée pendant la mesure ; le jugement (`Juger`) veut qu'au
    //     moins `partDesImagesTenues` des images durent au plus 1 / `imagesParSecondeAuMoins` seconde, sur les
    //     réglages de l'affichage livrés ou sur ceux de `-larsenAffichage`.
    // Le relevé dit le nombre de corps, le héros (son dossier et sa lame), le décor posé (ses décors, ses feux, ses murets et le nom de sa salle), les flocons vivants au
    // début et à la fin, la durée, les images, la part tenue, les gestes que le héros et les ennemis ont joués, les éclats
    // émis, vivants au plus et éclatés, les chiffres écrits et montrés au plus, et le verdict. La mesure sort 0 si le seuil est tenu, 1 s'il ne l'est pas ou si la
    // mesure ne prouve rien (un ennemi ou le héros hors du champ, un décor, un feu ou un muret absent, une neige disparue ou sans
    // flocon vivant, l'horloge audio arrêtée, le héros ou un ennemi sans squelette, le héros ou les ennemis qui n'ont pas
    // joué au moins `GESTES_DISTINCTS_MIN` gestes différents, aucun éclat émis, aucun éclatement, aucun chiffre écrit), 2 si elle n'a pas pu
    // commencer (dont un héros qui ne porte pas le dossier nommé ou qui ne mène pas son squelette, et un temps du jeu qui
    // ne va pas à sa vitesse, `Time.timeScale` différent de 1 : `FauteDuTempsDuJeu`).
    [InitializeOnLoad]
    public static class MesureDeLaCadence
    {
        public const string REGLAGES_LIVRES = "Assets/Larsen/Affichage/Resources/ReglagesDeLAffichage.asset";
        public const string DOSSIER_DES_SALLES = "Assets/Larsen/Salles/Run";
        public const string CATALOGUE_LIVRE = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";

        const string Actif = "Larsen.Cadence.Actif";
        const string Releve = "Larsen.Cadence.Releve";
        const string Affichage = "Larsen.Cadence.Affichage";
        // Le dossier de Modeles/ que porte le type contact pendant la mesure, quand `-larsenCorpsDuContact` le dit.
        const string CorpsDuContact = "Larsen.Cadence.CorpsDuContact";
        const string TYPE_DU_CONTACT = "contact";
        // Le corps que porte chaque type pendant la mesure, pour le relevé.
        static List<string> corpsDesTypes = new List<string>();
        const string Corps = "Larsen.Cadence.Corps";
        const string Ennemis = "Larsen.Cadence.Ennemis";
        const string Sortie = "Larsen.Cadence.Sortie";
        const int CODE_REFUS = 2;

        // Les images que la scène prend pour se poser avant les ennemis, la chauffe et la durée de la mesure.
        const int IMAGES_D_ATTENTE = 30;
        const double CHAUFFE_S = 2;
        const double DUREE_S = 10;
        // Les ennemis se posent sur un arc autour du héros, à cette distance de lui, du côté où la caméra voit le sol le plus
        // loin, de `BORD_DE_L_ARC_DEG` degrés de sa droite à autant de sa gauche ; un ennemi repoussé au-delà, sa glissade
        // finie, est ramené à sa place s'il en est à plus de `ECART_A_SA_PLACE_M`. Sa place suit le héros, que ses dashs
        // déplacent et que la caméra suit.
        const float RAYON_DES_ENNEMIS_M = 4.5f;
        const float BORD_DE_L_ARC_DEG = 40f;
        const float ECART_A_SA_PLACE_M = 0.5f;
        // L'horloge audio doit avancer au moins de cette part de la mesure : sans quoi les corps n'étaient pas animés.
        const double PART_DE_L_HORLOGE_MIN = 0.5;
        // Le nombre de gestes différents (hors repos) que le lecteur du héros, et ceux des ennemis ensemble, doivent avoir
        // joués pendant le relevé.
        public const int GESTES_DISTINCTS_MIN = 2;
        // Les actions que le héros presse, une par temps du morceau, dans cet ordre en boucle.
        static readonly ActionDuHeros[] ACTIONS_DU_HEROS =
            { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Dash, ActionDuHeros.Parade, ActionDuHeros.Ultime };

        // ---- Le jugement, en fonctions pures ----

        // Le plus grand nombre d'ennemis que la salle peut avoir en vie ensemble. Une vague qui part par ses temps peut
        // partir tous les ennemis d'avant encore en vie : elle s'y ajoute. Une vague qui ne part que par `restants` part
        // quand il en reste au plus ce nombre.
        public static int EnnemisEnVieEnsemble(Salle salle)
        {
            int vivants = 0, plus = 0;
            foreach (var vague in salle.Vagues)
            {
                if (vague.TempsApres >= 0) vivants += vague.Ennemis.Count;
                else vivants = Math.Min(vivants, vague.EnnemisRestants) + vague.Ennemis.Count;
                plus = Math.Max(plus, vivants);
            }
            return plus;
        }

        // Le plus grand nombre d'ennemis en vie ensemble sur les salles données ; -1 sans aucune salle.
        public static int EnnemisDeLaSalleLaPlusChargee(IEnumerable<Salle> salles)
        {
            int plus = -1;
            foreach (var salle in salles) plus = Math.Max(plus, EnnemisEnVieEnsemble(salle));
            return plus;
        }

        // Les salles de la run, lues dans leur dossier, dans l'ordre de leur nom.
        public static List<Salle> SallesDeLaRun()
        {
            if (!Directory.Exists(DOSSIER_DES_SALLES)) throw new DirectoryNotFoundException("le dossier des salles de la run, " + DOSSIER_DES_SALLES + ", est introuvable");
            return Directory.GetFiles(DOSSIER_DES_SALLES, "*.txt").OrderBy(f => f, StringComparer.Ordinal).Select(f => Salle.LireFichier(f)).ToList();
        }

        // Le nombre de corps de la mesure : la salle la plus chargée de la run, plus le héros.
        public static int CorpsDeLaRun() => EnnemisDeLaSalleLaPlusChargee(SallesDeLaRun()) + 1;

        public sealed class Jugement
        {
            public int images;
            public int tenues;
            public double part;
            public List<string> fautes = new List<string>();
            public bool Tenu => fautes.Count == 0;
        }

        // Juge les durées d'images `durees` (en secondes) : la part de celles qui durent au plus 1 / `imagesParSecondeAuMoins`
        // doit atteindre `partDesImagesTenues`. Un échantillon vide, ou un seuil qui n'est pas au-dessus de 0, échoue.
        public static Jugement Juger(IReadOnlyList<double> durees, int imagesParSecondeAuMoins, float partDesImagesTenues)
        {
            var jugement = new Jugement { images = durees?.Count ?? 0 };
            if (imagesParSecondeAuMoins <= 0)
            {
                jugement.fautes.Add("le seuil de " + imagesParSecondeAuMoins + " images par seconde n'est pas au-dessus de 0 : la mesure ne prouve rien");
                return jugement;
            }
            if (jugement.images == 0)
            {
                jugement.fautes.Add("aucune image mesurée : la mesure ne prouve rien");
                return jugement;
            }
            double plusLongue = 1.0 / imagesParSecondeAuMoins;
            jugement.tenues = durees.Count(d => d <= plusLongue);
            jugement.part = (double)jugement.tenues / jugement.images;
            // La part se compare en simple précision, comme la donnée : 99 images sur 100 tiennent 0,99.
            if ((float)jugement.part < partDesImagesTenues)
                jugement.fautes.Add(Pour100(jugement.part) + " des images tiennent " + imagesParSecondeAuMoins + " images par seconde, il en faut " + Pour100(partDesImagesTenues));
            return jugement;
        }

        // Juge les gestes que le lecteur du héros (ou de `qui`) a joués : au moins `GESTES_DISTINCTS_MIN` noms différents,
        // hors le repos, qui n'est pas un geste. Aucun geste, ou un seul nom, échoue.
        public static List<string> JugerLesGestes(IEnumerable<string> joues, string qui = "le héros")
        {
            var distincts = (joues ?? Enumerable.Empty<string>()).Where(g => !string.IsNullOrEmpty(g) && g != AnimationDuHeros.REPOS).Distinct().OrderBy(g => g, StringComparer.Ordinal).ToList();
            var fautes = new List<string>();
            if (distincts.Count < GESTES_DISTINCTS_MIN)
                fautes.Add(qui + " : seulement " + distincts.Count + " geste(s) distinct(s) joué(s)" + (distincts.Count > 0 ? " (" + string.Join(", ", distincts) + ")" : "")
                    + ", il en faut au moins " + GESTES_DISTINCTS_MIN + " : la mesure ne prouve rien");
            return fautes;
        }

        // Juge les éclats du relevé : `emis` éclats émis par la réserve du héros, `vivantsAuPlus` éclats vivants ensemble au
        // plus (relevé sans être jugé), `eclatements` ennemis éclatés. Aucun éclat émis, ou aucun éclatement, est une faute
        // qui nomme ce qui manque.
        public static List<string> JugerLesEclats(long emis, int vivantsAuPlus, int eclatements)
        {
            var fautes = new List<string>();
            if (emis <= 0) fautes.Add("aucun éclat émis par les coups du héros pendant le relevé : la mesure ne prouve rien");
            if (eclatements <= 0) fautes.Add("aucun ennemi n'a éclaté pendant le relevé : la mesure ne prouve rien");
            return fautes;
        }

        // Juge les chiffres des dégâts du relevé : `ecrits` chiffres écrits par les coups du héros. Aucun chiffre écrit est une
        // faute qui le dit ; le plus de chiffres montrés ensemble à une image se relève sans être jugé.
        public static List<string> JugerLesChiffres(long ecrits)
        {
            var fautes = new List<string>();
            if (ecrits <= 0) fautes.Add("aucun chiffre des dégâts écrit par les coups du héros pendant le relevé : la mesure ne prouve rien");
            return fautes;
        }

        // Ce que le héros de la scène a de faux face aux réglages des modèles : `nomme` est le dossier que
        // `ReglagesDesModeles.heros` nomme, `porte` celui que le corps du héros (`CorpsDuHeros.nom`) porte. Nulle s'ils
        // s'accordent ; sinon la faute, qui dit les deux noms : un nom absent d'un côté ou de l'autre, ou deux noms différents.
        public static string FauteDuHeros(string nomme, string porte)
        {
            if (string.IsNullOrWhiteSpace(nomme)) return "les réglages des modèles ne nomment pas le dossier du héros";
            if (string.IsNullOrWhiteSpace(porte)) return "le corps du héros ne porte aucun dossier, les réglages des modèles nomment « " + nomme + " »";
            if (porte != nomme) return "le corps du héros porte « " + porte + " », les réglages des modèles nomment « " + nomme + " »";
            return null;
        }

        // Ce que le temps du jeu a de faux pour la mesure : `echelle` est `Time.timeScale`. Nulle à 1 ; sinon la faute, qui
        // dit l'échelle : à une autre vitesse, le combat ne joue pas ce qu'il joue en jeu, et la cadence relevée ne prouve
        // rien.
        public static string FauteDuTempsDuJeu(float echelle)
        {
            if (Mathf.Abs(echelle - 1f) <= 1e-6f) return null;
            return "le temps du jeu va à " + echelle.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture).Replace('.', ',')
                + " fois sa vitesse (Time.timeScale), il faut 1";
        }

        // La ligne du relevé qui dit le héros : le dossier qu'il porte, et s'il tient une lame que le jeu lui pose
        // (`lameTenue`, lue sur son corps posé : la main droite tient la pièce) ou sa propre arme. Nulle quand le corps ne
        // porte pas le dossier nommé ou que l'un des noms est vide (`FauteDuHeros` dit pourquoi) : le relevé ne dit rien de
        // faux.
        public static string LigneDuHeros(string nomme, string porte, bool lameTenue) =>
            FauteDuHeros(nomme, porte) != null ? null : "héros : " + porte + ", " + (lameTenue ? "lame tenue" : "son arme");

        // Les types que la mesure fabrique, chacun à son tour : ceux du catalogue qui ont un corps à squelette.
        public static List<string> TypesASquelette(CatalogueDesEnnemis catalogue)
        {
            var types = new List<string>();
            if (catalogue == null || catalogue.corpsDesEnnemis == null) return types;
            foreach (var t in catalogue.corpsDesEnnemis.types ?? new List<CorpsDesEnnemis.CorpsDUnType>())
                if (t != null && catalogue.Trouver(t.type) != null && !types.Contains(t.type)) types.Add(t.type);
            return types;
        }

        // La salle du décor la plus chargée, en un seul parcours, par comparaison lexicographique : celle qui a un enclos
        // passe devant toutes les autres, puis le plus de places, puis le plus de feux, puis la première dans l'ordre de la
        // donnée (à égalité, la première gardée). Nulle sans décor ou sans salle.
        public static string SalleLaPlusChargee(DecorDesSalles decor)
        {
            if (decor == null || decor.salles == null) return null;
            string choisie = null;
            bool aUnEnclosChoisie = false;
            int plusDePlaces = -1, plusDeFeux = -1;
            foreach (var salle in decor.salles)
            {
                if (salle == null || salle.places == null) continue;
                bool aUnEnclos = decor.EnclosDe(salle.salle) != null;
                int places = salle.places.Count(p => p != null);
                int feux = salle.places.Count(p => p != null && p.cle == FormesDuDecor.CLE_FEU);
                bool plusChargee = plusDePlaces < 0
                    || (aUnEnclos != aUnEnclosChoisie ? aUnEnclos
                        : places != plusDePlaces ? places > plusDePlaces
                        : feux > plusDeFeux);
                if (plusChargee)
                {
                    choisie = salle.salle;
                    aUnEnclosChoisie = aUnEnclos;
                    plusDePlaces = places;
                    plusDeFeux = feux;
                }
            }
            return choisie;
        }

        static string Pour100(double part) => (part * 100).ToString("0.#", CultureInfo.InvariantCulture) + " %";

        // ---- La commande ----

        static MesureDeLaCadence()
        {
            EditorApplication.update += Tick;
        }

        static string Argument(string nom)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, nom);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        public static void Mesurer()
        {
            string releve = Argument("-larsenReleve");
            string affichage = Argument("-larsenAffichage") ?? REGLAGES_LIVRES;
            string scene = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).FirstOrDefault();
            try
            {
                if (releve == null) throw new ArgumentException("il manque -larsenReleve <fichier>");
                if (scene == null) throw new InvalidOperationException("aucune scène au build");
                if (AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(affichage) == null) throw new FileNotFoundException("aucun réglage de l'affichage à " + affichage);
                int ennemis = EnnemisDeLaSalleLaPlusChargee(SallesDeLaRun());
                if (ennemis <= 0) throw new InvalidOperationException("aucun ennemi lu dans les salles de la run : la mesure ne prouverait rien");
                SessionState.SetString(Releve, Path.GetFullPath(releve));
                SessionState.SetString(Affichage, affichage);
                string contact = Argument("-larsenCorpsDuContact");
                if (contact != null && !AssetDatabase.IsValidFolder(ImportDesModeles.DOSSIER + "/" + contact))
                    throw new DirectoryNotFoundException("aucun dossier de modèle « " + contact + " » pour le type contact");
                SessionState.SetString(CorpsDuContact, contact ?? "");
                SessionState.SetInt(Ennemis, ennemis);
                SessionState.SetInt(Corps, ennemis + 1);
            }
            catch (Exception e)
            {
                Debug.LogError("CADENCE : la mesure ne commence pas : " + e.Message);
                EditorApplication.Exit(CODE_REFUS);
                return;
            }
            SessionState.EraseInt(Sortie);
            SessionState.SetBool(Actif, true);
            Remettre();
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
            EditorApplication.EnterPlaymode();
        }

        // L'état de la mesure en cours, en Play : il ne passe pas de rechargement, la mesure n'en fait aucun.
        static int imagesVues, derniere = -1;
        static Camera camera;
        static RenderTexture cible;
        static double debutDeLaChauffe = -1, debutDeLaMesure = -1, derniereImage = -1, horlogeAuDebut;
        static readonly List<double> durees = new List<double>();
        // Les rendus de la caméra du jeu et les images de la chauffe : si le moteur ne la rend pas de lui-même (sans
        // écran, rien ne le lui demande), la mesure la fait rendre une fois par image.
        static int rendus, imagesDeChauffe;
        static bool rendueParLaMesure;
        // Le héros de la scène et le morceau qui juge ses gestes ; les rendus de son corps à squelette et leurs plans de
        // champ ; le dernier temps du morceau où une action est partie, et le rang de la prochaine action.
        static ControleDuHeros heros;
        static HorlogeDuMorceau morceau;
        static ControleDeLaSalle salle;
        static Renderer[] rendusDuHeros;
        static readonly Plane[] plansDuChamp = new Plane[6];
        static long dernierTemps = -1;
        static int rangDeLAction;
        // Les noms des gestes vus au lecteur du héros pendant le relevé, les pressions tentées et acceptées, et la première
        // image où le héros est sorti du champ (-1 : jamais).
        static readonly HashSet<string> gestesVus = new HashSet<string>();
        static int pressionsTentees, pressionsAcceptees, imageDeLaSortie = -1;
        // Les ennemis posés, leurs places de départ et leurs gestes ; les gestes vus à leurs lecteurs pendant le relevé, les
        // ennemis reposés après leur chute, et la première image où un ennemi est sorti du champ (-1 : jamais).
        static readonly List<ControleDeLEnnemi> ennemisPoses = new List<ControleDeLEnnemi>();
        static readonly List<GestesDeLEnnemi> gestesDesEnnemis = new List<GestesDeLEnnemi>();
        static readonly List<Vector3> placesDesEnnemis = new List<Vector3>();
        // Où se tenait le héros quand les ennemis ont été posés.
        static Vector3 centreDesEnnemis;
        static readonly HashSet<string> gestesDesEnnemisVus = new HashSet<string>();
        static int ennemisReposes, ennemisRamenes, imageDeLaSortieDUnEnnemi = -1;
        static string ennemiSorti;
        // Les éclats du relevé : le compte émis de la réserve du héros au début du relevé, le plus d'éclats vivants ensemble
        // à une image, les éclatements d'ennemis, et les ennemis dont l'automate a éclaté sans avoir été reposé (chacun ne se
        // compte qu'une fois par éclatement).
        static long eclatsAuDebut;
        static int eclatsVivantsAuPlus, eclatements;
        static readonly HashSet<ControleDeLEnnemi> ennemisEclates = new HashSet<ControleDeLEnnemi>();
        // Les chiffres des dégâts du relevé : le compte écrit du héros au début du relevé, et le plus de chiffres montrés
        // ensemble à une image.
        static long chiffresAuDebut;
        static int chiffresMontresAuPlus;
        // Le poseur du décor de la scène, la salle dont la mesure impose le décor, et ce qu'il a posé au début : le nombre
        // de décors, de feux et de tronçons de muret.
        static PoseurDuDecor poseurDuDecor;
        static string salleDuDecor;
        static int decorsPoses, feuxPoses, muretsPoses;
        // La neige de la scène et ses flocons vivants au début et à la fin de la mesure.
        static NeigeQuiTombe neige;
        static int floconsAuDebut, floconsALaFin;
        // La ligne du relevé qui dit le héros de la scène, lue à sa préparation.
        static string ligneDuHeros;

        // Une mesure qui ne peut pas commencer : elle sort avec `CODE_REFUS`, non avec l'échec d'une mesure commencée.
        sealed class RefusDeLaMesure : InvalidOperationException
        {
            public RefusDeLaMesure(string message) : base(message) { }
        }

        static void Remettre()
        {
            poseurDuDecor = null;
            salleDuDecor = null;
            decorsPoses = feuxPoses = muretsPoses = 0;
            neige = null;
            floconsAuDebut = floconsALaFin = 0;
            ligneDuHeros = null;
            heros = null;
            morceau = null;
            salle = null;
            rendusDuHeros = null;
            dernierTemps = -1;
            rangDeLAction = pressionsTentees = pressionsAcceptees = 0;
            imageDeLaSortie = -1;
            gestesVus.Clear();
            ennemisPoses.Clear();
            gestesDesEnnemis.Clear();
            placesDesEnnemis.Clear();
            gestesDesEnnemisVus.Clear();
            ennemisReposes = 0;
            ennemisRamenes = 0;
            imageDeLaSortieDUnEnnemi = -1;
            ennemiSorti = null;
            eclatsAuDebut = 0;
            eclatsVivantsAuPlus = eclatements = 0;
            ennemisEclates.Clear();
            chiffresAuDebut = 0;
            chiffresMontresAuPlus = 0;
            imagesVues = 0;
            derniere = -1;
            camera = null;
            cible = null;
            rendus = imagesDeChauffe = 0;
            rendueParLaMesure = false;
            debutDeLaChauffe = debutDeLaMesure = derniereImage = -1;
            durees.Clear();
        }

        // Quitter l'éditeur en plein Play peut le laisser pendre : la mesure sort d'abord du Play, et `Tick` ferme
        // l'éditeur une fois revenu en édition.
        static void Terminer(int code)
        {
            SessionState.SetBool(Actif, false);
            RenderPipelineManager.endCameraRendering -= CompterUnRendu;
            if (camera != null) camera.targetTexture = null;
            if (cible != null)
            {
                cible.Release();
                UnityEngine.Object.Destroy(cible);
            }
            Remettre();
            if (!EditorApplication.isPlaying)
            {
                EditorApplication.Exit(code);
                return;
            }
            SessionState.SetInt(Sortie, code);
            EditorApplication.ExitPlaymode();
        }

        // Une copie en mémoire du catalogue `catalogue` dont le type contact porte le corps du dossier `dossier` de Modeles/,
        // lu comme l'éditeur le lit pour le build : rien ne s'enregistre, la mesure compare deux corps sans toucher aux assets.
        static CatalogueDesEnnemis AvecLeCorpsDuContact(CatalogueDesEnnemis catalogue, string dossier)
        {
            var corps = UnityEngine.Object.Instantiate(catalogue.corpsDesEnnemis);
            var lu = CorpsDesEnnemisAuBuild.Lire(TYPE_DU_CONTACT, dossier);
            var fautes = lu.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("le corps « " + dossier + " » ne joue pas : " + string.Join(" ; ", fautes));
            int i = corps.types.FindIndex(t => t != null && t.type == TYPE_DU_CONTACT);
            if (i < 0) throw new InvalidOperationException("les corps des ennemis n'ont pas de type « " + TYPE_DU_CONTACT + " » à remplacer");
            corps.types[i] = lu;
            var copie = UnityEngine.Object.Instantiate(catalogue);
            copie.corpsDesEnnemis = corps;
            return copie;
        }

        // Pose `nombre` ennemis sur un arc autour du héros, du côté où la caméra regarde (les coups du héros les
        // repoussent loin de lui : vers le fond de l'image, qui en montre le plus), fabriqués par le catalogue de la salle
        // (le catalogue livré sans salle), des types qui mènent un corps à squelette, chacun à son tour. Ils ne visent
        // personne : la mesure mène leur automate, et aucun de leurs coups n'est résolu.
        static void PoserLesEnnemis(int nombre)
        {
            var catalogue = salle != null && salle.catalogue != null ? salle.catalogue : AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CATALOGUE_LIVRE);
            if (catalogue == null) throw new InvalidOperationException("aucun catalogue des ennemis : la mesure ne prouve rien");
            string contact = SessionState.GetString(CorpsDuContact, "");
            if (!string.IsNullOrEmpty(contact)) catalogue = AvecLeCorpsDuContact(catalogue, contact);
            corpsDesTypes = (catalogue.corpsDesEnnemis?.types ?? new List<CorpsDesEnnemis.CorpsDUnType>()).Where(t => t != null).Select(t => t.type + " = " + t.nom).ToList();
            var types = TypesASquelette(catalogue);
            if (types.Count == 0) throw new InvalidOperationException("le catalogue des ennemis n'a aucun type à corps à squelette : la mesure ne prouve rien");
            var centre = heros.transform.position;
            centre.y = 0;
            centreDesEnnemis = centre;
            var avant = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            var droite = Vector3.Cross(Vector3.up, avant);
            float bord = BORD_DE_L_ARC_DEG * Mathf.Deg2Rad;
            for (int i = 0; i < nombre; i++)
            {
                float angle = bord + (Mathf.PI - 2 * bord) * (i + 0.5f) / nombre;
                var place = centre + (droite * Mathf.Cos(angle) + avant * Mathf.Sin(angle)) * RAYON_DES_ENNEMIS_M;
                var ennemi = catalogue.Fabriquer(types[i % types.Count], place, null, morceau, centre - place);
                ennemi.name += " de la mesure " + (i + 1);
                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                if (gestes == null || !gestes.MeneUnSquelette) throw new InvalidOperationException(ennemi.name + " ne mène pas de squelette : la mesure ne prouve rien");
                ennemisPoses.Add(ennemi);
                gestesDesEnnemis.Add(gestes);
                placesDesEnnemis.Add(ennemi.transform.position);
            }
        }

        // Vrai si l'enveloppe des rendus du corps posé de l'ennemi est tout entière hors du champ de la caméra du jeu, ou
        // s'il n'en a pas.
        static bool EnnemiHorsDuChamp(GestesDeLEnnemi gestes)
        {
            if (gestes.CorpsPose == null) return true;
            var rendus = gestes.CorpsPose.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (rendus.Length == 0) return true;
            var enveloppe = rendus[0].bounds;
            for (int i = 1; i < rendus.Length; i++) enveloppe.Encapsulate(rendus[i].bounds);
            GeometryUtility.CalculateFrustumPlanes(camera, plansDuChamp);
            return !GeometryUtility.TestPlanesAABB(plansDuChamp, enveloppe);
        }

        // Chaque ennemi mène son squelette et a posé son corps, dans le champ de la caméra : sinon la mesure ne prouve rien.
        static void VerifierLesEnnemis()
        {
            for (int i = 0; i < gestesDesEnnemis.Count; i++)
            {
                var gestes = gestesDesEnnemis[i];
                if (!gestes.MeneUnSquelette || gestes.CorpsPose == null || gestes.Animation == null)
                    throw new InvalidOperationException(ennemisPoses[i].name + " n'a pas posé son corps à squelette : la mesure ne prouve rien");
                if (EnnemiHorsDuChamp(gestes)) throw new InvalidOperationException(ennemisPoses[i].name + " est hors du champ de la caméra : la mesure ne prouve rien");
            }
        }

        // Les ennemis jouent : leur automate fait son pas sur l'horloge audio, vers le héros, sans qu'aucun coup soit résolu,
        // et leur corps suit. Un ennemi tombé, son temps à terre passé, est reposé frais à sa place. Pendant le relevé, les
        // gestes de leurs lecteurs et la sortie du champ se notent.
        static void LesEnnemisJouent(float dt, bool releve)
        {
            var horloge = morceau.Commence ? morceau.Horloge : null;
            long echantillons = horloge != null ? morceau.EchantillonsJoues : 0;
            var cible = heros.transform.position;
            for (int i = 0; i < ennemisPoses.Count; i++)
            {
                var ennemi = ennemisPoses[i];
                var automate = ennemi.Automate;
                if (automate.Etat == EtatDeLEnnemi.Tombe && horloge != null && !automate.CorpsATerre(horloge.Instant(echantillons)))
                {
                    ennemi.Poser(PlaceDe(i));
                    ennemisReposes++;
                    automate = ennemi.Automate;
                }
                if (!automate.Eveille) automate.Eveiller();
                var ici = ennemi.transform.position;
                var pas = automate.Avancer(dt, new Vector2(ici.x, ici.z), new Vector2(cible.x, cible.z), horloge, echantillons, 0);
                // Un ennemi qui éclate se compte une fois, à l'image où son automate éclate, avant d'être reposé : ses éclats
                // d'éclatement partent alors dans la réserve du héros, comme en jeu. Il ne vise pas le héros (son contrôle ne
                // joue pas lui-même), d'où l'émission que la mesure lui demande.
                if (automate.Eclate)
                {
                    if (ennemisEclates.Add(ennemi))
                    {
                        ennemi.EmettreSonEclatement(heros);
                        if (releve) eclatements++;
                    }
                }
                else ennemisEclates.Remove(ennemi);
                var deplacement = new Vector3(pas.Deplacement.x, 0, pas.Deplacement.y);
                if (deplacement != Vector3.zero)
                {
                    if (ennemi.CorpsDeLEnnemi.enabled) ennemi.CorpsDeLEnnemi.Move(deplacement);
                    else ennemi.transform.position += deplacement;
                }
                if (!automate.Repousse && Vector3.Distance(Horizontal(ennemi.transform.position), Horizontal(cible)) > RAYON_DES_ENNEMIS_M + ECART_A_SA_PLACE_M
                    && Vector3.Distance(Horizontal(ennemi.transform.position), Horizontal(PlaceDe(i))) > ECART_A_SA_PLACE_M)
                {
                    Ramener(ennemi, PlaceDe(i));
                    ennemisRamenes++;
                }
                var vers = Vector3.ProjectOnPlane(cible - ennemi.transform.position, Vector3.up);
                if (automate.Etat == EtatDeLEnnemi.Approche && vers.sqrMagnitude > 1e-6f) ennemi.transform.rotation = Quaternion.LookRotation(vers, Vector3.up);
                if (!releve) continue;
                var gestes = gestesDesEnnemis[i];
                if (gestes.Animation != null) gestesDesEnnemisVus.Add(gestes.Animation.Geste);
                if (imageDeLaSortieDUnEnnemi < 0 && EnnemiHorsDuChamp(gestes))
                {
                    imageDeLaSortieDUnEnnemi = durees.Count;
                    ennemiSorti = ennemi.name;
                }
            }
        }

        // La place de l'ennemi `i` : celle où il a été posé, déplacée avec le héros.
        static Vector3 PlaceDe(int i) => placesDesEnnemis[i] + Horizontal(heros.transform.position) - centreDesEnnemis;

        // Ramène l'ennemi en `place`, sans toucher à son automate : éveillé, à terre ou étourdi, il le reste.
        static void Ramener(ControleDeLEnnemi ennemi, Vector3 place)
        {
            bool actif = ennemi.CorpsDeLEnnemi.enabled;
            ennemi.CorpsDeLEnnemi.enabled = false;
            ennemi.transform.position = new Vector3(place.x, ennemi.transform.position.y, place.z);
            ennemi.CorpsDeLEnnemi.enabled = actif;
        }

        static Vector3 Horizontal(Vector3 v) => new Vector3(v.x, 0, v.z);

        // Prend le héros de la scène pour dernier corps : il doit mener son squelette, porter le dossier que les réglages des
        // modèles nomment, avoir posé son corps et être dans le champ de la caméra du jeu. Sans squelette ou avec un autre
        // dossier, la mesure ne commence pas. La salle reste en attente : son cercle de départ se retire, comme le fait le
        // boss, pour qu'aucun ennemi n'entre et ne touche le héros.
        static void PreparerLeHeros()
        {
            heros = UnityEngine.Object.FindFirstObjectByType<ControleDuHeros>();
            if (heros == null) throw new InvalidOperationException("aucun héros dans la scène : la mesure ne prouve rien");
            var gestes = heros.Gestes;
            if (!gestes.MeneUnSquelette) throw new RefusDeLaMesure("le héros ne mène pas de squelette : la mesure ne prouve rien");
            string faute = FauteDuHeros(ControleDesModeles.NomDuHeros(), gestes.corps != null ? gestes.corps.nom : null);
            if (faute != null) throw new RefusDeLaMesure(faute + " : la mesure ne prouve rien");
            if (gestes.CorpsPose == null || gestes.Animation == null) throw new RefusDeLaMesure("le héros mène son squelette, mais n'a pas posé son corps : la mesure ne prouve rien");
            // La lame est tenue quand la main droite du corps posé tient la pièce que le jeu lui pose ; un corps qui doit la
            // recevoir sans la tenir ne se mesure pas.
            var piece = ArmeTenue.PieceDe(ArmeTenue.MainDroite(gestes.CorpsPose));
            bool lameTenue = piece != null && piece.gameObject.activeInHierarchy;
            if (gestes.corps.arme != null && !lameTenue)
                throw new RefusDeLaMesure("la main droite du héros ne tient pas la lame que son corps lui donne : la mesure ne prouve rien");
            ligneDuHeros = LigneDuHeros(ControleDesModeles.NomDuHeros(), gestes.corps.nom, lameTenue);
            morceau = heros.horloge != null ? heros.horloge : UnityEngine.Object.FindFirstObjectByType<HorlogeDuMorceau>();
            if (morceau == null) throw new InvalidOperationException("aucun morceau dans la scène : les gestes du héros ne se règlent sur rien, la mesure ne prouve rien");
            // Les chiffres des dégâts s'affichent quoi que le joueur ait choisi : la préférence lue est forcée en mémoire, sans
            // rien enregistrer, et la fenêtre et le retard du jugement restent les siens, comme avant que les chiffres existent.
            var preferences = morceau.Preferences;
            if (preferences != null) preferences.ChiffresAffiches = true;
            if (!heros.ChiffresAffiches) throw new InvalidOperationException("les chiffres des dégâts restent cachés : la mesure ne prouve rien");
            rendusDuHeros = gestes.CorpsPose.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled).ToArray<Renderer>();
            if (rendusDuHeros.Length == 0) throw new InvalidOperationException("le corps du héros n'a aucun rendu à squelette allumé : la mesure ne prouve rien");
            salle = UnityEngine.Object.FindFirstObjectByType<ControleDeLaSalle>();
            if (salle != null && !salle.CercleRetire) salle.RetirerLeCercle();
            if (HerosHorsDuChamp()) throw new InvalidOperationException("le héros est hors du champ de la caméra : la mesure ne prouve rien");
        }

        // Impose au poseur de la scène le décor de la salle la plus chargée et le pose tout de suite : sans poseur, sans
        // décor, ou sans aucun décor ni feu posé (ni muret, pour une salle à enclos), la mesure ne prouve rien.
        static void PoserLeDecor()
        {
            poseurDuDecor = UnityEngine.Object.FindFirstObjectByType<PoseurDuDecor>();
            if (poseurDuDecor == null) throw new InvalidOperationException("aucun poseur de décor dans la scène : la mesure ne prouve rien");
            if (poseurDuDecor.decor == null) throw new InvalidOperationException("le poseur de décor n'a pas de décor : la mesure ne prouve rien");
            salleDuDecor = SalleLaPlusChargee(poseurDuDecor.decor);
            if (salleDuDecor == null) throw new InvalidOperationException("le décor des salles n'a aucune salle : la mesure ne prouve rien");
            poseurDuDecor.SalleImposee = salleDuDecor;
            poseurDuDecor.Actualiser();
            decorsPoses = poseurDuDecor.Poses.Count;
            feuxPoses = poseurDuDecor.LumieresDesFeux.Count;
            muretsPoses = poseurDuDecor.Murets.Count;
            if (decorsPoses == 0) throw new InvalidOperationException("aucun décor posé pour la salle « " + salleDuDecor + " » : la mesure ne prouve rien");
            if (feuxPoses == 0) throw new InvalidOperationException("aucun feu posé pour la salle « " + salleDuDecor + " » : la mesure ne prouve rien");
            if (poseurDuDecor.decor.EnclosDe(salleDuDecor) != null && muretsPoses == 0)
                throw new InvalidOperationException("l'enclos de la salle « " + salleDuDecor + " » ne pose aucun muret : la mesure ne prouve rien");
        }

        // Le décor imposé est toujours posé : la salle, ses décors, ses feux et ses murets.
        static bool DecorToujoursPose() =>
            poseurDuDecor != null && poseurDuDecor.SalleEnCours == salleDuDecor
            && poseurDuDecor.Poses.Count == decorsPoses && poseurDuDecor.LumieresDesFeux.Count == feuxPoses
            && poseurDuDecor.Murets.Count == muretsPoses;

        // Prend la neige de la scène : une seule, déjà appliquée par son réveil, aux flocons vivants. Sinon la mesure ne
        // commence pas : sans neige à l'écran, elle ne compterait pas ce que la caméra rend.
        static void PrendreLaNeige()
        {
            var neiges = UnityEngine.Object.FindObjectsByType<NeigeQuiTombe>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (neiges.Length != 1) throw new RefusDeLaMesure("la scène porte " + neiges.Length + " neige(s) au lieu d'une seule : la mesure ne prouve rien");
            neige = neiges[0];
            if (neige.Systeme == null) throw new RefusDeLaMesure("la neige de la scène n'a pas de flocons, elle n'est pas appliquée : la mesure ne prouve rien");
            floconsAuDebut = neige.Systeme.particleCount;
            if (floconsAuDebut == 0) throw new RefusDeLaMesure("la neige de la scène n'a aucun flocon vivant au début : la mesure ne prouve rien");
        }

        // La neige est toujours là, et ses flocons sont encore vivants.
        static bool NeigeToujoursLa() => neige != null && neige.Systeme != null && neige.Systeme.particleCount > 0;

        // Vrai si l'enveloppe des rendus du corps du héros est tout entière hors du champ de la caméra du jeu.
        static bool HerosHorsDuChamp()
        {
            var enveloppe = rendusDuHeros[0].bounds;
            for (int i = 1; i < rendusDuHeros.Length; i++) enveloppe.Encapsulate(rendusDuHeros[i].bounds);
            GeometryUtility.CalculateFrustumPlanes(camera, plansDuChamp);
            return !GeometryUtility.TestPlanesAABB(plansDuChamp, enveloppe);
        }

        // Le héros joue ses gestes : à chaque nouveau temps du morceau, lu sur son horloge audio, l'action suivante est
        // pressée par sa vraie commande. Il reste où il est, et doit rester en vie, la salle en attente. Pendant le
        // relevé, les gestes du lecteur, les pressions et la sortie du champ se notent.
        static void LeHerosJoue(bool releve)
        {
            if (heros.Tombe || heros.CoupsRecus > 0) throw new InvalidOperationException("le héros a été touché pendant la mesure : elle ne prouve rien");
            if (salle != null && salle.Etat != EtatDeLaSalle.Attente) throw new InvalidOperationException("la salle s'est lancée pendant la mesure : elle ne prouve rien");
            if (morceau.Commence)
            {
                long temps = morceau.Horloge.TempsEnCours(morceau.EchantillonsJoues);
                if (temps != dernierTemps)
                {
                    dernierTemps = temps;
                    var action = ACTIONS_DU_HEROS[rangDeLAction++ % ACTIONS_DU_HEROS.Length];
                    if (action == ActionDuHeros.Ultime)
                        for (int i = 0; i < heros.reglages.chargeMaximaleDeLUltime; i++) heros.Automate.Charger();
                    bool acceptee = heros.Commander(action);
                    if (releve)
                    {
                        pressionsTentees++;
                        if (acceptee) pressionsAcceptees++;
                    }
                }
            }
            if (!releve) return;
            eclatsVivantsAuPlus = Math.Max(eclatsVivantsAuPlus, heros.Eclats.Vivants);
            if (heros.ChiffresFabriques != null)
                chiffresMontresAuPlus = Math.Max(chiffresMontresAuPlus, heros.ChiffresFabriques.Chiffres.Vivants.Count(c => c.Montre));
            gestesVus.Add(heros.Gestes.Animation.Geste);
            if (imageDeLaSortie < 0 && HerosHorsDuChamp()) imageDeLaSortie = durees.Count;
        }

        static void Tick()
        {
            int code = SessionState.GetInt(Sortie, -1);
            if (code >= 0)
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                SessionState.EraseInt(Sortie);
                EditorApplication.Exit(code);
                return;
            }
            if (!SessionState.GetBool(Actif, false) || !Application.isPlaying || derniere == Time.frameCount) return;
            derniere = Time.frameCount;
            try
            {
                if (camera == null)
                {
                    if (++imagesVues < IMAGES_D_ATTENTE) return;
                    Commencer();
                    return;
                }
                Image();
            }
            catch (RefusDeLaMesure e)
            {
                Debug.LogError("CADENCE : la mesure ne commence pas : " + e.Message);
                Ecrire(new List<string> { "verdict : la mesure ne commence pas, " + e.Message });
                Terminer(CODE_REFUS);
            }
            catch (Exception e)
            {
                Debug.LogError("CADENCE : la mesure a échoué : " + e);
                Ecrire(new List<string> { "verdict : la mesure a échoué, " + e.Message });
                Terminer(1);
            }
        }

        static void Commencer()
        {
            camera = Camera.main ?? UnityEngine.Object.FindFirstObjectByType<Camera>();
            if (camera == null) throw new InvalidOperationException("aucune caméra dans la scène");
            string fauteDuTemps = FauteDuTempsDuJeu(Time.timeScale);
            if (fauteDuTemps != null) throw new RefusDeLaMesure(fauteDuTemps + " : la mesure ne prouve rien");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            RenduAContours.AppliquerLesReglagesLivres();
            cible = new RenderTexture(Capture.LARGEUR, Capture.HAUTEUR, 24, RenderTextureFormat.ARGB32);
            cible.Create();
            camera.targetTexture = cible;
            RenderPipelineManager.endCameraRendering += CompterUnRendu;
            // Le héros de la scène est l'un des corps : les ennemis sont les autres.
            PreparerLeHeros();
            PoserLeDecor();
            PrendreLaNeige();
            PoserLesEnnemis(SessionState.GetInt(Corps, 0) - 1);
            debutDeLaChauffe = Time.realtimeSinceStartupAsDouble;
            Debug.Log("CADENCE : " + ennemisPoses.Count + " ennemis posés sur leurs corps à squelette (" + string.Join(", ", ennemisPoses.Select(e => e.reglages.type)) + ") et le héros sur son squelette, la chauffe commence");
        }

        static void CompterUnRendu(ScriptableRenderContext contexte, Camera rendue)
        {
            if (rendue == camera) rendus++;
        }

        // Une image : les ennemis et le héros jouent sur l'horloge audio, la caméra rendue, et la durée de l'image relevée.
        static void Image()
        {
            double maintenant = Time.realtimeSinceStartupAsDouble;
            double instant = AudioSettings.dspTime;
            LesEnnemisJouent(Time.deltaTime, debutDeLaMesure >= 0);
            LeHerosJoue(debutDeLaMesure >= 0);
            if (rendueParLaMesure) RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = cible });

            if (debutDeLaMesure < 0)
            {
                imagesDeChauffe++;
                if (maintenant - debutDeLaChauffe < CHAUFFE_S) return;
                rendueParLaMesure = rendus * 2 < imagesDeChauffe;
                VerifierLesEnnemis();
                Debug.Log("CADENCE : la caméra du jeu a rendu " + rendus + " fois en " + imagesDeChauffe + " images de chauffe ; "
                    + (rendueParLaMesure ? "la mesure la fait rendre à chaque image" : "le moteur la rend de lui-même"));
                debutDeLaMesure = maintenant;
                eclatsAuDebut = heros.Eclats.Emis;
                chiffresAuDebut = ChiffresEcrits();
                derniereImage = maintenant;
                horlogeAuDebut = instant;
                return;
            }
            durees.Add(maintenant - derniereImage);
            derniereImage = maintenant;
            if (maintenant - debutDeLaMesure < DUREE_S) return;
            Conclure(maintenant - debutDeLaMesure, instant - horlogeAuDebut);
        }

        static void Conclure(double duree, double avanceeDeLHorloge)
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(SessionState.GetString(Affichage, REGLAGES_LIVRES));
            var jugement = Juger(durees, reglages.imagesParSecondeAuMoins, reglages.partDesImagesTenues);
            if (avanceeDeLHorloge < PART_DE_L_HORLOGE_MIN * duree)
                jugement.fautes.Add("l'horloge audio n'a avancé que de " + Secondes(avanceeDeLHorloge) + " : les corps n'étaient pas animés, la mesure ne prouve rien");
            jugement.fautes.AddRange(JugerLesGestes(gestesVus));
            jugement.fautes.AddRange(JugerLesGestes(gestesDesEnnemisVus, "les ennemis"));
            long eclatsEmis = heros.Eclats.Emis - eclatsAuDebut;
            jugement.fautes.AddRange(JugerLesEclats(eclatsEmis, eclatsVivantsAuPlus, eclatements));
            long chiffresEcrits = ChiffresEcrits() - chiffresAuDebut;
            jugement.fautes.AddRange(JugerLesChiffres(chiffresEcrits));
            var sansSquelette = ennemisPoses.Where((e, i) => !gestesDesEnnemis[i].MeneUnSquelette).Select(e => e.name).ToList();
            if (sansSquelette.Count > 0) jugement.fautes.Add("des ennemis ne mènent plus de squelette (" + string.Join(", ", sansSquelette) + ") : la mesure ne prouve rien");
            if (imageDeLaSortieDUnEnnemi >= 0)
                jugement.fautes.Add(ennemiSorti + " est sorti du champ de la caméra à l'image " + imageDeLaSortieDUnEnnemi + " du relevé : la mesure ne prouve rien");
            if (!heros.Gestes.MeneUnSquelette)
                jugement.fautes.Add("le héros ne mène plus de squelette : la mesure ne prouve rien");
            if (imageDeLaSortie >= 0)
                jugement.fautes.Add("le héros est sorti du champ de la caméra à l'image " + imageDeLaSortie + " du relevé : la mesure ne prouve rien");
            if (!DecorToujoursPose())
                jugement.fautes.Add("le décor de la salle « " + salleDuDecor + " » n'est plus posé à la fin de la mesure : elle ne prouve rien");
            floconsALaFin = neige != null && neige.Systeme != null ? neige.Systeme.particleCount : 0;
            if (!NeigeToujoursLa())
                jugement.fautes.Add("la neige n'est plus là ou n'a plus de flocon vivant à la fin de la mesure : elle ne prouve rien");
            int ennemis = SessionState.GetInt(Ennemis, 0);
            double plusLongue = durees.Count > 0 ? durees.Max() : 0;
            var joues = gestesVus.Where(g => g != AnimationDuHeros.REPOS).OrderBy(g => g, StringComparer.Ordinal).ToList();
            var jouesParLesEnnemis = gestesDesEnnemisVus.Where(g => g != AnimationDeLEnnemi.REPOS).OrderBy(g => g, StringComparer.Ordinal).ToList();
            var parType = ennemisPoses.GroupBy(e => e.reglages.type).Select(g => g.Count() + " " + g.Key);
            var lignes = new List<string>
            {
                "corps : " + (ennemisPoses.Count + 1) + " corps à contours, " + ennemisPoses.Count + " ennemis sur leurs corps à squelette (" + string.Join(", ", parType) + ") et le héros sur son squelette (" + ennemis + " ennemis en vie ensemble au plus dans une salle de la run, et le héros)",
                ligneDuHeros,
                "corps des ennemis : " + string.Join(", ", corpsDesTypes),
                "décor : " + decorsPoses + " décors, " + feuxPoses + " feux et " + muretsPoses + " murets posés, ceux de la salle « " + salleDuDecor + " », la plus chargée",
                "neige : " + floconsAuDebut + " flocons vivants au début, " + floconsALaFin + " à la fin",
                "gestes du héros : " + joues.Count + " gestes distincts joués (" + string.Join(", ", joues) + "), " + pressionsAcceptees + " pressions acceptées sur " + pressionsTentees + " tentées, une par temps du morceau",
                "gestes des ennemis : " + jouesParLesEnnemis.Count + " gestes distincts joués (" + string.Join(", ", jouesParLesEnnemis) + "), " + ennemisReposes + " ennemis reposés après leur chute, " + ennemisRamenes + " ramenés à leur place après une glissade",
                "éclats : " + eclatsEmis + " éclats émis, " + eclatsVivantsAuPlus + " vivants ensemble au plus (sur " + heros.Eclats.Capacite + " de réserve), " + eclatements + " ennemis éclatés",
                "chiffres des dégâts : " + chiffresEcrits + " chiffres écrits par les coups du héros, " + chiffresMontresAuPlus + " montrés ensemble au plus, affichés de force sans toucher au jugement",
                "durée : " + Secondes(duree) + " de mesure, après " + Secondes(CHAUFFE_S) + " de chauffe, sans synchronisation verticale ni plafond, en " + Capture.LARGEUR + " × " + Capture.HAUTEUR,
                "images : " + jugement.images + ", soit " + (jugement.images / Math.Max(duree, 1e-9)).ToString("0.#", CultureInfo.InvariantCulture) + " images par seconde en moyenne ; la plus longue a duré "
                    + (plusLongue * 1000).ToString("0.#", CultureInfo.InvariantCulture) + " ms",
                "part tenue : " + Pour100(jugement.part) + " des images durent au plus 1/" + reglages.imagesParSecondeAuMoins + " s (" + jugement.tenues + " sur " + jugement.images + ")",
                "seuil : " + reglages.imagesParSecondeAuMoins + " images par seconde, tenu par " + Pour100(reglages.partDesImagesTenues) + " des images",
                "horloge audio : avancée de " + Secondes(avanceeDeLHorloge),
                "caméra du jeu : " + (rendueParLaMesure ? "rendue par la mesure à chaque image (le moteur ne la rend pas sans écran)" : "rendue par le moteur à chaque image"),
                "verdict : " + (jugement.Tenu ? "tenu" : "non tenu, " + string.Join(" ; ", jugement.fautes)),
            };
            Ecrire(lignes);
            Terminer(jugement.Tenu ? 0 : 1);
        }

        // Le nombre de chiffres que le héros a écrits depuis la scène ; zéro tant qu'il n'en a posé aucun.
        static long ChiffresEcrits() => heros.ChiffresFabriques != null ? heros.ChiffresFabriques.Chiffres.Poses : 0;

        static string Secondes(double s) => s.ToString("0.0#", CultureInfo.InvariantCulture) + " s";

        static void Ecrire(List<string> lignes)
        {
            foreach (var ligne in lignes) Debug.Log("CADENCE : " + ligne);
            string chemin = SessionState.GetString(Releve, "");
            if (chemin.Length > 0) File.WriteAllLines(chemin, lignes, new System.Text.UTF8Encoding(false));
        }
    }
}
