using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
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
    //     chacun à son tour des types que fait entrer la salle dont le décor est posé (`TypesDeLaSalle`, lus dans son fichier
    //     de `DOSSIER_DES_SALLES`, un par ennemi, ceux qui mènent un corps à squelette : la première salle ne fait entrer que
    //     des pillards, le type contact) ; une salle sans un tel type fait échouer la mesure (`FauteDesTypesDeLaSalle`) : il est posé sur un arc autour du héros, du côté où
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
    //     retiré, puis rentre frais à sa place et sort de la neige (`SortirDeLaNeige`, sa marque comprise),
    //     comme la salle retire ses tombés et fait entrer ses vagues : les tombés attendent, couchés ou éclatés, d'être
    //     autant que la plus grande vague des salles de la run (`PlusGrandeVague`), puis toute la vague entre dans la même
    //     image. Comme une salle, la mesure prépare ses ennemis avant la chauffe (`CatalogueDesEnnemis.Preparer`), et un tombé
    //     rentre par le chemin d'un ennemi préparé (`Reserver`, puis `Entrer`) : une vague ne fabrique rien, et la scène n'a
    //     pas plus d'ennemis que celle du jeu. La mesure habille leur sortie après chaque pas. Un ennemi repoussé au-delà
    //     de l'arc, sa glissade finie, y est ramené. La mesure échoue si un ennemi ne mène pas son squelette ou sort du
    //     champ.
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
    //     tombé dont l'automate éclate, compté une fois, avant qu'il soit remplacé). La mesure échoue (`JugerLesEclats`) si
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
    //   - Chaque image du relevé garde aussi ce qu'elle a coûté et ce qui s'y est passé (`ImageMesuree`) : le temps des
    //     scripts du jeu, du rendu, de l'éditeur et du ramassage de la mémoire et la mémoire allouée, lus au profileur
    //     (`ProfilerRecorder`, calé sur les images par le temps du fil principal), le pas de la mesure et le rendu qu'elle
    //     demande, chronométrés, et ses événements : ramassage achevé, ennemi fabriqué, corps posé, marque fabriquée,
    //     éclatement, texte de chiffre fabriqué, chiffre écrit, maillage d'effet refait, action du héros acceptée. Le
    //     relevé est réservé à l'avance et la mesure n'alloue rien à chaque image. Chaque image au-delà de
    //     1 / `imagesParSecondeAuMoins` est dite avec ses causes, ou « cause inconnue » (`JugerLesImagesLongues`) ; un relevé
    //     vide est une faute.
    // Le relevé dit le nombre de corps, les ennemis fabriqués (leur nombre par type, le dossier que porte chaque type et la
    // salle dont ils viennent : `LigneDesEnnemisFabriques`), le corps de chaque type, le héros (son dossier et sa lame), le décor posé (ses décors, ses feux, ses murets et le nom de sa salle), les flocons vivants au
    // début et à la fin, la durée, les images, la part tenue, les gestes que le héros et les ennemis ont joués, les éclats
    // émis, vivants au plus et éclatés, les chiffres écrits et montrés au plus, les images longues comptées par cause (dans
    // les longues et dans toutes), la durée des images de chaque cause, les dix images les plus longues (au-delà du seuil
    // ou non) et ce qu'elles ont coûté, ce
    // que le profileur a relevé, et le verdict. La mesure sort 0 si le seuil est tenu, 1 s'il ne l'est pas ou si la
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
        // Le dossier de Modeles/ que porte chaque type, pour le relevé des ennemis fabriqués.
        static Dictionary<string, string> dossiersDesTypes = new Dictionary<string, string>();
        const string Corps = "Larsen.Cadence.Corps";
        const string Ennemis = "Larsen.Cadence.Ennemis";
        const string Vague = "Larsen.Cadence.Vague";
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

        // Le plus grand nombre d'ennemis qu'une vague fait entrer ensemble, sur les salles données ; -1 sans aucune vague.
        public static int PlusGrandeVague(IEnumerable<Salle> salles)
        {
            int plus = -1;
            foreach (var salle in salles)
                foreach (var vague in salle.Vagues)
                    plus = Math.Max(plus, vague.Ennemis.Count);
            return plus;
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

        // Ce qu'une image du relevé a coûté et ce qui s'y est passé. `duree` est en secondes ; les temps lus au profileur
        // (le fil principal, la boucle du jeu entière, les scripts du jeu, le rendu du moteur, l'éditeur, le ramassage) sont en
        // millisecondes, et `octets` est la mémoire allouée dans l'image : -1 quand le profileur ne les relève pas, 0 est
        // une mesure. `mesure` et `renduParLaMesure` sont le pas que la mesure mène elle-même (les automates des ennemis,
        // leurs remplacements, les commandes du héros) et le rendu qu'elle demande, chronométrés. Les événements se comptent
        // dans l'image où leur coût tombe : ce que la mesure fait (un éclatement, une action pressée) compte dans l'image qui
        // suit son pas, ce qu'elle voit changer (un ennemi fabriqué, un corps, une marque, un chiffre écrit, un texte, un
        // maillage, un ramassage) dans l'image où le changement a eu lieu.
        public struct ImageMesuree
        {
            public double duree;
            public double filPrincipal, boucleDuJeu, scripts, rendu, editeur, ramassage;
            public double mesure, renduParLaMesure;
            public long octets;
            public int ramassages;
            public int ennemisFabriques, corpsPoses, marquesFabriquees, eclatements, chiffresEcrits, textesFabriques, maillagesRefaits;
            // Les actions du héros acceptées, et la dernière.
            public int actions;
            public ActionDuHeros action;
        }

        // Les causes qu'une image peut porter.
        public const string CAUSE_RAMASSAGE = "ramassage de mémoire";
        public const string CAUSE_ENNEMI_FABRIQUE = "ennemi fabriqué";
        public const string CAUSE_CORPS_POSE = "corps posé";
        public const string CAUSE_MARQUE_FABRIQUEE = "marque fabriquée";
        public const string CAUSE_ECLATEMENT = "éclatement";
        public const string CAUSE_TEXTE_FABRIQUE = "texte de chiffre fabriqué";
        public const string CAUSE_CHIFFRE_ECRIT = "chiffre écrit";
        public const string CAUSE_MAILLAGE_REFAIT = "maillage d'effet refait";
        public const string PREFIXE_CAUSE_ACTION = "action ";
        public const string CAUSE_INCONNUE = "cause inconnue";

        // Les causes relevées dans `image`, dans un ordre fixe ; « cause inconnue » seule quand rien n'y est relevé.
        public static List<string> CausesDe(ImageMesuree image)
        {
            var causes = new List<string>();
            if (image.ramassages > 0) causes.Add(CAUSE_RAMASSAGE);
            if (image.ennemisFabriques > 0) causes.Add(CAUSE_ENNEMI_FABRIQUE);
            if (image.corpsPoses > 0) causes.Add(CAUSE_CORPS_POSE);
            if (image.marquesFabriquees > 0) causes.Add(CAUSE_MARQUE_FABRIQUEE);
            if (image.eclatements > 0) causes.Add(CAUSE_ECLATEMENT);
            if (image.textesFabriques > 0) causes.Add(CAUSE_TEXTE_FABRIQUE);
            if (image.chiffresEcrits > 0) causes.Add(CAUSE_CHIFFRE_ECRIT);
            if (image.maillagesRefaits > 0) causes.Add(CAUSE_MAILLAGE_REFAIT);
            if (image.actions > 0) causes.Add(PREFIXE_CAUSE_ACTION + image.action.ToString().ToLowerInvariant());
            if (causes.Count == 0) causes.Add(CAUSE_INCONNUE);
            return causes;
        }

        // Une image longue du relevé : son rang, ce qu'elle a coûté et ses causes.
        public sealed class ImageLongue
        {
            public int rang;
            public ImageMesuree image;
            public List<string> causes;
        }

        public sealed class ImagesLongues
        {
            public List<ImageLongue> longues = new List<ImageLongue>();
            public List<string> fautes = new List<string>();
        }

        // Les images de `images` qui durent plus de 1 / `imagesParSecondeAuMoins` seconde (la borne est tenue), dans leur
        // ordre, chacune avec ses causes relevées, ou « cause inconnue » : aucune n'est passée sous silence. Un relevé vide
        // ou absent, ou un seuil qui n'est pas au-dessus de 0, est une faute.
        public static ImagesLongues JugerLesImagesLongues(IReadOnlyList<ImageMesuree> images, int imagesParSecondeAuMoins)
        {
            var jugees = new ImagesLongues();
            if (imagesParSecondeAuMoins <= 0)
            {
                jugees.fautes.Add("le seuil de " + imagesParSecondeAuMoins + " images par seconde n'est pas au-dessus de 0 : les images longues ne se jugent pas");
                return jugees;
            }
            if (images == null || images.Count == 0)
            {
                jugees.fautes.Add("aucune image relevée : les images longues ne se jugent pas, la mesure ne prouve rien");
                return jugees;
            }
            double plusLongue = 1.0 / imagesParSecondeAuMoins;
            for (int i = 0; i < images.Count; i++)
                if (images[i].duree > plusLongue) jugees.longues.Add(new ImageLongue { rang = i, image = images[i], causes = CausesDe(images[i]) });
            return jugees;
        }

        // Chaque cause des images longues, avec le nombre d'images longues qui la portent et celui de toutes les images du
        // relevé qui la portent : une cause qui pèse plus dans les longues que dans toutes coûte. Rangées de la plus
        // fréquente dans les longues à la moins fréquente, puis par nom.
        public static List<(string cause, int longues, int toutes)> CompterLesCauses(IReadOnlyList<ImageMesuree> images, ImagesLongues jugees)
        {
            var dansLesLongues = new Dictionary<string, int>();
            foreach (var longue in jugees.longues)
                foreach (var cause in longue.causes)
                    dansLesLongues[cause] = (dansLesLongues.TryGetValue(cause, out int n) ? n : 0) + 1;
            var dansToutes = new Dictionary<string, int>();
            foreach (var image in images ?? new ImageMesuree[0])
                foreach (var cause in CausesDe(image))
                    dansToutes[cause] = (dansToutes.TryGetValue(cause, out int n) ? n : 0) + 1;
            return dansLesLongues.Select(c => (c.Key, c.Value, dansToutes.TryGetValue(c.Key, out int n) ? n : 0))
                .OrderByDescending(c => c.Item2).ThenBy(c => c.Key, StringComparer.Ordinal).ToList();
        }

        // Pour chaque cause relevée dans `images`, le nombre d'images qui la portent, leur durée moyenne et la plus longue,
        // en millisecondes : ce qu'une cause coûte même quand ses images tiennent le seuil. Rangées de la plus longue moyenne
        // à la plus courte, puis par nom.
        public static List<(string cause, int images, double moyenneMs, double plusLongueMs)> DureesParCause(IReadOnlyList<ImageMesuree> images)
        {
            var sommes = new Dictionary<string, (int n, double somme, double plus)>();
            foreach (var image in images ?? new ImageMesuree[0])
                foreach (var cause in CausesDe(image))
                {
                    sommes.TryGetValue(cause, out var s);
                    sommes[cause] = (s.n + 1, s.somme + image.duree * 1000, Math.Max(s.plus, image.duree * 1000));
                }
            return sommes.Select(c => (c.Key, c.Value.n, c.Value.somme / c.Value.n, c.Value.plus))
                .OrderByDescending(c => c.Item3).ThenBy(c => c.Key, StringComparer.Ordinal).ToList();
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

        // Les types du catalogue qui ont un corps à squelette : ceux que la mesure peut fabriquer.
        public static List<string> TypesASquelette(CatalogueDesEnnemis catalogue)
        {
            var types = new List<string>();
            if (catalogue == null || catalogue.corpsDesEnnemis == null) return types;
            foreach (var t in catalogue.corpsDesEnnemis.types ?? new List<CorpsDesEnnemis.CorpsDUnType>())
                if (t != null && catalogue.Trouver(t.type) != null && !types.Contains(t.type)) types.Add(t.type);
            return types;
        }

        // Les types que la salle fait entrer, un par ennemi, dans l'ordre de ses vagues puis de chaque vague, répétitions
        // comprises, limités à ceux du catalogue qui ont un corps à squelette : un type sans corps à squelette ne se pose pas.
        public static List<string> TypesDeLaSalle(Salle salle, CatalogueDesEnnemis catalogue)
        {
            var types = new List<string>();
            if (salle == null) return types;
            var aSquelette = TypesASquelette(catalogue);
            foreach (var vague in salle.Vagues)
                foreach (var ennemi in vague.Ennemis)
                    if (aSquelette.Contains(ennemi.Type)) types.Add(ennemi.Type);
            return types;
        }

        // Le refus de la mesure quand la salle du décor ne fait entrer aucun type à corps à squelette ; nul sinon.
        public static string FauteDesTypesDeLaSalle(string nomDeLaSalle, IList<string> types) =>
            types != null && types.Count > 0
                ? null
                : "la salle « " + nomDeLaSalle + " » ne fait entrer aucun type à corps à squelette : la mesure ne prouve rien";

        // La ligne du relevé qui dit les ennemis fabriqués : leur nombre par type, dans l'ordre où les types entrent, et le
        // dossier de Modeles/ que porte chaque type (`dossiers`, type -> dossier ; « sans corps » pour un type absent), d'après
        // la salle dont le décor est posé.
        public static string LigneDesEnnemisFabriques(IEnumerable<string> types, IDictionary<string, string> dossiers, string nomDeLaSalle) =>
            "ennemis fabriqués : "
            + string.Join(", ", types.GroupBy(t => t).Select(g =>
                g.Count() + " × " + g.Key + " (" + (dossiers != null && dossiers.TryGetValue(g.Key, out var dossier) ? dossier : "sans corps") + ")"))
            + ", d'après " + nomDeLaSalle;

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
                var salles = SallesDeLaRun();
                int ennemis = EnnemisDeLaSalleLaPlusChargee(salles);
                if (ennemis <= 0) throw new InvalidOperationException("aucun ennemi lu dans les salles de la run : la mesure ne prouverait rien");
                SessionState.SetInt(Vague, Math.Min(PlusGrandeVague(salles), ennemis));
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
        // ennemis tombés rentrés par la réserve, et la première image où un ennemi est sorti du champ (-1 : jamais).
        static readonly List<ControleDeLEnnemi> ennemisPoses = new List<ControleDeLEnnemi>();
        static readonly List<GestesDeLEnnemi> gestesDesEnnemis = new List<GestesDeLEnnemi>();
        static readonly List<Vector3> placesDesEnnemis = new List<Vector3>();
        // Où se tenait le héros quand les ennemis ont été posés.
        static Vector3 centreDesEnnemis;
        static readonly HashSet<string> gestesDesEnnemisVus = new HashSet<string>();
        static int ennemisReposes, ennemisRamenes, imageDeLaSortieDUnEnnemi = -1;
        static string ennemiSorti;
        // Les éclats du relevé : le compte émis de la réserve du héros au début du relevé, le plus d'éclats vivants ensemble
        // à une image, les éclatements d'ennemis, et les ennemis dont l'automate a éclaté sans avoir été remplacé (chacun ne se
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
        // Les tombés dont le temps à terre est passé attendent leur vague (`enAttente`, `attente`) ; elle entre quand ils sont
        // `tailleDeLaVague`, la plus grande vague de la run, et `vaguesEntrees` les compte.
        static bool[] enAttente;
        static int attente, tailleDeLaVague, vaguesEntrees;

        // Le relevé image par image, réservé à l'avance pour qu'il n'alloue rien pendant la mesure : chaque image, et la
        // lecture du profileur prise au même pas ; ce que le pas en cours fait, compté dans l'image qui suit.
        const int CAPACITE_DU_RELEVE = 20000;
        static readonly List<ImageMesuree> images = new List<ImageMesuree>();
        static readonly List<LectureDuProfileur> lectures = new List<LectureDuProfileur>();
        static ImageMesuree aVenir;
        // Ce que la dernière observation a vu : les ramassages, les chiffres posés et les textes fabriqués, le corps posé et
        // la marque de chaque ennemi (et les rendus de son corps, pris quand il change), le corps du héros, les ennemis
        // connus, et le maillage de la trace des effets du héros.
        static int ramassagesVus, textesVus;
        static long chiffresVus;
        static GameObject[] corpsVus;
        static SkinnedMeshRenderer[][] rendusDesEnnemis;
        static GameObject corpsDuHerosVu;
        static long fabriquesVus, corpsPosesVus, marquesFabriqueesVues;
        static EffetsDuHeros effets;
        static Mesh traceVue;
        // La demande de rendu de la caméra du jeu, faite une fois.
        static UniversalRenderPipeline.SingleCameraRequest requete;

        // Ce que le profileur relève, par marqueur ou compteur : le temps du fil principal (qui sert à caler ses lectures sur
        // les images), les scripts du jeu (la somme de leurs marqueurs), le rendu du moteur (le plus grand de ses marqueurs,
        // qui s'emboîtent), l'éditeur, le ramassage de la mémoire et la mémoire allouée.
        enum Role { FilPrincipal, BoucleDuJeu, Scripts, Rendu, Editeur, Ramassage, Memoire }
        static readonly (Role role, string nom, ProfilerCategory categorie)[] MARQUEURS =
        {
            (Role.FilPrincipal, "Main Thread", ProfilerCategory.Internal),
            (Role.BoucleDuJeu, "PlayerLoop", ProfilerCategory.Internal),
            (Role.Scripts, "Update.ScriptRunBehaviourUpdate", ProfilerCategory.Scripts),
            (Role.Scripts, "PreLateUpdate.ScriptRunBehaviourLateUpdate", ProfilerCategory.Scripts),
            (Role.Scripts, "FixedUpdate.ScriptRunBehaviourFixedUpdate", ProfilerCategory.Scripts),
            (Role.Rendu, "PostLateUpdate.FinishFrameRendering", ProfilerCategory.Render),
            (Role.Rendu, "RenderPipelineManager.DoRenderLoop_Internal()", ProfilerCategory.Render),
            (Role.Rendu, "UniversalRenderTotal", ProfilerCategory.Render),
            (Role.Editeur, "EditorLoop", ProfilerCategory.Internal),
            (Role.Ramassage, "GC.Collect", ProfilerCategory.Scripts),
            (Role.Memoire, "GC Allocated In Frame", ProfilerCategory.Memory),
        };
        static readonly ProfilerRecorder[] enregistreurs = new ProfilerRecorder[MARQUEURS.Length];
        // Un marqueur qui n'a jamais rendu que 0 n'a rien relevé : il est déclaré non relevé.
        static readonly bool[] marqueursNonNuls = new bool[MARQUEURS.Length];

        // Une lecture du profileur : la dernière image qu'il a close, en millisecondes et en octets ; -1, non relevé.
        struct LectureDuProfileur
        {
            public double filPrincipal, boucleDuJeu, scripts, rendu, editeur, ramassage;
            public long octets;
        }

        // Chaque sous-système de la boucle du jeu (« Phase.SousSysteme », le nom de son marqueur), lu sur la boucle en cours,
        // son enregistreur, et ses temps en millisecondes, lecture après lecture (`tempsDesSystemes[lecture * n + j]`),
        // réservés à l'avance : une image longue dit ceux qui l'ont le plus coûtée, même sans cause relevée.
        static string[] nomsDesSystemes = new string[0];
        static ProfilerRecorder[] systemes = new ProfilerRecorder[0];
        static double[] tempsDesSystemes = new double[0];
        // Le décalage choisi entre les images et les lectures du profileur.
        static int decalageDuProfileur;
        // Le nombre de sous-systèmes qu'une image longue nomme.
        const int SYSTEMES_DITS = 3;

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
            enAttente = null;
            attente = tailleDeLaVague = vaguesEntrees = 0;
            images.Clear();
            lectures.Clear();
            aVenir = default;
            ramassagesVus = textesVus = 0;
            chiffresVus = 0;
            corpsVus = null;
            rendusDesEnnemis = null;
            corpsDuHerosVu = null;
            fabriquesVus = corpsPosesVus = marquesFabriqueesVues = 0;
            effets = null;
            traceVue = null;
            requete = null;
            FermerLeProfileur();
        }

        // Ouvre un enregistreur par marqueur du profileur : celui que le profileur connaît sous ce nom, ou sinon un
        // enregistreur qui l'attend dans sa catégorie (s'il ne rend jamais que 0, il est déclaré non relevé).
        static void OuvrirLeProfileur()
        {
            FermerLeProfileur();
            var disponibles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(disponibles);
            var parNom = new Dictionary<string, ProfilerRecorderHandle>();
            foreach (var h in disponibles)
            {
                string nom = ProfilerRecorderHandle.GetDescription(h).Name;
                if (nom != null && !parNom.ContainsKey(nom)) parNom[nom] = h;
            }
            for (int i = 0; i < MARQUEURS.Length; i++)
            {
                enregistreurs[i] = parNom.TryGetValue(MARQUEURS[i].nom, out var h)
                    ? new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default)
                    : new ProfilerRecorder(MARQUEURS[i].categorie, MARQUEURS[i].nom, 1, ProfilerRecorderOptions.Default);
                enregistreurs[i].Start();
                marqueursNonNuls[i] = false;
            }

            var noms = new List<string>();
            foreach (var phase in UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop().subSystemList ?? new UnityEngine.LowLevel.PlayerLoopSystem[0])
                foreach (var systeme in phase.subSystemList ?? new UnityEngine.LowLevel.PlayerLoopSystem[0])
                    if (phase.type != null && systeme.type != null) noms.Add(phase.type.Name + "." + systeme.type.Name);
            nomsDesSystemes = noms.Distinct().ToArray();
            systemes = new ProfilerRecorder[nomsDesSystemes.Length];
            for (int j = 0; j < systemes.Length; j++)
            {
                systemes[j] = parNom.TryGetValue(nomsDesSystemes[j], out var h)
                    ? new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default)
                    : new ProfilerRecorder(ProfilerCategory.Internal, nomsDesSystemes[j], 1, ProfilerRecorderOptions.Default);
                systemes[j].Start();
            }
            tempsDesSystemes = new double[CAPACITE_DU_RELEVE * systemes.Length];
        }

        static void FermerLeProfileur()
        {
            for (int i = 0; i < enregistreurs.Length; i++)
            {
                if (enregistreurs[i].Valid) enregistreurs[i].Dispose();
                enregistreurs[i] = default;
                marqueursNonNuls[i] = false;
            }
            for (int j = 0; j < systemes.Length; j++)
                if (systemes[j].Valid) systemes[j].Dispose();
            systemes = new ProfilerRecorder[0];
            nomsDesSystemes = new string[0];
            tempsDesSystemes = new double[0];
            decalageDuProfileur = 0;
        }

        // Les `combien` sous-systèmes de la boucle du jeu qui ont le plus coûté à l'image de rang `rang`, lue avec le décalage
        // choisi, le plus lourd d'abord, chacun avec son temps ; vide sans lecture pour cette image.
        static List<(string nom, double ms)> SystemesLesPlusLourds(int rang, int combien)
        {
            int lecture = rang + decalageDuProfileur, n = nomsDesSystemes.Length;
            if (n == 0 || lecture < 0 || lecture >= lectures.Count || (lecture + 1) * n > tempsDesSystemes.Length) return new List<(string, double)>();
            return Enumerable.Range(0, n).Select(j => (nomsDesSystemes[j], tempsDesSystemes[lecture * n + j]))
                .Where(s => s.Item2 > 0).OrderByDescending(s => s.Item2).Take(combien).ToList();
        }

        // La dernière image que le profileur a close : les temps de chaque rôle en millisecondes (sommés sur ses marqueurs,
        // le plus grand pour le rendu) et la mémoire allouée ; -1 pour un rôle dont aucun marqueur n'est ouvert. N'alloue
        // rien.
        static LectureDuProfileur LireLeProfileur()
        {
            int rang = lectures.Count, n = systemes.Length;
            if ((rang + 1) * n <= tempsDesSystemes.Length)
                for (int j = 0; j < n; j++)
                    tempsDesSystemes[rang * n + j] = systemes[j].Valid ? systemes[j].LastValue / NANOSECONDES_PAR_MS : 0;
            var lecture = new LectureDuProfileur { filPrincipal = -1, boucleDuJeu = -1, scripts = -1, rendu = -1, editeur = -1, ramassage = -1, octets = -1 };
            for (int i = 0; i < MARQUEURS.Length; i++)
            {
                if (!enregistreurs[i].Valid) continue;
                long valeur = enregistreurs[i].LastValue;
                if (valeur != 0) marqueursNonNuls[i] = true;
                double ms = valeur / NANOSECONDES_PAR_MS;
                switch (MARQUEURS[i].role)
                {
                    case Role.FilPrincipal: lecture.filPrincipal = Ajouter(lecture.filPrincipal, ms); break;
                    case Role.BoucleDuJeu: lecture.boucleDuJeu = Ajouter(lecture.boucleDuJeu, ms); break;
                    case Role.Scripts: lecture.scripts = Ajouter(lecture.scripts, ms); break;
                    case Role.Rendu: lecture.rendu = Math.Max(lecture.rendu, ms); break;
                    case Role.Editeur: lecture.editeur = Ajouter(lecture.editeur, ms); break;
                    case Role.Ramassage: lecture.ramassage = Ajouter(lecture.ramassage, ms); break;
                    default: lecture.octets = Math.Max(0, lecture.octets) + valeur; break;
                }
            }
            return lecture;
        }

        const double NANOSECONDES_PAR_MS = 1e6;

        // `somme` augmentée de `valeur`, une somme encore non relevée (-1) partant de 0.
        static double Ajouter(double somme, double valeur) => Math.Max(0, somme) + valeur;

        // Vrai si l'un des marqueurs du rôle `role` a rendu autre chose que 0 pendant le relevé.
        static bool RoleReleve(Role role)
        {
            for (int i = 0; i < MARQUEURS.Length; i++)
                if (MARQUEURS[i].role == role && marqueursNonNuls[i]) return true;
            return false;
        }

        // Le décalage, en images, entre une image du relevé et la lecture du profileur qui la dit : 0 si le profileur avait
        // déjà clos l'image au pas qui la relève, 1 s'il la clôt au pas suivant. Il se choisit sur l'écart moyen entre la
        // durée de chaque image et le temps du fil principal ; sans fil principal relevé, 0, et les deux écarts à -1.
        static int DecalageDuProfileur(out double ecartA0, out double ecartA1)
        {
            ecartA0 = EcartMoyen(0);
            ecartA1 = EcartMoyen(1);
            if (ecartA0 < 0 || ecartA1 < 0) return ecartA0 < 0 && ecartA1 >= 0 ? 1 : 0;
            return ecartA1 < ecartA0 ? 1 : 0;
        }

        static double EcartMoyen(int decalage)
        {
            if (!RoleReleve(Role.FilPrincipal)) return -1;
            double somme = 0;
            int n = 0;
            for (int i = 0; i + decalage < lectures.Count && i < images.Count; i++)
            {
                double fil = lectures[i + decalage].filPrincipal;
                if (fil < 0) continue;
                somme += Math.Abs(images[i].duree * 1000 - fil);
                n++;
            }
            return n > 0 ? somme / n : -1;
        }

        // Pose sur chaque image du relevé la lecture du profileur qui la dit, décalée de `decalage` : un rôle qui n'a rien
        // relevé reste à -1.
        static void CalerLeProfileur(int decalage)
        {
            decalageDuProfileur = decalage;
            bool fil = RoleReleve(Role.FilPrincipal), boucle = RoleReleve(Role.BoucleDuJeu), scripts = RoleReleve(Role.Scripts), rendu = RoleReleve(Role.Rendu);
            bool editeur = RoleReleve(Role.Editeur), ramassage = RoleReleve(Role.Ramassage), memoire = RoleReleve(Role.Memoire);
            for (int i = 0; i < images.Count; i++)
            {
                var image = images[i];
                bool lue = i + decalage < lectures.Count;
                var l = lue ? lectures[i + decalage] : default;
                image.filPrincipal = lue && fil ? l.filPrincipal : -1;
                image.boucleDuJeu = lue && boucle ? l.boucleDuJeu : -1;
                image.scripts = lue && scripts ? l.scripts : -1;
                image.rendu = lue && rendu ? l.rendu : -1;
                image.editeur = lue && editeur ? l.editeur : -1;
                image.ramassage = lue && ramassage ? l.ramassage : -1;
                image.octets = lue && memoire ? l.octets : -1;
                images[i] = image;
            }
        }

        // Regarde ce qui a changé depuis la dernière observation et le compte dans `image` : les ramassages achevés, les
        // ennemis fabriqués, les corps à squelette d'ennemi posés et les disques de marque fabriqués (lus aux compteurs du
        // jeu), le corps du héros posé, les chiffres écrits et les textes fabriqués, le maillage de la trace refait. Les
        // rendus du corps d'un ennemi se prennent ici, quand il change, et nulle part ailleurs. N'alloue rien hors de ces
        // changements.
        static void Observer(ref ImageMesuree image)
        {
            int ramassages = GC.CollectionCount(0);
            image.ramassages += ramassages - ramassagesVus;
            ramassagesVus = ramassages;
            image.ennemisFabriques += (int)(CatalogueDesEnnemis.EnnemisFabriques - fabriquesVus);
            fabriquesVus = CatalogueDesEnnemis.EnnemisFabriques;
            image.corpsPoses += (int)(GestesDeLEnnemi.CorpsPoses - corpsPosesVus);
            corpsPosesVus = GestesDeLEnnemi.CorpsPoses;
            image.marquesFabriquees += (int)(ControleDeLEnnemi.MarquesFabriquees - marquesFabriqueesVues);
            marquesFabriqueesVues = ControleDeLEnnemi.MarquesFabriquees;
            for (int i = 0; i < ennemisPoses.Count; i++)
            {
                var corps = gestesDesEnnemis[i].CorpsPose;
                if (corps == corpsVus[i]) continue;
                corpsVus[i] = corps;
                rendusDesEnnemis[i] = corps != null ? corps.GetComponentsInChildren<SkinnedMeshRenderer>(true) : new SkinnedMeshRenderer[0];
            }
            var corpsDuHeros = heros.Gestes.CorpsPose;
            if (corpsDuHeros != corpsDuHerosVu)
            {
                corpsDuHerosVu = corpsDuHeros;
                if (corpsDuHeros != null)
                {
                    image.corpsPoses++;
                    var allumes = corpsDuHeros.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(r => r.enabled).ToArray<Renderer>();
                    if (allumes.Length > 0) rendusDuHeros = allumes;
                }
            }
            var chiffres = heros.ChiffresFabriques;
            long poses = chiffres != null ? chiffres.Chiffres.Poses : 0;
            int textes = chiffres != null ? chiffres.Textes.Count : 0;
            image.chiffresEcrits += (int)(poses - chiffresVus);
            chiffresVus = poses;
            image.textesFabriques += textes - textesVus;
            textesVus = textes;
            if (effets != null)
            {
                var trace = effets.MaillageDeLaTrace;
                if (trace != traceVue)
                {
                    traceVue = trace;
                    if (trace != null) image.maillagesRefaits++;
                }
            }
        }

        // Prend ce que la scène porte au début de la chauffe pour point de départ des observations : rien n'y compte.
        static void ObserverLeDepart()
        {
            int n = ennemisPoses.Count;
            corpsVus = new GameObject[n];
            rendusDesEnnemis = new SkinnedMeshRenderer[n][];
            for (int i = 0; i < n; i++) rendusDesEnnemis[i] = new SkinnedMeshRenderer[0];
            ramassagesVus = GC.CollectionCount(0);
            corpsDuHerosVu = heros.Gestes.CorpsPose;
            effets = UnityEngine.Object.FindFirstObjectByType<EffetsDuHeros>();
            traceVue = effets != null ? effets.MaillageDeLaTrace : null;
            var depart = default(ImageMesuree);
            Observer(ref depart);
            aVenir = default;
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
        // (le catalogue livré sans salle), chacun à son tour des types que fait entrer la salle dont le décor est posé (son
        // fichier dans `DOSSIER_DES_SALLES`), ceux qui mènent un corps à squelette : l'ennemi `i` est du type `i` modulo le
        // nombre de types. Une salle sans un tel type fait échouer la mesure. Ils ne visent personne : la mesure mène leur
        // automate, et aucun de leurs coups n'est résolu.
        static void PoserLesEnnemis(int nombre)
        {
            var catalogue = salle != null && salle.catalogue != null ? salle.catalogue : AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CATALOGUE_LIVRE);
            if (catalogue == null) throw new InvalidOperationException("aucun catalogue des ennemis : la mesure ne prouve rien");
            string contact = SessionState.GetString(CorpsDuContact, "");
            if (!string.IsNullOrEmpty(contact)) catalogue = AvecLeCorpsDuContact(catalogue, contact);
            corpsDesTypes = (catalogue.corpsDesEnnemis?.types ?? new List<CorpsDesEnnemis.CorpsDUnType>()).Where(t => t != null).Select(t => t.type + " = " + t.nom).ToList();
            dossiersDesTypes = (catalogue.corpsDesEnnemis?.types ?? new List<CorpsDesEnnemis.CorpsDUnType>()).Where(t => t != null)
                .GroupBy(t => t.type).ToDictionary(g => g.Key, g => g.First().nom);
            var fichierDeLaSalle = Path.Combine(DOSSIER_DES_SALLES, salleDuDecor + ".txt");
            var types = TypesDeLaSalle(Salle.LireFichier(fichierDeLaSalle), catalogue);
            string fauteDesTypes = FauteDesTypesDeLaSalle(salleDuDecor, types);
            if (fauteDesTypes != null) throw new InvalidOperationException(fauteDesTypes);
            enAttente = new bool[nombre];
            tailleDeLaVague = Math.Max(1, SessionState.GetInt(Vague, 1));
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
                var ennemi = catalogue.Preparer(types[i % types.Count], place, null, morceau);
                ennemi.Entrer(place, centre - place);
                ennemi.name += " de la mesure " + (i + 1);
                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                if (gestes == null || !gestes.MeneUnSquelette) throw new InvalidOperationException(ennemi.name + " ne mène pas de squelette : la mesure ne prouve rien");
                ennemisPoses.Add(ennemi);
                gestesDesEnnemis.Add(gestes);
                placesDesEnnemis.Add(ennemi.transform.position);
            }
        }

        // Vrai si l'enveloppe des rendus du corps posé de l'ennemi `i` (pris par `Observer` quand son corps change) est tout
        // entière hors du champ de la caméra du jeu, ou s'il n'en a pas.
        static bool EnnemiHorsDuChamp(int i)
        {
            if (gestesDesEnnemis[i].CorpsPose == null || rendusDesEnnemis == null) return true;
            var rendus = rendusDesEnnemis[i];
            if (rendus.Length == 0) return true;
            var enveloppe = rendus[0].bounds;
            for (int r = 1; r < rendus.Length; r++) enveloppe.Encapsulate(rendus[r].bounds);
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
                if (EnnemiHorsDuChamp(i)) throw new InvalidOperationException(ennemisPoses[i].name + " est hors du champ de la caméra : la mesure ne prouve rien");
            }
        }

        // Les ennemis jouent : leur automate fait son pas sur l'horloge audio, vers le héros, sans qu'aucun coup soit résolu,
        // et leur corps suit, sa sortie de la neige habillée comme en jeu. Un ennemi tombé, son temps à terre passé, attend
        // sa vague ; quand `tailleDeLaVague` tombés attendent, ils rentrent tous dans la même image, frais, et
        // sortent de la neige (`Remplacer`), comme une vague de la salle entre d'un coup. Pendant le relevé, les gestes de
        // leurs lecteurs et la sortie du champ se notent ; les éclatements se comptent dans l'image à venir.
        static void LesEnnemisJouent(float dt, bool releve)
        {
            var horloge = morceau.Commence ? morceau.Horloge : null;
            long echantillons = horloge != null ? morceau.EchantillonsJoues : 0;
            var cible = heros.transform.position;
            for (int i = 0; i < ennemisPoses.Count; i++)
            {
                var ennemi = ennemisPoses[i];
                var automate = ennemi.Automate;
                if (!enAttente[i] && automate.Etat == EtatDeLEnnemi.Tombe && horloge != null && !automate.CorpsATerre(horloge.Instant(echantillons)))
                {
                    enAttente[i] = true;
                    attente++;
                }
                if (!automate.Eveille) automate.Eveiller();
                var ici = ennemi.transform.position;
                var pas = automate.Avancer(dt, new Vector2(ici.x, ici.z), new Vector2(cible.x, cible.z), horloge, echantillons, 0);
                // Un ennemi qui éclate se compte une fois, à l'image où son automate éclate, avant d'être remplacé : ses éclats
                // d'éclatement partent alors dans la réserve du héros, comme en jeu. Il ne vise pas le héros (son contrôle ne
                // joue pas lui-même), d'où l'émission que la mesure lui demande.
                if (automate.Eclate)
                {
                    if (ennemisEclates.Add(ennemi))
                    {
                        ennemi.EmettreSonEclatement(heros);
                        aVenir.eclatements++;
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
                // Son contrôle, sans héros, ne joue pas lui-même : la mesure habille sa sortie de la neige après son pas.
                ennemi.Habiller();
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
                // Un ennemi neuf dont le corps n'est pas encore posé (il l'est à la fin de l'image) ne se juge pas.
                if (imageDeLaSortieDUnEnnemi < 0 && gestes.CorpsPose != null && EnnemiHorsDuChamp(i))
                {
                    imageDeLaSortieDUnEnnemi = durees.Count;
                    ennemiSorti = ennemi.name;
                }
            }
            if (attente < tailleDeLaVague) return;
            for (int i = 0; i < ennemisPoses.Count; i++)
            {
                if (!enAttente[i]) continue;
                Remplacer(i);
                enAttente[i] = false;
                ennemisReposes++;
            }
            attente = 0;
            vaguesEntrees++;
        }

        // Fait rentrer l'ennemi tombé `i` comme un ennemi préparé de son type entre dans une salle : remis en réserve, éteint
        // avec sa zone (`ControleDeLEnnemi.Reserver`), il entre à sa place, tourné vers le héros, se pose frais et sort de la
        // neige, sans que rien soit fabriqué ni détruit. La scène de la mesure garde ainsi ses seuls ennemis posés, autant
        // qu'une salle en prépare. Un ennemi rentré sans squelette ne prouve rien.
        static ControleDeLEnnemi Remplacer(int i)
        {
            var ennemi = ennemisPoses[i];
            var place = PlaceDe(i);
            ennemisEclates.Remove(ennemi);
            ennemi.Reserver();
            ennemi.Entrer(place, Horizontal(heros.transform.position) - place);
            var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
            if (gestes == null || !gestes.MeneUnSquelette) throw new InvalidOperationException(ennemi.name + ", rentré de la réserve, ne mène pas de squelette : la mesure ne prouve rien");
            ennemi.SortirDeLaNeige();
            return ennemi;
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
                    if (acceptee)
                    {
                        aVenir.actions++;
                        aVenir.action = action;
                    }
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
            {
                var vivants = heros.ChiffresFabriques.Chiffres.Vivants;
                int montres = 0;
                for (int i = 0; i < vivants.Count; i++)
                    if (vivants[i].Montre) montres++;
                chiffresMontresAuPlus = Math.Max(chiffresMontresAuPlus, montres);
            }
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
            requete = new UniversalRenderPipeline.SingleCameraRequest { destination = cible };
            durees.Capacity = Math.Max(durees.Capacity, CAPACITE_DU_RELEVE);
            images.Capacity = Math.Max(images.Capacity, CAPACITE_DU_RELEVE);
            lectures.Capacity = Math.Max(lectures.Capacity, CAPACITE_DU_RELEVE);
            ObserverLeDepart();
            OuvrirLeProfileur();
            debutDeLaChauffe = Time.realtimeSinceStartupAsDouble;
            Debug.Log("CADENCE : " + ennemisPoses.Count + " ennemis posés sur leurs corps à squelette (" + string.Join(", ", ennemisPoses.Select(e => e.reglages.type)) + ") et le héros sur son squelette, la chauffe commence");
        }

        static void CompterUnRendu(ScriptableRenderContext contexte, Camera rendue)
        {
            if (rendue == camera) rendus++;
        }

        // Une image : pendant le relevé, l'image qui vient de finir est relevée (sa durée, ce qui a changé depuis le pas
        // d'avant, ce que ce pas a fait, la lecture du profileur) ; puis les ennemis et le héros jouent sur l'horloge audio
        // et la caméra est rendue, ce pas et ce rendu chronométrés pour l'image qui commence. Rien n'est alloué, hors des
        // remplacements d'ennemis et des corps posés.
        static void Image()
        {
            double maintenant = Time.realtimeSinceStartupAsDouble;
            double instant = AudioSettings.dspTime;
            bool releve = debutDeLaMesure >= 0;
            if (releve)
            {
                var image = aVenir;
                image.duree = maintenant - derniereImage;
                Observer(ref image);
                images.Add(image);
                lectures.Add(LireLeProfileur());
                durees.Add(image.duree);
                derniereImage = maintenant;
                if (maintenant - debutDeLaMesure >= DUREE_S)
                {
                    Conclure(maintenant - debutDeLaMesure, instant - horlogeAuDebut);
                    return;
                }
            }
            else
            {
                var chauffe = aVenir;
                Observer(ref chauffe);
            }
            aVenir = default;

            long debutDuPas = System.Diagnostics.Stopwatch.GetTimestamp();
            LesEnnemisJouent(Time.deltaTime, releve);
            LeHerosJoue(releve);
            long finDuPas = System.Diagnostics.Stopwatch.GetTimestamp();
            if (rendueParLaMesure) RenderPipeline.SubmitRenderRequest(camera, requete);
            long finDuRendu = System.Diagnostics.Stopwatch.GetTimestamp();
            aVenir.mesure = Millisecondes(finDuPas - debutDuPas);
            aVenir.renduParLaMesure = rendueParLaMesure ? Millisecondes(finDuRendu - finDuPas) : 0;
            if (releve) return;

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
        }

        static double Millisecondes(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        static void Conclure(double duree, double avanceeDeLHorloge)
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(SessionState.GetString(Affichage, REGLAGES_LIVRES));
            var jugement = Juger(durees, reglages.imagesParSecondeAuMoins, reglages.partDesImagesTenues);
            int decalage = DecalageDuProfileur(out double ecartA0, out double ecartA1);
            CalerLeProfileur(decalage);
            var longues = JugerLesImagesLongues(images, reglages.imagesParSecondeAuMoins);
            jugement.fautes.AddRange(longues.fautes);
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
                LigneDesEnnemisFabriques(ennemisPoses.Select(e => e.reglages.type), dossiersDesTypes, salleDuDecor),
                "corps des ennemis : " + string.Join(", ", corpsDesTypes),
                "décor : " + decorsPoses + " décors, " + feuxPoses + " feux et " + muretsPoses + " murets posés, ceux de la salle « " + salleDuDecor + " », la plus chargée",
                "neige : " + floconsAuDebut + " flocons vivants au début, " + floconsALaFin + " à la fin",
                "gestes du héros : " + joues.Count + " gestes distincts joués (" + string.Join(", ", joues) + "), " + pressionsAcceptees + " pressions acceptées sur " + pressionsTentees + " tentées, une par temps du morceau",
                "gestes des ennemis : " + jouesParLesEnnemis.Count + " gestes distincts joués (" + string.Join(", ", jouesParLesEnnemis) + "), " + ennemisReposes + " ennemis tombés rentrés par la réserve et sortis de la neige, en " + vaguesEntrees + " vagues de " + tailleDeLaVague + " (la plus grande vague de la run), " + ennemisRamenes + " ramenés à leur place après une glissade",
                "éclats : " + eclatsEmis + " éclats émis, " + eclatsVivantsAuPlus + " vivants ensemble au plus (sur " + heros.Eclats.Capacite + " de réserve), " + eclatements + " ennemis éclatés",
                "chiffres des dégâts : " + chiffresEcrits + " chiffres écrits par les coups du héros, " + chiffresMontresAuPlus + " montrés ensemble au plus, affichés de force sans toucher au jugement",
                "durée : " + Secondes(duree) + " de mesure, après " + Secondes(CHAUFFE_S) + " de chauffe, sans synchronisation verticale ni plafond, en " + Capture.LARGEUR + " × " + Capture.HAUTEUR,
                "images : " + jugement.images + ", soit " + (jugement.images / Math.Max(duree, 1e-9)).ToString("0.#", CultureInfo.InvariantCulture) + " images par seconde en moyenne ; la plus longue a duré "
                    + (plusLongue * 1000).ToString("0.#", CultureInfo.InvariantCulture) + " ms",
                "part tenue : " + Pour100(jugement.part) + " des images durent au plus 1/" + reglages.imagesParSecondeAuMoins + " s (" + jugement.tenues + " sur " + jugement.images + ")",
                "seuil : " + reglages.imagesParSecondeAuMoins + " images par seconde, tenu par " + Pour100(reglages.partDesImagesTenues) + " des images",
                LigneDesImagesLongues(images, longues, reglages.imagesParSecondeAuMoins),
                "durée par cause : " + string.Join(", ", DureesParCause(images).Select(c => c.cause + " " + c.images + " images, " + Ms(c.moyenneMs) + " en moyenne, " + Ms(c.plusLongueMs) + " au plus")),
                LigneDesPlusLongues(images),
                LigneDuProfileur(decalage, ecartA0, ecartA1),
                "horloge audio : avancée de " + Secondes(avanceeDeLHorloge),
                "caméra du jeu : " + (rendueParLaMesure ? "rendue par la mesure à chaque image (le moteur ne la rend pas sans écran)" : "rendue par le moteur à chaque image"),
                "verdict : " + (jugement.Tenu ? "tenu" : "non tenu, " + string.Join(" ; ", jugement.fautes)),
            };
            Ecrire(lignes);
            Terminer(jugement.Tenu ? 0 : 1);
        }

        // Le nombre d'images plus longues que le seuil, et leurs causes : pour chacune, dans combien d'images longues et dans
        // combien de toutes les images du relevé elle apparaît.
        static string LigneDesImagesLongues(IReadOnlyList<ImageMesuree> toutes, ImagesLongues longues, int imagesParSecondeAuMoins)
        {
            string debut = "images longues : ";
            if (longues.longues.Count == 0) return debut + "aucune au-delà de 1/" + imagesParSecondeAuMoins + " s, sur " + toutes.Count;
            return debut + longues.longues.Count + " sur " + toutes.Count + " au-delà de 1/" + imagesParSecondeAuMoins + " s ; leurs causes, dans les images longues puis dans toutes : "
                + string.Join(", ", CompterLesCauses(toutes, longues).Select(c => c.cause + " " + c.longues + "/" + c.toutes));
        }

        // Les dix images les plus longues du relevé, qu'elles passent le seuil ou non : leur durée, leur rang, le temps de la
        // boucle du jeu et hors d'elle, ses sous-systèmes les plus lourds, le temps des scripts du jeu, du pas de la mesure,
        // du rendu, de l'éditeur et du ramassage, la mémoire allouée, et leurs causes.
        static string LigneDesPlusLongues(IReadOnlyList<ImageMesuree> toutes)
        {
            if (toutes.Count == 0) return "les plus longues : aucune image relevée";
            var dix = Enumerable.Range(0, toutes.Count).OrderByDescending(r => toutes[r].duree).Take(IMAGES_LONGUES_DITES)
                .Select(r => new ImageLongue { rang = r, image = toutes[r], causes = CausesDe(toutes[r]) });
            return "les dix plus longues : " + string.Join(" ; ", dix.Select(l =>
            {
                var i = l.image;
                var lourds = SystemesLesPlusLourds(l.rang, SYSTEMES_DITS);
                double horsDeLaBoucle = i.filPrincipal >= 0 && i.boucleDuJeu >= 0 ? Math.Max(0, i.filPrincipal - i.boucleDuJeu) : -1;
                return Ms(i.duree * 1000) + " à l'image " + l.rang + " (boucle du jeu " + MsOuNon(i.boucleDuJeu) + ", hors d'elle " + MsOuNon(horsDeLaBoucle)
                    + " ; plus lourds : " + (lourds.Count > 0 ? string.Join(", ", lourds.Select(s => s.nom + " " + Ms(s.ms))) : "non relevés")
                    + " ; scripts du jeu " + MsOuNon(i.scripts) + ", pas de la mesure " + Ms(i.mesure)
                    + ", rendu du moteur " + MsOuNon(i.rendu) + ", rendu demandé par la mesure " + Ms(i.renduParLaMesure) + ", éditeur " + MsOuNon(i.editeur)
                    + ", ramassage " + MsOuNon(i.ramassage) + ", " + (i.octets >= 0 ? (i.octets / 1024.0).ToString("0.#", CultureInfo.InvariantCulture) + " Ko alloués" : "allocation non relevée")
                    + ") : " + string.Join(", ", l.causes);
            }));
        }

        // Ce que le profileur a relevé : les marqueurs qui ont rendu des valeurs, ceux qui n'ont rien rendu, et le décalage
        // choisi entre ses lectures et les images, avec l'écart moyen au temps du fil principal à 0 et à 1 image.
        static string LigneDuProfileur(int decalage, double ecartA0, double ecartA1)
        {
            var releves = new List<string>();
            var muets = new List<string>();
            for (int i = 0; i < MARQUEURS.Length; i++) (marqueursNonNuls[i] ? releves : muets).Add(MARQUEURS[i].nom);
            return "profileur : relevés " + (releves.Count > 0 ? string.Join(", ", releves) : "aucun") + " ; non relevés " + (muets.Count > 0 ? string.Join(", ", muets) : "aucun")
                + " ; " + nomsDesSystemes.Length + " sous-systèmes de la boucle du jeu suivis"
                + " ; lectures calées à " + decalage + " image(s) de décalage (écart moyen au fil principal : " + MsOuNon(ecartA0) + " à 0, " + MsOuNon(ecartA1) + " à 1)";
        }

        // Le nombre d'images, les plus longues, que le relevé détaille.
        const int IMAGES_LONGUES_DITES = 10;

        static string Ms(double ms) => ms.ToString("0.##", CultureInfo.InvariantCulture) + " ms";
        static string MsOuNon(double ms) => ms >= 0 ? Ms(ms) : "non relevé";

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
