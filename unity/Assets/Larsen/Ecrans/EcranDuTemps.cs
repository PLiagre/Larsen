using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les huit lignes de la pause, de haut en bas.
    public enum LigneDeLEcran { Reprendre, Tolerance, RetardDuSon, BattementAuSol, ChiffresDesDegats, CommandesEtRegles, Repertoire, Quitter }

    // La pause : reprendre, régler la tolérance du geste, régler ou mesurer le retard du son, cacher ou afficher le
    // battement au sol, cacher ou afficher les chiffres des dégâts, relire les commandes et les règles, relire le
    // répertoire, quitter le jeu. Sur une toile posée
    // par-dessus toutes les autres et fabriquée par script, à la première demande.
    //   - Elle s'ouvre et se ferme par ses entrées (`EntreesDuTemps`). Ouverte, elle coupe les entrées du héros, qui
    //     s'arrête, et suspend le combat autour de lui (`SuspendreLeCombat`) : aucun ennemi ne marche ni ne frappe. Elle
    //     ne touche ni à la musique, ni à `Time.timeScale`, ni à l'anneau : le morceau continue, et l'anneau bat si le
    //     battement au sol est affiché. Elle
    //     s'ouvre sur « Reprendre ». Elle passe avant le héros à chaque image : la pression qui la ferme est lue alors
    //     que les entrées du héros sont encore coupées, et ne le fait ni dasher ni frapper.
    //   - Le premier lancement (`OuvrirAuLancement`) : quand les préférences de l'horloge n'ont pas lu de fichier (aucun,
    //     ou abîmé), la pause s'ouvre sur « Retard du son », la même pause, sans texte de plus. La reprendre, mesure faite
    //     ou non, enregistre les valeurs en cours : le fichier existe, et le lancement suivant ne s'ouvre plus sur elle.
    //     Quitter le jeu, ou une pause détruite avec la scène, n'enregistre rien. Seul le jeu construit l'appelle à son
    //     démarrage : l'éditeur, la capture et les tests partagent le fichier du joueur de la machine, et n'en
    //     dépendent pas.
    //   - Sous le titre, une phrase dit que le combat est suspendu, ce que vaut le combo de `combo`, qui ne bouge pas
    //     tant qu'elle est ouverte, et ce qu'il risque à la reprise : dans combien de temps il commence à retomber, ou de
    //     combien il retombe par temps s'il retombe déjà ; à combo nul, le nombre seul. Sans combo relié, la phrase ne dit
    //     pas de nombre, et un avertissement le déclare une fois.
    //   - Sous cette phrase, un texte dit chaque emplacement du butin et ce que le héros y porte (« arme : lance a bobine »,
    //     « armure : rien »), une rangée par emplacement, sur les rangées que les réglages du butin lui réservent : la
    //     hauteur du panneau ne dépend pas de ce qu'il dit. Il se refait à chaque ouverture. Sans équipement ni réglages du
    //     butin reliés, il n'y a ni texte ni rangées.
    //   - Sous les emplacements, une rangée dit les contraintes de `run` (`ControleDeLaRun.Contraintes`) : « Contraintes :
    //     coups lourds, halte seche », leurs noms sans tirets dans l'ordre du fichier de run, celles que le joueur a prises
    //     avant le cercle, puis celles de la run en cours. Une seule rangée, réservée comme celle d'une phrase, refaite à
    //     chaque ouverture. Sans contrainte, son objet est éteint et le panneau ne lui réserve aucune place ; sans `run`
    //     reliée, il n'y a pas de rangée.
    //   - Monter et descendre font le tour des huit lignes. Changer de ligne abandonne la mesure en cours, son
    //     résultat affiché et la confirmation de quitter.
    //   - « Battement au sol » dit son état dans son nom (« Battement au sol : caché », caché au départ), sans phrase
    //     dessous : le joueur découvre le temps en jouant. ◄ le cache, ► l'affiche, comme un réglage, et la flèche de son
    //     bout s'éteint ; valider (ou cliquer sur la ligne) le bascule. Chaque changement s'enregistre, et l'anneau le lit
    //     à l'image suivante. La molette ne le change pas.
    //   - « Chiffres des dégâts » se comporte de même (« Chiffres des dégâts : affichés » au départ, « : cachés »),
    //     sans phrase dessous : ◄ les cache, ► les affiche, valider (ou cliquer sur la ligne) la bascule, la flèche de
    //     son bout s'éteint, chaque changement s'enregistre, et la molette ne le change pas. Le héros lit la préférence
    //     à chaque coup : cachés, aucun chiffre ne se fabrique.
    //   - Valider « Commandes et règles » ouvre sa page à la place du panneau des lignes : le panneau des commandes entier
    //     en icônes dans la colonne de gauche (les rangées de `LegendesDesCommandes`, tirées des liaisons réelles, posées
    //     par `PanneauDesCommandes.Poser` avec les boutons du dernier appareil du joueur), les cinq phrases de règles (la
    //     zone, le hors-temps, la vie, le combo, l'ultime : `PanneauDesCommandes.PhrasesDuPanneau`, que le panneau ne porte
    //     plus) dans celle de droite, et la ligne du retour, tirée des liaisons. Icônes et textes se refont à chaque
    //     ouverture : une liaison changée, un autre appareil s'y lisent. Valider, cliquer, reprendre ou ouvrir la referment
    //     sur sa ligne ; fermer la pause la referme aussi. La colonne de gauche prend la hauteur des icônes sans le
    //     rembourrage du panneau, que la page remplace par ses marges ; chaque texte se réserve ses rangées, et
    //     `FautesDeLaPage` liste ce qui ne tient pas à une taille d'écran donnée, une icône qui sort de sa colonne comprise.
    //   - Valider « Répertoire » ouvre, de même, la page du répertoire, opaque et centrée comme l'autre : son titre, une
    //     rangée par emplacement du butin de `run`, dans l'ordre, avec une case par objet de l'emplacement, centrées. Un
    //     objet connu de `run.Repertoire` a la couleur de sa rareté et son nom dessous ; un objet inconnu, la couleur de
    //     l'inconnu et pas de nom. Puis le compte (« 10 sur 15 »), et la ligne du retour, tirée des liaisons. Elle se
    //     refait à chaque ouverture et se ferme comme l'autre, et une seule page est ouverte à la fois. Sans `run`, sans
    //     butin lu ou sans réglages du butin, elle ne s'ouvre pas, et le journal le dit. Chaque place se réserve sa
    //     largeur et ses rangées de nom, et `FautesDeLaPageDuRepertoire` liste ce qui ne tient pas à une taille d'écran
    //     donnée.
    //   - La tolérance (la demi-fenêtre du jugement) et le retard du son (le décalage du matériel) changent d'un cran
    //     par gauche ou droite sur leur ligne, et par un clic sur leurs ◄ ►, qui choisit aussi leur ligne. La molette
    //     change le retard quand sa ligne est choisie, la tolérance sinon, dont elle choisit la ligne. Toujours dans les
    //     bornes des réglages, et chaque changement s'enregistre. Une flèche arrivée au bout de sa plage s'éteint, et la
    //     phrase de chaque réglage dit sa plage et sa valeur de départ. La tolérance vaut de chaque côté du temps : son
    //     nom dit « N ms avant ou après le temps », et sa plage se lit en ±. La phrase du retard au repos dit dans quel
    //     sens aller selon que le témoin bat avant ou après le son ; le signe vient du calcul de l'échantillon que le
    //     témoin lit (`EchantillonDuTemoin`), jamais d'un signe écrit à la main.
    //   - Valider sur « Reprendre » ferme la pause. Sur « Retard du son », la première validation lance la mesure, sans
    //     appui ; chaque suivante est un appui, lu sur l'horloge audio du morceau à l'image de la pression. Au dernier
    //     appui demandé, le décalage mesuré par le cœur remplace celui du joueur et s'enregistre, et la phrase le dit ;
    //     sauf si les appuis sont trop dispersés : la mesure est refusée, la phrase dit de combien ils s'écartent et
    //     combien il faut au plus, et qu'on peut recommencer ou régler à la main. Régler le retard à la main abandonne la
    //     mesure en cours. Sans morceau qui joue, ou avant son premier échantillon, rien ne se lance. Sur « Quitter le
    //     jeu », la première validation demande de valider encore, la seconde appelle `Quitter`.
    //   - Une mesure ou une confirmation interrompues (pause fermée ou rouverte, ligne changée) ne changent rien.
    //   - Le témoin du temps, un disque sur la ligne du retard, montre le temps à l'image : il bat comme l'anneau, sur
    //     l'horloge audio, retardé du décalage du joueur. Quand le décalage est juste, il bat avec le son entendu : c'est
    //     ce que le réglage à la main cherche, et ce qu'on vérifie après une mesure. Il reste au repos tant qu'une mesure
    //     est en cours : elle mesure ce que le joueur entend, et un repère à l'image, retardé du décalage en cours, ferait
    //     taper sur lui et rendrait ce décalage au lieu de le mesurer. Qui joue sans le son règle à la main.
    //   - Un clic choisit la ligne sous le pointeur et la valide : sur « Retard du son », chaque clic est donc un appui.
    //     Le pointeur qui bouge sur une ligne la choisit, sans la valider ; un pointeur immobile ne choisit rien, et une
    //     mesure en cours ne se perd pas parce qu'il passe sur une autre ligne. Le fond de survol ne s'allume que sur la
    //     ligne choisie : une seule ligne est désignée à la fois. La position se teste sur les rectangles de la toile,
    //     sans EventSystem.
    //   - Le texte est posé sur un panneau opaque, centré, sur un voile qui couvre le reste de l'écran. Chaque phrase se
    //     réserve ses rangées : la hauteur du panneau ne dépend pas de ce qu'elle dit, et rien ne saute quand la mesure
    //     commence. La ligne des touches, en bas, et les touches de la mesure se tirent des liaisons des entrées. La toile
    //     suit la hauteur de l'écran : ses unités valent un pixel à la hauteur de référence, et le panneau garde la même
    //     taille, en unités, à toute taille d'écran.
    // Tous les chiffres et les couleurs viennent des réglages du temps de `horloge`.
    [DefaultExecutionOrder(-1)]
    public sealed class EcranDuTemps : MonoBehaviour
    {
        // Le milieu d'un rectangle, en part de sa taille : là où le panneau s'ancre et pivote.
        static readonly Vector2 MILIEU = new Rect(0, 0, 1, 1).center;

        // Le jeu laissé à la mesure des boîtes : une demi-unité de la toile.
        static readonly float JEU = MILIEU.x;

        // La toile de la pause passe au-dessus de toutes les autres : c'est le plus grand ordre qu'une toile accepte.
        public const int ORDRE_DE_LA_TOILE = short.MaxValue;

        const string TITRE = "Pause";
        public const string TITRE_DE_LA_PAGE = "Commandes et règles";
        public const string PHRASE_DU_COMBAT = "Le combat est suspendu : la Vie, le combo et l'ultime ne bougent pas.";
        const string COMBO_GARDE = " Combo : {0}.";
        const string COMBO_EN_DELAI = " Combo : {0}, qui commence à retomber dans {1} temps.";
        const string COMBO_QUI_RETOMBE = " Combo : {0}, qui retombe de {1} par temps dès la reprise.";
        const string EMPLACEMENT_PORTE = "{0} : {1}";
        const string RETOUR = "Revenir à la pause : ";
        const string CONFIRMER = "Valider encore pour quitter";
        const string MARQUE = "» ";
        const string GAUCHE = "◄";
        const string DROITE = "►";
        const string FORMAT_DU_RETARD = "{0:+0;-0;0} ms";
        public const string TITRE_DU_REPERTOIRE = "Répertoire";
        const string COMPTE_DU_REPERTOIRE = "{0} sur {1}";
        static readonly string[] NOMS = { "Reprendre", "Tolérance du geste", "Retard du son", "Battement au sol", "Chiffres des dégâts", TITRE_DE_LA_PAGE, TITRE_DU_REPERTOIRE, "Quitter le jeu" };
        public const string BATTEMENT_CACHE = "caché";
        public const string BATTEMENT_AFFICHE = "affiché";
        const string NOM_DU_BATTEMENT = "{0} : {1}";
        public const string CHIFFRES_CACHES = "cachés";
        public const string CHIFFRES_AFFICHES = "affichés";
        const string NOM_DES_CHIFFRES = "{0} : {1}";
        const string PHRASE_DE_LA_TOLERANCE =
            "Plus elle est large, plus le geste juste est facile à trouver ; plus elle est étroite, plus il demande de précision.";
        const string NOM_DE_LA_TOLERANCE = "{0:0} ms avant ou après le temps";
        const string PLAGE_DE_LA_TOLERANCE = "De ±{0:0} à ±{1:0} ms ; ±{2:0} ms au départ.";
        const string PHRASE_DU_RETARD =
            "À régler quand le geste juste semble tomber à côté du temps entendu, ou après avoir changé de casque, " +
            "d'enceintes ou d'écran. Valider pour le mesurer en {0} appuis sur le temps entendu, ou le régler à la main " +
            "avec " + GAUCHE + " " + DROITE + " jusqu'à ce que le témoin batte avec le son.";
        const string SENS_DU_RETARD = "Le témoin bat avant le son : aller vers {0}. Après le son : aller vers {1}.";
        const string PLUS = "+";
        const string MOINS = "−";
        const string PLAGE_DU_RETARD = "De " + FORMAT_DU_RETARD + " à {1:+0;-0;0} ms ; {2:+0;-0;0} ms au départ.";
        const string PHRASE_DES_APPUIS = "Appuyer à chaque temps entendu, avec {0} : {1} / {2}";
        const string PHRASE_DU_REFUS =
            "Appuis trop dispersés : {0:0} ms d'écart entre eux, {1:0} ms au plus. Valider pour recommencer, ou régler à " +
            "la main avec " + GAUCHE + " " + DROITE + ".";
        const string PHRASE_DE_LA_REUSSITE =
            "Retard mesuré : " + FORMAT_DU_RETARD + ". Le témoin bat maintenant avec le son entendu ; sinon, retoucher " +
            "avec " + GAUCHE + " " + DROITE + ".";

        public HorlogeDuMorceau horloge;
        public ControleDuHeros heros;
        [Tooltip("le combo du héros, que la pause dit gardé")]
        public ComboDuHeros combo;
        [Tooltip("l'équipement du héros, dont la pause dit chaque emplacement ; sans lui, la pause n'en dit rien")]
        public EquipementDuHeros equipement;
        [Tooltip("les réglages du butin : les rangées que la pause réserve aux emplacements")]
        public ReglagesDuButin reglagesDuButin;
        [Tooltip("la run : la page Répertoire lit son répertoire ; sans elle, la page ne s'ouvre pas")]
        public ControleDeLaRun run;

        // Ce que la seconde validation de « Quitter le jeu » déclenche ; par défaut, fermer le jeu. Un test y met la
        // sienne.
        public Action Quitter = QuitterLeJeu;

        readonly List<long> tapes = new List<long>();
        EntreesDuTemps entrees;
        GameObject toile;
        Image voile;
        Image panneau;
        Text titre;
        Text aide;
        readonly RectTransform[] lignes = new RectTransform[NOMS.Length];
        readonly Image[] fonds = new Image[NOMS.Length];
        readonly Text[] noms = new Text[NOMS.Length];
        readonly Text[] phrases = new Text[NOMS.Length];
        readonly Text[] flechesGauches = new Text[NOMS.Length];
        readonly Text[] flechesDroites = new Text[NOMS.Length];
        Image temoin;
        Sprite disque;
        string texte;
        Text phraseDuCombat;
        Text emplacements;
        Text rangeeDesContraintes;
        bool comboManquantDit;
        Image page;
        Text titreDeLaPage;
        Text retourDeLaPage;
        readonly List<Text> textesDeLaPage = new List<Text>();
        readonly List<PhraseDuPanneau> phrasesDeLaPage = new List<PhraseDuPanneau>();
        // Le panneau des commandes de la page : ses rangées, son conteneur et les icônes posées dedans, refaits à chaque
        // ouverture ; les dessins, lus une fois, durent autant que l'écran.
        readonly List<RangeeDuPanneau> rangeesDeLaPage = new List<RangeeDuPanneau>();
        readonly List<PanneauDesCommandes.IconeALEcran> iconesDeLaPage = new List<PanneauDesCommandes.IconeALEcran>();
        RectTransform conteneurDesIcones;
        DessinDesIcones dessinsDeLaPage;
        Image pageDuRepertoire;
        Text titreDuRepertoire;
        Text compteDuRepertoire;
        Text retourDuRepertoire;
        // Ce que la page du répertoire montre à sa dernière ouverture, dans l'ordre du butin : l'objet, sa case et son nom.
        readonly List<Objet> objetsDuRepertoire = new List<Objet>();
        readonly List<Image> casesDuRepertoire = new List<Image>();
        readonly List<Text> nomsDuRepertoire = new List<Text>();
        // Les objets de chaque rangée de la page du répertoire, un nombre par emplacement du butin ; sert à la mise en page.
        readonly List<int> placesParRangee = new List<int>();
        // La dernière position connue du pointeur : il ne choisit une ligne que quand il bouge.
        Vector2 dernierPointeur;
        bool pointeurConnu;

        public bool Ouvert { get; private set; }
        // La pause a été ouverte par le premier lancement et n'a pas encore été reprise : la reprendre enregistre les
        // préférences.
        public bool OuverteAuLancement { get; private set; }
        // La page « Commandes et règles » est ouverte, à la place du panneau des lignes.
        public bool PageOuverte { get; private set; }
        // La page du répertoire est ouverte, à la place du panneau des lignes ; jamais avec l'autre page.
        public bool PageDuRepertoireOuverte { get; private set; }
        public LigneDeLEcran Ligne { get; private set; }
        // Les choix de ligne et les validations faits depuis le début ; le Studio la suit pour faire sonner l'interface.
        public int Choix { get; private set; }
        public bool CalibrageEnCours { get; private set; }
        // La dernière mesure finie a été refusée, ses appuis trop dispersés ; elle se recommence par une validation.
        public bool CalibrageRefuse { get; private set; }
        // La dernière mesure finie a réglé le décalage : la phrase le dit jusqu'à ce que la ligne change.
        public bool CalibrageReussi { get; private set; }
        // La dispersion des appuis de la dernière mesure finie, en millisecondes ; -1 tant qu'aucune n'a fini.
        public float DispersionMesuree { get; private set; } = -1;
        // « Quitter le jeu » a été validé une fois : la prochaine validation sur cette ligne quitte.
        public bool ConfirmationDeQuitter { get; private set; }
        public int TapesFaites => tapes.Count;
        // La ligne que le pointeur survole ; nulle quand il n'en survole aucune.
        public LigneDeLEcran? LigneSurvolee { get; private set; }
        // Le battement que le témoin montre : 1 pile sur le temps entendu, 0 entre deux temps.
        public float BattementDuTemoin { get; private set; }

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Voile => voile;
        public Image Panneau => panneau;
        public Text Titre => titre;
        public Text Aide => aide;
        // La phrase du combat suspendu, sous le titre.
        public Text PhraseDuCombat => phraseDuCombat;
        // Le texte des emplacements, sous la phrase du combat ; nul sans équipement ni réglages du butin reliés.
        public Text Emplacements => emplacements;
        // La rangée des contraintes, sous les emplacements ; nulle sans `run` reliée, éteinte sans contrainte.
        public Text RangeeDesContraintes => rangeeDesContraintes;
        // Le fond de la page « Commandes et règles » ; nul avant la construction.
        public Image Page => page;
        public Text TitreDeLaPage => titreDeLaPage;
        public Text RetourDeLaPage => retourDeLaPage;
        // Les textes de la page, un par phrase, à sa dernière ouverture ; les commandes n'y sont qu'en icônes.
        public IReadOnlyList<Text> TextesDeLaPage => textesDeLaPage;
        public IReadOnlyList<PhraseDuPanneau> PhrasesDeLaPage => phrasesDeLaPage;
        // Les rangées du panneau des commandes que la page montre, et leurs icônes posées, pointes comprises.
        public IReadOnlyList<RangeeDuPanneau> RangeesDeLaPage => rangeesDeLaPage;
        public IReadOnlyList<PanneauDesCommandes.IconeALEcran> IconesDeLaPage => iconesDeLaPage;
        // Le fond de la page du répertoire ; nul avant la construction.
        public Image PageDuRepertoire => pageDuRepertoire;
        public Text TitreDuRepertoire => titreDuRepertoire;
        // Le compte des objets connus sur ceux du butin : « 10 sur 15 ».
        public Text CompteDuRepertoire => compteDuRepertoire;
        public Text RetourDuRepertoire => retourDuRepertoire;
        // Les objets que la page montre à sa dernière ouverture, dans l'ordre du butin (emplacement par emplacement), connus
        // ou non ; leurs cases et leurs noms vont avec, un de chaque par objet (le nom d'un objet inconnu est vide).
        public IReadOnlyList<Objet> ObjetsDuRepertoire => objetsDuRepertoire;
        public IReadOnlyList<Image> CasesDuRepertoire => casesDuRepertoire;
        public IReadOnlyList<Text> NomsDuRepertoire => nomsDuRepertoire;
        // Le nom d'une touche de lettre dans la disposition du joueur, pour la page ; nul : celle du clavier courant.
        public Func<string, string> NomDeLaTouche { get; set; }
        // La famille des boutons à montrer sur la page quoi que dise l'appareil du joueur ; nulle : celle d'`AppareilDuJoueur`.
        public FamilleDAppareil? FamilleImposee { get; set; }
        FamilleDAppareil Famille => FamilleImposee ?? AppareilDuJoueur.Famille;
        public Image Temoin => temoin;
        // Les flèches de la tolérance.
        public RectTransform FlecheGauche => Fleche(flechesGauches, LigneDeLEcran.Tolerance);
        public RectTransform FlecheDroite => Fleche(flechesDroites, LigneDeLEcran.Tolerance);
        // La flèche ◄ ou ► d'une ligne de réglage ; nulle pour une ligne qui n'en a pas, et avant la construction.
        public Text FlecheGaucheDeLaLigne(LigneDeLEcran ligne) => flechesGauches[(int)ligne];
        public Text FlecheDroiteDeLaLigne(LigneDeLEcran ligne) => flechesDroites[(int)ligne];
        // Le rectangle de la ligne, celui où un clic la choisit et la valide ; nul avant la construction.
        public RectTransform RectDeLaLigne(LigneDeLEcran ligne) => lignes[(int)ligne];
        // Le fond de la ligne, éclairé quand le pointeur la survole.
        public Image FondDeLaLigne(LigneDeLEcran ligne) => fonds[(int)ligne];
        public Text NomDeLaLigne(LigneDeLEcran ligne) => noms[(int)ligne];
        // La phrase sous la ligne ; nulle pour une ligne qui n'en a pas.
        public Text PhraseDeLaLigne(LigneDeLEcran ligne) => phrases[(int)ligne];

        // Tous les textes de la pause, de haut en bas, recalculés à chaque changement.
        public string Texte
        {
            get
            {
                if (texte == null) Actualiser();
                return texte;
            }
        }

        public EntreesDuTemps Entrees => entrees ?? (entrees = new EntreesDuTemps());

        float SeuilDuStick => horloge != null && horloge.reglages != null ? horloge.reglages.seuilDuStick : 0;

        static RectTransform Fleche(Text[] fleches, LigneDeLEcran ligne)
        {
            var fleche = fleches[(int)ligne];
            return fleche != null ? fleche.rectTransform : null;
        }

        // Les lignes qui se règlent par ◄ ► : elles ont leurs flèches.
        static bool EstUnReglage(LigneDeLEcran ligne) =>
            ligne == LigneDeLEcran.Tolerance || ligne == LigneDeLEcran.RetardDuSon || ligne == LigneDeLEcran.BattementAuSol
            || ligne == LigneDeLEcran.ChiffresDesDegats;

        // Les lignes qui ont une phrase dessous, sur leurs rangées réservées.
        static bool PorteUnePhrase(LigneDeLEcran ligne) => ligne == LigneDeLEcran.Tolerance || ligne == LigneDeLEcran.RetardDuSon;

        void OnEnable() => Entrees.Activer();

        // Le jeu construit s'ouvre sur la pause tant que la machine n'a pas de fichier de préférences lisible.
        void Start()
        {
            if (!Application.isEditor) OuvrirAuLancement();
        }

        // Une pause éteinte ou détruite se ferme sans être reprise : elle n'enregistre rien.
        void OnDisable()
        {
            entrees?.Couper();
            OuverteAuLancement = false;
            Fermer();
        }

        void OnDestroy()
        {
            OuverteAuLancement = false;
            Fermer();
            entrees?.Dispose();
            entrees = null;
            dessinsDeLaPage?.Detruire();
            dessinsDeLaPage = null;
            if (disque != null) Detruire(disque.texture);
            Detruire(disque);
            disque = null;
            Detruire(toile);
            toile = null;
        }

        void Update()
        {
            Traiter(Entrees.Lire(SeuilDuStick));
            ActualiserLeTemoin();
        }

        // Ce que le joueur a fait à cette image. La page ouverte, ouvrir, reprendre, valider ou cliquer la referment, et
        // rien d'autre ne compte. Sinon, ouvrir bascule la pause et ne fait rien d'autre à cette image ; pause fermée, le
        // reste est ignoré. Le pointeur est suivi à chaque image, pause ouverte ou non : il ne choisit une ligne que
        // quand il a bougé depuis l'image d'avant.
        public void Traiter(EntreesDuTemps.Image image)
        {
            bool bouge = image.pointeurPresent && pointeurConnu && image.survol != dernierPointeur;
            if (image.pointeurPresent)
            {
                dernierPointeur = image.survol;
                pointeurConnu = true;
            }
            if (UnePageEstOuverte)
            {
                if (image.ouvrir || image.reprendre || image.valider || image.clic) FermerLaPageOuverte();
                return;
            }
            if (image.ouvrir)
            {
                Basculer();
                return;
            }
            if (!Ouvert) return;
            if (image.reprendre)
            {
                Fermer();
                return;
            }
            if (bouge) Survoler(image.survol);
            if (image.monter) Monter();
            if (image.descendre) Descendre();
            if (image.gauche) Gauche();
            if (image.droite) Droite();
            if (image.molette != 0) Tourner(image.molette);
            if (image.valider) Valider();
            if (image.clic) Cliquer(image.pointeur);
        }

        public void Ouvrir() => Ouvrir(LigneDeLEcran.Reprendre);

        // Ouvre la pause sur `ligne`, sans compter de choix.
        public void Ouvrir(LigneDeLEcran ligne)
        {
            Construire();
            Annuler();
            OublierLaMesure();
            Ligne = ligne;
            LigneSurvolee = null;
            MontrerLaPage(false);
            Ouvert = true;
            if (heros != null)
            {
                heros.CouperLesEntrees(true);
                heros.SuspendreLeCombat(true);
            }
            if (toile != null) toile.SetActive(true);
            Actualiser();
        }

        // Le premier lancement : sans fichier de préférences lu, la pause s'ouvre sur « Retard du son » et retient qu'elle
        // enregistrera à la reprise. Avec un fichier lu, rien ne change. Vrai si la pause s'est ouverte.
        public bool OuvrirAuLancement()
        {
            var preferences = Preferences();
            if (preferences == null || preferences.FichierLu) return false;
            Ouvrir(LigneDeLEcran.RetardDuSon);
            OuverteAuLancement = Ouvert;
            return Ouvert;
        }

        // Ferme la pause. Ouverte par le premier lancement, elle enregistre les valeurs en cours, mesure faite ou non.
        public void Fermer()
        {
            if (!Ouvert) return;
            Ouvert = false;
            if (OuverteAuLancement)
            {
                OuverteAuLancement = false;
                var preferences = Preferences();
                if (preferences != null) Enregistrer(preferences);
            }
            Annuler();
            LigneSurvolee = null;
            MontrerLaPage(false);
            if (heros != null)
            {
                heros.CouperLesEntrees(false);
                heros.SuspendreLeCombat(false);
            }
            if (toile != null) toile.SetActive(false);
            Actualiser();
        }

        public void Basculer()
        {
            if (Ouvert) Fermer();
            else Ouvrir();
        }

        // Monter et descendre font le tour : au-dessus de la première ligne vient la dernière.
        public void Monter() => Choisir((LigneDeLEcran)(((int)Ligne + NOMS.Length - 1) % NOMS.Length));

        public void Descendre() => Choisir((LigneDeLEcran)(((int)Ligne + 1) % NOMS.Length));

        // Choisit `ligne`. Une autre ligne que celle choisie abandonne la mesure en cours, son résultat et la
        // confirmation.
        public void Choisir(LigneDeLEcran ligne)
        {
            if (ligne == Ligne) return;
            Choix++;
            Annuler();
            OublierLaMesure();
            Ligne = ligne;
            Actualiser();
        }

        public void Gauche() => Changer(Ligne, -1);

        public void Droite() => Changer(Ligne, 1);

        // La molette : elle change le retard du son quand sa ligne est choisie ; sinon la tolérance, dont elle choisit la
        // ligne.
        public void Tourner(int crans) => Changer(Ligne == LigneDeLEcran.RetardDuSon ? LigneDeLEcran.RetardDuSon : LigneDeLEcran.Tolerance, crans);

        // La tolérance change de `crans` crans, et sa ligne est choisie.
        public void ChangerLaTolerance(int crans) => Changer(LigneDeLEcran.Tolerance, crans);

        // Le retard du son change de `crans` crans à la main, et sa ligne est choisie : la mesure en cours est abandonnée.
        public void ChangerLeRetard(int crans) => Changer(LigneDeLEcran.RetardDuSon, crans);

        // Change le réglage de `ligne` de `crans` crans et choisit sa ligne ; une ligne qui n'est pas un réglage ne change
        // rien.
        void Changer(LigneDeLEcran ligne, int crans)
        {
            if (!EstUnReglage(ligne)) return;
            Choisir(ligne);
            var preferences = Preferences();
            if (preferences == null || crans == 0) return;
            if (ligne == LigneDeLEcran.Tolerance) preferences.ElargirLaFenetre(crans);
            else if (ligne == LigneDeLEcran.BattementAuSol) preferences.BattementAuSol = crans > 0;
            else if (ligne == LigneDeLEcran.ChiffresDesDegats) preferences.ChiffresAffiches = crans > 0;
            else
            {
                Annuler();
                OublierLaMesure();
                preferences.DecalerLeDecalage(crans);
            }
            Enregistrer(preferences);
            Actualiser();
        }

        // Ce que la validation fait sur la ligne choisie ; une page ouverte, elle la referme.
        public void Valider()
        {
            Choix++;
            if (UnePageEstOuverte)
            {
                FermerLaPageOuverte();
                return;
            }
            switch (Ligne)
            {
                case LigneDeLEcran.Reprendre:
                    Fermer();
                    break;
                case LigneDeLEcran.RetardDuSon:
                    Calibrer();
                    break;
                case LigneDeLEcran.BattementAuSol:
                {
                    // Valider bascule : caché devient affiché, affiché devient caché.
                    var preferences = Preferences();
                    if (preferences != null) Changer(LigneDeLEcran.BattementAuSol, preferences.BattementAuSol ? -1 : 1);
                    break;
                }
                case LigneDeLEcran.ChiffresDesDegats:
                {
                    // Valider bascule : affichés devient cachés, cachés devient affichés.
                    var preferences = Preferences();
                    if (preferences != null) Changer(LigneDeLEcran.ChiffresDesDegats, preferences.ChiffresAffiches ? -1 : 1);
                    break;
                }
                case LigneDeLEcran.CommandesEtRegles:
                    OuvrirLaPage();
                    break;
                case LigneDeLEcran.Repertoire:
                    OuvrirLaPageDuRepertoire();
                    break;
                case LigneDeLEcran.Quitter:
                    if (!ConfirmationDeQuitter)
                    {
                        ConfirmationDeQuitter = true;
                        Actualiser();
                        break;
                    }
                    ConfirmationDeQuitter = false;
                    // Quitter n'est pas reprendre : la pause du premier lancement n'enregistre rien en fermant le jeu.
                    OuverteAuLancement = false;
                    Actualiser();
                    Quitter?.Invoke();
                    break;
            }
        }

        // Un clic à `point`, en pixels d'écran : sur ◄ ou ►, le réglage de leur ligne change d'un cran ; sur une ligne,
        // elle est choisie et validée. Ailleurs, rien.
        public void Cliquer(Vector2 point)
        {
            if (!Ouvert || toile == null || UnePageEstOuverte) return;
            var camera = CameraDeLaToile();
            for (int i = 0; i < lignes.Length; i++)
            {
                if (flechesGauches[i] != null && Contient(flechesGauches[i].rectTransform, point, camera))
                {
                    Changer((LigneDeLEcran)i, -1);
                    return;
                }
                if (flechesDroites[i] != null && Contient(flechesDroites[i].rectTransform, point, camera))
                {
                    Changer((LigneDeLEcran)i, 1);
                    return;
                }
            }
            var ligne = LigneSous(point, camera);
            if (ligne == null) return;
            Choisir(ligne.Value);
            Valider();
        }

        // Le pointeur a bougé jusqu'à `point`, en pixels d'écran : la ligne sous lui est choisie, sans être validée. Pendant
        // une mesure, il ne choisit pas une autre ligne : la mesure ne se perd pas parce qu'il passe dessus.
        public void Survoler(Vector2 point)
        {
            if (!Ouvert || toile == null || UnePageEstOuverte) return;
            var survolee = LigneSous(point, CameraDeLaToile());
            bool choisir = survolee.HasValue && survolee.Value != Ligne && !CalibrageEnCours;
            if (survolee == LigneSurvolee && !choisir) return;
            LigneSurvolee = survolee;
            if (choisir) Choisir(survolee.Value);
            else Actualiser();
        }

        // Ouvre la page « Commandes et règles » à la place du panneau des lignes, ses icônes et ses textes refaits des
        // liaisons et des réglages d'aujourd'hui. Sans héros, sans ses réglages ou sans les dessins de ses icônes, la page
        // n'a rien à dire : elle ne s'ouvre pas, et le journal le dit.
        public void OuvrirLaPage()
        {
            if (!Ouvert || page == null) return;
            if (heros == null || heros.reglages == null || heros.reglages.dessinsDesIcones == null)
            {
                Debug.LogError("PAUSE : sans héros, sans réglages du héros ou sans dessins d'icônes, la page des commandes n'a rien à dire, sur " + name);
                return;
            }
            RemplirLaPage();
            MontrerLaPage(true);
            Actualiser();
        }

        // Referme la page : le panneau des lignes revient, sur « Commandes et règles ».
        public void FermerLaPage()
        {
            if (!PageOuverte) return;
            MontrerLaPage(false);
            Actualiser();
        }

        // Ouvre la page du répertoire à la place du panneau des lignes : ses cases, ses noms et son compte refaits du
        // répertoire de la run d'aujourd'hui. Sans run, sans butin lu ou sans réglages du butin, la page n'a rien à dire :
        // elle ne s'ouvre pas, et le journal le dit.
        public void OuvrirLaPageDuRepertoire()
        {
            if (!Ouvert || pageDuRepertoire == null) return;
            string manque = null;
            if (run == null) manque = "sans run";
            else if (reglagesDuButin == null) manque = "sans réglages du butin";
            else if (run.equipement == null || run.equipement.Butin == null) manque = "sans butin lu";
            if (manque != null)
            {
                Debug.LogError("PAUSE : " + manque + ", la page du répertoire n'a rien à dire, sur " + name);
                return;
            }
            RemplirLaPageDuRepertoire(run.equipement.Butin);
            MontrerLesPages(false, true);
            Actualiser();
        }

        // Referme la page du répertoire : le panneau des lignes revient, sur « Répertoire ».
        public void FermerLaPageDuRepertoire()
        {
            if (!PageDuRepertoireOuverte) return;
            MontrerLesPages(false, false);
            Actualiser();
        }

        bool UnePageEstOuverte => PageOuverte || PageDuRepertoireOuverte;

        // Referme la page qui est ouverte, quelle qu'elle soit.
        void FermerLaPageOuverte()
        {
            FermerLaPage();
            FermerLaPageDuRepertoire();
        }

        void MontrerLaPage(bool ouverte) => MontrerLesPages(ouverte, false);

        // Une seule page à la fois : le panneau des lignes ne revient que quand aucune n'est ouverte.
        void MontrerLesPages(bool commandes, bool repertoire)
        {
            PageOuverte = commandes;
            PageDuRepertoireOuverte = repertoire;
            if (page != null) page.gameObject.SetActive(commandes);
            if (pageDuRepertoire != null) pageDuRepertoire.gameObject.SetActive(repertoire);
            if (panneau != null) panneau.gameObject.SetActive(!commandes && !repertoire);
        }

        LigneDeLEcran? LigneSous(Vector2 point, Camera camera)
        {
            for (int i = 0; i < lignes.Length; i++)
                if (Contient(lignes[i], point, camera)) return (LigneDeLEcran)i;
            return null;
        }

        static bool Contient(RectTransform rect, Vector2 point, Camera camera) =>
            rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, point, camera);

        // La toile posée par-dessus l'écran n'a pas de caméra ; confiée à une caméra (la capture), elle a la sienne.
        Camera CameraDeLaToile()
        {
            var canvas = Toile;
            return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        }

        // Sur le retard du son : la première validation lance, les suivantes sont des appuis, le dernier demandé mesure.
        void Calibrer()
        {
            var preferences = Preferences();
            if (preferences == null || horloge == null || !horloge.Commence) return;
            int demandees = horloge.reglages.tapesDuCalibrage;
            if (demandees <= 0)
            {
                Debug.LogError("PAUSE : la mesure du retard demande au moins un appui dans les réglages de " + horloge.name);
                return;
            }

            if (!CalibrageEnCours)
            {
                OublierLaMesure();
                CalibrageEnCours = true;
                tapes.Clear();
                Actualiser();
                return;
            }

            tapes.Add(horloge.EchantillonsJoues);
            if (tapes.Count >= demandees)
            {
                // Des appuis trop dispersés (au hasard, ou un retard proche d'un demi-temps) ne mesurent rien : le
                // décalage reste tel quel, et la ligne dit de recommencer ou de régler à la main.
                DispersionMesuree = (float)Calibrage.Dispersion(horloge.Horloge, tapes);
                CalibrageRefuse = DispersionMesuree > horloge.reglages.dispersionMaxDuCalibrage;
                CalibrageReussi = !CalibrageRefuse;
                if (CalibrageReussi)
                {
                    preferences.ReglerLeDecalage((float)Calibrage.Mesurer(horloge.Horloge, tapes, demandees));
                    Enregistrer(preferences);
                }
                Annuler();
            }
            Actualiser();
        }

        // Abandonne la mesure en cours et la confirmation de quitter, sans rien changer aux préférences.
        void Annuler()
        {
            CalibrageEnCours = false;
            tapes.Clear();
            ConfirmationDeQuitter = false;
        }

        // Oublie le résultat de la dernière mesure : la phrase du retard redit ce que la ligne règle.
        void OublierLaMesure()
        {
            CalibrageRefuse = false;
            CalibrageReussi = false;
        }

        PreferencesDuTemps Preferences() => horloge != null ? horloge.Preferences : null;

        // Un disque qui refuse l'écriture ne coupe pas le réglage : il vaut pour la session.
        static void Enregistrer(PreferencesDuTemps preferences)
        {
            try
            {
                preferences.Enregistrer();
            }
            catch (Exception e)
            {
                Debug.LogWarning("PAUSE : les préférences ne s'enregistrent pas : " + e.Message);
            }
        }

        static void QuitterLeJeu() => Application.Quit();

        // Fabrique la toile une seule fois, éteinte tant que la pause est fermée. Aucun EventSystem : la pause lit ses
        // propres entrées. Le voile couvre l'écran ; le panneau, centré, prend la largeur des réglages et la hauteur de
        // ce qu'il empile : le titre, les huit lignes (un nom, et pour une ligne de réglage ses flèches, et sa phrase aux
        // rangées réservées pour la tolérance et le retard ; le témoin du temps sur celle du retard), la ligne des touches.
        public void Construire()
        {
            if (toile != null) return;
            if (horloge == null || horloge.reglages == null)
            {
                Debug.LogError("PAUSE : aucun réglage du temps sur " + name);
                return;
            }
            var r = horloge.reglages;

            toile = new GameObject("Toile de la pause", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ORDRE_DE_LA_TOILE;
            var echelle = toile.GetComponent<CanvasScaler>();
            echelle.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            echelle.referenceResolution = new Vector2(r.largeurDeReference, r.hauteurDeReference);
            echelle.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            echelle.matchWidthOrHeight = 1;

            voile = Poser<Image>("Voile", toile.transform);
            voile.color = r.couleurDuFondDeLEcran;
            var plein = voile.rectTransform;
            plein.anchorMin = Vector2.zero;
            plein.anchorMax = Vector2.one;
            plein.offsetMin = plein.offsetMax = Vector2.zero;

            panneau = Poser<Image>("Panneau", toile.transform);
            panneau.color = r.couleurDuPanneau;
            var cadre = panneau.rectTransform;
            cadre.anchorMin = cadre.anchorMax = cadre.pivot = MILIEU;
            cadre.sizeDelta = new Vector2(r.largeurDuPanneau, 0);
            int marge = Mathf.RoundToInt(r.margeDuPanneau);
            Empiler(panneau.gameObject, r.ecartEntreLesLignes, new RectOffset(marge, marge, marge, marge));
            var ajuste = panneau.gameObject.AddComponent<ContentSizeFitter>();
            ajuste.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            titre = Ecrire("Titre", panneau.transform, r.tailleDuTitre, r.couleurDuTexte);
            titre.fontStyle = FontStyle.Bold;
            phraseDuCombat = Ecrire("Phrase du combat", panneau.transform, r.tailleDesPhrases, r.couleurDesPhrases);
            Reserver(phraseDuCombat.gameObject, r.rangeesDeLaPhraseDuCombat * r.hauteurDUneRangeeDePhrase);
            if (equipement != null && reglagesDuButin != null)
            {
                emplacements = Ecrire("Emplacements", panneau.transform, r.tailleDesPhrases, r.couleurDesPhrases);
                Reserver(emplacements.gameObject, reglagesDuButin.rangeesDesEmplacements * r.hauteurDUneRangeeDePhrase);
            }
            if (run != null)
            {
                rangeeDesContraintes = Ecrire("Contraintes", panneau.transform, r.tailleDesPhrases, r.couleurDesPhrases);
                Reserver(rangeeDesContraintes.gameObject, r.hauteurDUneRangeeDePhrase);
                rangeeDesContraintes.gameObject.SetActive(false);
            }
            for (int i = 0; i < NOMS.Length; i++)
            {
                var ligne = (LigneDeLEcran)i;
                fonds[i] = Poser<Image>("Ligne " + NOMS[i], panneau.transform);
                fonds[i].raycastTarget = false;
                fonds[i].color = Color.clear;
                Empiler(fonds[i].gameObject, 0, new RectOffset());
                lignes[i] = fonds[i].rectTransform;
                noms[i] = Ecrire("Nom", lignes[i], r.tailleDuTexteDeLEcran, r.couleurDuTexte);
                if (!EstUnReglage(ligne)) continue;
                flechesGauches[i] = Fleche("Flèche gauche", noms[i].rectTransform, GAUCHE, 0, r);
                flechesDroites[i] = Fleche("Flèche droite", noms[i].rectTransform, DROITE, 1, r);
                if (ligne == LigneDeLEcran.RetardDuSon) temoin = PoserLeTemoin(lignes[i], r);
                if (!PorteUnePhrase(ligne)) continue;
                phrases[i] = Ecrire("Phrase", lignes[i], r.tailleDesPhrases, r.couleurDesPhrases);
                phrases[i].alignment = TextAnchor.UpperCenter;
                int rangees = ligne == LigneDeLEcran.Tolerance ? r.rangeesDeLaPhraseDeLaTolerance : r.rangeesDeLaPhraseDuRetard;
                Reserver(phrases[i].gameObject, rangees * r.hauteurDUneRangeeDePhrase);
            }
            aide = Ecrire("Touches", panneau.transform, r.tailleDeLAide, r.couleurDesPhrases);

            // La page, opaque et centrée comme le panneau, éteinte tant qu'elle n'est pas ouverte. Son titre et sa ligne
            // du retour restent ; ses commandes et ses règles se refont à chaque ouverture.
            page = Poser<Image>("Page des commandes", toile.transform);
            page.color = r.couleurDuPanneau;
            var cadreDeLaPage = page.rectTransform;
            cadreDeLaPage.anchorMin = cadreDeLaPage.anchorMax = cadreDeLaPage.pivot = MILIEU;
            titreDeLaPage = EcrireDansLaPage(page, "Titre de la page", r.margeDeLaPage, r.margeDeLaPage, LargeurInterieure(r), r.hauteurDuTitreDeLaPage, r.tailleDuTitre, r.couleurDuTexte);
            titreDeLaPage.fontStyle = FontStyle.Bold;
            titreDeLaPage.alignment = TextAnchor.MiddleCenter;
            titreDeLaPage.text = TITRE_DE_LA_PAGE;
            retourDeLaPage = EcrireDansLaPage(page, "Retour", r.margeDeLaPage, 0, LargeurInterieure(r), r.rangeesDuRetourDeLaPage * r.hauteurDUneRangeeDeLaPage, r.tailleDeLAide, r.couleurDesPhrases);
            retourDeLaPage.alignment = TextAnchor.MiddleCenter;

            // La page du répertoire, opaque et centrée de même, éteinte tant qu'elle n'est pas ouverte. Son titre, son compte
            // et sa ligne du retour restent ; ses places se refont à chaque ouverture.
            pageDuRepertoire = Poser<Image>("Page du répertoire", toile.transform);
            pageDuRepertoire.color = r.couleurDuPanneau;
            var cadreDuRepertoire = pageDuRepertoire.rectTransform;
            cadreDuRepertoire.anchorMin = cadreDuRepertoire.anchorMax = cadreDuRepertoire.pivot = MILIEU;
            titreDuRepertoire = EcrireDansLaPage(pageDuRepertoire, "Titre du répertoire", r.margeDeLaPage, r.margeDeLaPage, LargeurInterieure(r), r.hauteurDuTitreDeLaPage, r.tailleDuTitre, r.couleurDuTexte);
            titreDuRepertoire.fontStyle = FontStyle.Bold;
            titreDuRepertoire.alignment = TextAnchor.MiddleCenter;
            titreDuRepertoire.text = TITRE_DU_REPERTOIRE;
            compteDuRepertoire = EcrireDansLaPage(pageDuRepertoire, "Compte du répertoire", r.margeDeLaPage, 0, LargeurInterieure(r), r.hauteurDUneRangeeDeLaPage, r.tailleDuTexteDeLaPage, r.couleurDuTexte);
            compteDuRepertoire.alignment = TextAnchor.MiddleCenter;
            retourDuRepertoire = EcrireDansLaPage(pageDuRepertoire, "Retour du répertoire", r.margeDeLaPage, 0, LargeurInterieure(r), r.rangeesDuRetourDeLaPage * r.hauteurDUneRangeeDeLaPage, r.tailleDeLAide, r.couleurDesPhrases);
            retourDuRepertoire.alignment = TextAnchor.MiddleCenter;
            MontrerLesPages(PageOuverte, PageDuRepertoireOuverte);

            toile.SetActive(Ouvert);
            Actualiser();
        }

        // La largeur de la page sans ses marges.
        static float LargeurInterieure(ReglagesDuTemps r) => r.largeurDeLaPage - r.margeDeLaPage - r.margeDeLaPage;

        // La largeur d'une des deux colonnes de la page.
        static float LargeurDUneColonne(ReglagesDuTemps r) => (LargeurInterieure(r) - r.ecartEntreLesColonnes) * MILIEU.x;

        // La hauteur d'une colonne qui empile des textes de `rangees` rangées chacun, à l'écart des réglages.
        static float HauteurDUneColonne(ReglagesDuTemps r, IEnumerable<int> rangees)
        {
            float hauteur = 0;
            int textes = 0;
            foreach (int n in rangees)
            {
                hauteur += n * r.hauteurDUneRangeeDeLaPage;
                textes++;
            }
            return textes == 0 ? 0 : hauteur + (textes - 1) * r.ecartEntreLesTextesDeLaPage;
        }

        // La hauteur de la page, en unités de la toile : ses marges, son titre, la plus haute des deux colonnes (les icônes des
        // commandes, de `hauteurDesIcones`, ou les phrases) et la ligne du retour, chacun à l'écart des réglages. Elle se
        // calcule des réglages et des rangées, jamais du texte mesuré.
        public static float HauteurDeLaPage(ReglagesDuTemps r, float hauteurDesIcones, IReadOnlyList<PhraseDuPanneau> phrases)
        {
            float colonnes = Mathf.Max(hauteurDesIcones, HauteurDUneColonne(r, phrases.Select(p => p.rangees)));
            return r.margeDeLaPage + r.hauteurDuTitreDeLaPage + r.ecartEntreLesTextesDeLaPage + colonnes
                + r.ecartEntreLesTextesDeLaPage + r.rangeesDuRetourDeLaPage * r.hauteurDUneRangeeDeLaPage + r.margeDeLaPage;
        }

        // Refait la page : le panneau des commandes en icônes à gauche, les phrases à droite, de haut en bas sous le titre,
        // puis la ligne du retour en bas.
        void RemplirLaPage()
        {
            var r = horloge.reglages;
            var h = heros.reglages;
            foreach (var ancien in textesDeLaPage) Retirer(ancien);
            Retirer(conteneurDesIcones);
            conteneurDesIcones = null;
            textesDeLaPage.Clear();
            phrasesDeLaPage.Clear();
            rangeesDeLaPage.Clear();
            iconesDeLaPage.Clear();

            AppareilDuJoueur.Ecouter();
            if (dessinsDeLaPage == null) dessinsDeLaPage = DessinDesIcones.Lire(h.dessinsDesIcones.text);
            rangeesDeLaPage.AddRange(LegendesDesCommandes.Rangees(heros.Entrees, Entrees, PanneauDesCommandes.CoupsDeLaSuiteDe(heros), Famille, NomDeLaTouche, dessinsDeLaPage.Connait));
            phrasesDeLaPage.AddRange(PanneauDesCommandes.PhrasesDuPanneau(h, horloge.couches));

            float largeur = LargeurDUneColonne(r);
            float debut = r.margeDeLaPage + r.hauteurDuTitreDeLaPage + r.ecartEntreLesTextesDeLaPage;
            float hauteurDesIcones = PanneauDesCommandes.HauteurDesIcones(h, rangeesDeLaPage);
            conteneurDesIcones = new GameObject("Icônes des commandes", typeof(RectTransform)).GetComponent<RectTransform>();
            conteneurDesIcones.SetParent(page.transform, false);
            conteneurDesIcones.anchorMin = conteneurDesIcones.anchorMax = conteneurDesIcones.pivot = new Vector2(0, 1);
            conteneurDesIcones.sizeDelta = new Vector2(largeur, hauteurDesIcones);
            conteneurDesIcones.anchoredPosition = new Vector2(r.margeDeLaPage, -debut);
            iconesDeLaPage.AddRange(PanneauDesCommandes.Poser(conteneurDesIcones, new Vector2(0, hauteurDesIcones), rangeesDeLaPage, h, dessinsDeLaPage, r.tailleDuSigneDeLaPage));

            float haut = debut;
            float droite = r.margeDeLaPage + largeur + r.ecartEntreLesColonnes;
            for (int i = 0; i < phrasesDeLaPage.Count; i++)
                haut = EcrireUnTexteDeLaPage("Phrase " + i, phrasesDeLaPage[i].texte, phrasesDeLaPage[i].rangees, droite, haut, largeur, r.couleurDesPhrases, r);

            float hauteur = HauteurDeLaPage(r, hauteurDesIcones, phrasesDeLaPage);
            page.rectTransform.sizeDelta = new Vector2(r.largeurDeLaPage, hauteur);
            var e = Entrees;
            retourDeLaPage.text = RETOUR + EntreesDuTemps.Decrire(e.Valider, e.Clic, e.Ouvrir, e.Reprendre);
            retourDeLaPage.rectTransform.anchoredPosition = new Vector2(r.margeDeLaPage, -(hauteur - r.margeDeLaPage - retourDeLaPage.rectTransform.sizeDelta.y));
        }

        // Pose un texte de la page sur `rangees` rangées, son coin haut gauche en (`gauche`, `haut`) ; rend le haut du
        // texte suivant de sa colonne.
        float EcrireUnTexteDeLaPage(string nom, string contenu, int rangees, float gauche, float haut, float largeur, Color couleur, ReglagesDuTemps r)
        {
            var texte = EcrireDansLaPage(page, nom, gauche, haut, largeur, rangees * r.hauteurDUneRangeeDeLaPage, r.tailleDuTexteDeLaPage, couleur);
            texte.text = contenu;
            textesDeLaPage.Add(texte);
            return haut + rangees * r.hauteurDUneRangeeDeLaPage + r.ecartEntreLesTextesDeLaPage;
        }

        // Un texte de `fond` (une page), aligné en haut à gauche, son coin haut gauche à `gauche` du bord gauche de la page et
        // `haut` sous son bord haut, de `largeur` × `hauteur` unités.
        Text EcrireDansLaPage(Image fond, string nom, float gauche, float haut, float largeur, float hauteur, int taille, Color couleur)
        {
            var texte = Ecrire(nom, fond.transform, taille, couleur);
            texte.alignment = TextAnchor.UpperLeft;
            var rect = texte.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(largeur, hauteur);
            rect.anchoredPosition = new Vector2(gauche, -haut);
            return texte;
        }

        // La hauteur d'une rangée de la page du répertoire, en unités de la toile : la case, l'écart sous elle, puis les rangées
        // du nom.
        static float HauteurDUneRangeeDuRepertoire(ReglagesDuTemps r, ReglagesDuButin b) =>
            b.coteDUneCaseDuRepertoire + b.ecartSousLaCaseDuRepertoire + b.rangeesDuNomDuRepertoire * r.hauteurDUneRangeeDeLaPage;

        // La hauteur de la page du répertoire pour `rangees` emplacements : ses marges, son titre, les rangées, le compte et la
        // ligne du retour, chacun à l'écart des réglages. Elle se calcule des réglages et des rangées, jamais du texte mesuré.
        public static float HauteurDeLaPageDuRepertoire(ReglagesDuTemps r, ReglagesDuButin b, int rangees)
        {
            float places = rangees <= 0 ? 0 : rangees * HauteurDUneRangeeDuRepertoire(r, b) + (rangees - 1) * b.ecartEntreLesRangeesDuRepertoire;
            return r.margeDeLaPage + r.hauteurDuTitreDeLaPage + r.ecartEntreLesTextesDeLaPage + places
                + r.ecartEntreLesTextesDeLaPage + r.hauteurDUneRangeeDeLaPage
                + r.ecartEntreLesTextesDeLaPage + r.rangeesDuRetourDeLaPage * r.hauteurDUneRangeeDeLaPage + r.margeDeLaPage;
        }

        // Refait la page du répertoire : une rangée par emplacement du butin, de haut en bas sous le titre, une case par objet
        // de l'emplacement, la rangée centrée. Un objet du répertoire de la run a la couleur de sa rareté et son nom dessous ;
        // un autre, la couleur de l'inconnu et un nom vide. Puis le compte, et la ligne du retour en bas.
        void RemplirLaPageDuRepertoire(Butin butin)
        {
            var r = horloge.reglages;
            var b = reglagesDuButin;
            foreach (var ancienne in casesDuRepertoire) Retirer(ancienne);
            foreach (var ancien in nomsDuRepertoire) Retirer(ancien);
            casesDuRepertoire.Clear();
            nomsDuRepertoire.Clear();
            objetsDuRepertoire.Clear();
            var connus = new HashSet<string>(run.Repertoire.Select(objet => objet.Nom));

            var rangees = butin.Emplacements.Select(emplacement => butin.Objets.Where(objet => objet.Emplacement == emplacement).ToList()).ToList();
            float hauteurDeRangee = HauteurDUneRangeeDuRepertoire(r, b);
            float debut = r.margeDeLaPage + r.hauteurDuTitreDeLaPage + r.ecartEntreLesTextesDeLaPage;
            float haut = debut;
            int nombreConnus = 0;
            foreach (var rangee in rangees)
            {
                float largeurDeLaRangee = rangee.Count * b.largeurDUnePlaceDuRepertoire + Mathf.Max(0, rangee.Count - 1) * b.ecartEntreLesPlacesDuRepertoire;
                float gauche = (r.largeurDeLaPage - largeurDeLaRangee) * MILIEU.x;
                foreach (var objet in rangee)
                {
                    bool connu = connus.Contains(objet.Nom);
                    if (connu) nombreConnus++;
                    var carre = Poser<Image>("Case " + objet.Nom, pageDuRepertoire.transform);
                    carre.raycastTarget = false;
                    carre.color = connu ? CouleurDeLaRarete(b, objet.Rarete) : b.couleurDUnObjetInconnu;
                    var cadre = carre.rectTransform;
                    cadre.anchorMin = cadre.anchorMax = cadre.pivot = new Vector2(0, 1);
                    cadre.sizeDelta = new Vector2(b.coteDUneCaseDuRepertoire, b.coteDUneCaseDuRepertoire);
                    cadre.anchoredPosition = new Vector2(gauche + (b.largeurDUnePlaceDuRepertoire - b.coteDUneCaseDuRepertoire) * MILIEU.x, -haut);
                    var nom = EcrireDansLaPage(pageDuRepertoire, "Nom " + objet.Nom, gauche, haut + b.coteDUneCaseDuRepertoire + b.ecartSousLaCaseDuRepertoire,
                        b.largeurDUnePlaceDuRepertoire, b.rangeesDuNomDuRepertoire * r.hauteurDUneRangeeDeLaPage, r.tailleDuTexteDeLaPage, r.couleurDesPhrases);
                    nom.alignment = TextAnchor.UpperCenter;
                    nom.text = connu ? TextesDuButin.NomALEcran(objet) : "";
                    objetsDuRepertoire.Add(objet);
                    casesDuRepertoire.Add(carre);
                    nomsDuRepertoire.Add(nom);
                    gauche += b.largeurDUnePlaceDuRepertoire + b.ecartEntreLesPlacesDuRepertoire;
                }
                haut += hauteurDeRangee + b.ecartEntreLesRangeesDuRepertoire;
            }

            // `haut` a compté un écart de trop sous la dernière rangée.
            float finDesRangees = rangees.Count == 0 ? debut : haut - b.ecartEntreLesRangeesDuRepertoire;
            float hautDuCompte = finDesRangees + r.ecartEntreLesTextesDeLaPage;
            float hautDuRetour = hautDuCompte + r.hauteurDUneRangeeDeLaPage + r.ecartEntreLesTextesDeLaPage;
            compteDuRepertoire.text = string.Format(COMPTE_DU_REPERTOIRE, nombreConnus, objetsDuRepertoire.Count);
            compteDuRepertoire.rectTransform.anchoredPosition = new Vector2(r.margeDeLaPage, -hautDuCompte);
            var e = Entrees;
            retourDuRepertoire.text = RETOUR + EntreesDuTemps.Decrire(e.Valider, e.Clic, e.Ouvrir, e.Reprendre);
            retourDuRepertoire.rectTransform.anchoredPosition = new Vector2(r.margeDeLaPage, -hautDuRetour);
            pageDuRepertoire.rectTransform.sizeDelta = new Vector2(r.largeurDeLaPage, HauteurDeLaPageDuRepertoire(r, b, rangees.Count));
        }

        // La couleur de la rareté d'un objet ; celle d'une case vide si les réglages n'en donnent pas.
        static Color CouleurDeLaRarete(ReglagesDuButin b, Rarete rarete)
        {
            var couleurs = b.couleursDesRaretes;
            int i = (int)rarete;
            return couleurs != null && i < couleurs.Length ? couleurs[i] : b.couleurDUneCaseVide;
        }

        static void Retirer(Component composant)
        {
            if (composant == null) return;
            composant.gameObject.SetActive(false);
            Detruire(composant.gameObject);
        }

        // La boîte d'un élément posé depuis le coin haut gauche de sa page : son coin, puis sa taille.
        static Rect BoiteDeLaPage(RectTransform rect) =>
            new Rect(rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.sizeDelta.x, rect.sizeDelta.y);

        // Ce qui ne tient pas sur la page du répertoire, sur un écran de `largeur` × `hauteur` pixels (la toile est celle de
        // `FautesDeLaPage`). La page doit être remplie.
        public List<string> FautesDeLaPageDuRepertoire(int largeur, int hauteur)
        {
            var r = horloge.reglages;
            var toileALEcran = new Vector2(largeur * r.hauteurDeReference / hauteur, r.hauteurDeReference);
            var textes = new List<(string nom, float voulue, Rect boite)>();
            var blocs = new List<(string nom, Rect boite)>();
            foreach (var texte in new[] { titreDuRepertoire, compteDuRepertoire, retourDuRepertoire }.Concat(nomsDuRepertoire))
            {
                if (texte == null) continue;
                string nom = texte.text.Length > 0 ? texte.text : texte.name;
                var boite = BoiteDeLaPage(texte.rectTransform);
                textes.Add((nom, texte.preferredHeight, boite));
                if (!nomsDuRepertoire.Contains(texte)) blocs.Add((nom, boite));
            }
            // Une place est sa case et son nom, d'un seul tenant.
            for (int i = 0; i < casesDuRepertoire.Count && i < nomsDuRepertoire.Count; i++)
            {
                var carre = BoiteDeLaPage(casesDuRepertoire[i].rectTransform);
                var nom = BoiteDeLaPage(nomsDuRepertoire[i].rectTransform);
                blocs.Add(("la place de " + TextesDuButin.NomALEcran(objetsDuRepertoire[i]), Rect.MinMaxRect(
                    Mathf.Min(carre.xMin, nom.xMin), Mathf.Min(carre.yMin, nom.yMin), Mathf.Max(carre.xMax, nom.xMax), Mathf.Max(carre.yMax, nom.yMax))));
            }
            var taille = pageDuRepertoire != null ? pageDuRepertoire.rectTransform.sizeDelta : Vector2.zero;
            return FautesDuRepertoire(taille, toileALEcran, objetsDuRepertoire.Count, textes, blocs);
        }

        // Les fautes de mise en page du répertoire : celles de toute page, puis un bloc (le titre, une place, le compte, le
        // retour) qui sort de la page ou en recouvre un autre. Une page sans objet ne prouve rien : c'est une faute.
        public static List<string> FautesDuRepertoire(Vector2 page, Vector2 toile, int objets, IEnumerable<(string nom, float voulue, Rect boite)> textes,
            IReadOnlyList<(string nom, Rect boite)> blocs)
        {
            var fautes = new List<string>();
            if (objets == 0) fautes.Add("la page n'a aucun objet : le contrôle ne prouve rien");
            fautes.AddRange(FautesDeMiseEnPage(page, toile, textes));
            for (int i = 0; i < blocs.Count; i++)
            {
                if (HorsDeLaPage(blocs[i].boite, page)) fautes.Add("« " + blocs[i].nom + " » sort de la page : " + blocs[i].boite + " dans " + page);
                for (int j = i + 1; j < blocs.Count; j++)
                    if (SeChevauchent(blocs[i].boite, blocs[j].boite))
                        fautes.Add("« " + blocs[i].nom + " » et « " + blocs[j].nom + " » se chevauchent : " + blocs[i].boite + " et " + blocs[j].boite);
            }
            return fautes;
        }

        // Ce qui ne tient pas sur la page, sur un écran de `largeur` × `hauteur` pixels : la toile y mesure la largeur de
        // l'écran fois la hauteur de référence sur sa hauteur, sur la hauteur de référence. La page doit être remplie.
        public List<string> FautesDeLaPage(int largeur, int hauteur)
        {
            var r = horloge.reglages;
            var toileALEcran = new Vector2(largeur * r.hauteurDeReference / hauteur, r.hauteurDeReference);
            var textes = new List<(string nom, float voulue, Rect boite)>();
            foreach (var texte in new[] { titreDeLaPage, retourDeLaPage }.Concat(textesDeLaPage))
            {
                if (texte == null) continue;
                var rect = texte.rectTransform;
                textes.Add((texte.text, texte.preferredHeight, new Rect(rect.anchoredPosition.x, -rect.anchoredPosition.y, rect.sizeDelta.x, rect.sizeDelta.y)));
            }
            var taille = page != null ? page.rectTransform.sizeDelta : Vector2.zero;
            var fautes = Fautes(taille, toileALEcran, textesDeLaPage.Count, textes);

            // Les icônes se mesurent dans le conteneur de leur colonne, posé depuis le coin haut gauche de la page.
            var colonne = conteneurDesIcones != null ? BoiteDeLaPage(conteneurDesIcones) : Rect.zero;
            var icones = new List<(string nom, Rect boite)>();
            foreach (var icone in iconesDeLaPage)
            {
                var rect = icone.image.rectTransform;
                var boite = new Rect(colonne.x + rect.anchoredPosition.x, colonne.y + colonne.height - rect.anchoredPosition.y, rect.sizeDelta.x, rect.sizeDelta.y);
                icones.Add(("l'icône « " + icone.donnee.dessin + (icone.signe != null ? " " + icone.signe.text : "") + " »", boite));
            }
            fautes.AddRange(FautesDesIcones(colonne, taille, icones));
            return fautes;
        }

        // Les fautes des icônes de la page : aucune icône ne prouve rien, et une icône qui sort de la colonne de gauche (un
        // signe long qui l'élargit trop) ou de la page est une faute. Les boîtes se mesurent depuis le coin haut gauche de la
        // page, comme celles des textes.
        public static List<string> FautesDesIcones(Rect colonne, Vector2 page, IReadOnlyList<(string nom, Rect boite)> icones)
        {
            var fautes = new List<string>();
            if (icones.Count == 0)
            {
                fautes.Add("la page n'a aucune icône : le contrôle ne prouve rien");
                return fautes;
            }
            foreach (var (nom, boite) in icones)
            {
                bool horsDeLaColonne = boite.xMin < colonne.xMin - JEU || boite.yMin < colonne.yMin - JEU || boite.xMax > colonne.xMax + JEU || boite.yMax > colonne.yMax + JEU;
                if (horsDeLaColonne) fautes.Add("« " + nom + " » sort de la colonne de gauche : " + boite + " dans " + colonne);
                if (HorsDeLaPage(boite, page)) fautes.Add("« " + nom + " » sort de la page : " + boite + " dans " + page);
            }
            return fautes;
        }

        // Les fautes de mise en page : une page plus large ou plus haute que la toile, un texte plus haut que la boîte qu'il
        // se réserve, une boîte qui sort de la page. Les boîtes se mesurent depuis le coin haut gauche de la page, en
        // unités de la toile. Une page sans commandes ni règles ne prouve rien : c'est une faute.
        public static List<string> Fautes(Vector2 page, Vector2 toile, int textesRemplis, IEnumerable<(string nom, float voulue, Rect boite)> textes)
        {
            var fautes = new List<string>();
            if (textesRemplis == 0) fautes.Add("la page n'a ni commande ni règle : le contrôle ne prouve rien");
            fautes.AddRange(FautesDeMiseEnPage(page, toile, textes));
            return fautes;
        }

        // Ce qui ne tient pas à la toile ou à la page, pour toute page : sa taille contre celle de la toile, chaque texte contre
        // la boîte qu'il se réserve et contre la page.
        static List<string> FautesDeMiseEnPage(Vector2 page, Vector2 toile, IEnumerable<(string nom, float voulue, Rect boite)> textes)
        {
            var fautes = new List<string>();
            if (page.x > toile.x) fautes.Add("la page, large de " + page.x + ", dépasse la toile, large de " + toile.x);
            if (page.y > toile.y) fautes.Add("la page, haute de " + page.y + ", dépasse la toile, haute de " + toile.y);
            foreach (var (nom, voulue, boite) in textes)
            {
                if (voulue > boite.height + JEU) fautes.Add("« " + nom + " » déborde : il lui faut " + voulue + " unités de haut, il en a " + boite.height);
                if (HorsDeLaPage(boite, page)) fautes.Add("« " + nom + " » sort de la page : " + boite + " dans " + page);
            }
            return fautes;
        }

        // Vrai si `boite`, mesurée depuis le coin haut gauche de la page, dépasse un de ses bords de plus que le jeu.
        static bool HorsDeLaPage(Rect boite, Vector2 page) =>
            boite.xMin < -JEU || boite.yMin < -JEU || boite.xMax > page.x + JEU || boite.yMax > page.y + JEU;

        // Vrai si `a` et `b` se recouvrent, dans les deux sens, de plus que le jeu.
        static bool SeChevauchent(Rect a, Rect b) =>
            a.xMin < b.xMax - JEU && b.xMin < a.xMax - JEU && a.yMin < b.yMax - JEU && b.yMin < a.yMax - JEU;

        static T Poser<T>(string nom, Transform parent) where T : Component
        {
            var objet = new GameObject(nom, typeof(RectTransform), typeof(T));
            objet.transform.SetParent(parent, false);
            return objet.GetComponent<T>();
        }

        // Ses enfants s'empilent de haut en bas, à la largeur de l'objet et chacun à la hauteur de son texte.
        static void Empiler(GameObject objet, float ecart, RectOffset marges)
        {
            var pile = objet.AddComponent<VerticalLayoutGroup>();
            pile.padding = marges;
            pile.spacing = ecart;
            pile.childAlignment = TextAnchor.UpperCenter;
            pile.childControlWidth = true;
            pile.childControlHeight = true;
            pile.childForceExpandWidth = true;
            pile.childForceExpandHeight = false;
        }

        // L'objet garde `hauteur` unités dans sa pile, quoi qu'il contienne.
        static void Reserver(GameObject objet, float hauteur)
        {
            var place = objet.AddComponent<LayoutElement>();
            place.minHeight = hauteur;
            place.preferredHeight = hauteur;
        }

        // Un texte centré, qui revient à la ligne dans sa largeur et déborde en hauteur plutôt que de se couper : un
        // texte trop long se voit.
        static Text Ecrire(string nom, Transform parent, int taille, Color couleur)
        {
            var texte = Poser<Text>(nom, parent);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = taille;
            texte.color = couleur;
            texte.alignment = TextAnchor.MiddleCenter;
            texte.supportRichText = true;
            texte.horizontalOverflow = HorizontalWrapMode.Wrap;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.raycastTarget = false;
            return texte;
        }

        // Une flèche ◄ ou ►, posée au bord gauche (`cote` 0) ou droit (1) du nom d'une ligne de réglage, sur toute sa
        // hauteur.
        static Text Fleche(string nom, RectTransform ligne, string signe, float cote, ReglagesDuTemps r)
        {
            var fleche = Ecrire(nom, ligne, r.tailleDuTexteDeLEcran, r.couleurDuChoix);
            fleche.text = signe;
            var rect = fleche.rectTransform;
            rect.anchorMin = new Vector2(cote, 0);
            rect.anchorMax = new Vector2(cote, 1);
            rect.pivot = new Vector2(cote, MILIEU.y);
            rect.sizeDelta = new Vector2(r.largeurDesFleches, 0);
            rect.anchoredPosition = Vector2.zero;
            return fleche;
        }

        // Le témoin du temps : un disque centré dans une rangée de la ligne, haute de sa taille quand il bat le plus fort.
        Image PoserLeTemoin(RectTransform ligne, ReglagesDuTemps r)
        {
            var rangee = new GameObject("Rangée du témoin", typeof(RectTransform));
            rangee.transform.SetParent(ligne, false);
            Reserver(rangee, r.tailleDuTemoin * (1 + r.amplitudeDuBattement));

            if (disque == null) disque = Disque(Mathf.Max(1, Mathf.CeilToInt(r.tailleDuTemoin + r.tailleDuTemoin)));
            var image = Poser<Image>("Témoin du temps", rangee.transform);
            image.sprite = disque;
            image.raycastTarget = false;
            image.color = r.couleurDuTemoinEteint;
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = MILIEU;
            rect.sizeDelta = new Vector2(r.tailleDuTemoin, r.tailleDuTemoin);
            rect.anchoredPosition = Vector2.zero;
            return image;
        }

        // Un disque blanc plein de `cote` pixels de côté, au bord adouci sur un pixel.
        static Sprite Disque(int cote)
        {
            var texture = new Texture2D(cote, cote, TextureFormat.RGBA32, false) { name = "Disque du témoin", wrapMode = TextureWrapMode.Clamp };
            var centre = new Vector2(cote, cote) * MILIEU.x;
            var pixels = new Color[cote * cote];
            for (int y = 0; y < cote; y++)
                for (int x = 0; x < cote; x++)
                    pixels[y * cote + x] = new Color(1, 1, 1, Mathf.Clamp01(centre.x - Vector2.Distance(new Vector2(x, y) + MILIEU, centre)));
            texture.SetPixels(pixels);
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, cote, cote), MILIEU);
            sprite.name = texture.name;
            return sprite;
        }

        // Le témoin bat sur le temps entendu : le battement de l'anneau, lu sur l'horloge audio à l'échantillon joué moins
        // le décalage du joueur. Il grossit et s'éclaire sur le temps, puis revient au repos. Sans morceau qui joue, ou
        // pendant une mesure, il reste au repos : la mesure ne montre aucun temps à l'image.
        public void ActualiserLeTemoin()
        {
            if (!Ouvert || temoin == null || horloge == null || horloge.reglages == null) return;
            var r = horloge.reglages;
            float battement = 0;
            var preferences = Preferences();
            if (horloge.Commence && preferences != null && !CalibrageEnCours)
            {
                var h = horloge.Horloge;
                battement = AnneauDuTemps.Battement(h, EchantillonDuTemoin(horloge.EchantillonsJoues, preferences.DecalageMs, h.Frequence), r.dureeDuBattement);
            }
            BattementDuTemoin = battement;
            float taille = 1 + r.amplitudeDuBattement * battement;
            temoin.rectTransform.localScale = new Vector3(taille, taille, 1);
            temoin.color = Color.Lerp(r.couleurDuTemoinEteint, r.couleurDuChoix, battement);
        }

        // Recalcule les textes de la pause, les pose dans la toile et la remet en page : un clic de la même image
        // trouve déjà les lignes à leur place.
        public void Actualiser()
        {
            var preferences = Preferences();
            if (preferences == null || horloge.reglages == null)
            {
                texte = TITRE + "\nLes réglages du temps manquent";
                return;
            }
            var r = horloge.reglages;
            string combat = PhraseDuCombatSuspendu();
            var morceaux = new List<string> { TITRE, combat };
            if (titre != null) titre.text = TITRE;
            if (phraseDuCombat != null) phraseDuCombat.text = combat;
            string portes = LesEmplacements();
            if (portes.Length > 0) morceaux.Add(portes);
            if (emplacements != null) emplacements.text = portes;
            string contraintes = run != null ? TextesDesContraintes.RangeeDeLaPause(run.Contraintes) : "";
            if (contraintes.Length > 0) morceaux.Add(contraintes);
            if (rangeeDesContraintes != null)
            {
                rangeeDesContraintes.text = contraintes;
                rangeeDesContraintes.gameObject.SetActive(contraintes.Length > 0);
            }
            for (int i = 0; i < NOMS.Length; i++)
            {
                var ligne = (LigneDeLEcran)i;
                bool choisie = Ligne == ligne;
                string nom = (choisie ? MARQUE : "") + Nom(ligne, preferences, r);
                string phrase = Phrase(ligne, preferences, r);
                morceaux.Add(nom);
                if (phrase != null) morceaux.Add(phrase);
                if (noms[i] != null)
                {
                    noms[i].text = nom;
                    noms[i].color = choisie ? r.couleurDuChoix : r.couleurDuTexte;
                    noms[i].fontStyle = choisie ? FontStyle.Bold : FontStyle.Normal;
                }
                if (phrases[i] != null) phrases[i].text = phrase ?? "";
                // Le fond de survol ne s'allume que sur la ligne choisie : une seule ligne est désignée à la fois.
                if (fonds[i] != null) fonds[i].color = Ouvert && choisie && LigneSurvolee == ligne ? r.couleurDuSurvol : Color.clear;
                if (flechesGauches[i] != null) flechesGauches[i].color = AuBout(ligne, -1, preferences, r) ? r.couleurDeLaFlecheEteinte : r.couleurDuChoix;
                if (flechesDroites[i] != null) flechesDroites[i].color = AuBout(ligne, 1, preferences, r) ? r.couleurDeLaFlecheEteinte : r.couleurDuChoix;
            }
            string touches = LigneDesTouches();
            morceaux.Add(touches);
            if (aide != null) aide.text = touches;
            texte = string.Join("\n", morceaux);

            if (panneau != null && panneau.gameObject.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(panneau.rectTransform);
            ActualiserLeTemoin();
        }

        // La phrase sous le titre : le combat est suspendu, ce que vaut le combo du héros et ce qu'il risque à la reprise,
        // lus sur le combo, qui ne bouge pas tant que la pause est ouverte : les temps qui restent avant qu'il commence à
        // retomber, ou, s'il retombe déjà, ce que chaque temps lui retire ; rien à combo nul. Sans combo relié, elle ne dit
        // pas de nombre, et un avertissement le déclare une fois.
        string PhraseDuCombatSuspendu()
        {
            if (combo != null && combo.reglages != null) return PHRASE_DU_COMBAT + PhraseDuCombo(combo.Valeur, combo.TempsAvantLErosion, combo.reglages.erosionParTemps);
            if (!comboManquantDit)
            {
                comboManquantDit = true;
                Debug.LogWarning("PAUSE : aucun combo relié à " + name + " : la pause ne dit pas ce que vaut le combo");
            }
            return PHRASE_DU_COMBAT;
        }

        // Chaque emplacement du butin et ce qu'il porte, une rangée chacun : « arme : lance a bobine », « armure : rien ».
        // Vide sans équipement ni réglages du butin reliés, ou si le butin n'est pas lu.
        string LesEmplacements()
        {
            var butin = equipement != null && reglagesDuButin != null ? equipement.Butin : null;
            if (butin == null) return "";
            return string.Join("\n", butin.Emplacements.Select(emplacement =>
            {
                var porte = equipement.Porte(emplacement);
                return string.Format(EMPLACEMENT_PORTE, emplacement, porte != null ? TextesDuButin.NomALEcran(porte) : TextesDuButin.RIEN);
            }));
        }

        // Ce que la phrase du combat suspendu dit du combo : sa valeur, puis son délai en temps tant qu'il en reste, ou son
        // érosion par temps quand il n'en reste plus ; la valeur seule à combo nul.
        static string PhraseDuCombo(int valeur, int tempsAvantLErosion, int erosionParTemps)
        {
            if (valeur <= 0) return string.Format(COMBO_GARDE, valeur);
            if (tempsAvantLErosion > 0) return string.Format(COMBO_EN_DELAI, valeur, tempsAvantLErosion);
            return string.Format(COMBO_QUI_RETOMBE, valeur, erosionParTemps);
        }

        // Vrai si le réglage de `ligne` est au bout de sa plage du côté de `sens` (-1 vers le bas, 1 vers le haut) : un
        // cran de plus ne le changerait pas.
        public static bool AuBout(LigneDeLEcran ligne, int sens, PreferencesDuTemps preferences, ReglagesDuTemps r)
        {
            if (ligne == LigneDeLEcran.Tolerance)
                return sens < 0 ? preferences.DemiFenetreMs <= r.demiFenetreMin : preferences.DemiFenetreMs >= r.demiFenetreMax;
            if (ligne == LigneDeLEcran.RetardDuSon)
                return sens < 0 ? preferences.DecalageMs <= -r.decalageMax : preferences.DecalageMs >= r.decalageMax;
            if (ligne == LigneDeLEcran.BattementAuSol)
                return sens < 0 ? !preferences.BattementAuSol : preferences.BattementAuSol;
            if (ligne == LigneDeLEcran.ChiffresDesDegats)
                return sens < 0 ? !preferences.ChiffresAffiches : preferences.ChiffresAffiches;
            return true;
        }

        // Le nom de la ligne, et ses millisecondes en petit derrière lui ; pour le battement au sol et les chiffres des
        // dégâts, leur état.
        string Nom(LigneDeLEcran ligne, PreferencesDuTemps preferences, ReglagesDuTemps r)
        {
            switch (ligne)
            {
                case LigneDeLEcran.Tolerance:
                    return NOMS[(int)ligne] + Petit(string.Format(NOM_DE_LA_TOLERANCE, preferences.DemiFenetreMs), r);
                case LigneDeLEcran.RetardDuSon:
                    return NOMS[(int)ligne] + Petit(string.Format(FORMAT_DU_RETARD, preferences.DecalageMs), r);
                case LigneDeLEcran.BattementAuSol:
                    return string.Format(NOM_DU_BATTEMENT, NOMS[(int)ligne], preferences.BattementAuSol ? BATTEMENT_AFFICHE : BATTEMENT_CACHE);
                case LigneDeLEcran.ChiffresDesDegats:
                    return string.Format(NOM_DES_CHIFFRES, NOMS[(int)ligne], preferences.ChiffresAffiches ? CHIFFRES_AFFICHES : CHIFFRES_CACHES);
                case LigneDeLEcran.Quitter:
                    return ConfirmationDeQuitter ? CONFIRMER : NOMS[(int)ligne];
                default:
                    return NOMS[(int)ligne];
            }
        }

        static string Petit(string texte, ReglagesDuTemps r) => string.Format("  <size={0}>{1}</size>", r.tailleDesMillisecondes, texte);

        // La phrase en mots de joueur sous une ligne de réglage : ce qu'elle change, sa plage et sa valeur de départ ;
        // pour le retard, pendant et après une mesure, où elle en est. Nulle pour les autres lignes.
        string Phrase(LigneDeLEcran ligne, PreferencesDuTemps preferences, ReglagesDuTemps r)
        {
            switch (ligne)
            {
                case LigneDeLEcran.Tolerance:
                    return PHRASE_DE_LA_TOLERANCE + "\n" + string.Format(PLAGE_DE_LA_TOLERANCE, r.demiFenetreMin, r.demiFenetreMax, r.demiFenetreDeDepart);
                case LigneDeLEcran.RetardDuSon:
                    if (CalibrageEnCours) return string.Format(PHRASE_DES_APPUIS, TouchesDeLaMesure(), TapesFaites, r.tapesDuCalibrage);
                    if (CalibrageRefuse) return string.Format(PHRASE_DU_REFUS, DispersionMesuree, r.dispersionMaxDuCalibrage);
                    if (CalibrageReussi) return string.Format(PHRASE_DE_LA_REUSSITE, preferences.DecalageMs);
                    string sens = SensDuRetard(r);
                    return string.Format(PHRASE_DU_RETARD, r.tapesDuCalibrage) + "\n" + (sens != null ? sens + "\n" : "")
                        + string.Format(PLAGE_DU_RETARD, -r.decalageMax, r.decalageMax, r.decalageDeDepart);
                default:
                    return null;
            }
        }

        // Le sens du réglage à la main, dit depuis le témoin : s'il bat avant le son, aller vers le signe qui le fait battre
        // plus tard ; s'il bat après, vers l'autre. Le signe sort du calcul du témoin, jamais d'un choix écrit ici. Quand un
        // cran ne déplace pas le témoin d'un échantillon (un pas non réglé, aucune fréquence connue), le sens n'est pas
        // connu : la phrase n'en dit rien plutôt que de deviner.
        string SensDuRetard(ReglagesDuTemps r)
        {
            int frequence = horloge.Horloge != null ? horloge.Horloge.Frequence : AudioSettings.outputSampleRate;
            const long JOUES = (long)uint.MaxValue + 1;
            if (EchantillonDuTemoin(JOUES, r.pasDuDecalage, frequence) == EchantillonDuTemoin(JOUES, 0, frequence)) return null;
            bool plusPositifEstPlusTard = UnDecalagePlusGrandFaitBattrePlusTard(r.pasDuDecalage, frequence);
            return string.Format(SENS_DU_RETARD, plusPositifEstPlusTard ? PLUS : MOINS, plusPositifEstPlusTard ? MOINS : PLUS);
        }

        // L'échantillon que le témoin lit : l'échantillon joué moins le décalage du joueur, en échantillons. Un décalage
        // plus grand fait lire un échantillon plus ancien.
        public static long EchantillonDuTemoin(long echantillonsJoues, float decalageMs, int frequence) =>
            echantillonsJoues - (long)Math.Round(TimeSpan.FromMilliseconds(decalageMs).TotalSeconds * frequence);

        // Vrai si un décalage plus grand (d'un cran de `pasMs`) fait battre le témoin plus tard : il lit alors un échantillon
        // plus ancien. Calculé de `EchantillonDuTemoin`, à un échantillon joué et un décalage quelconques.
        public static bool UnDecalagePlusGrandFaitBattrePlusTard(float pasMs, int frequence)
        {
            const long JOUES = (long)uint.MaxValue + 1;
            return EchantillonDuTemoin(JOUES, pasMs, frequence) < EchantillonDuTemoin(JOUES, 0, frequence);
        }

        // Ce qu'un appui de la mesure accepte, tiré des liaisons réelles : « bouton du bas, Espace, Entrée ou clic ».
        public string TouchesDeLaMesure()
        {
            var touches = EntreesDuTemps.Noms(Entrees.Valider, Entrees.Clic);
            if (touches.Count <= 1) return string.Join("", touches);
            return string.Join(", ", touches.GetRange(0, touches.Count - 1)) + " ou " + touches[touches.Count - 1];
        }

        // Ce que chaque geste de la pause demande, tiré des liaisons réelles des entrées : choisir, changer, valider,
        // reprendre, une ligne chacun.
        public string LigneDesTouches()
        {
            var e = Entrees;
            return string.Join("\n",
                "Choisir : " + EntreesDuTemps.Decrire(e.Monter, e.Descendre, e.Stick),
                "Changer : " + EntreesDuTemps.Decrire(e.Gauche, e.Droite, e.Molette) + ", " + EntreesDuTemps.Decrire(e.Clic) + " sur " + GAUCHE + " " + DROITE,
                "Valider : " + EntreesDuTemps.Decrire(e.Valider, e.Clic),
                "Reprendre : " + EntreesDuTemps.Decrire(e.Ouvrir, e.Reprendre));
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
