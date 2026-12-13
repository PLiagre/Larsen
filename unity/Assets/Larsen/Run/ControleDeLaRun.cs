using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // La run en scène : elle joue ce que le cœur décide (`Run`), salle après salle, dans la même scène, sans chargement.
    //   - Le fichier de run du jeu nomme ses salles ; chacune est un fichier de salle de `salles`, nommé comme elle. Le
    //     cœur lit le plan une fois, avec la liste de ces noms : un fichier refusé (sans série, une salle qu'aucun fichier
    //     ne porte…) est dit au journal (`RUN : …`, avec sa raison et sa ligne), et la run ne part jamais.
    //   - La run part quand le héros entre dans le cercle de la première salle : sa graine est le nombre d'échantillons
    //     joués à cet instant sur l'horloge audio, par tous les morceaux depuis son départ. Ce compte ne revient jamais en
    //     arrière, même quand le morceau des salles repart après celui du boss : la run suivante part toujours sur une
    //     graine neuve. La salle charge alors la première salle que le cœur a tirée, et s'ouvre sur le temps suivant. Ce que le héros porte est celui de la run, vide au départ.
    //   - La salle nettoyée paie la bourse (le gain de la salle, plus celui du cuivre si sa porte en promettait) et pose
    //     sur le seuil l'objet que sa porte promettait, à cette image ; ses portes s'ouvrent, une ou deux, selon ce que la
    //     run propose.
    //   - La porte franchie lance le passage (`PassageDUnePorte`) : les portes ne se repèrent plus, le voile (`Voile`,
    //     que la run ajoute en jeu) se ferme en `tempsDeFermeture`, et au plus noir la run prend la porte : la salle
    //     suivante se charge sur place et s'ouvre sur le temps qui suit, sans cercle, le héros posé à sa place de départ ;
    //     puis le voile se lève en `tempsDOuverture`
    //     (`OpaciteDuVoile`). Ces temps se comptent sur l'horloge audio, sur tous les morceaux, sans ceux passés combat
    //     suspendu : la pause fige le passage. Aucune entrée n'est coupée, et le héros garde sa vie, son ultime, son
    //     combo, ce qu'il porte et sa bourse. La halte est une salle sans ennemi aux portes ouvertes : le héros y entre la
    //     vie pleine (le seul soin du jeu), ou avec les points que rend la halte sous la contrainte de soin, et le combo
    //     n'y fond pas (`ComboDuHeros` lit `EnHalte`, jusqu'au plus noir du passage qui la quitte). L'étal du cœur s'y
    //     montre (`MarchandDeLaHalte`) : `EchangerALEtal` y achète ou y reprend un achat, par le cœur, tant qu'aucune porte
    //     n'est franchie. Après la dernière salle, sans boss, la porte de la fin finit la run tout de suite, sans voile.
    //   - Le boss : un lieu qui nomme un boss n'est accepté que si la scène relie un boss qui se joue, nommé comme son
    //     fichier de boss ; sinon le fichier de run est refusé, pour que la run ne mène jamais à une porte que la scène ne
    //     sait pas jouer. Après la dernière série, la halte n'a qu'une porte, vers le boss du lieu. Au plus noir de son
    //     passage, le héros est posé à sa place de départ sans rien lui retirer, la salle est remise (portes fermées, plus
    //     repérées) et ce boss est engagé comme son cercle le ferait : son morceau part, sur les couches de l'intensité du
    //     combat, et ses phases sont endurcies du facteur de vie des contraintes de la run. Le voile reste au plus noir
    //     pendant le délai du départ de ce morceau, où rien ne joue, et se lève sur ses temps. Le boss tombé, la run est
    //     finie.
    //   - Les chiffres des contraintes (`Run.Chiffres`) : donnés à la salle et au héros au départ de la run, retirés à sa
    //     clôture (la relance) et quand le départ échoue. Le boss engagé par son cercle et le mannequin ne les ont jamais.
    //   - `Abandonner` : le héros est tombé, dans une salle ou face au boss, ou la run finie repart. La run est close (sa
    //     bourse et ce qu'il porte se vident, sauf l'objet choisi), un passage en cours est oublié et le voile levé à cette
    //     image, et la suivante attendra de nouveau le cercle, sur une graine neuve.
    //   - `PartirSansLeCercle` : hors d'une run, la run part comme au cercle, et sa première salle s'ouvre sur le temps qui
    //     suit cette image, sans que le héros entre dans le cercle. Le banc de réglage s'en sert pour rejouer la salle.
    //   - L'état du joueur (`EtatDuJoueur`) : son répertoire, l'objet qu'il garde, ses victoires et les contraintes qu'il a
    //     prises, lus une fois dans le fichier du joueur (`FichierDuJoueur`) à la préparation, et l'objet gardé porté tout
    //     de suite, avant le cercle. La run part de cet état, et sous ses contraintes. Tout ce que le fichier enregistre
    //     pendant une run ou à sa fin garde les victoires et les contraintes du départ, plus une victoire quand la run est
    //     finie sur son boss vaincu. À l'entrée d'une halte, les objets de l'étal que la run n'avait jamais vus sont
    //     « nouveaux » (`EstNouveau`), et le fichier enregistre le répertoire grandi de ces rencontres, avec l'objet gardé
    //     du départ : quitter en pleine run garde celui d'avant.
    //   - Les contraintes : `Contraintes` sont celles de la run en cours, ou, hors d'une run, celles que l'état porte pour
    //     la suivante, toujours dans l'ordre du fichier de run. Une fois le boss vaincu au bout d'une run, et tant que la
    //     run n'est pas partie, `Basculer` prend ou laisse une contrainte du fichier, et l'état s'enregistre tout de suite.
    //   - La fin d'une run (le héros tombé, ou la run finie) : `ObjetsDeLaFin` sont les objets qu'il porte, dans l'ordre des
    //     emplacements, aucun quand le plan ne laisse rien garder. Le plus rare est choisi d'office, à rareté égale celui du
    //     premier emplacement ; `ChangerLeChoix` fait le tour de la rangée. Le choix s'enregistre quand la fin est notée et
    //     quand il change : quitter le jeu à cet instant garde l'objet choisi. La fin d'une run finie sur son boss se note à
    //     l'image où il tombe : la victoire est enregistrée avant la relance. `Abandonner` fait garder le choix par le
    //     cœur, et l'état qui en sort est celui de la run suivante.
    //   - La durée de la run se lit sur l'horloge audio : les échantillons joués de son départ à sa fin, sans ceux passés
    //     combat suspendu (la pause ouverte). Ceux de la halte, des passages et du boss comptent : la halte n'est pas une
    //     pause.
    //   - Les lieux : un fichier de run qui en déclare n'est accepté que si chacun a sa place dans la scène (`lieux`, nommé
    //     comme dans le fichier, avec son ambiance, et son morceau en sections ou aucun pour le morceau des salles) ; sinon
    //     il est refusé (`RUN : …`). La run part dans le lieu que l'état du joueur porte, le premier sans choix (`Lieu`), et
    //     le cœur ne tire que les salles de ce lieu. Tant que la run n'est pas partie et qu'aucun boss n'est engagé,
    //     `ChangerDeLieu` passe au lieu suivant du fichier, à tour de rôle : l'état s'enregistre tout de suite, et
    //     `LeLieuAChange` le dit. Le cercle du boss ne s'ouvre que si le lieu choisi a un boss (`BossDuLieuSeJoue`). Le
    //     morceau prend celui du lieu (`HorlogeDuMorceau.ChoisirLeMorceauDuLieu`) dès que l'état du joueur est lu, avant
    //     qu'aucun morceau n'ait fait entendre un échantillon au lancement, puis à chaque changement de lieu ;
    //     l'ambiance de l'arène suit sa place (`PlaceDuLieuLue`).
    //   - Les fichiers changés : hors d'une run, `UtiliserLeFichierDeRun` prend un autre fichier de run, et l'équipement un
    //     autre fichier d'objets (`EquipementDuHeros.UtiliserLeFichierDObjets`, que la run refuse pendant une run). La run se
    //     relit alors sur eux, comme au lancement : le plan, l'état du joueur dans son fichier, l'objet gardé porté et le
    //     morceau du lieu ; `LeLieuAChange` le dit quand le lieu n'est plus celui d'avant.
    public sealed class ControleDeLaRun : MonoBehaviour
    {
        [Tooltip("le fichier de run du jeu (docs/REGLES.md, « La run »)")]
        public TextAsset fichier;
        [Tooltip("les fichiers des salles de la run, chacun nommé comme la salle que le fichier de run nomme")]
        public TextAsset[] salles;
        [Tooltip("la salle de la scène : elle joue chaque salle de la run, l'une après l'autre")]
        public ControleDeLaSalle salle;
        public ControleDuHeros heros;
        [Tooltip("le morceau : ses échantillons joués donnent la graine de la run et sa durée")]
        public HorlogeDuMorceau horloge;
        [Tooltip("ce que le héros porte : le butin lu y donne celui de la run")]
        public EquipementDuHeros equipement;
        [Tooltip("le butin du seuil : il pose l'objet que la salle nettoyée donne")]
        public ButinDuSeuil seuil;
        [Tooltip("les réglages de la run à l'écran : la salle les donne aux repères du bord, qui laissent la place du compteur de la bourse")]
        public ReglagesDeLaRun reglages;
        [Tooltip("le boss de la scène : la run qui en nomme un l'engage après sa dernière halte ; sans lui, elle est refusée")]
        public ControleDuBoss boss;
        [Tooltip("les lieux du fichier de run, chacun nommé comme dans le fichier, avec son morceau et son ambiance")]
        public LieuEnScene[] lieux;

        // La bourse vient de gagner tant de cuivre : la salle est nettoyée à cette image.
        public event Action<int> LaBourseAGagne;
        // Une porte vient d'être passée : la run est dans la salle suivante, à la halte, au boss ou finie.
        public event Action UnePorteEstPassee;
        // Le voile du passage est au plus noir : la salle vient d'y changer, à cette image.
        public event Action LeVoileEstAuPlusNoir;
        // La run vient de partir, sa première salle chargée : à cette image.
        public event Action UneRunEstPartie;
        // Le lieu de la prochaine run vient de changer : à cette image.
        public event Action LeLieuAChange;

        readonly Dictionary<string, TextAsset> fichiersDesSalles = new Dictionary<string, TextAsset>();
        PlanDeRun plan;
        bool lu;
        Run run;
        ControleDeLaSalle salleBranchee;
        ControleDuBoss bossBranche;
        EquipementDuHeros equipementBranche;
        Vector3 place;
        Quaternion regard;
        bool placeNotee;
        // Le dernier nombre d'échantillons joués lu pour la durée ; -1 hors d'une run.
        long dernierEchantillon = -1;
        // L'état du joueur : celui que la prochaine run prendra au départ, ou, pendant une run, ce que le fichier enregistre.
        EtatDuJoueur etat;
        FichierDuJoueur fichierDuJoueur;
        bool cheminDonne;
        string cheminDuJoueur;
        // Les objets que l'étal de la halte en cours fait rencontrer pour la première fois.
        readonly List<Objet> nouveaux = new List<Objet>();
        // La fin de la run en cours a été notée, et l'objet choisi pour la suivante ; nul : rien.
        bool finNotee;
        Objet choix;
        // Le passage de la porte franchie, jusqu'au voile levé ; nul hors d'un passage.
        PassageDUnePorte passage;
        // La porte que le passage fait prendre au plus noir ; -1 quand elle est prise, ou hors d'un passage.
        int porteDuPassage = -1;
        // Les échantillons joués sur tous les morceaux au dernier pas du passage ; -1 hors d'un passage.
        long echantillonDuPassage = -1;

        // Le plan lu ; nul tant qu'il n'est pas lu, ou s'il est refusé.
        public PlanDeRun Plan => Preparer() ? plan : null;
        // La raison du refus du fichier de run ; nulle s'il est accepté.
        public string Refus { get; private set; }
        // La run du cœur ; nulle avant son départ et après la mort du héros.
        public Run Run => run;
        public bool Partie => run != null;
        public bool Finie => run != null && run.Etat == EtatDeRun.Finie;
        public bool EnHalte => run != null && run.Etat == EtatDeRun.ALaHalte;
        // La run a passé la porte du boss, et le boss n'est pas encore tombé.
        public bool AuBoss => run != null && run.Etat == EtatDeRun.AuBoss;
        // Le nombre de runs parties depuis le début.
        public int Departs { get; private set; }
        // Le voile du passage, ajouté à l'objet de la run en jeu ; nul tant que la run n'est pas branchée.
        public VoileDuPassage Voile { get; private set; }
        // Un passage est en cours : de la porte franchie au voile levé.
        public bool EnPassage => passage != null;
        // La phase du passage en cours ; `Fini` hors d'un passage.
        public PhaseDuPassage PhaseDuPassage => passage != null ? passage.Phase : PhaseDuPassage.Fini;
        // L'opacité du voile du passage, de 0 (le jeu se voit) à 1 (le plus noir) ; 0 hors d'un passage.
        public float OpaciteDuVoile => passage != null ? (float)passage.Opacite : 0f;
        // Le cuivre de la bourse ; 0 hors d'une run.
        public int Cuivre => run != null ? run.Bourse.Cuivre : 0;
        // Les salles que joue toute la run, dans son lieu ; 0 sans plan lu.
        public int NombreDeSalles => LieuChoisi != null ? LieuChoisi.NombreDeSalles : 0;

        // Le lieu de la run en cours ; hors d'une run, celui de la suivante : celui que l'état du joueur porte, ou le premier
        // du fichier. Nul sans plan lu.
        public LieuDeRun LieuChoisi
        {
            get
            {
                if (!Preparer()) return null;
                if (run != null) return run.Lieu;
                return plan.TrouverLeLieu(etat != null ? etat.Lieu : null) ?? plan.Lieux[0];
            }
        }

        // Le nom du lieu choisi ; nul sans plan lu, ou pour un fichier de run sans lieu.
        public string Lieu => LieuChoisi?.Nom;

        // Le nom du lieu qui suit le lieu choisi dans le fichier, à tour de rôle : celui où `ChangerDeLieu` mène. Nul sans
        // plan lu, ou quand le fichier a moins de deux lieux.
        public string LieuSuivant
        {
            get
            {
                var choisi = LieuChoisi;
                if (choisi == null || plan.Lieux.Count <= 1) return null;
                int i = 0;
                while (i < plan.Lieux.Count && !ReferenceEquals(plan.Lieux[i], choisi)) i++;
                return plan.Lieux[(i + 1) % plan.Lieux.Count].Nom;
            }
        }

        // La place du lieu choisi dans la scène : son morceau et son ambiance ; nulle pour un fichier de run sans lieu.
        public LieuEnScene PlaceDuLieu
        {
            get
            {
                var choisi = LieuChoisi;
                return choisi != null && choisi.Nom != null ? TrouverEnScene(choisi.Nom) : null;
            }
        }

        // La place du lieu choisi, sans préparer la run : nulle tant que le plan n'est pas lu.
        public LieuEnScene PlaceDuLieuLue => lu && plan != null ? PlaceDuLieu : null;

        // Le lieu choisi a un boss, que la scène joue : un lieu qui nomme un boss n'est accepté qu'avec lui.
        public bool BossDuLieuSeJoue => LieuChoisi != null && LieuChoisi.Boss != null;

        // Le joueur peut changer de lieu : le fichier en déclare au moins deux, l'état est lu, la run n'est pas partie, et
        // aucun boss n'est engagé, vaincu compris, jusqu'à sa remise.
        public bool PeutChangerDeLieu => Preparer() && etat != null && run == null && plan.Lieux.Count > 1 && (boss == null || boss.Combat == null);

        // Passe au lieu suivant du fichier, à tour de rôle : l'état le porte et s'enregistre tout de suite, et
        // `LeLieuAChange` le dit. Faux, et rien ne change, quand le joueur ne peut pas changer de lieu.
        public bool ChangerDeLieu()
        {
            if (!PeutChangerDeLieu) return false;
            etat = etat.ChoisirLeLieu(LieuSuivant);
            Enregistrer();
            AccorderLeMorceau();
            LeLieuAChange?.Invoke();
            return true;
        }

        // Donne au morceau celui du lieu choisi (aucun : le morceau des salles), sauf pendant le combat du boss, dont le
        // morceau joue jusqu'à sa remise, qui revient au morceau du lieu. Un fichier de run sans lieu laisse le morceau tel
        // qu'il est.
        void AccorderLeMorceau()
        {
            var place = PlaceDuLieu;
            if (horloge == null || place == null || (boss != null && boss.Combat != null)) return;
            horloge.ChoisirLeMorceauDuLieu(place.morceau);
        }

        // La place du lieu `nom` dans la scène ; nulle s'il n'en a pas.
        LieuEnScene TrouverEnScene(string nom)
        {
            foreach (var lieu in lieux ?? Array.Empty<LieuEnScene>())
                if (lieu != null && lieu.nom == nom) return lieu;
            return null;
        }

        // Le rang de la salle en cours dans toute la run, à partir de 1 ; à la halte, celui de la salle qu'elle suit ; 1
        // avant le départ.
        public int NumeroDeLaSalle
        {
            get
            {
                if (run == null) return 1;
                int numero = run.Rang + 1;
                for (int s = 0; s < run.Serie; s++) numero += run.SallesTirees[s].Count;
                return numero;
            }
        }
        // Les échantillons joués depuis le départ de la run, sans ceux passés combat suspendu, jusqu'à sa fin.
        public long EchantillonsDeLaRun { get; private set; }
        // La durée de la run en secondes, lue sur l'horloge audio ; 0 sans morceau.
        public double Duree => horloge != null && horloge.Horloge != null ? EchantillonsDeLaRun / (double)horloge.Horloge.Frequence : 0;
        // La place de départ du héros, où la porte franchie le pose ; celle de la scène tant qu'elle n'est pas notée.
        public Vector3 PlaceDeDepart => placeNotee || heros == null ? place : heros.transform.position;

        // Le chemin du fichier du joueur : celui du jeu (`FichierDuJoueur.CheminParDefaut`), ou celui qu'un test ou un
        // scénario donne ; nul : l'état ne s'enregistre nulle part.
        public string CheminDuJoueur => cheminDonne ? cheminDuJoueur : FichierDuJoueur.CheminParDefaut;
        // L'état du joueur : son répertoire et ce qu'il garde ; nul tant que la run ne peut pas se jouer.
        public EtatDuJoueur EtatDuJoueur => Preparer() ? etat : null;
        // L'état du joueur s'il est déjà lu, sans préparer la run ; nul avant.
        public EtatDuJoueur EtatDuJoueurLu => etat;
        // Le fichier du joueur a été lu à la préparation ; faux s'il manquait ou ne se lisait pas.
        public bool FichierDuJoueurLu { get; private set; }
        // Les objets connus, dans l'ordre du butin : ceux du départ de la run, plus ceux que ses étals ont fait rencontrer.
        public IReadOnlyList<Objet> Repertoire => EtatDuJoueur != null ? etat.Repertoire : (IReadOnlyList<Objet>)Array.Empty<Objet>();
        // Tous les objets du butin, dans son ordre ; aucun sans butin lu.
        public IReadOnlyList<Objet> ObjetsDuButin => equipement != null && equipement.Butin != null ? equipement.Butin.Objets : (IReadOnlyList<Objet>)Array.Empty<Objet>();
        // Les objets que le héros porte à la fin de la run (tombé, ou la run finie), dans l'ordre des emplacements, parmi
        // lesquels il en garde un ; aucun hors d'une fin, sans run, ou quand le plan ne laisse rien garder.
        public IReadOnlyList<Objet> ObjetsDeLaFin
        {
            get
            {
                if (run == null || plan == null || plan.Garde < 1) return Array.Empty<Objet>();
                if (run.Etat == EtatDeRun.Finie || run.Etat == EtatDeRun.Morte) return run.PorteALaFin;
                if (heros != null && heros.Tombe) return run.Equipement.Portes;
                return Array.Empty<Objet>();
            }
        }
        // L'objet choisi pour la run suivante ; nul hors d'une fin, ou sans objet porté.
        public Objet Choix => choix;
        // La fin de la run en cours est notée : le choix est fait et enregistré.
        public bool FinNotee => finNotee;

        // Les contraintes de la run en cours, prises à son départ ; hors d'une run, celles que l'état du joueur porte pour
        // la suivante. Dans l'ordre du fichier de run ; aucune sans plan lu ni état.
        public IReadOnlyList<Contrainte> Contraintes
        {
            get
            {
                if (!Preparer() || etat == null) return Array.Empty<Contrainte>();
                var noms = run != null ? run.EtatDeDepart.Contraintes : etat.Contraintes;
                var rangees = new List<Contrainte>();
                foreach (var contrainte in plan.Contraintes)
                    if (Contient(noms, contrainte.Nom)) rangees.Add(contrainte);
                return rangees;
            }
        }

        // Le joueur peut prendre ou laisser une contrainte : le plan en déclare, l'état compte au moins une victoire, et la
        // run n'est pas partie.
        public bool PeutChoisirDesContraintes => Preparer() && etat != null && etat.Victoires > 0 && run == null && plan.Contraintes.Count > 0;

        // Vrai si la contrainte `nom` est l'une de `Contraintes`.
        public bool EstPrise(string nom)
        {
            foreach (var contrainte in Contraintes)
                if (contrainte.Nom == nom) return true;
            return false;
        }

        // Prend la contrainte `nom` si elle est laissée, la laisse si elle est prise : l'état garde ses contraintes dans
        // l'ordre du fichier de run et s'enregistre tout de suite. Faux, et rien ne change, quand le joueur ne peut pas
        // choisir (sans victoire, pendant une run) ou pour un nom que le fichier de run ne déclare pas.
        public bool Basculer(string nom)
        {
            if (!PeutChoisirDesContraintes || nom == null || plan.Trouver(nom) == null) return false;
            var prises = new List<string>();
            foreach (var contrainte in plan.Contraintes)
            {
                bool prise = Contient(etat.Contraintes, contrainte.Nom);
                if (contrainte.Nom == nom) prise = !prise;
                if (prise) prises.Add(contrainte.Nom);
            }
            etat = etat.Prendre(prises);
            Enregistrer();
            return true;
        }

        static bool Contient(IReadOnlyList<string> noms, string nom)
        {
            foreach (var present in noms)
                if (present == nom) return true;
            return false;
        }

        // La run est à sa fin : le héros est tombé, ou elle est finie.
        bool AFin => run != null && (run.Etat == EtatDeRun.Finie || run.Etat == EtatDeRun.Morte || (heros != null && heros.Tombe));

        void Awake() => Brancher();

        // La scène lancée, la run se prépare : le fichier du joueur est lu, et l'objet gardé porté avant le cercle.
        void Start() => Preparer();

        void OnDestroy() => Debrancher();

        void Update() => Actualiser();

        // Note la place de départ du héros, une seule fois, et prend la main sur le départ, le nettoyage et la sortie de
        // la salle, et sur la chute du boss, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            if (heros != null && !placeNotee)
            {
                place = heros.transform.position;
                regard = heros.transform.rotation;
                placeNotee = true;
            }
            if (Voile == null) Voile = GetComponent<VoileDuPassage>();
            if (Voile == null) Voile = gameObject.AddComponent<VoileDuPassage>();
            Voile.run = this;
            Voile.reglages = reglages;
            Debrancher();
            if (boss != null)
            {
                bossBranche = boss;
                bossBranche.EstVaincu += VaincreLeBoss;
            }
            if (equipement != null)
            {
                equipementBranche = equipement;
                equipementBranche.PeutChangerDeFichier = HorsDUneRun;
                equipementBranche.LeButinAChange += RelireSurLeButin;
            }
            if (salle == null) return;
            salleBranchee = salle;
            salleBranchee.ReglagesDeLaRun = reglages;
            salleBranchee.AvantDOuvrir = Partir;
            salleBranchee.Sortir = PasserLaPorte;
            salleBranchee.EstNettoyee += Nettoyer;
        }

        void Debrancher()
        {
            if (bossBranche != null)
            {
                bossBranche.EstVaincu -= VaincreLeBoss;
                bossBranche = null;
            }
            if (equipementBranche != null)
            {
                equipementBranche.LeButinAChange -= RelireSurLeButin;
                if (equipementBranche.PeutChangerDeFichier == (Func<bool>)HorsDUneRun) equipementBranche.PeutChangerDeFichier = null;
                equipementBranche = null;
            }
            if (salleBranchee == null) return;
            salleBranchee.EstNettoyee -= Nettoyer;
            if (salleBranchee.AvantDOuvrir == (Func<bool>)Partir) salleBranchee.AvantDOuvrir = null;
            salleBranchee = null;
        }

        // Lit le fichier de run une seule fois, avec les noms des fichiers de salle ; chaque lieu qui nomme un boss n'est
        // accepté que si la scène relie un boss qui se joue sous ce nom. Faux s'il ne peut pas se jouer.
        public bool Preparer()
        {
            if (lu) return plan != null;
            lu = true;
            if (fichier == null || salle == null || heros == null || horloge == null || equipement == null)
            {
                Refuser("il manque le fichier de run, la salle, le héros, le morceau ou l'équipement", -1);
                return false;
            }
            foreach (var fichierDeSalle in salles ?? Array.Empty<TextAsset>())
            {
                if (fichierDeSalle == null) continue;
                if (fichiersDesSalles.ContainsKey(fichierDeSalle.name))
                {
                    Refuser("deux fichiers de salle se nomment « " + fichierDeSalle.name + " »", -1);
                    return false;
                }
                fichiersDesSalles.Add(fichierDeSalle.name, fichierDeSalle);
            }
            PlanDeRun lecture;
            try
            {
                // Les noms des boss ne sont pas jugés à la lecture : chaque lieu est jugé ensuite, contre les boss de la scène.
                lecture = PlanDeRun.Lire(fichier.text, fichiersDesSalles.Keys);
            }
            catch (RunRefusee refus)
            {
                Refuser(refus.Message, refus.Ligne);
                return false;
            }
            foreach (var lieu in lecture.Lieux)
            {
                if (lieu.Boss == null || (boss != null && boss.SeJoue(lieu.Boss))) continue;
                Refuser((lieu.Nom != null ? "le lieu « " + lieu.Nom + " » mène" : "la run mène") + " au boss « " + lieu.Boss + " », mais "
                    + (boss != null ? boss.PourquoiIlNeSeJouePas(lieu.Boss) : "la scène ne relie aucun boss"), -1);
                return false;
            }
            // La première ligne de butin doit payer mieux que le fichier d'objets : la run du cœur le vérifie à son départ,
            // il se juge ici, pour que le cercle ne lance jamais une run refusée.
            if (equipement.Butin != null)
            {
                try
                {
                    lecture.VerifierLeButin(equipement.Butin);
                }
                catch (RunRefusee refus)
                {
                    Refuser(refus.Message, refus.Ligne);
                    return false;
                }
            }
            string sansPlace = LieuSansPlace(lecture);
            if (sansPlace != null)
            {
                Refuser(sansPlace, -1);
                return false;
            }
            plan = lecture;
            LireLeJoueur();
            return true;
        }

        // La raison pour laquelle un lieu de `lecture` ne peut pas se jouer dans la scène : deux places du même nom, ou un
        // lieu sans place ou sans ambiance. Nulle quand chacun a la sienne, et pour un fichier sans lieu.
        string LieuSansPlace(PlanDeRun lecture)
        {
            if (!lecture.ALieux) return null;
            var noms = new HashSet<string>();
            foreach (var place in lieux ?? Array.Empty<LieuEnScene>())
                if (place != null && !noms.Add(place.nom)) return "deux lieux de la scène se nomment « " + place.nom + " »";
            foreach (var lieu in lecture.Lieux)
            {
                var place = TrouverEnScene(lieu.Nom);
                if (place == null) return "le lieu « " + lieu.Nom + " » n'a pas de place dans la scène : ni morceau ni ambiance";
                if (place.ambiance == null) return "le lieu « " + lieu.Nom + " » n'a pas d'ambiance dans la scène";
            }
            return null;
        }

        // Lit l'état du joueur dans son fichier, et fait porter au héros l'objet qu'il garde. Sans butin lu, il n'y a pas
        // d'état : la run ne part pas.
        void LireLeJoueur()
        {
            var butin = equipement.Butin;
            if (butin == null) return;
            fichierDuJoueur = new FichierDuJoueur(CheminDuJoueur);
            etat = fichierDuJoueur.Lire(butin, plan, out bool fichierLu);
            FichierDuJoueurLu = fichierLu;
            equipement.PorterLesGardes(etat);
            AccorderLeMorceau();
        }

        // Prend le fichier du joueur à `chemin` (nul : nulle part). Avant la préparation, elle le lira ; après, hors d'une
        // run, l'état est relu, ce que le héros porte devient l'objet que ce fichier garde, et `LeLieuAChange` le dit si son
        // lieu n'est pas celui d'avant. Pendant une run, le fichier ne sert qu'à partir de son prochain enregistrement.
        public void UtiliserLeFichierDuJoueur(string chemin)
        {
            cheminDonne = true;
            cheminDuJoueur = chemin;
            if (!lu || plan == null) return;
            if (run != null)
            {
                fichierDuJoueur = new FichierDuJoueur(chemin);
                return;
            }
            if (equipement.Butin == null) return;
            string avant = Lieu;
            equipement.Vider();
            LireLeJoueur();
            if (Lieu != avant) LeLieuAChange?.Invoke();
        }

        // Prend `autre` pour fichier de run, hors d'une run : la run se relit sur lui, avec les salles, les lieux et le boss de
        // la scène, puis relit l'état du joueur et fait porter l'objet gardé. Faux, et rien ne change, pendant une run ; faux
        // aussi quand le nouveau fichier est refusé (dit au journal) : la run ne part plus.
        public bool UtiliserLeFichierDeRun(TextAsset autre)
        {
            if (run != null) return false;
            string avant = lu && plan != null ? Lieu : null;
            fichier = autre;
            return Relire(avant);
        }

        // Le fichier d'objets ne change que hors d'une run.
        bool HorsDUneRun() => run == null;

        // L'équipement vient de relire son butin d'un autre fichier : la run, déjà préparée, se relit sur lui.
        void RelireSurLeButin()
        {
            if (!lu) return;
            Relire(plan != null ? Lieu : null);
        }

        // Oublie le plan et l'état du joueur, vide ce que le héros porte, puis se prépare de nouveau, comme au lancement ;
        // `LeLieuAChange` le dit quand le lieu n'est plus `avant`. Faux si la run ne peut plus se jouer.
        bool Relire(string avant)
        {
            lu = false;
            plan = null;
            etat = null;
            fichierDuJoueur = null;
            FichierDuJoueurLu = false;
            Refus = null;
            fichiersDesSalles.Clear();
            if (equipement != null) equipement.Vider();
            bool pret = Preparer();
            if (Lieu != avant) LeLieuAChange?.Invoke();
            return pret;
        }

        // Vrai si `objet` est sur l'étal de la halte en cours sans que le héros l'ait jamais vu : il rejoint le répertoire
        // à cette halte.
        public bool EstNouveau(Objet objet) => objet != null && EnHalte && nouveaux.Exists(o => ReferenceEquals(o, objet));

        // Note la fin de la run, une seule fois : le plus rare des objets portés est choisi, à rareté égale celui du premier
        // emplacement, et le choix s'enregistre. Rien hors d'une fin.
        public void NoterLaFin()
        {
            if (finNotee || !AFin) return;
            finNotee = true;
            choix = null;
            foreach (var objet in ObjetsDeLaFin)
                if (choix == null || objet.Rarete > choix.Rarete) choix = objet;
            EnregistrerLeChoix();
        }

        // Choisit `objet`, l'un des objets de la fin, et l'enregistre. Faux hors d'une fin, ou pour un objet que le héros ne
        // porte pas : rien ne change.
        public bool Choisir(Objet objet)
        {
            NoterLaFin();
            if (!finNotee || objet == null || !Parmi(ObjetsDeLaFin, objet)) return false;
            if (ReferenceEquals(objet, choix)) return true;
            choix = objet;
            EnregistrerLeChoix();
            return true;
        }

        // Fait passer le choix à l'objet suivant de la rangée (`sens` positif) ou au précédent, en faisant le tour. Faux
        // hors d'une fin ou avec moins de deux objets : rien ne change.
        public bool ChangerLeChoix(int sens)
        {
            NoterLaFin();
            var objets = ObjetsDeLaFin;
            if (!finNotee || objets.Count <= 1 || sens == 0) return false;
            int i = 0;
            while (i < objets.Count && !ReferenceEquals(objets[i], choix)) i++;
            int n = objets.Count;
            return Choisir(objets[(((i + Math.Sign(sens)) % n) + n) % n]);
        }

        static bool Parmi(IReadOnlyList<Objet> objets, Objet objet)
        {
            foreach (var present in objets)
                if (ReferenceEquals(present, objet)) return true;
            return false;
        }

        // L'état que le fichier enregistre à la fin de la run, avec l'objet choisi.
        void EnregistrerLeChoix()
        {
            etat = EtatDeLaRun(choix != null ? new[] { choix } : Array.Empty<Objet>());
            Enregistrer();
        }

        // L'état que le fichier enregistre pendant la run ou à sa fin, le seul endroit qui le construit : le répertoire du
        // départ grandi des rencontres, les objets `gardes`, les victoires que la run du cœur laisse (celles du départ,
        // plus une quand elle est finie sur son boss vaincu), les contraintes et le lieu du départ.
        EtatDuJoueur EtatDeLaRun(IEnumerable<Objet> gardes)
        {
            var repertoire = new List<Objet>(run.EtatDeDepart.Repertoire);
            repertoire.AddRange(run.Rencontres);
            bool close = run.Etat == EtatDeRun.Finie || run.Etat == EtatDeRun.Morte;
            int victoires = close ? run.EtatSuivant.Victoires : run.EtatDeDepart.Victoires;
            return new EtatDuJoueur(run.Butin, repertoire, gardes, victoires, run.EtatDeDepart.Contraintes, run.EtatDeDepart.Lieu);
        }

        void Enregistrer()
        {
            if (fichierDuJoueur != null && etat != null) fichierDuJoueur.Enregistrer(etat);
        }

        // La run vient d'entrer dans une halte : les objets que son étal fait rencontrer pour la première fois (ceux que la
        // run du cœur a ajoutés à ses rencontres, au-delà de `dejaRencontres`) sont nouveaux, et le fichier enregistre le
        // répertoire grandi, avec l'objet gardé du départ.
        void NoterLesRencontres(int dejaRencontres)
        {
            nouveaux.Clear();
            for (int i = dejaRencontres; i < run.Rencontres.Count; i++) nouveaux.Add(run.Rencontres[i]);
            etat = EtatDeLaRun(run.EtatDeDepart.Gardes);
            Enregistrer();
        }

        void Refuser(string raison, int ligne)
        {
            Refus = raison;
            Debug.LogError("RUN : " + name + " ne peut pas se jouer : " + raison + (ligne >= 0 ? " (ligne " + ligne + ")" : ""));
        }

        // Une image : la durée de la run avance des échantillons joués, le passage en cours aussi, et la fin de la run se note
        // à l'image où elle arrive.
        public void Actualiser()
        {
            Compter();
            AvancerLePassage();
            if (!finNotee && AFin) NoterLaFin();
        }

        // Fait avancer le passage en cours des échantillons joués depuis son dernier pas, sur tous les morceaux, comptés en
        // temps du morceau qui joue. Rien n'avance pendant que le combat est suspendu (la pause ouverte, le héros tombé),
        // dont les échantillons sont laissés, ni avant le premier échantillon d'un morceau. Au plus noir, la run prend la
        // porte ; le voile levé, le passage est fini.
        void AvancerLePassage()
        {
            if (passage == null) return;
            double temps = 0;
            if (horloge != null && horloge.Commence)
            {
                long joues = horloge.EchantillonsDeTousLesMorceaux;
                if (echantillonDuPassage >= 0 && !(heros != null && heros.CombatSuspendu))
                    temps = TempsDuMorceau(Math.Max(0, joues - echantillonDuPassage));
                echantillonDuPassage = joues;
            }
            if (passage.Avancer(temps))
            {
                PasserAuPlusNoir();
                if (horloge != null) echantillonDuPassage = horloge.EchantillonsDeTousLesMorceaux;
            }
            if (passage != null && passage.Phase == PhaseDuPassage.Fini) OublierLePassage();
        }

        // Les temps du morceau qui joue que durent `echantillons` échantillons, sur la durée du temps où en est son horloge,
        // lue sur sa carte des temps. Le dernier temps d'une carte listée n'a pas de suivant : c'est celui d'avant qui
        // donne la durée. Une carte qui ne liste pas deux temps n'en donne aucune : rien n'avance.
        double TempsDuMorceau(long echantillons)
        {
            var lue = horloge.Horloge;
            var carte = lue.Carte;
            long k = Math.Max(0, carte.DernierTempsAtteint(lue.Instant(horloge.EchantillonsJoues)));
            if (!carte.EstConstante)
            {
                // Le dernier temps de la carte n'a pas de suivant : la durée se lit sur celui d'avant.
                long dernier = carte.NombreDeTemps - 1;
                if (k >= dernier) k = dernier - 1;
            }
            if (k < 0) return 0;
            double duree = carte.InstantDuTemps(k + 1) - carte.InstantDuTemps(k);
            return duree > 0 ? echantillons / (double)lue.Frequence / duree : 0;
        }

        void OublierLePassage()
        {
            passage = null;
            porteDuPassage = -1;
            echantillonDuPassage = -1;
        }

        // Ajoute à la durée les échantillons joués depuis la dernière lecture, sauf combat suspendu ; rien hors d'une run
        // en cours. Ils se comptent sur tous les morceaux joués : au changement de morceau, la durée ne perd ni ne gagne
        // rien.
        void Compter()
        {
            if (horloge == null || !horloge.Commence) return;
            long joues = horloge.EchantillonsDeTousLesMorceaux;
            bool enCours = run != null && run.Etat != EtatDeRun.Finie && run.Etat != EtatDeRun.Morte;
            if (enCours && dernierEchantillon >= 0 && !(heros != null && heros.CombatSuspendu))
                EchantillonsDeLaRun += Math.Max(0, joues - dernierEchantillon);
            dernierEchantillon = enCours ? joues : -1;
        }

        // Le héros entre dans le cercle : la run part, sur les échantillons joués et de l'état du joueur, et la salle charge
        // sa première salle. Faux si elle ne peut pas partir : la salle ne s'ouvre pas.
        bool Partir()
        {
            if (!Preparer() || equipement.Butin == null || etat == null || horloge == null || !horloge.Commence) return false;
            long graine = horloge.EchantillonsDeTousLesMorceaux;
            run = new Run(plan, equipement.Butin, (ulong)graine, etat);
            OublierLaFin();
            equipement.Adopter(run.Equipement);
            EchantillonsDeLaRun = 0;
            dernierEchantillon = horloge.EchantillonsDeTousLesMorceaux;
            Departs++;
            DonnerLesChiffres(run.Chiffres);
            if (salle.Charger(fichiersDesSalles[run.Salle]))
            {
                UneRunEstPartie?.Invoke();
                return true;
            }
            run = null;
            dernierEchantillon = -1;
            DonnerLesChiffres(ChiffresDesContraintes.Aucune);
            return false;
        }

        // Hors d'une run, la run part sans le cercle : la salle lit le temps de cette image, la run part comme au cercle et
        // charge sa première salle, qui s'ouvre sur le temps qui suit, quel que soit l'ordre où la salle et la run jouent leur
        // image. Faux si une run est déjà partie ou si elle ne peut pas partir : la salle reste en attente.
        public bool PartirSansLeCercle()
        {
            if (run != null || salle == null) return false;
            salle.LireLeTemps();
            if (!Partir()) return false;
            salle.Lancer();
            return true;
        }

        // Donne à la salle et au héros les chiffres des contraintes de la run : au départ ceux de la run, à sa clôture
        // aucun. La salle les prend à son prochain `Charger` ou à sa prochaine remise ; le boss reçoit son facteur de vie à
        // la porte du boss.
        void DonnerLesChiffres(ChiffresDesContraintes chiffres)
        {
            salle.Contraintes = chiffres;
            if (heros != null) heros.Contraintes = chiffres;
        }

        // La salle est nettoyée : la run paie la bourse, tire l'objet promis et ses portes ; les portes s'ouvrent et
        // l'objet se pose, à cette image.
        void Nettoyer()
        {
            if (run == null || run.Etat != EtatDeRun.EnSalle) return;
            Compter();
            int avant = run.Bourse.Cuivre;
            run.Nettoyer();
            salle.OuvrirLesPortes(run.Portes.Count);
            if (seuil != null) seuil.Poser(run.AuSeuil);
            int gain = run.Bourse.Cuivre - avant;
            if (gain > 0) LaBourseAGagne?.Invoke(gain);
        }

        // Le héros a franchi une porte ouverte : le passage part de cette image, et les portes ne se repèrent plus au bord de
        // l'écran. La porte de la fin, elle, est prise tout de suite : rien ne change de salle, l'écran de fin a la parole.
        // Sans réglages, le passage n'a ni fermeture ni ouverture : la porte est prise à cette image. Une porte de la halte
        // franchie pendant que le voile de l'entrée se lève relance le passage depuis l'opacité où il en est.
        void PasserLaPorte()
        {
            if (run == null || (run.Etat != EtatDeRun.SurLeSeuil && run.Etat != EtatDeRun.ALaHalte)) return;
            if (passage != null && passage.Phase == PhaseDuPassage.Fermeture) return;
            int indice = salle.PorteFranchie;
            if (indice < 0 || indice >= run.Portes.Count) return;
            if (run.Portes[indice].Destination == DestinationDePorte.Fin)
            {
                Prendre(indice);
                return;
            }
            Compter();
            double depuis = passage != null ? passage.Opacite : 0;
            // Un échantillon de l'horloge audio, en temps : l'arrondi dont les pas du passage peuvent manquer leur fin.
            double unEchantillon = horloge != null && horloge.Commence ? TempsDuMorceau(1) : 0;
            passage = new PassageDUnePorte(reglages != null ? reglages.tempsDeFermeture : 0, reglages != null ? reglages.tempsDOuverture : 0, depuis, unEchantillon);
            porteDuPassage = indice;
            echantillonDuPassage = horloge != null && horloge.Commence ? horloge.EchantillonsDeTousLesMorceaux : -1;
            if (salle.porte != null) salle.NePlusReperer(salle.porte.transform);
            if (salle.secondePorte != null) salle.NePlusReperer(salle.secondePorte.transform);
            AvancerLePassage();
        }

        // Le voile est au plus noir : la run prend la porte franchie, et `LeVoileEstAuPlusNoir` le dit.
        void PasserAuPlusNoir()
        {
            int indice = porteDuPassage;
            porteDuPassage = -1;
            if (run == null || (run.Etat != EtatDeRun.SurLeSeuil && run.Etat != EtatDeRun.ALaHalte) || indice < 0 || indice >= run.Portes.Count) return;
            Prendre(indice);
            LeVoileEstAuPlusNoir?.Invoke();
        }

        // La run prend la porte `indice` : la salle devient la suivante, ouverte sur le temps qui suit cette image, la halte,
        // laisse la place au boss, ou reste ouverte sur la fin.
        void Prendre(int indice)
        {
            Compter();
            if (seuil != null) seuil.Retirer();
            int dejaRencontres = run.Rencontres.Count;
            run.Prendre(indice);
            switch (run.Etat)
            {
                case EtatDeRun.EnSalle:
                    RamenerLeHeros();
                    // La salle lit le temps de cette image avant d'être lancée : elle s'ouvre sur celui qui suit, quel que
                    // soit l'ordre où la salle et la run jouent leur image.
                    salle.LireLeTemps();
                    if (salle.Charger(fichiersDesSalles[run.Salle])) salle.Lancer();
                    break;
                case EtatDeRun.ALaHalte:
                    NoterLesRencontres(dejaRencontres);
                    RamenerLeHeros();
                    if (heros != null) heros.Soigner(run.Chiffres.SoinDeLaHalte);
                    salle.OuvrirLaHalte(run.Portes.Count);
                    break;
                case EtatDeRun.AuBoss:
                    // Le héros garde tout ; la salle remise ferme ses portes, et son cercle de départ, retiré, n'ouvre rien.
                    RamenerLeHeros();
                    salle.Remettre();
                    salle.RetirerLeCercle();
                    if (boss == null || !boss.Engager(run.Chiffres.FacteurDeVie))
                        Debug.LogError("RUN : " + name + " a passé la porte du boss, mais le boss ne s'engage pas");
                    break;
                case EtatDeRun.Finie:
                    // L'écran de fin a la parole : les portes restent ouvertes, mais ne se repèrent plus au bord de l'écran.
                    if (salle.porte != null) salle.NePlusReperer(salle.porte.transform);
                    if (salle.secondePorte != null) salle.NePlusReperer(salle.secondePorte.transform);
                    break;
            }
            UnePorteEstPassee?.Invoke();
        }

        // À la halte, le geste de l'étal à cet emplacement : l'achat de l'objet à vendre, ou la reprise de l'achat qui y a été
        // fait. Le cœur décide et le récit le garde ; vrai si l'équipement et la bourse ont changé. Faux hors de la halte,
        // une fois sa porte franchie, sans objet à vendre ni achat à reprendre, ou sans assez de cuivre : rien ne change.
        public bool EchangerALEtal(string emplacement)
        {
            if ((passage != null && passage.Phase == PhaseDuPassage.Fermeture) || run == null || run.Etat != EtatDeRun.ALaHalte || run.Etal == null) return false;
            return run.Etal.Achete(emplacement) ? run.Reprendre(emplacement) : run.Acheter(emplacement);
        }

        // Pose le héros à sa place de départ, sans rien changer d'autre en lui.
        void RamenerLeHeros()
        {
            Brancher();
            if (heros == null || !placeNotee) return;
            heros.Placer(place);
            heros.transform.rotation = regard;
            Physics.SyncTransforms();
        }

        // Le boss engagé par la run est tombé : la run est finie, sans rien payer, et sa durée s'arrête à cette image. Sa fin
        // se note à cette image : la victoire est enregistrée avant la relance. Le boss engagé par son cercle, sans run, ne
        // finit rien et ne compte aucune victoire.
        void VaincreLeBoss()
        {
            if (run == null || run.Etat != EtatDeRun.AuBoss) return;
            Compter();
            run.VaincreLeBoss();
            NoterLaFin();
        }

        // Le héros est tombé, ou la run finie repart : la run est close, sa bourse et ce qu'il porte se vident. Le cœur garde
        // l'objet choisi (le plus rare, sans choix), et l'état qui en sort, enregistré, est celui de la run suivante, qui
        // attend le cercle. Une run qui n'est ni tombée ni finie (relancée à une halte) garde l'état déjà enregistré. Un
        // passage en cours est oublié : le voile est levé à cette image, sans fondu.
        public void Abandonner()
        {
            OublierLePassage();
            if (run == null) return;
            Compter();
            if (run.Etat == EtatDeRun.EnSalle || run.Etat == EtatDeRun.AuBoss) run.Mourir();
            if (run.Etat == EtatDeRun.Finie || run.Etat == EtatDeRun.Morte)
            {
                NoterLaFin();
                run.Garder(choix != null ? new[] { choix } : Array.Empty<Objet>());
                etat = run.EtatSuivant;
                Enregistrer();
            }
            run = null;
            DonnerLesChiffres(ChiffresDesContraintes.Aucune);
            OublierLaFin();
            EchantillonsDeLaRun = 0;
            dernierEchantillon = -1;
        }

        // Plus de fin notée, ni de choix, ni d'objets nouveaux : une run part ou vient d'être close.
        void OublierLaFin()
        {
            finNotee = false;
            choix = null;
            nouveaux.Clear();
        }
    }

    // La place d'un lieu du fichier de run dans la scène : son nom, tel que le fichier l'écrit, le morceau qui s'y joue et
    // son ambiance.
    [Serializable]
    public sealed class LieuEnScene
    {
        [Tooltip("le nom du lieu, tel que le fichier de run l'écrit")]
        public string nom;
        [Tooltip("le morceau du lieu, en sections ; aucun : le morceau des salles")]
        public ReglagesDuMorceauEnSections morceau;
        [Tooltip("l'ambiance du lieu : sa salle, sa halte et son boss")]
        public ReglagesDeLAmbiance ambiance;
    }
}
