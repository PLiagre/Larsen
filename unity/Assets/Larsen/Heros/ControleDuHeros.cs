using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le héros en scène : il lit les entrées de l'image, les donne à l'automate (`Heros`), déplace son corps
    // (un CharacterController) et porte ses coups.
    //   - Les pressions de l'image passent à l'automate avant le pas de temps : l'action part à cette image. Une
    //     pression acceptée lève l'arrêt sur image.
    //   - Une pression que l'état du héros refuse (l'attaque, la spéciale, le dash, la parade ; l'ultime seulement
    //     chargé) est gardée (`AppuiGarde`) : elle vieillit des secondes de l'image, arrêt sur image compris, et part à la
    //     première image où l'automate l'accepte, après son pas, tant qu'elle n'a pas passé la fenêtre de l'appui gardé
    //     (sous son plafond) ; au-delà, elle est perdue. Rien n'est retardé : une pression qui peut partir part dans
    //     l'appel. Un seul appui attend, le dernier pressé ; toute action qui part l'efface, la chute, la relance et les
    //     entrées coupées aussi.
    //   - Sans visée à la souris, l'attaque tourne vers la cible touchable la plus proche, à la portée de l'aimantation et
    //     dans son cône autour du stick (ou du regard), d'au plus l'angle d'aimantation sous son plafond (`Tourner`). Hors
    //     du cône, rien ne tourne ; l'aimantation ne déplace jamais le héros. Un appui gardé s'aimante quand il part.
    //   - Le stick se lit par rapport à la caméra : pousser vers le haut fait monter le héros à l'écran.
    //   - Le pas de temps du héros passe par l'arrêt sur image : pendant l'arrêt, il ne bouge ni ne vieillit.
    //   - Pendant le dash, le corps du héros ignore celui des cibles (il les traverse), jamais celui des bords.
    //   - Pendant la fenêtre d'un coup, chaque cible à portée est touchée une fois par coup : l'attaque dans sa part de
    //     disque, la spéciale dans la sienne, plus longue et plus large, l'ultime tout autour du héros, dans son rayon.
    //   - Chaque coup a sa ligne d'impact (`LigneDe`) : le coup de l'attaque en cours, qui porte la sienne, la spéciale et
    //     l'ultime portés (`ReglagesDuHeros.ImpactDe`), le coup ennemi bloqué ou renvoyé (`Defendre`) et le coup reçu
    //     (`Recevoir`). Elle arrête l'image (sauf « aucun arrêt »), fait trembler la caméra et allume l'éclat d'impact
    //     là où elle le dit (sauf « aucun éclat »), blanc atténué :
    //     jamais la couleur du danger, réservée aux attaques ennemies. L'arrêt et la secousse sont bornés par leurs
    //     plafonds, l'éclat par la taille maximale des effets. Un coup porté rend son impact une fois, à l'image où il
    //     touche pour la première fois, sur la première cible touchée ; chaque cible touchée compte un coup porté. Deux
    //     impacts de suite ne s'additionnent pas. Chaque impact rendu est annoncé (`UnImpactEstRendu`), avec sa ligne. Le
    //     temps n'entre pas dans le choix d'une ligne : un coup hors du temps a la même qu'un coup sur le temps.
    //   - Chaque cible qu'un coup porté touche reçoit, avec ses dégâts, ce que la ligne du coup fait à son corps (`CoupPorte`) :
    //     la force, le sens, la part du recul sous son plafond et l'arrêt sous son plafond. L'arrêt est partagé : la cible se
    //     fige comme le héros, et une pression acceptée ne lève que l'arrêt du héros.
    //   - Le coup de l'attaque fait partir de chaque cible touchée ses éclats par cible (`Eclats`), dans le sens du coup, sans
    //     que le coup entier passe le plafond d'éclats par coup ; sa traînée de lame (`Lame`) suit le coup figé à la
    //     pression. Leur rendu (`Traces`) est posé à part dans le monde. Ils ne changent rien à ce que fait le héros.
    //   - Chaque cible qu'un coup porté touche est annoncée (`UneCibleEstTouchee`) ; celle qu'un coup porté ou renvoyé
    //     vient de rendre intouchable (un ennemi tombé, le boss vaincu) l'est aussi (`UneCibleEstAbattue`). Un ennemi abattu
    //     qui éclate l'annonce par lui (`AnnoncerLEclatement`, `UnEnnemiEclate`).
    //   - Chaque coup de l'attaque (un coup de la suite, le coup de dash) et la spéciale annoncent leur départ
    //     (`UnCoupPart`), avec le sifflement de leur lame, à l'image où ils partent : un appui gardé à l'image où il part,
    //     un appui refusé jamais. L'ultime ne l'annonce pas : il n'a que sa banque. Le temps n'y entre pas.
    //   - Il compte ses pas (`Images`), pour qu'un son ne parte qu'une fois par image.
    //   - Chaque pression est jugée sur l'horloge du morceau à l'image de la pression, et annoncée (`UnGesteEstJuge`)
    //     quand son action part : un appui gardé porte le jugement de sa pression, pas celui de l'image où il part. Le
    //     jugement ne retarde, n'annule ni n'abrège rien. L'attaque,
    //     la spéciale et l'ultime gardent le jugement de leur pression jusqu'à leur coup : sur le temps, il porte ses
    //     dégâts plus le bonus des réglages du temps ; hors du temps, ou sans morceau, ses dégâts, entiers.
    //   - Un geste sur le temps charge l'ultime d'un cran, sauf l'ultime lui-même, qui se vide en partant ; un geste
    //     hors du temps ne change pas sa charge.
    //   - La parade et le dash retiennent le temps de leur dernière pression si elle était sur le temps, -1 sinon :
    //     c'est ce temps qu'une attaque ennemie compare au sien. Le jugement n'enlève rien au geste.
    //   - Le héros a ses points de vie. Un coup reçu (`Recevoir`) en retire ses dégâts, l'éclaire en blanc et rend la
    //     ligne d'impact du coup reçu : jamais la couleur du danger. Il annonce chaque coup reçu (`UnCoupEstRecu`). À zéro, il
    //     tombe et l'annonce une seule fois (`EstTombe`). Tombé, il ne marche plus, ses pressions ne font rien, et le
    //     combat autour de lui est suspendu, que la pause soit ouverte ou non. Il retient qui a porté le dernier coup
    //     reçu, si celui qui frappe le dit. `Relever` le remet à son état de départ, là où on le pose. `Soigner` lui
    //     rend tous ses points de vie, ou les points qu'on lui dit sans dépasser sa vie, et rien d'autre : la run s'en sert
    //     à l'entrée d'une halte, le seul soin du jeu.
    //   - Les contraintes de la run (`Contraintes`, que la run donne à son départ et retire à sa clôture) ajoutent leurs
    //     points à chaque coup reçu qui retire de la vie, jamais à un coup qui ne coûte rien. Sans run, aucun.
    //   - Ce qu'il porte (`equipement`) change ses gestes, des effets que le cœur borne : des points au coup de l'attaque,
    //     avant le bonus du temps (la spéciale et l'ultime ne changent pas), des mètres au dash, des crans en moins sur la
    //     charge qu'il faut à l'ultime. Le genre de l'arme portée change l'attaque : ses durées, sa portée, son demi-angle,
    //     ses dégâts, et si elle enchaîne. Les effets et le genre se posent sur l'automate avant chaque pression et chaque
    //     pas : un objet équipé au seuil compte dès le geste suivant, et l'attaque déjà partie garde ce qui était porté à
    //     sa pression. Le hors-temps n'est jamais puni : l'effet s'ajoute pareil sur le temps et hors du temps. Sans
    //     équipement, ou sans genre porté, chaque chiffre est celui de `reglages`.
    //   - Il retient de quoi dessiner la traînée du dash (`EffetsDuHeros`), sans rien changer à ce qu'il fait : d'où le dash
    //     est parti (`DepartDuDash`, posé quand un dash part, un dash gardé compris), où le héros était à son dernier pas de
    //     dash (`FinDuDash`, tenu à jour tant que l'automate est en dash, donc figé là où une attaque coupe le dash), et le
    //     temps de l'image passé depuis (`DepuisLaFinDuDash`) : -1 tant qu'aucun dash n'est parti et après `Relever`, 0
    //     pendant le dash, puis le `dt` brut de chaque pas, arrêt sur image compris, que le dash ait fini ou été coupé.
    //   - Chaque cible qu'un coup porté touche reçoit son chiffre des dégâts (`Chiffres`) : les dégâts qu'elle encaisse,
    //     bonus du temps et du butin compris, à l'échelle et dans l'or du coup. Chaque coup reçu qui retire de la vie écrit
    //     « −N » au-dessus du héros, N étant les points perdus fois `valeurDUnPointDeVie` : un coup bloqué, renvoyé ou
    //     traversé ne passe pas par `Recevoir` et n'écrit rien. Les préférences du joueur qui cachent les chiffres n'en
    //     font fabriquer aucun. Les chiffres ne changent rien à ce que fait le héros.
    //   - Ses gestes (`GestesDuHeros`) sont posés au démarrage : ils lisent l'automate et posent son squelette ou son
    //     habit, sans rien changer à ce qu'il fait, ni au corps qui touche.
    // Tous les chiffres viennent de `reglages`, des réglages du temps de `horloge` et du fichier d'objets de `equipement`.
    // Des réglages dont l'attaque ne peut pas jouer (`ReglagesDuHeros.Fautes` : une suite vide, un coup non réglé) sont
    // refusés au démarrage, nommés au journal, et le héros reste éteint. Une ligne de son non réglée
    // (`ReglagesDuHeros.FautesDesSons`) est nommée au journal, en avertissement, et le héros joue.
    [RequireComponent(typeof(CharacterController))]
    public sealed class ControleDuHeros : MonoBehaviour
    {
        public ReglagesDuHeros reglages;
        [Tooltip("l'éclat d'impact, éteint hors d'un coup porté")]
        public Renderer eclat;
        [Tooltip("la caméra dont le stick et la souris prennent le repère ; la principale si vide")]
        public Camera vue;
        [Tooltip("le morceau sur lequel les gestes se jugent ; sans lui, aucun geste n'est sur le temps")]
        public HorlogeDuMorceau horloge;
        [Tooltip("ce que le héros porte ; sans lui, aucun objet ne change ses gestes")]
        public EquipementDuHeros equipement;

        // Un geste vient de partir, jugé à sa pression.
        public event Action<GesteDuHeros> UnGesteEstJuge;
        // Un coup vient d'être reçu, de tant de dégâts.
        public event Action<int> UnCoupEstRecu;
        // Les points de vie viennent de tomber à zéro.
        public event Action EstTombe;
        // Un coup vient de rendre son impact, avec sa ligne telle que les réglages la donnent.
        public event Action<CoupRendu, ImpactDUnCoup> UnImpactEstRendu;
        // Un coup du héros vient de toucher cette cible : chaque cible touchée l'annonce, une fois par coup.
        public event Action<Cible> UneCibleEstTouchee;
        // Cette cible vient de ne plus pouvoir être touchée sous un coup du héros, porté ou renvoyé : elle est abattue.
        public event Action<Cible> UneCibleEstAbattue;
        // Un coup de l'attaque (un coup de la suite ou le coup de dash) ou la spéciale vient de partir, avec le sifflement de
        // sa lame tel que les réglages le donnent ; l'ultime ne l'annonce pas.
        public event Action<ActionDuHeros, LigneDeSon> UnCoupPart;
        // Un ennemi que son coup a abattu vient d'éclater.
        public event Action<ControleDeLEnnemi> UnEnnemiEclate;

        Heros automate;
        readonly AppuiGarde appui = new AppuiGarde();
        bool coupSurLeTemps;
        // Un morceau a jugé la pression du coup en cours : sans lui, le coup n'est ni sur le temps ni hors du temps.
        bool coupJuge;
        int pointsPerdus;
        bool suspenduParUnEcran;
        float eclairRestant;
        MaterialPropertyBlock eclaire;
        EntreesDuHeros entrees;
        CharacterController corps;
        readonly ArretSurImage arret = new ArretSurImage();
        float eclatRestant;
        // Le numéro du dernier coup porté qui a rendu son impact (`Heros.NumeroDAttaque`) : un coup ne le rend qu'une fois.
        int coupRendu;

        public Heros Automate => automate ?? (automate = new Heros(reglages) { Effets = Effets, Genre = Genre });
        // Ce que l'équipement porté ajoute aux gestes, borné par le cœur ; aucun effet sans équipement ou sans butin lu.
        public EffetsDuButin Effets => EffetsDuButin.De(equipement);
        // Le genre de l'arme portée ; nul sans équipement, sans butin lu, ou sans arme qui en nomme un.
        public GenreDArme Genre => equipement != null && equipement.Equipement != null ? equipement.Equipement.Genre : null;
        public ArretSurImage Arret => arret;
        public Tremblement Tremblement { get; } = new Tremblement();
        public CharacterController Corps => corps != null ? corps : (corps = GetComponent<CharacterController>());
        public int CoupsPortes { get; private set; }
        public int CoupsRecus { get; private set; }
        // Les images du héros : une de plus à chaque pas (`Avancer`), depuis sa création ; la relance ne le remet pas à zéro.
        public int Images { get; private set; }
        // Le dernier coup qui a rendu son impact ; nul avant le premier et après la relance.
        public CoupRendu? DernierImpact { get; private set; }
        // Ce que le dernier coup porté a fait au corps de la dernière cible touchée : sa force, son sens, sa part du recul et
        // son arrêt, sous leurs plafonds ; sans force (`NonReglee`) avant le premier et après la relance.
        public CoupPorte DernierCoupPorte { get; private set; }
        // Ce qui a porté le dernier coup reçu, tel que l'écran le nomme ; nul si personne ne l'a dit.
        public string DernierCoupRecu { get; private set; }
        public int PointsDeVie => Mathf.Max(0, reglages.pointsDeVie - pointsPerdus);
        public bool Tombe => PointsDeVie == 0;
        public bool Eclaire => eclairRestant > 0;
        // Le temps du morceau de la dernière parade et du dernier dash pressés, s'ils étaient sur le temps ; -1 sinon,
        // tant qu'aucun n'est parti, ou quand le morceau a changé depuis : un temps de l'ancien morceau ne vaut rien sur
        // le nouveau.
        public long TempsDeLaDerniereParade => DuMorceauEnCours(tempsDeLaParade, morceauDeLaParade);
        public long TempsDuDernierDash => DuMorceauEnCours(tempsDuDash, morceauDuDash);
        long tempsDeLaParade = -1;
        long tempsDuDash = -1;
        // Où le dernier dash est parti, où le héros était à son dernier pas de dash, et le temps de l'image passé depuis
        // (-1 : aucun dash). La traînée du dash les lit ; ils vivent en temps de l'image, comme l'éclat.
        public Vector3 DepartDuDash { get; private set; }
        public Vector3 FinDuDash { get; private set; }
        public float DepuisLaFinDuDash { get; private set; } = -1;
        // Un dash gardé vient de partir dans ce pas : son départ se pose une fois le corps déplacé.
        bool departDuDashGardeAPoser;
        // Le numéro du morceau sur lequel chacun a été pressé.
        int morceauDeLaParade;
        int morceauDuDash;
        // Les entrées du héros, créées à la première demande.
        public EntreesDuHeros Entrees
        {
            get
            {
                if (entrees == null) entrees = new EntreesDuHeros();
                return entrees;
            }
        }
        public bool EntreesCoupees { get; private set; }
        // Les chiffres des contraintes de la run en cours, que la run pose et retire ; aucun hors d'une run. Non
        // sérialisés : la scène ne les porte pas.
        public ChiffresDesContraintes Contraintes
        {
            get => contraintes;
            set => contraintes = value ?? ChiffresDesContraintes.Aucune;
        }
        ChiffresDesContraintes contraintes = ChiffresDesContraintes.Aucune;

        Camera Vue => vue != null ? vue : Camera.main;

        void Awake()
        {
            if (reglages == null)
            {
                Debug.LogError("HÉROS : aucun réglage sur " + name);
                enabled = false;
                return;
            }
            var fautes = reglages.Fautes();
            if (fautes.Count > 0)
            {
                Debug.LogError("HÉROS : réglages refusés sur " + name + " : " + string.Join(" ; ", fautes));
                enabled = false;
                return;
            }
            _ = Gestes;
            _ = Traces;
            var fautesDesChiffres = reglages.FautesDesChiffres();
            if (fautesDesChiffres.Count > 0)
                Debug.LogError("HÉROS : ces coups n'écriront pas leurs dégâts, sur " + name + " : " + string.Join(" ; ", fautesDesChiffres));
            var fautesDesSons = reglages.FautesDesSons();
            if (fautesDesSons.Count > 0)
                Debug.LogWarning(PHRASE_SONS_NON_REGLES + name + " : " + string.Join(" ; ", fautesDesSons));
            PreparerLesChiffres();
        }

        // Le début de ce que le journal dit d'une ligne de son non réglée : elle reste muette, le héros joue.
        public const string PHRASE_SONS_NON_REGLES = "HÉROS : ces sons resteront muets, sur ";

        // Les éclats du combat : ceux de ses coups portés, et ceux des ennemis qui éclatent ; une réserve au plafond des éclats
        // vivants, fabriquée à la première demande.
        public EclatsDuCombat Eclats => eclats ?? (eclats = new EclatsDuCombat(reglages.eclatsVivantsMaximaux));
        EclatsDuCombat eclats;
        // La traînée de lame de son attaque, menée par l'automate.
        public TraineeDeLame Lame { get; } = new TraineeDeLame();

        // Le rendu de la traînée et des éclats, posé à part dans le monde, dans la scène du héros, à la première demande : ni
        // son éclair ni ses gestes ne le touchent. Il part avec le héros.
        public TracesDuCoup Traces
        {
            get
            {
                if (traces != null) return traces;
                var objet = new GameObject("Traces du coup de " + name);
                if (gameObject.scene.IsValid() && objet.scene != gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(objet, gameObject.scene);
                traces = objet.AddComponent<TracesDuCoup>();
                traces.heros = this;
                return traces;
            }
        }
        TracesDuCoup traces;

        // Les chiffres des dégâts de ses coups portés et reçus, posés à part dans la scène du héros à la première demande :
        // ils partent avec lui. `ChiffresFabriques` est nul tant que personne ne les a demandés.
        public ChiffresDesDegats Chiffres
        {
            get
            {
                if (chiffres != null) return chiffres;
                var objet = new GameObject("Chiffres des dégâts de " + name);
                if (gameObject.scene.IsValid() && objet.scene != gameObject.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(objet, gameObject.scene);
                chiffres = objet.AddComponent<ChiffresDesDegats>();
                chiffres.heros = this;
                return chiffres;
            }
        }
        public ChiffresDesDegats ChiffresFabriques => chiffres;
        ChiffresDesDegats chiffres;

        // Fabrique d'avance la toile et les textes de ses chiffres (`ChiffresDesDegats.Preparer`), à son éveil : son premier
        // coup ne fabrique rien.
        public void PreparerLesChiffres() => Chiffres.Preparer();

        // Les préférences du joueur montrent les chiffres des dégâts ; sans morceau ou sans préférences, ils se montrent.
        public bool ChiffresAffiches
        {
            get
            {
                var preferences = horloge != null ? horloge.Preferences : null;
                return preferences == null || preferences.ChiffresAffiches;
            }
        }

        // Les gestes du héros sur son habit, posés au démarrage : ils suivent l'automate et ne le changent pas.
        public GestesDuHeros Gestes
        {
            get
            {
                if (gestes == null) gestes = GetComponent<GestesDuHeros>();
                if (gestes == null) gestes = gameObject.AddComponent<GestesDuHeros>();
                return gestes;
            }
        }
        GestesDuHeros gestes;

        void OnEnable()
        {
            if (!EntreesCoupees) Entrees.Activer();
        }

        void OnDisable() => entrees?.Couper();

        // Coupe les entrées du héros, ou les rend : un écran qui prend la main les coupe le temps qu'il est ouvert.
        // Coupées, les actions sont désactivées : le stick lit zéro et aucune pression n'arrive, le héros s'arrête,
        // et le temps du jeu continue de passer. Rendues, elles ne s'activent que si le héros est actif.
        public void CouperLesEntrees(bool coupees)
        {
            EntreesCoupees = coupees;
            if (coupees) appui.Effacer();
            if (coupees) Entrees.Couper();
            else if (isActiveAndEnabled) Entrees.Activer();
        }

        // Suspend le combat autour du héros, ou le reprend : la pause le suspend le temps qu'elle est ouverte. Les ennemis
        // qui le visent le lisent : suspendu, aucun ne marche, ne décide ni ne résout un coup. Le héros tombé le suspend
        // par lui-même.
        public void SuspendreLeCombat(bool suspendu) => suspenduParUnEcran = suspendu;

        public bool CombatSuspendu => suspenduParUnEcran || Tombe;

        void OnDestroy()
        {
            entrees?.Dispose();
            entrees = null;
            if (chiffres != null)
            {
                if (Application.isPlaying) Destroy(chiffres.gameObject);
                else DestroyImmediate(chiffres.gameObject);
            }
            if (traces == null) return;
            if (Application.isPlaying) Destroy(traces.gameObject);
            else DestroyImmediate(traces.gameObject);
        }

        void Update() => JouerUneImage(Time.deltaTime);

        // Une image du jeu : les pressions que les entrées lisent à cette image partent, puis `dt` secondes passent.
        public void JouerUneImage(float dt)
        {
            var image = Entrees.Lire();
            if (Tombe)
            {
                Automate.Diriger(Vector2.zero);
                Avancer(dt);
                return;
            }
            Automate.Diriger(VersLeSol(image.marche));
            if (image.attaque) Commander(ActionDuHeros.Attaque, image.attaqueALaSouris ? Viser(image.pointeur) : Vector2.zero);
            if (image.speciale) Commander(ActionDuHeros.Speciale, image.specialeALaSouris ? Viser(image.pointeur) : Vector2.zero);
            if (image.dash) Commander(ActionDuHeros.Dash);
            if (image.parade) Commander(ActionDuHeros.Parade);
            if (image.ultime) Commander(ActionDuHeros.Ultime);
            Avancer(dt);
        }

        // Presse `action` tout de suite, comme le bouton du joueur : la pression est jugée sur l'horloge du morceau à cet
        // instant, et l'automate change d'état dans l'appel. `visee`, dans le plan du sol, oriente l'attaque ; zéro sinon.
        // Vrai si l'action part. Refusée par l'état du héros, la pression est gardée (`Appui`) et partira à la première
        // image où elle le peut, avant la fin de la fenêtre ; l'ultime ne se garde que chargé. Le héros tombé ne lance ni ne
        // garde rien.
        public bool Commander(ActionDuHeros action, Vector2 visee = default)
        {
            if (Tombe) return false;
            PoserLesEffets();
            var geste = Juger(action);
            int morceau = NumeroDuMorceau;
            if (Partir(action, visee, geste, morceau)) return true;
            if (action != ActionDuHeros.Ultime || Automate.UltimePret) appui.Garder(action, visee, geste, morceau);
            return false;
        }

        // La pression qui attend de partir ; rien n'attend tant que `Appui.Garde` est faux.
        public AppuiGarde Appui => appui;

        // Lance `action` si l'automate l'accepte, avec le jugement `geste` de sa pression et le morceau qui jouait alors :
        // l'attaque sans visée s'aimante d'abord vers la cible de son cône. Une action qui part efface l'appui gardé (la
        // dernière pression l'emporte), lève l'arrêt sur image, porte le bonus et la charge de sa pression, et s'annonce.
        bool Partir(ActionDuHeros action, Vector2 visee, GesteDuHeros geste, int morceau)
        {
            if (action == ActionDuHeros.Attaque && visee == Vector2.zero) visee = Aimanter();
            if (!Automate.Presser(action, visee)) return false;
            appui.Effacer();
            long temps = geste.SurLeTemps ? geste.Jugement.Indice : -1;
            if (action == ActionDuHeros.Attaque || action == ActionDuHeros.Speciale || action == ActionDuHeros.Ultime)
            {
                coupSurLeTemps = geste.SurLeTemps;
                coupJuge = geste.Juge;
            }
            if (action == ActionDuHeros.Parade)
            {
                tempsDeLaParade = temps;
                morceauDeLaParade = morceau;
            }
            if (action == ActionDuHeros.Dash)
            {
                tempsDuDash = temps;
                morceauDuDash = morceau;
                DepartDuDash = transform.position;
                FinDuDash = DepartDuDash;
                DepuisLaFinDuDash = 0;
            }
            if (geste.SurLeTemps && action != ActionDuHeros.Ultime) Automate.Charger();
            arret.Lever();
            Orienter();
            if (action == ActionDuHeros.Attaque) UnCoupPart?.Invoke(action, Automate.AttaqueEnCours.sifflement);
            else if (action == ActionDuHeros.Speciale) UnCoupPart?.Invoke(action, reglages.sifflementDeLaSpeciale);
            UnGesteEstJuge?.Invoke(geste);
            return true;
        }

        // `ennemi`, abattu, vient d'éclater : le héros l'annonce (`UnEnnemiEclate`), sans rien changer à ce qu'il fait.
        public void AnnoncerLEclatement(ControleDeLEnnemi ennemi) => UnEnnemiEclate?.Invoke(ennemi);

        // L'appui gardé vieillit de `dt` secondes de l'image ; s'il est encore dans sa fenêtre et que l'automate l'accepte,
        // il part, avec le jugement de sa pression.
        void LancerLAppuiGarde(float dt)
        {
            if (!appui.Garde) return;
            appui.Vieillir(dt, reglages.FenetreDeLAppuiGarde);
            if (!appui.Garde) return;
            var action = appui.Action;
            // Le corps ne se déplace qu'après : un dash gardé part d'où le héros sera à la fin de ce pas.
            if (Partir(action, appui.Visee, appui.Geste, appui.Morceau) && action == ActionDuHeros.Dash) departDuDashGardeAPoser = true;
        }

        // La visée aimantée d'une attaque pressée maintenant, sans souris : l'axe du stick, sinon le regard, tourné vers la
        // cible touchable la plus proche à la portée de l'aimantation et dans son cône, d'au plus l'angle d'aimantation. Zéro
        // quand aucune cible n'attire le coup : l'automate vise alors comme il le fait toujours.
        Vector2 Aimanter()
        {
            var axe = Automate.Direction.sqrMagnitude > 0 ? Automate.Direction.normalized : Automate.Regard;
            var ici = transform.position;
            Vector2 meilleure = Vector2.zero;
            float plusPres = float.PositiveInfinity;
            foreach (var cible in Cible.Toutes)
            {
                if (cible == null || !cible.isActiveAndEnabled || !cible.Touchable) continue;
                var vers3 = cible.transform.position - ici;
                var vers = new Vector2(vers3.x, vers3.z);
                float distance = vers.magnitude;
                if (!(distance > 0) || distance > reglages.porteeDeLAimantation || distance >= plusPres) continue;
                if (Mathf.Abs(Vector2.SignedAngle(axe, vers)) > reglages.demiAngleDuConeDAimantation) continue;
                plusPres = distance;
                meilleure = vers;
            }
            return meilleure == Vector2.zero ? Vector2.zero : Tourner(axe, meilleure, reglages.demiAngleDuConeDAimantation, reglages.AngleDAimantation);
        }

        // `axe` tourné vers `versLaCible` d'au plus `angleMaximal` degrés, si la cible est à `demiAngleDuCone` degrés de
        // l'axe au plus ; l'axe tel quel sinon. Rend une direction de longueur 1.
        public static Vector2 Tourner(Vector2 axe, Vector2 versLaCible, float demiAngleDuCone, float angleMaximal)
        {
            var depart = axe.normalized;
            if (versLaCible == Vector2.zero) return depart;
            float angle = Vector2.SignedAngle(depart, versLaCible);
            if (Mathf.Abs(angle) > demiAngleDuCone) return depart;
            float tour = Mathf.Clamp(angle, -angleMaximal, angleMaximal) * Mathf.Deg2Rad;
            float cos = Mathf.Cos(tour);
            float sin = Mathf.Sin(tour);
            return new Vector2(cos * depart.x - sin * depart.y, sin * depart.x + cos * depart.y).normalized;
        }

        // Le numéro du morceau qui joue ; 0 sans morceau.
        int NumeroDuMorceau => horloge != null ? horloge.NumeroDuMorceau : 0;

        // Un temps retenu sur le morceau `morceau` : lui-même si c'est encore le morceau qui joue, -1 sinon.
        long DuMorceauEnCours(long temps, int morceau) => morceau == NumeroDuMorceau ? temps : -1;

        GesteDuHeros Juger(ActionDuHeros action)
        {
            if (horloge == null || !horloge.Juger(out var jugement)) return new GesteDuHeros(action, false, default);
            return new GesteDuHeros(action, true, jugement);
        }

        // L'automate reçoit les effets et le genre de ce que le héros porte à cet instant.
        void PoserLesEffets()
        {
            Automate.Effets = Effets;
            Automate.Genre = Genre;
        }

        // Les dégâts du coup en cours (celui de l'attaque hors d'une fenêtre de coup) : ceux de l'attaque, de la spéciale
        // ou de l'ultime. Le bonus des réglages du temps s'ajoute si sa pression était sur le temps, et rien ne se retire
        // sinon.
        public float DegatsDuCoup
        {
            get
            {
                float degats = DegatsDe(Automate.CoupOuvert ?? ActionDuHeros.Attaque);
                if (!coupSurLeTemps || horloge == null || horloge.reglages == null) return degats;
                return (float)Recompense.Degats(degats, true, horloge.reglages.bonusDeDegats);
            }
        }

        // Les dégâts d'un coup hors bonus du temps : ceux du réglage pour la spéciale et l'ultime ; pour l'attaque, ceux de
        // l'arme plus l'effet de dégâts porté, figés à sa pression pendant l'attaque.
        public float DegatsDe(ActionDuHeros coup)
        {
            if (coup == ActionDuHeros.Speciale) return reglages.degatsDeLaSpeciale;
            if (coup == ActionDuHeros.Ultime) return reglages.degatsDeLUltime;
            PoserLesEffets();
            return Automate.DegatsDeLAttaque;
        }

        // Pose le héros à `position`, sans le faire marcher jusque-là.
        public void Placer(Vector3 position)
        {
            bool actif = Corps.enabled;
            Corps.enabled = false;
            transform.position = position;
            Corps.enabled = actif;
        }

        // Relève le héros à `position`, tourné comme `rotation`, dans son état de départ : la vie pleine, libre, l'ultime
        // vide, aucun coup en cours, ni arrêt sur image, ni éclair, ni éclat, ses compteurs à zéro. Ses entrées et la
        // suspension du combat par un écran ne changent pas : elles appartiennent à l'écran qui les a prises.
        public void Relever(Vector3 position, Quaternion rotation)
        {
            automate = null;
            appui.Effacer();
            coupSurLeTemps = false;
            coupJuge = false;
            pointsPerdus = 0;
            CoupsPortes = 0;
            CoupsRecus = 0;
            DernierCoupRecu = null;
            DernierImpact = null;
            DernierCoupPorte = default;
            coupRendu = 0;
            tempsDeLaParade = -1;
            tempsDuDash = -1;
            DepartDuDash = Vector3.zero;
            FinDuDash = Vector3.zero;
            DepuisLaFinDuDash = -1;
            departDuDashGardeAPoser = false;
            arret.Lever();
            eclairRestant = 0;
            PeindreLEclair();
            eclatRestant = 0;
            if (eclat != null) eclat.enabled = false;
            eclats?.Vider();
            if (chiffres != null) chiffres.Vider();
            Lame.Effacer();
            numeroDesEclats = -1;
            eclatsDuCoup = 0;
            Placer(position);
            transform.rotation = rotation;
            PoserLesCorps(false);
        }

        // Rend au héros tous ses points de vie, ou, avec `points`, ces points-là sans dépasser sa vie, sans toucher l'ultime,
        // les compteurs, l'état de ses gestes ni sa place. Le héros tombé ne se soigne pas : seule la relance le relève.
        public void Soigner(int? points = null)
        {
            if (Tombe) return;
            if (points.HasValue && points.Value < 0) throw new ArgumentOutOfRangeException(nameof(points), points.Value, "un soin rend des points positifs ou nuls");
            pointsPerdus = points.HasValue ? Mathf.Max(0, pointsPerdus - points.Value) : 0;
        }

        // Fait passer `dt` secondes, comme une image du jeu : l'arrêt sur image filtre le temps, l'automate avance,
        // le corps se déplace, puis le coup touche ce qui est à sa portée.
        public void Avancer(float dt)
        {
            Images++;
            PoserLesEffets();
            bool enDash = Automate.Etat == EtatDuHeros.Dash;
            var deplacement = Automate.Avancer(arret.Filtrer(dt));
            if (Tombe) appui.Effacer();
            else LancerLAppuiGarde(dt);
            PoserLesCorps(Automate.TraverseLesCorps);
            if (deplacement != Vector2.zero && Corps.enabled) Corps.Move(new Vector3(deplacement.x, 0, deplacement.y));
            Orienter();
            SuivreLeDash(enDash, dt);
            // L'éclat d'avant s'éteint avant que le coup de cette image n'en allume un : un coup porté garde son
            // éclat toute sa durée, même sur une image longue. Les éclats du combat volent de même avant que le coup de cette
            // image n'en fasse partir d'autres, et la traînée de lame suit l'automate, en temps de l'image.
            Eteindre(dt);
            EteindreLEclair(dt);
            Eclats.Avancer(dt);
            Lame.Suivre(Automate, Pieds, reglages.dureeDeLaTraineeDeLame, dt);
            Frapper();
        }

        // Les pieds du héros : le bas de son corps.
        Vector3 Pieds
        {
            get
            {
                var ici = transform.position;
                return Corps.enabled ? new Vector3(ici.x, Corps.bounds.min.y, ici.z) : ici;
            }
        }

        // Le numéro de l'attaque dont les éclats se comptent, et ceux qu'elle a déjà fait partir.
        int numeroDesEclats = -1;
        int eclatsDuCoup;

        // Le coup de l'attaque en cours touche `cible` : ses éclats par cible partent du bord de la cible du côté du héros,
        // à mi-hauteur de son corps, dans le sens du coup, sans que le coup entier passe le plafond d'éclats par coup ; à la
        // braise du héros sous le plafond d'opacité des traces, à la taille d'un éclat sous son plafond.
        void EmettreLesEclats(Cible cible)
        {
            if (numeroDesEclats != Automate.NumeroDAttaque)
            {
                numeroDesEclats = Automate.NumeroDAttaque;
                eclatsDuCoup = 0;
            }
            int nombre = Mathf.Min(Automate.AttaqueEnCours.eclatsParCible, reglages.eclatsMaximauxParCoup - eclatsDuCoup);
            if (nombre <= 0) return;
            eclatsDuCoup += nombre;
            var sens = SensDuCoup(cible);
            var la = cible.Corps != null ? cible.Corps.bounds.center : cible.transform.position;
            var origine = la - new Vector3(sens.x, 0, sens.y) * cible.Rayon;
            var couleur = reglages.couleurDesEclats;
            couleur.a = Mathf.Min(couleur.a, reglages.opaciteMaximaleDesTraces);
            Eclats.Emettre(origine, sens, nombre, reglages.vitesseDesEclats, reglages.ouvertureDesEclats, reglages.TailleDUnEclatBornee(reglages.tailleDUnEclat), reglages.dureeDesEclats, couleur);
        }

        // La traînée du dash vit en temps de l'image : un pas où le héros dashait (au début ou à la fin du pas, le pas qui
        // finit le dash compris) tient `FinDuDash` à la place du héros et remet le temps passé à 0 ; tout autre pas, dash
        // fini ou coupé, y ajoute `dt`, sans filtre de l'arrêt sur image. Rien ne court tant qu'aucun dash n'est parti.
        void SuivreLeDash(bool enDash, float dt)
        {
            if (departDuDashGardeAPoser) DepartDuDash = transform.position;
            departDuDashGardeAPoser = false;
            if (enDash || Automate.Etat == EtatDuHeros.Dash)
            {
                FinDuDash = transform.position;
                DepuisLaFinDuDash = 0;
            }
            else if (DepuisLaFinDuDash >= 0) DepuisLaFinDuDash += dt;
        }

        // Le héros reçoit un coup de `degats` points, plus les points des contraintes de la run quand le coup en coûte : ils
        // se retirent de sa vie, sans descendre sous zéro. Il s'éclaire en blanc et rend la ligne du coup reçu. À zéro, il
        // tombe et l'annonce ; tombé, il ne reçoit plus rien. `auteur` nomme ce qui frappe, pour l'écran de mort.
        public void Recevoir(int degats, string auteur = null)
        {
            if (Tombe) return;
            if (degats < 0) throw new ArgumentOutOfRangeException(nameof(degats), degats, "des dégâts reçus sont positifs ou nuls");
            degats = contraintes.DegatsRecus(degats);
            CoupsRecus++;
            DernierCoupRecu = auteur;
            int perdusAvant = pointsPerdus;
            pointsPerdus = Mathf.Min(reglages.pointsDeVie, pointsPerdus + degats);
            eclairRestant = reglages.dureeDeLEclairDuHeros;
            PeindreLEclair();
            Rendre(CoupRendu.Recu, null);
            if (pointsPerdus > perdusAvant && ChiffresAffiches) Chiffres.Recevoir(pointsPerdus - perdusAvant);
            UnCoupEstRecu?.Invoke(degats);
            if (Tombe) appui.Effacer();
            if (Tombe) EstTombe?.Invoke();
        }

        // Un coup ennemi de `qui` vient de se résoudre sur la défense du héros : bloqué, il rend la ligne du coup bloqué,
        // l'éclat au bord du héros du côté de `qui` ; renvoyé, celle du coup renvoyé, l'éclat au bord de `qui`, et `qui`
        // abattu par le renvoi (que le coup du héros ne touche plus) l'annonce. Les autres issues ne rendent rien ici : le
        // coup reçu passe par `Recevoir`. Tombé, le héros ne rend plus rien.
        public void Defendre(IssueDuCoup issue, Cible qui)
        {
            if (Tombe) return;
            if (issue == IssueDuCoup.Bloque) Rendre(CoupRendu.Bloque, qui);
            else if (issue == IssueDuCoup.Renvoye)
            {
                Rendre(CoupRendu.Renvoye, qui);
                if (qui != null && !qui.Touchable) UneCibleEstAbattue?.Invoke(qui);
            }
        }

        // Rend la ligne d'impact de `coup` : l'arrêt sur image et la secousse sous leurs plafonds, l'éclat là où la ligne
        // le pose, par rapport à `cible`, sous la taille maximale des effets, puis l'annonce. La secousse d'un coup porté est
        // dirigée : son premier écart va dans le sens du coup vers `cible`, vu à l'écran de la caméra du héros.
        void Rendre(CoupRendu coup, Cible cible)
        {
            var ligne = LigneDe(coup);
            if (!ligne.sansArret) arret.Declencher(ArretDe(ligne));
            bool porte = coup == CoupRendu.Attaque || coup == CoupRendu.Speciale || coup == CoupRendu.Ultime;
            var sens = porte && cible != null ? SensALEcran(SensDuCoup(cible)) : Vector2.zero;
            Tremblement.Declencher(Mathf.Min(ligne.amplitudeDeLaSecousse, reglages.amplitudeMaximaleDuTremblement), ligne.dureeDeLaSecousse, reglages.frequenceDuTremblement, sens);
            PoserLEclat(ligne, cible);
            DernierImpact = coup;
            UnImpactEstRendu?.Invoke(coup, ligne);
        }

        // L'arrêt sur image de `ligne`, sous son plafond ; 0 si la ligne n'arrête pas l'image.
        float ArretDe(ImpactDUnCoup ligne) => ligne.sansArret ? 0 : Mathf.Min(ligne.arret, reglages.arretSurImageMaximal);

        // La ligne d'impact de `coup` : celle du coup de l'attaque en cours (un coup de la suite ou le coup de dash, figé à
        // sa pression), celle des réglages pour les autres.
        public ImpactDUnCoup LigneDe(CoupRendu coup) => coup == CoupRendu.Attaque ? Automate.AttaqueEnCours.impact : reglages.ImpactDe(coup);

        // L'éclat de `ligne` : au bord du héros du côté de `cible` pour un coup bloqué ; au bord de `cible`, du côté du
        // héros, sinon. Sans cible, au milieu du corps du héros.
        void PoserLEclat(ImpactDUnCoup ligne, Cible cible)
        {
            if (eclat == null || !ligne.AUnEclat) return;
            var ici = Corps.enabled ? Corps.bounds.center : transform.position;
            var ou = ici;
            if (cible != null)
            {
                var la = cible.Corps != null ? cible.Corps.bounds.center : cible.transform.position;
                var versLaCible = la - ici;
                versLaCible.y = 0;
                var direction = versLaCible.normalized;
                ou = ligne.eclat == PlaceDeLEclat.SurLeHeros ? ici + direction * Corps.radius : la - direction * cible.Rayon;
            }
            eclat.transform.position = ou;
            eclat.transform.localScale = Vector3.one * Mathf.Min(ligne.tailleDeLEclat, reglages.tailleMaximaleDesEffets);
            eclat.enabled = true;
            eclatRestant = ligne.dureeDeLEclat;
        }

        // L'éclair vit en temps de l'image, comme l'éclat.
        void EteindreLEclair(float dt)
        {
            if (eclairRestant <= 0) return;
            eclairRestant -= dt;
            if (eclairRestant <= 0) PeindreLEclair();
        }

        // Le corps du héros (ses rendus, hors l'éclat d'impact) dans l'éclair du coup reçu pendant l'éclair, de sa matière
        // sinon.
        void PeindreLEclair()
        {
            if (eclaire == null) eclaire = new MaterialPropertyBlock();
            foreach (var rendu in GetComponentsInChildren<Renderer>())
                if (rendu != eclat) EclairDuCoup.Peindre(rendu, Eclaire, eclaire);
        }

        // Le corps du héros ignore ceux des cibles tant qu'il les traverse, et toujours celui d'une cible que son coup ne
        // touche plus (un ennemi tombé). La physique refuse la paire si l'un des deux corps est éteint.
        void PoserLesCorps(bool traverse)
        {
            if (!Corps.enabled) return;
            foreach (var cible in Cible.Toutes)
                if (cible != null && cible.Corps != null && cible.Corps.enabled)
                    Physics.IgnoreCollision(Corps, cible.Corps, traverse || !cible.Touchable);
        }

        void Frapper()
        {
            var coup = Automate.CoupOuvert;
            if (!coup.HasValue) return;
            var ici = transform.position;
            // Le registre peut changer pendant la boucle (un ennemi qui tombe emporte sa zone) : le coup en lit une copie.
            var cibles = new System.Collections.Generic.List<Cible>(Cible.Toutes);
            for (int i = 0; i < cibles.Count; i++)
            {
                var cible = cibles[i];
                if (cible == null || !cible.isActiveAndEnabled || !cible.Touchable) continue;
                if (!Atteint(coup.Value, ici, cible)) continue;
                if (Automate.Toucher(cible)) Impact(cible, coup.Value);
            }
        }

        // Vrai si le coup `coup`, porté depuis `ici`, atteint `cible` : la part de disque de l'attaque (celle de l'arme figée
        // à sa pression) ou de la spéciale devant le héros, ou le disque entier de l'ultime autour de lui.
        bool Atteint(ActionDuHeros coup, Vector3 ici, Cible cible)
        {
            var ou = cible.transform.position;
            if (coup == ActionDuHeros.Ultime)
                return Vector2.Distance(new Vector2(ici.x, ici.z), new Vector2(ou.x, ou.z)) <= reglages.rayonDeLUltime + cible.Rayon;
            if (coup == ActionDuHeros.Speciale)
                return Frappe.Touche(ici, Automate.Regard, ou, cible.Rayon, reglages.porteeDeLaSpeciale, reglages.demiAngleDeLaSpeciale);
            var attaque = Automate.AttaqueEnCours;
            return Frappe.Touche(ici, Automate.Regard, ou, cible.Rayon, attaque.portee, attaque.demiAngle);
        }

        // Le coup `coup` touche `cible` : elle encaisse, avec la force de la ligne d'impact du coup, son sens, sa part du recul
        // (sous son plafond) et son arrêt sur image (sous son plafond ; aucun si la ligne n'arrête pas l'image) : chaque cible
        // touchée se fige comme le héros. Le coup l'annonce, puis annonce la cible abattue si elle ne peut plus être touchée,
        // et rend son impact s'il ne l'a pas déjà rendu.
        void Impact(Cible cible, ActionDuHeros coup)
        {
            CoupsPortes++;
            var rendu = coup == ActionDuHeros.Speciale ? CoupRendu.Speciale : coup == ActionDuHeros.Ultime ? CoupRendu.Ultime : CoupRendu.Attaque;
            var ligne = LigneDe(rendu);
            var porte = new CoupPorte(ligne.force, SensDuCoup(cible), reglages.PartDuReculBornee(ligne), ArretDe(ligne));
            DernierCoupPorte = porte;
            if (rendu == CoupRendu.Attaque) EmettreLesEclats(cible);
            float degats = DegatsDuCoup;
            cible.Encaisser(reglages, degats, coupJuge ? coupSurLeTemps : (bool?)null, porte);
            if (ChiffresAffiches) EcrireLeChiffre(cible, degats, coup);
            UneCibleEstTouchee?.Invoke(cible);
            if (!cible.Touchable) UneCibleEstAbattue?.Invoke(cible);
            if (coupRendu == Automate.NumeroDAttaque) return;
            coupRendu = Automate.NumeroDAttaque;
            Rendre(rendu, cible);
        }

        // Le chiffre des `degats` que `cible` encaisse du coup `coup`, à l'échelle et dans l'or de ce coup : celui de l'attaque
        // en cours (un coup de la suite ou le coup de dash, figé à sa pression), de la spéciale ou de l'ultime.
        void EcrireLeChiffre(Cible cible, float degats, ActionDuHeros coup)
        {
            if (coup == ActionDuHeros.Speciale) Chiffres.Porter(cible, degats, reglages.echelleDuChiffreDeLaSpeciale, reglages.chiffreDeLaSpecialeDore);
            else if (coup == ActionDuHeros.Ultime) Chiffres.Porter(cible, degats, reglages.echelleDuChiffreDeLUltime, reglages.chiffreDeLUltimeDore);
            else Chiffres.Porter(cible, degats, Automate.AttaqueEnCours.echelleDuChiffre, Automate.AttaqueEnCours.chiffreDore);
        }

        // Le sens d'un coup qui touche `cible` : au sol, du héros vers elle, de longueur 1. Une cible au centre même du héros
        // est poussée dans son regard.
        Vector2 SensDuCoup(Cible cible)
        {
            var vers = cible.transform.position - transform.position;
            var sens = new Vector2(vers.x, vers.z);
            return sens != Vector2.zero ? sens.normalized : Automate.Regard.normalized;
        }

        // Un sens au sol vu à l'écran : sa part sur la droite et sur le haut de la caméra, de longueur 1 ; nul sans caméra, ou
        // s'il ne se voit pas à l'écran.
        Vector2 SensALEcran(Vector2 auSol)
        {
            var camera = Vue;
            if (camera == null) return Vector2.zero;
            var monde = new Vector3(auSol.x, 0, auSol.y);
            var ecran = new Vector2(Vector3.Dot(monde, camera.transform.right), Vector3.Dot(monde, camera.transform.up));
            return ecran.sqrMagnitude > 0 ? ecran.normalized : Vector2.zero;
        }

        // L'éclat vit en temps de l'image, pas du héros : il reste visible pendant l'arrêt sur image.
        void Eteindre(float dt)
        {
            if (eclat == null || !eclat.enabled) return;
            eclatRestant -= dt;
            if (eclatRestant <= 0) eclat.enabled = false;
        }

        void Orienter()
        {
            var regard = Automate.Regard;
            transform.rotation = Quaternion.LookRotation(new Vector3(regard.x, 0, regard.y), Vector3.up);
        }

        // Le stick dans le repère de la caméra, ramené au plan du sol.
        Vector2 VersLeSol(Vector2 stick)
        {
            var camera = Vue;
            if (camera == null || stick == Vector2.zero) return stick;
            var avant = camera.transform.forward;
            var droite = camera.transform.right;
            var auSol = new Vector2(avant.x, avant.z).normalized * stick.y + new Vector2(droite.x, droite.z).normalized * stick.x;
            return Vector2.ClampMagnitude(auSol, stick.magnitude);
        }

        // Le point du sol sous le pointeur, vu du héros ; zéro s'il n'y en a pas.
        Vector2 Viser(Vector2 pointeur)
        {
            var camera = Vue;
            if (camera == null) return Vector2.zero;
            var rayon = camera.ScreenPointToRay(pointeur);
            var sol = new Plane(Vector3.up, transform.position);
            if (!sol.Raycast(rayon, out float distance)) return Vector2.zero;
            var vers = rayon.GetPoint(distance) - transform.position;
            return new Vector2(vers.x, vers.z);
        }
    }
}
