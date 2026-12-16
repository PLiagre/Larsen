using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Relie automatiquement au lancement du jeu les assets enregistrés dans `CatalogueDesAssetsStudio`
    // (modèle 3D du héros, modèles d'ennemis par type, le boss sous son nom au catalogue, banques de sons de combat,
    // modèles des objets du butin). Un héros que mène un squelette (`GestesDuHeros.MeneUnSquelette`) garde son corps : le
    // modèle du héros ne l'habille pas, et ses gestes et ses impacts sonnent comme avant. De même, un ennemi que mène un
    // squelette (`GestesDeLEnnemi.MeneUnSquelette`) garde son corps : le modèle de son type ne l'habille pas.
    //   - Si le catalogue est absent ou vide, rien n'est créé en scène et le jeu garde ses formes simples.
    //   - Les modèles 3D posés en enfant (`ModeleStudio`) n'ont aucun collider : toute collision et portée
    //     restent portées par le `CharacterController` d'origine.
    //   - Les rendus du héros et des ennemis gardent leur éclair blanc au coup reçu (`GetComponentsInChildren<Renderer>`).
    //   - Sur les ennemis, les formes simples d'origine (`Silhouette …`) sont désactivées afin que `Montrer(true)`
    //     ne les rallume jamais par-dessus le modèle importé.
    //   - Le butin : à chaque image, chaque forme du seuil (`ButinDuSeuil`) et de l'étal (`MarchandDeLaHalte`) qui montre
    //     un objet est suivie. Quand l'objet montré change (posé, échangé, acheté, repris, ou la forme réemployée par une
    //     autre place), la forme prend le modèle rangé sous `objet:<nom>`, ou à défaut `arme:<nom>` (`HabillerObjet`), ou
    //     redevient la forme simple s'il n'en a pas. La forme garde sa place, sa teinte et sa visibilité : la cacher cache
    //     tout ce qu'elle porte. Les tailles viennent des réglages du butin et de ceux du décor (`ReglagesDuDecor`).
    //   - Le son de l'interface : choisir ou valider une ligne de la pause, relancer depuis l'écran de mort ou de fin fait
    //     sonner `sfx:ui_clic` s'il est au catalogue, à l'image où le compteur de l'écran monte ; sans lui, l'interface
    //     reste muette. Les écrans ne changent pas.
    //   - Le son des coups : chaque impact que le héros rend (`ControleDuHeros.UnImpactEstRendu` : l'attaque, la spéciale et
    //     l'ultime qui touchent, le coup bloqué, renvoyé ou reçu) fait partir une variation du son de sa ligne, une fois, à
    //     l'image du coup ; chaque coup de l'attaque et la spéciale qui partent (`ControleDuHeros.UnCoupPart`) font partir
    //     le sifflement de leur lame, à l'image où ils partent, qu'ils touchent ou non. Le son d'une ligne est sa banque à sa
    //     hauteur, ou, tant qu'elle n'a aucun clip, son repli à la hauteur du repli (`SonQuiJoue`), au volume de la ligne,
    //     sous les plafonds des réglages du héros (`ReglagesDuHeros.SonBorne`) ; un sifflement ne joue pas son repli quand
    //     les sifflements d'emprunt sont muets. Une ligne dont ni la banque ni le repli n'ont de clip reste muette, et se dit
    //     une fois au journal (`PhraseDuSonMuet`), en simple message. Le dash, la parade et l'ultime pressés, et le geste
    //     sur le temps, sonnent à leur pression, à pleine échelle. Le temps ne change le son d'aucun coup.
    //   - Le son de l'ennemi : un coup du héros qui touche un ennemi encore debout (`ControleDuHeros.UneCibleEstTouchee`)
    //     fait partir le son de l'ennemi touché, une fois par coup quel que soit le nombre d'ennemis touchés ; un ennemi
    //     abattu fait partir celui de l'ennemi qui tombe, à l'image du coup (`UneCibleEstAbattue`), ou, pour un type qui
    //     éclate en tombant, à l'image de son éclatement (`UnEnnemiEclate`), une fois par image du héros
    //     (`ControleDuHeros.Images`). Ni le mannequin ni le boss ne les font partir. Leurs lignes sont celles des réglages du
    //     héros, jouées comme les autres, repli compris.
    //   - Chaque son part d'une source libre de la réserve de sa famille, ajoutée au besoin : régler la hauteur d'un son ne
    //     change pas celle d'un son déjà en cours. Les sons des coups (les impacts, le dash, la parade, l'ultime, le geste
    //     sur le temps) partent de la réserve des coups, sur l'enfant `NOM_SONS_DES_COUPS` ; le clic part de celle de
    //     l'interface, sur l'enfant `NOM_SONS_DE_L_INTERFACE`. Chaque source y est rangée dans sa famille
    //     (`SourceDuMixage`) et en prend le niveau, que le volume d'un son multiplie. Chaque son parti est retenu
    //     (`SonsPartis`) : la banque qui a joué, celle de sa ligne, sa famille, son volume, sa hauteur.
    public sealed class HabilleurStudio : MonoBehaviour
    {
        public const string SON_IMPACT = "impact";
        public const string SON_PARADE = "parade";
        public const string SON_DASH = "dash";
        public const string SON_GESTE_JUSTE = "geste_juste";
        public const string SON_ULTIME = "ultime";
        public const string SON_COUP_RECU = "coup_recu";
        public const string SON_DE_L_INTERFACE = "ui_clic";
        public const string SON_LAME = "lame";
        public const string SON_IMPACT_LOURD = "impact_lourd";
        public const string SON_COUP_DE_DASH = "coup_de_dash";
        public const string SON_ENNEMI_TOUCHE = "ennemi_touche";
        public const string SON_ENNEMI_TOMBE = "ennemi_tombe";
        // Les clés de son que l'habilleur joue.
        public static readonly string[] SONS_JOUES =
        {
            SON_IMPACT, SON_PARADE, SON_DASH, SON_GESTE_JUSTE, SON_ULTIME, SON_COUP_RECU, SON_DE_L_INTERFACE,
            SON_LAME, SON_IMPACT_LOURD, SON_COUP_DE_DASH, SON_ENNEMI_TOUCHE, SON_ENNEMI_TOMBE,
        };
        // Les sons des coups qui partent à la pression d'un geste, à pleine échelle (`SurGesteDuHeros`) : le dash, la
        // parade, l'ultime, et le geste sur le temps.
        public static readonly string[] SONS_DES_GESTES = { SON_DASH, SON_PARADE, SON_ULTIME, SON_GESTE_JUSTE };
        // Les banques des coups : celles des lignes d'impact et des gestes pressés.
        public static readonly string[] BANQUES_DES_COUPS =
        {
            SON_IMPACT, SON_PARADE, SON_DASH, SON_COUP_RECU, SON_ULTIME, SON_GESTE_JUSTE,
            SON_LAME, SON_IMPACT_LOURD, SON_COUP_DE_DASH, SON_ENNEMI_TOUCHE, SON_ENNEMI_TOMBE,
        };
        public const string NOM_MODELE = "ModeleStudio";
        public const string NOM_SOCLE = "Socle de l'objet";
        public const string PREFIXE_OBJET = "objet:";
        public const string PREFIXE_ARME = "arme:";
        public const string CLE_PORTE = "decor:porte-arene";
        public const string CLE_ETAL = "decor:etal-marchand";
        public const string CLE_MANNEQUIN = "decor:mannequin";
        public const string CLE_PILIER = "decor:pilier-ampli";
        // Les clés du décor que le jeu lit : celles que l'habilleur pose, et celles du décor des salles (`FormesDuDecor`).
        public static readonly string[] CLES_DU_DECOR = { CLE_PORTE, CLE_ETAL, CLE_MANNEQUIN, CLE_PILIER, FormesDuDecor.CLE_TERTRE, FormesDuDecor.CLE_FEU, FormesDuDecor.CLE_MURET };
        // La lame que le héros tient comme une pièce à part : posée dans sa main droite quand son corps ne tient rien (`ArmeTenue`).
        public const string CLE_LAME_DU_HEROS = "arme:lame-de-brandr";
        // Les pièces que le jeu pose sur un corps, lues hors du décor.
        public static readonly string[] CLES_DES_PIECES = { CLE_LAME_DU_HEROS };
        public const string PHRASE_SANS_EMPLOI = "STUDIO : clé sans emploi ";
        public const string PHRASE_BANQUE_VIDE = "STUDIO : banque de sons vide, le coup reste muet : ";
        public const string SANS_REPLI = ", sans repli";
        public const string REPLI_VIDE = ", repli vide : ";

        // Les objets enfants qui portent la réserve de chaque famille.
        public const string NOM_SONS_DES_COUPS = "Sons des coups";
        public const string NOM_SONS_DE_L_INTERFACE = "Sons de l'interface";

        // Un son parti : la banque qui a joué, celle que sa ligne nomme (la même, sauf quand le repli a joué), sa famille, son
        // volume, sa hauteur.
        public struct SonParti
        {
            public string cle;
            public string banqueDeLaLigne;
            public FamilleDuSon famille;
            public float volume;
            public float hauteur;
        }
        const string PREFIXE_SILHOUETTE = "Silhouette";
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public CatalogueDesAssetsStudio catalogue;
        [Tooltip("les tailles du socle")]
        public ReglagesDuDecor decor;

        readonly HashSet<int> habilles = new HashSet<int>();
        readonly Dictionary<string, int> indexVariations = new Dictionary<string, int>();
        // L'objet que chaque forme du butin montrait quand elle a été habillée (ou rendue à sa forme simple).
        readonly Dictionary<GameObject, Objet> objetsMontres = new Dictionary<GameObject, Objet>();
        // L'échelle de chaque plateau d'étal quand il a été habillé : un plateau qui change de taille est rhabillé.
        readonly Dictionary<GameObject, Vector3> plateauxHabilles = new Dictionary<GameObject, Vector3>();
        // Les sons partis, par clé.
        readonly Dictionary<string, int> sonsJoues = new Dictionary<string, int>();
        // Le dernier compte vu de chaque écran, pour faire sonner chaque hausse une fois.
        readonly Dictionary<Object, int> comptesDesEcrans = new Dictionary<Object, int>();
        ButinDuSeuil[] seuils;
        MarchandDeLaHalte[] marchands;
        ControleDeLaSalle[] salles;
        Mannequin[] mannequins;
        EcranDuTemps[] pauses;
        EcranDeMort[] morts;
        EcranDeFin[] fins;
        bool sceneCherchee;
        ControleDuHeros herosSuivi;
        // La réserve des sources des sons de chaque famille, et ce qui est parti par elles.
        readonly Dictionary<FamilleDuSon, List<AudioSource>> reserves = new Dictionary<FamilleDuSon, List<AudioSource>>();
        readonly List<SonParti> sonsPartis = new List<SonParti>();
        // Les lignes muettes déjà dites au journal, par leur phrase.
        readonly HashSet<string> banquesDitesVides = new HashSet<string>();

        public IReadOnlyList<SonParti> SonsPartis => sonsPartis;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Initialiser()
        {
            var charge = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            if (charge == null || charge.EstVide) return;

            var hote = new GameObject("HabilleurStudio");
            DontDestroyOnLoad(hote);
            var habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = charge;
            habilleur.decor = Resources.Load<ReglagesDuDecor>(ReglagesDuDecor.NOM_RESSOURCE);
            if (habilleur.decor == null) Debug.LogError("STUDIO : les réglages du décor manquent dans Resources (" + ReglagesDuDecor.NOM_RESSOURCE + ")");
            habilleur.AppliquerDansLaScene();
            habilleur.SignalerLesClesSansEmploi();
        }

        // Dit au journal chaque clé du catalogue que rien ne lit, d'après le fichier d'objets de l'équipement de la scène et
        // les catalogues des ennemis de ses salles et de son boss. Sans l'un ou l'autre, la vérification ne se fait pas, et
        // le journal le dit.
        public void SignalerLesClesSansEmploi()
        {
            var equipement = Object.FindFirstObjectByType<EquipementDuHeros>();
            var butin = equipement != null ? equipement.Butin : null;
            var types = new HashSet<string>();
            foreach (var salle in Object.FindObjectsByType<ControleDeLaSalle>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                types.UnionWith(TypesDEnnemis(salle.catalogue));
            foreach (var boss in Object.FindObjectsByType<ControleDuBoss>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                types.UnionWith(TypesDEnnemis(boss.catalogue));
            if (butin == null || types.Count == 0)
            {
                Debug.LogWarning("STUDIO : les clés sans emploi ne se vérifient pas : " + (butin == null ? "aucun fichier d'objets lu" : "aucun catalogue des ennemis"));
                return;
            }
            var noms = new List<string>();
            foreach (var objet in butin.Objets) noms.Add(objet.Nom);
            SignalerLesClesSansEmploi(catalogue, noms, types);
        }

        // Écrit au journal « STUDIO : clé sans emploi <clé> » pour chaque clé que `ClesSansEmploi` rend, et les rend.
        public static List<string> SignalerLesClesSansEmploi(CatalogueDesAssetsStudio catalogue, IEnumerable<string> nomsDesObjets, IEnumerable<string> typesDEnnemis)
        {
            var sansEmploi = ClesSansEmploi(catalogue, nomsDesObjets, typesDEnnemis);
            foreach (string cle in sansEmploi) Debug.LogWarning(PHRASE_SANS_EMPLOI + cle);
            return sansEmploi;
        }

        // Les types d'ennemis d'un catalogue des ennemis, tous ses boss compris ; aucun sans catalogue.
        public static List<string> TypesDEnnemis(CatalogueDesEnnemis catalogueDesEnnemis)
        {
            var types = new List<string>();
            if (catalogueDesEnnemis == null) return types;
            types.AddRange(catalogueDesEnnemis.Noms());
            foreach (var boss in catalogueDesEnnemis.TousLesBoss())
                if (!string.IsNullOrEmpty(boss.type)) types.Add(boss.type);
            return types;
        }

        // Les clés du catalogue que rien ne lit, telles que le Studio les range (`ennemi:<type>`, `sfx:<clé>`, `objet:<nom>`,
        // `arme:<nom>`, `decor:<nom>`). Une clé est lue quand c'est un type de `typesDEnnemis`, un son que l'habilleur joue
        // (`SONS_JOUES`), un objet ou une arme de `nomsDesObjets`, ou l'une des clés du décor ou des pièces ; la casse ne
        // compte pas. Une fonction pure.
        public static List<string> ClesSansEmploi(CatalogueDesAssetsStudio catalogue, IEnumerable<string> nomsDesObjets, IEnumerable<string> typesDEnnemis)
        {
            var sansEmploi = new List<string>();
            if (catalogue == null) return sansEmploi;
            var comparer = System.StringComparer.OrdinalIgnoreCase;
            var types = new HashSet<string>(typesDEnnemis ?? new string[0], comparer);
            var sons = new HashSet<string>(SONS_JOUES, comparer);
            var lues = new HashSet<string>(CLES_DU_DECOR, comparer);
            lues.UnionWith(CLES_DES_PIECES);
            foreach (string nom in nomsDesObjets ?? new string[0])
            {
                lues.Add(PREFIXE_OBJET + nom);
                lues.Add(PREFIXE_ARME + nom);
            }
            foreach (var entree in catalogue.modelesEnnemis ?? new List<EntreeModeleEnnemi>())
                if (!types.Contains(entree.type ?? "")) sansEmploi.Add("ennemi:" + entree.type);
            foreach (var entree in catalogue.sons ?? new List<EntreeSonStudio>())
                if (!sons.Contains(entree.cle ?? "")) sansEmploi.Add("sfx:" + entree.cle);
            foreach (var entree in catalogue.objets ?? new List<EntreeObjetStudio>())
                if (!lues.Contains(entree.cle ?? "")) sansEmploi.Add(entree.cle);
            return sansEmploi;
        }

        void OnEnable()
        {
            SceneManager.sceneLoaded += SurSceneChargee;
        }

        void OnDisable()
        {
            SceneManager.sceneLoaded -= SurSceneChargee;
            DetacherHeros();
        }

        void SurSceneChargee(Scene scene, LoadSceneMode mode)
        {
            habilles.Clear();
            objetsMontres.Clear();
            plateauxHabilles.Clear();
            comptesDesEcrans.Clear();
            sceneCherchee = false;
            DetacherHeros();
            AppliquerDansLaScene();
        }

        void LateUpdate()
        {
            if (catalogue == null) return;
            if (herosSuivi == null) AppliquerAuHeros();
            AppliquerAuxEnnemis();
            AppliquerAuButin();
            AppliquerAuDecor();
            SuivreLInterface();
        }

        // Fait sonner `ui_clic` une fois par hausse du compteur de chaque écran (la pause, l'écran de mort, l'écran de fin)
        // depuis la dernière fois. Un écran vu pour la première fois prend son compte sans rien jouer ; une baisse ne joue
        // rien.
        public void SuivreLInterface()
        {
            if (catalogue == null) return;
            ChercherLaScene();
            foreach (var pause in pauses)
            {
                if (pause == null) sceneCherchee = false;
                else SuivreLeCompte(pause, pause.Choix);
            }
            foreach (var mort in morts)
            {
                if (mort == null) sceneCherchee = false;
                else SuivreLeCompte(mort, mort.Validations);
            }
            foreach (var fin in fins)
            {
                if (fin == null) sceneCherchee = false;
                else SuivreLeCompte(fin, fin.Validations);
            }
        }

        void SuivreLeCompte(Object ecran, int compte)
        {
            if (comptesDesEcrans.TryGetValue(ecran, out int vu))
            {
                for (int i = vu; i < compte; i++) JouerSon(SON_DE_L_INTERFACE, FamilleDuSon.Interface);
            }
            comptesDesEcrans[ecran] = compte;
        }

        public void AppliquerDansLaScene()
        {
            if (catalogue == null) return;
            AppliquerAuHeros();
            AppliquerAuxEnnemis();
            AppliquerAuButin();
            AppliquerAuDecor();
        }

        // Suit l'objet que montre chaque forme du seuil et de l'étal : une forme dont l'objet a changé depuis la dernière
        // fois est habillée de son modèle, ou rendue à sa forme simple. Une forme cachée ne change pas.
        public void AppliquerAuButin()
        {
            if (catalogue == null || catalogue.objets == null || catalogue.objets.Count == 0) return;
            ChercherLaScene();
            foreach (var seuil in seuils)
            {
                if (seuil == null)
                {
                    sceneCherchee = false;
                    continue;
                }
                if (seuil.reglages == null) continue;
                Suivre(seuil.Forme, seuil.FormeVisible ? seuil.AuSol : null, seuil);
            }
            foreach (var marchand in marchands)
            {
                if (marchand == null)
                {
                    sceneCherchee = false;
                    continue;
                }
                var teintes = marchand.seuil;
                if (teintes == null || teintes.reglages == null) continue;
                var emplacements = marchand.Emplacements;
                for (int i = 0; i < emplacements.Count; i++)
                {
                    string emplacement = emplacements[i];
                    Suivre(marchand.FormeDe(emplacement), marchand.FormeVisible(emplacement) ? marchand.ObjetDe(emplacement) : null, teintes);
                }
            }
        }

        // Retrouve une fois par scène le seuil, l'étal, les salles, le mannequin et les écrans ; un composant détruit fait
        // chercher de nouveau.
        void ChercherLaScene()
        {
            if (sceneCherchee && seuils != null) return;
            seuils = Object.FindObjectsByType<ButinDuSeuil>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            marchands = Object.FindObjectsByType<MarchandDeLaHalte>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            salles = Object.FindObjectsByType<ControleDeLaSalle>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            mannequins = Object.FindObjectsByType<Mannequin>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            pauses = Object.FindObjectsByType<EcranDuTemps>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            morts = Object.FindObjectsByType<EcranDeMort>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            fins = Object.FindObjectsByType<EcranDeFin>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            sceneCherchee = true;
        }

        // Habille le décor de la scène des modèles du catalogue, chacun une fois : les deux portes de chaque salle
        // (`decor:porte-arene`), le mannequin (`decor:mannequin`) et le plateau de l'étal (`decor:etal-marchand`), rhabillé
        // quand il change de taille. Sans modèle pour une clé, sa cible garde sa forme simple. Les tertres, les feux, les
        // pierres dressées et les murets sont posés par le décor des salles (`PoseurDuDecor`).
        public void AppliquerAuDecor()
        {
            if (catalogue == null || catalogue.objets == null || catalogue.objets.Count == 0) return;
            ChercherLaScene();
            var modeleDesPortes = catalogue.ModeleObjet(CLE_PORTE);
            foreach (var salle in salles)
            {
                if (salle == null)
                {
                    sceneCherchee = false;
                    continue;
                }
                if (modeleDesPortes == null) continue;
                foreach (var porte in new[] { salle.porte, salle.secondePorte })
                    if (porte != null && habilles.Add(porte.GetInstanceID())) HabillerPorte(porte, modeleDesPortes);
            }

            var modeleDuMannequin = catalogue.ModeleObjet(CLE_MANNEQUIN);
            foreach (var mannequin in mannequins)
            {
                if (mannequin == null)
                {
                    sceneCherchee = false;
                    continue;
                }
                if (modeleDuMannequin != null && habilles.Add(mannequin.GetInstanceID())) HabillerMannequin(mannequin, modeleDuMannequin);
            }

            var modeleDeLEtal = catalogue.ModeleObjet(CLE_ETAL);
            if (modeleDeLEtal == null) return;
            foreach (var marchand in marchands)
            {
                if (marchand == null || marchand.seuil == null || marchand.seuil.reglages == null) continue;
                var plateau = marchand.Plateau;
                if (plateau == null) continue;
                var echelle = plateau.transform.localScale;
                if (plateauxHabilles.TryGetValue(plateau, out var habillee) && habillee == echelle) continue;
                plateauxHabilles[plateau] = echelle;
                HabillerPlateau(plateau, modeleDeLEtal, marchand.seuil.reglages);
            }
        }

        // Pose le modèle d'une porte dans la boîte de son pan de mur : fermée, il se montre à la place du pan, que la porte
        // garde éteint (`FormeSimpleCachee`) ; ouverte, rien ne se voit. Son corps ne change pas.
        public static GameObject HabillerPorte(Porte porte, GameObject modele)
        {
            if (porte == null || !BoiteDuMaillage(porte.transform, out var taille, out var bas)) return null;
            var pose = Ramener(porte.transform, modele, taille, bas);
            if (pose == null) return null;
            porte.FormeSimpleCachee = true;
            var propre = porte.GetComponent<Renderer>();
            if (propre != null) propre.enabled = false;
            foreach (var rendu in pose.GetComponentsInChildren<Renderer>(true)) rendu.enabled = !porte.Ouverte;
            return pose;
        }

        // Pose le modèle du mannequin dans les bornes de sa forme simple, qui s'éteint ; son corps, son nom et son éclair
        // restent.
        public static GameObject HabillerMannequin(Mannequin mannequin, GameObject modele)
        {
            if (mannequin == null || !BoiteDuMaillage(mannequin.transform, out var taille, out var bas)) return null;
            var pose = Ramener(mannequin.transform, modele, taille, bas);
            if (pose == null) return null;
            var propre = mannequin.GetComponent<Renderer>();
            if (propre != null) propre.enabled = false;
            return pose;
        }

        // Pose le modèle de l'étal dans l'emprise du plateau, posé au bas du plateau, sa hauteur bornée au bas des objets
        // de l'étal (`hauteurDeLObjet` moins la moitié de `tailleDeLObjet`) : il ne cache jamais un objet. Le plateau
        // s'éteint, et le modèle se cache avec lui.
        public static GameObject HabillerPlateau(GameObject plateau, GameObject modele, ReglagesDuButin butin)
        {
            if (plateau == null || butin == null || !BoiteDuMaillage(plateau.transform, out var taille, out var bas)) return null;
            taille.y = butin.hauteurDeLObjet - butin.tailleDeLObjet * MOITIE;
            if (!(taille.y > 0)) return null;
            var pose = Ramener(plateau.transform, modele, taille, bas);
            if (pose == null) return null;
            var propre = plateau.GetComponent<Renderer>();
            if (propre != null) propre.enabled = false;
            return pose;
        }

        // La boîte du maillage de `cible` dans son propre repère, en mètres : sa taille, et le milieu de sa face du bas
        // depuis son pivot. Faux sans maillage.
        public static bool BoiteDuMaillage(Transform cible, out Vector3 taille, out Vector3 bas)
        {
            taille = bas = Vector3.zero;
            var filtre = cible.GetComponent<MeshFilter>();
            if (filtre == null || filtre.sharedMesh == null) return false;
            var bornes = filtre.sharedMesh.bounds;
            var echelle = cible.lossyScale;
            echelle = new Vector3(Mathf.Abs(echelle.x), Mathf.Abs(echelle.y), Mathf.Abs(echelle.z));
            taille = Vector3.Scale(bornes.size, echelle);
            bas = Vector3.Scale(bornes.center, echelle) - Vector3.up * (taille.y * MOITIE);
            return true;
        }

        // Pose `modele` sous `parent` dans une boîte de `taille` mètres, dans le repère du parent, le milieu de sa face du
        // bas à `bas` du pivot. Un support (`ModeleStudio`) annule l'échelle du parent, qui peut ne pas être la même sur
        // ses trois axes : le modèle garde ses proportions, ramené pour tenir dans la boîte et en toucher un côté, posé au
        // bas de la boîte, sans collision. Un ancien support est retiré. Nul, sans rien changer, si le modèle n'a aucun rendu.
        public static GameObject Ramener(Transform parent, GameObject modele, Vector3 taille, Vector3 bas)
        {
            if (parent == null || modele == null) return null;
            var instance = Instantiate(modele);
            RetirerLesCollisions(instance);
            instance.transform.position = Vector3.zero;
            float facteur = float.PositiveInfinity;
            if (Bornes(instance, out var bornes))
            {
                for (int i = 0; i < 3; i++)
                    if (bornes.size[i] > 0) facteur = Mathf.Min(facteur, taille[i] / bornes.size[i]);
            }
            if (float.IsInfinity(facteur) || !(facteur > 0))
            {
                Detruire(instance);
                return null;
            }
            RetirerEnfant(parent, NOM_MODELE);

            var support = new GameObject(NOM_MODELE).transform;
            support.SetParent(parent, false);
            var echelle = parent.lossyScale;
            support.localScale = new Vector3(Inverse(echelle.x), Inverse(echelle.y), Inverse(echelle.z));

            // Racine à l'origine : les bornes, prises dans le repère du support, grandissent autour d'elle.
            var rotation = instance.transform.rotation;
            var echelleDuModele = instance.transform.localScale;
            instance.transform.SetParent(support, false);
            instance.transform.localRotation = rotation;
            instance.transform.localScale = echelleDuModele * facteur;
            var centre = bornes.center * facteur;
            instance.transform.localPosition = bas - new Vector3(centre.x, centre.y - bornes.extents.y * facteur, centre.z);
            return support.gameObject;
        }

        // Le nom de l'objet qui resserre ou allonge un modèle le long de sa boîte, sous son support.
        public const string NOM_ETIREMENT = "Étirement du modèle";

        // Pose `modele` sous `parent` dans une boîte de `taille` mètres (longueur en x, hauteur, épaisseur en z, dans le
        // repère du parent), le milieu de sa face du bas à `bas` du pivot, comme `Ramener` : un support annule l'échelle du
        // parent, le modèle n'a pas de collision, un ancien support est retiré. Mais seules sa hauteur et son épaisseur
        // gardent leurs proportions entre elles : le modèle touche l'une et tient dans l'autre ; sa longueur prend celle de
        // la boîte, resserrée ou allongée par un objet d'étirement (`NOM_ETIREMENT`) sous le support. Nul, sans rien
        // changer, si le modèle n'a aucun rendu ou une boîte à plat.
        public static GameObject RamenerALaLongueur(Transform parent, GameObject modele, Vector3 taille, Vector3 bas)
        {
            if (parent == null || modele == null) return null;
            var instance = Instantiate(modele);
            RetirerLesCollisions(instance);
            instance.transform.position = Vector3.zero;
            if (!Bornes(instance, out var bornes) || !(bornes.size.x > 0) || !(bornes.size.y > 0) || !(bornes.size.z > 0))
            {
                Detruire(instance);
                return null;
            }
            float facteur = Mathf.Min(taille.y / bornes.size.y, taille.z / bornes.size.z);
            float etirement = taille.x / (bornes.size.x * facteur);
            if (!(facteur > 0) || !(etirement > 0))
            {
                Detruire(instance);
                return null;
            }
            RetirerEnfant(parent, NOM_MODELE);

            var support = new GameObject(NOM_MODELE).transform;
            support.SetParent(parent, false);
            var echelle = parent.lossyScale;
            support.localScale = new Vector3(Inverse(echelle.x), Inverse(echelle.y), Inverse(echelle.z));
            // L'étirement, posé au milieu du bas de la boîte, n'allonge que l'axe de la longueur, dans le repère de la boîte.
            var etire = new GameObject(NOM_ETIREMENT).transform;
            etire.SetParent(support, false);
            etire.localPosition = bas;
            etire.localScale = new Vector3(etirement, 1, 1);

            var rotation = instance.transform.rotation;
            var echelleDuModele = instance.transform.localScale;
            instance.transform.SetParent(etire, false);
            instance.transform.localRotation = rotation;
            instance.transform.localScale = echelleDuModele * facteur;
            var centre = bornes.center * facteur;
            instance.transform.localPosition = -new Vector3(centre.x, centre.y - bornes.extents.y * facteur, centre.z);
            return support.gameObject;
        }

        static float Inverse(float v) => Mathf.Approximately(v, 0) ? 1 : 1 / v;

        // `forme` montre `objet` : si ce n'est plus celui qu'elle montrait, elle prend son modèle, ou sa forme simple.
        void Suivre(GameObject forme, Objet objet, ButinDuSeuil teintes)
        {
            if (forme == null || objet == null) return;
            if (objetsMontres.TryGetValue(forme, out var montre) && ReferenceEquals(montre, objet)) return;
            objetsMontres[forme] = objet;
            var modele = ModeleDeLObjet(catalogue, objet);
            if (modele == null || HabillerObjet(forme, modele, teintes.CouleurDe(objet.Rarete), teintes.reglages, decor) == null)
                DeshabillerObjet(forme);
        }

        // Le modèle d'un objet du butin : celui rangé sous `objet:<nom>`, ou à défaut sous `arme:<nom>` ; nul sans l'un ni
        // l'autre.
        public static GameObject ModeleDeLObjet(CatalogueDesAssetsStudio catalogue, Objet objet)
        {
            if (catalogue == null || objet == null) return null;
            var modele = catalogue.ModeleObjet(PREFIXE_OBJET + objet.Nom);
            return modele != null ? modele : catalogue.ModeleObjet(PREFIXE_ARME + objet.Nom);
        }

        // Habille la forme simple d'un objet du butin (un cube centré à `hauteurDeLObjet`) de son modèle : le rendu du cube
        // s'éteint, sa teinte reste. Le modèle, sous la forme (`ModeleStudio`), garde ses proportions et est ramené pour que
        // sa plus grande dimension, d'après les bornes de ses rendus, vaille `tailleDeLObjet` ; le centre de ses bornes est
        // au centre de la forme. Sous lui, le socle (`Socle de l'objet`) : un pavé plat de `coteDuSocle` de côté et
        // `epaisseurDuSocle` d'épaisseur, son dessus au bas du modèle, de la matière de la forme teinte de `couleur`, sans
        // ombre portée. Ni le modèle ni le socle n'ont de collision. Rend le modèle posé ; nul, sans rien changer, si un
        // argument manque ou si le modèle n'a aucun rendu.
        public static GameObject HabillerObjet(GameObject forme, GameObject modele, Color couleur, ReglagesDuButin butin, ReglagesDuDecor decor)
        {
            if (forme == null || modele == null || butin == null || decor == null) return null;
            var instance = Instantiate(modele);
            RetirerLesCollisions(instance);
            instance.transform.position = Vector3.zero;
            if (!Bornes(instance, out var bornes) || !(PlusGrandCote(bornes.size) > 0))
            {
                Detruire(instance);
                return null;
            }
            RetirerEnfant(forme.transform, NOM_MODELE);
            RetirerEnfant(forme.transform, NOM_SOCLE);

            // Sans parent, l'échelle propre est celle du monde ; la racine à l'origine, les bornes grandissent autour d'elle.
            float facteur = butin.tailleDeLObjet / PlusGrandCote(bornes.size);
            var centre = forme.transform.position;
            instance.name = NOM_MODELE;
            instance.transform.localScale *= facteur;
            instance.transform.position = centre - bornes.center * facteur;
            instance.transform.SetParent(forme.transform, true);

            var socle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            socle.name = NOM_SOCLE;
            RetirerLesCollisions(socle);
            float basDuModele = centre.y - bornes.extents.y * facteur;
            socle.transform.localScale = new Vector3(decor.coteDuSocle, decor.epaisseurDuSocle, decor.coteDuSocle);
            socle.transform.position = new Vector3(centre.x, basDuModele - decor.epaisseurDuSocle * MOITIE, centre.z);
            socle.transform.SetParent(forme.transform, true);

            var renduDuSocle = socle.GetComponent<MeshRenderer>();
            renduDuSocle.shadowCastingMode = ShadowCastingMode.Off;
            var renduDeLaForme = forme.GetComponent<MeshRenderer>();
            if (renduDeLaForme != null)
            {
                if (renduDeLaForme.sharedMaterial != null) renduDuSocle.sharedMaterial = renduDeLaForme.sharedMaterial;
                renduDeLaForme.enabled = false;
            }
            var teinte = new MaterialPropertyBlock();
            teinte.SetColor(COULEUR, couleur);
            renduDuSocle.SetPropertyBlock(teinte);
            return instance;
        }

        // Rend à une forme du butin sa forme simple : le modèle et le socle s'en vont, le rendu du cube revient.
        public static void DeshabillerObjet(GameObject forme)
        {
            if (forme == null) return;
            RetirerEnfant(forme.transform, NOM_MODELE);
            RetirerEnfant(forme.transform, NOM_SOCLE);
            var rendu = forme.GetComponent<MeshRenderer>();
            if (rendu != null) rendu.enabled = true;
        }

        // L'union des bornes des rendus actifs de `racine` ; faux s'il n'en a aucun.
        public static bool Bornes(GameObject racine, out Bounds bornes)
        {
            bornes = default;
            bool trouve = false;
            foreach (var rendu in racine.GetComponentsInChildren<Renderer>())
            {
                if (!rendu.enabled) continue;
                if (!trouve) bornes = rendu.bounds;
                else bornes.Encapsulate(rendu.bounds);
                trouve = true;
            }
            return trouve;
        }

        static float PlusGrandCote(Vector3 taille) => Mathf.Max(taille.x, Mathf.Max(taille.y, taille.z));

        // Retire l'enfant `nom` de `parent`. En jeu, la destruction attend la fin de l'image : l'enfant est d'abord caché et
        // renommé, pour qu'on ne le retrouve plus sous son nom.
        static void RetirerEnfant(Transform parent, string nom)
        {
            var enfant = parent.Find(nom);
            if (enfant == null) return;
            if (Application.isPlaying)
            {
                enfant.name = nom + " (retiré)";
                enfant.gameObject.SetActive(false);
            }
            Detruire(enfant.gameObject);
        }

        // Retire toute collision de `racine` et de ses enfants ; en jeu, elle est éteinte tout de suite.
        static void RetirerLesCollisions(GameObject racine)
        {
            foreach (var collision in racine.GetComponentsInChildren<Collider>(true))
            {
                collision.enabled = false;
                Detruire(collision);
            }
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }

        void AppliquerAuHeros()
        {
            var heros = Object.FindFirstObjectByType<ControleDuHeros>();
            if (heros == null) return;

            // Un héros que mène un squelette porte son corps : le modèle du Studio ne l'habille pas.
            if (catalogue.modeleHeros != null && !heros.Gestes.MeneUnSquelette && habilles.Add(heros.GetInstanceID()))
                HabillerHeros(heros, catalogue.modeleHeros);

            Suivre(heros);
        }

        // Écoute les gestes et les impacts de `heros`, et plus ceux du héros suivi avant lui.
        public void Suivre(ControleDuHeros heros)
        {
            if (herosSuivi == heros) return;
            DetacherHeros();
            if (heros == null) return;
            herosSuivi = heros;
            herosSuivi.UnGesteEstJuge += SurGesteDuHeros;
            herosSuivi.UnImpactEstRendu += SurImpact;
            herosSuivi.UnCoupPart += SurCoupQuiPart;
            herosSuivi.UneCibleEstTouchee += SurCibleTouchee;
            herosSuivi.UneCibleEstAbattue += SurCibleAbattue;
            herosSuivi.UnEnnemiEclate += SurEnnemiEclate;
            automateDuDernierTouche = null;
            imageDeLaDerniereChute = -1;
        }

        void DetacherHeros()
        {
            if (herosSuivi == null) return;
            herosSuivi.UnGesteEstJuge -= SurGesteDuHeros;
            herosSuivi.UnImpactEstRendu -= SurImpact;
            herosSuivi.UnCoupPart -= SurCoupQuiPart;
            herosSuivi.UneCibleEstTouchee -= SurCibleTouchee;
            herosSuivi.UneCibleEstAbattue -= SurCibleAbattue;
            herosSuivi.UnEnnemiEclate -= SurEnnemiEclate;
            herosSuivi = null;
        }

        void AppliquerAuxEnnemis()
        {
            if (catalogue.modelesEnnemis == null || catalogue.modelesEnnemis.Count == 0) return;
            var cibles = Cible.Toutes;
            for (int i = 0; i < cibles.Count; i++)
            {
                if (cibles[i] is CorpsDuBoss boss && boss != null && boss.reglages != null)
                {
                    int idDuBoss = boss.GetInstanceID();
                    if (habilles.Contains(idDuBoss)) continue;
                    var modeleDuBoss = catalogue.ModeleEnnemi(boss.reglages.type);
                    if (modeleDuBoss == null) continue;
                    habilles.Add(idDuBoss);
                    HabillerBoss(boss, modeleDuBoss);
                    continue;
                }
                if (!(cibles[i] is ControleDeLEnnemi ennemi) || ennemi == null || ennemi.reglages == null) continue;
                int id = ennemi.GetInstanceID();
                if (habilles.Contains(id)) continue;
                var gestes = ennemi.GetComponent<GestesDeLEnnemi>();
                if (gestes != null && gestes.MeneUnSquelette) continue;
                var modele = catalogue.ModeleEnnemi(ennemi.reglages.type);
                if (modele == null) continue;
                habilles.Add(id);
                HabillerEnnemi(ennemi, modele);
            }
        }

        void SurGesteDuHeros(GesteDuHeros geste)
        {
            if (geste.Action == ActionDuHeros.Dash) JouerSon(SON_DASH, FamilleDuSon.Coups);
            else if (geste.Action == ActionDuHeros.Parade) JouerSon(SON_PARADE, FamilleDuSon.Coups);
            else if (geste.Action == ActionDuHeros.Ultime) JouerSon(SON_ULTIME, FamilleDuSon.Coups);
            if (geste.SurLeTemps) JouerSon(SON_GESTE_JUSTE, FamilleDuSon.Coups);
        }

        // Un coup vient de rendre son impact : le son de sa ligne (sa banque, ou son repli) part dans les coups, à son volume et
        // à sa hauteur, sous leurs plafonds.
        void SurImpact(CoupRendu coup, ImpactDUnCoup ligne) => Jouer(Borne(ligne.Son), FamilleDuSon.Coups, true);

        // Un coup de l'attaque ou la spéciale vient de partir : son sifflement part dans les coups, sous ses plafonds, sans
        // repli quand les sifflements d'emprunt sont muets.
        void SurCoupQuiPart(ActionDuHeros action, LigneDeSon sifflement)
        {
            var reglages = herosSuivi != null ? herosSuivi.reglages : null;
            Jouer(Borne(reglages != null ? reglages.SifflementQuiJoue(sifflement) : sifflement), FamilleDuSon.Coups, true);
        }

        // Le coup (l'automate et son numéro d'attaque) qui a déjà fait partir le son d'un ennemi touché, et l'image du héros
        // où le son d'un ennemi qui tombe est parti : chacun ne part qu'une fois par coup, ou par image.
        Heros automateDuDernierTouche;
        int numeroDuDernierTouche;
        int imageDeLaDerniereChute = -1;

        // Un coup du héros vient de toucher `cible` : un ennemi encore debout fait partir le son de l'ennemi touché, une fois
        // par coup quel que soit le nombre d'ennemis touchés. Ni le mannequin ni le boss ne le font partir.
        void SurCibleTouchee(Cible cible)
        {
            if (!(cible is ControleDeLEnnemi ennemi) || ennemi == null || !ennemi.Touchable || herosSuivi == null || herosSuivi.reglages == null) return;
            var automate = herosSuivi.Automate;
            int numero = automate.NumeroDAttaque;
            if (automateDuDernierTouche == automate && numeroDuDernierTouche == numero) return;
            automateDuDernierTouche = automate;
            numeroDuDernierTouche = numero;
            Jouer(Borne(herosSuivi.reglages.sonDeLEnnemiTouche), FamilleDuSon.Coups, true);
        }

        // `cible` vient d'être abattue : un ennemi d'un type qui n'éclate pas fait partir le son de sa chute à cette image ;
        // un type qui éclate attend son éclatement (`SurEnnemiEclate`). Ni le mannequin ni le boss ne le font partir.
        void SurCibleAbattue(Cible cible)
        {
            if (!(cible is ControleDeLEnnemi ennemi) || ennemi == null || ennemi.reglages == null) return;
            if (!ennemi.reglages.eclateEnTombant) FaireTomber();
        }

        void SurEnnemiEclate(ControleDeLEnnemi ennemi) => FaireTomber();

        // Le son de l'ennemi qui tombe, une fois par image du héros : les chutes et les éclatements d'une même image n'en
        // font partir qu'un.
        void FaireTomber()
        {
            if (herosSuivi == null || herosSuivi.reglages == null || imageDeLaDerniereChute == herosSuivi.Images) return;
            imageDeLaDerniereChute = herosSuivi.Images;
            Jouer(Borne(herosSuivi.reglages.sonDeLEnnemiTombe), FamilleDuSon.Coups, true);
        }

        // `ligne` sous les plafonds des réglages du héros suivi ; telle quelle sans eux.
        LigneDeSon Borne(LigneDeSon ligne)
        {
            var reglages = herosSuivi != null ? herosSuivi.reglages : null;
            return reglages != null ? reglages.SonBorne(ligne) : ligne;
        }

        // Le nombre de fois où la banque `cle` a fait partir un son ; 0 si jamais.
        public int Joues(string cle) => cle != null && sonsJoues.TryGetValue(cle, out int n) ? n : 0;

        // Ce que `ligne` fait partir avec `catalogue` : sa banque à sa hauteur si elle a un clip ; sinon son repli à la hauteur
        // du repli s'il en a un ; sinon rien (faux). Une fonction pure : le relevé du mixage juge le même son.
        public static bool SonQuiJoue(CatalogueDesAssetsStudio catalogue, LigneDeSon ligne, out string banque, out float hauteur)
        {
            banque = null;
            hauteur = 0;
            if (catalogue == null) return false;
            if (AUnClip(catalogue, ligne.banque))
            {
                banque = ligne.banque;
                hauteur = ligne.hauteur;
                return true;
            }
            if (!ligne.ARepli || !AUnClip(catalogue, ligne.repli)) return false;
            banque = ligne.repli;
            hauteur = ligne.hauteurDuRepli;
            return true;
        }

        // Vrai si la banque `cle` de `catalogue` a au moins un clip.
        static bool AUnClip(CatalogueDesAssetsStudio catalogue, string cle)
        {
            if (string.IsNullOrEmpty(cle)) return false;
            foreach (var clip in catalogue.ClipsSon(cle))
                if (clip != null) return true;
            return false;
        }

        // Ce que le journal dit d'une ligne muette : sa banque, et son repli vide ou son absence.
        public static string PhraseDuSonMuet(LigneDeSon ligne) =>
            PHRASE_BANQUE_VIDE + ligne.banque + (ligne.ARepli ? REPLI_VIDE + ligne.repli : SANS_REPLI);

        void JouerSon(string cle, FamilleDuSon famille) => Jouer(new LigneDeSon { banque = cle, volume = 1, hauteur = 1 }, famille, false);

        // Fait partir la variation suivante de la banque que `ligne` fait jouer (`SonQuiJoue`), au volume de la ligne et à la
        // hauteur de la banque qui joue, par une source libre de la réserve de `famille`. Une ligne non réglée, ou dont ni la
        // banque ni le repli n'ont de clip, ne joue rien ; avec `direLeVide`, elle se dit une fois au journal.
        void Jouer(LigneDeSon ligne, FamilleDuSon famille, bool direLeVide)
        {
            if (catalogue == null || !ligne.EstReglee) return;
            if (!SonQuiJoue(catalogue, ligne, out string cle, out float hauteur))
            {
                string phrase = PhraseDuSonMuet(ligne);
                if (direLeVide && banquesDitesVides.Add(phrase)) Debug.Log(phrase);
                return;
            }
            indexVariations.TryGetValue(cle, out int curseur);
            var clip = ChoisirClip(catalogue.ClipsSon(cle), ref curseur);
            indexVariations[cle] = curseur;
            var source = SourceLibre(famille);
            source.pitch = hauteur;
            sonsJoues[cle] = Joues(cle) + 1;
            sonsPartis.Add(new SonParti { cle = cle, banqueDeLaLigne = ligne.banque, famille = famille, volume = ligne.volume, hauteur = hauteur });
            source.PlayOneShot(clip, ligne.volume);
        }

        // Une source de la réserve de `famille` qui ne joue rien ; une de plus, rangée dans la famille sur l'enfant qui
        // porte sa réserve, quand toutes jouent.
        AudioSource SourceLibre(FamilleDuSon famille)
        {
            if (!reserves.TryGetValue(famille, out var reserve)) reserves[famille] = reserve = new List<AudioSource>();
            foreach (var source in reserve)
                if (source != null && !source.isPlaying) return source;
            var nouvelle = SourceDuMixage.Ajouter(PorteurDeLaReserve(famille), famille);
            nouvelle.spatialBlend = 0;
            reserve.Add(nouvelle);
            return nouvelle;
        }

        // L'enfant qui porte la réserve de `famille`, fabriqué la première fois.
        GameObject PorteurDeLaReserve(FamilleDuSon famille)
        {
            string nom = famille == FamilleDuSon.Interface ? NOM_SONS_DE_L_INTERFACE : NOM_SONS_DES_COUPS;
            var enfant = transform.Find(nom);
            if (enfant != null) return enfant.gameObject;
            var porteur = new GameObject(nom);
            porteur.transform.SetParent(transform, false);
            return porteur;
        }

        // Remplace le rendu de la capsule d'attente du héros par le modèle importé, pieds au bas du CharacterController
        // et sans collider, en préservant l'éclat d'impact et l'éclair blanc au coup reçu.
        public static GameObject HabillerHeros(ControleDuHeros heros, GameObject modele)
        {
            if (heros == null || modele == null) return null;
            var renduCapsule = heros.GetComponent<MeshRenderer>();
            if (renduCapsule != null && renduCapsule != heros.eclat)
                renduCapsule.enabled = false;

            float hauteur = heros.Corps != null ? heros.Corps.height : 0;
            return PoserModele(heros.transform, modele, -hauteur * MOITIE);
        }

        // Remplace la silhouette primitive d'un ennemi par le modèle importé, en désactivant les enfants `Silhouette …`
        // pour éviter qu'une remise en vue (`Montrer(true)`) ne les superpose au modèle.
        public static GameObject HabillerEnnemi(ControleDeLEnnemi ennemi, GameObject modele)
        {
            if (ennemi == null || modele == null) return null;
            var renduPropre = ennemi.GetComponent<MeshRenderer>();
            if (renduPropre != null) renduPropre.enabled = false;

            for (int i = 0; i < ennemi.transform.childCount; i++)
            {
                var enfant = ennemi.transform.GetChild(i);
                if (enfant.name.StartsWith(PREFIXE_SILHOUETTE))
                    enfant.gameObject.SetActive(false);
            }

            float hauteur = ennemi.CorpsDeLEnnemi != null ? ennemi.CorpsDeLEnnemi.height : 0;
            var instance = PoserModele(ennemi.transform, modele, -hauteur * MOITIE);
            if (instance != null && !ennemi.Touchable)
            {
                foreach (var rendu in instance.GetComponentsInChildren<Renderer>(true))
                    rendu.enabled = false;
            }
            return instance;
        }

        // Remplace la silhouette primitive du boss par le modèle importé sous son nom au catalogue (« boss »), comme pour un
        // ennemi : ses parties `Silhouette …` s'éteignent, le modèle a les pieds au bas du corps, et un boss caché (tombé)
        // garde son modèle caché.
        public static GameObject HabillerBoss(CorpsDuBoss boss, GameObject modele)
        {
            if (boss == null || modele == null) return null;
            for (int i = 0; i < boss.transform.childCount; i++)
            {
                var enfant = boss.transform.GetChild(i);
                if (enfant.name.StartsWith(PREFIXE_SILHOUETTE))
                    enfant.gameObject.SetActive(false);
            }

            float hauteur = boss.CorpsDuControleur != null ? boss.CorpsDuControleur.height : 0;
            var instance = PoserModele(boss.transform, modele, -hauteur * MOITIE);
            if (instance != null && !boss.Touchable)
            {
                foreach (var rendu in instance.GetComponentsInChildren<Renderer>(true))
                    rendu.enabled = false;
            }
            return instance;
        }

        // Choisit la variation suivante dans `clips` en ignorant les entrées nulles.
        public static AudioClip ChoisirClip(AudioClip[] clips, ref int curseur)
        {
            if (clips == null || clips.Length == 0) return null;
            for (int essai = 0; essai < clips.Length; essai++)
            {
                int i = (curseur + essai) % clips.Length;
                if (i < 0) i += clips.Length;
                if (clips[i] != null)
                {
                    curseur = (i + 1) % clips.Length;
                    return clips[i];
                }
            }
            return null;
        }

        static GameObject PoserModele(Transform parent, GameObject modele, float decalageY)
        {
            var existant = parent.Find(NOM_MODELE);
            if (existant != null)
            {
                if (Application.isPlaying) Destroy(existant.gameObject);
                else DestroyImmediate(existant.gameObject);
            }

            var instance = Instantiate(modele, parent, false);
            instance.name = NOM_MODELE;
            instance.transform.localPosition = new Vector3(0, decalageY, 0);
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;

            foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
            {
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }
            return instance;
        }
    }
}
