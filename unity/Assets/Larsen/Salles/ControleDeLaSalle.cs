using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen
{
    public enum EtatDeLaSalle { Attente, Combat, Nettoyee }

    // Une salle en scène : elle joue les vagues que son fichier décrit, aux instants que le cœur lui dit
    // (`DeroulementDeLaSalle`), et s'ouvre quand le dernier ennemi tombe.
    //   - En attente, rien n'entre : le joueur lit, essaie ses gestes, et lance la salle en entrant dans le cercle de
    //     départ. La salle s'ouvre alors sur le temps suivant du morceau.
    //   - Avant le combat, la salle prépare ses ennemis : dès que son fichier est lu, et à chaque remise, le catalogue en
    //     fabrique d'avance autant de chaque type que ses vagues en font entrer, leur corps à squelette posé et le disque de
    //     leur marque fait, et ils attendent éteints sous la salle (`CatalogueDesEnnemis.Preparer`). Une vague ne fabrique
    //     rien : elle prend ses ennemis dans cette réserve.
    //   - En combat, chaque vague entre sur le temps que sa donnée dit : ses ennemis préparés entrent comme des ennemis
    //     neufs (`ControleDeLEnnemi.Entrer`) à leur entrée (celle qu'ils nomment, sinon la suivante à tour de rôle), tournés
    //     vers le héros, et éveillés ; ceux
    //     d'un type qui a une marque sortent de la neige (`ControleDeLEnnemi.SortirDeLaNeige`), qu'ils soient partis par
    //     leurs temps ou par les ennemis restants. Les ennemis d'un type qui va à plusieurs reçoivent la meute de leur type
    //     dans la salle (`MeuteDesEnnemis`, une par type, vidée à la remise) : leurs places autour du héros et leurs
    //     annonces ensemble. Un
    //     ennemi tombé ne revient pas : il ne compte plus dès l'image du coup (les vagues, la porte et le butin n'attendent
    //     pas), et son corps est retiré de la salle quand son temps à terre est passé. Le combo et les couches du morceau ne sont pas
    //     touchés : ils continuent d'une vague à l'autre. Elle dit les temps qui restent avant la vague due par ses temps
    //     (`TempsAvantLaProchaineVague`), et en allume les entrées pendant ses derniers temps (`EntreesAllumees`) ; une
    //     vague partie par les ennemis restants entre sans s'être annoncée.
    //   - Nettoyée (toutes les vagues parties, plus aucun ennemi), la porte s'ouvre et la salle le signale (`EstNettoyee`) :
    //     son corps n'arrête plus personne tout de suite, et elle s'efface en `tempsDOuvertureDeLaPorte` temps du morceau
    //     (`Porte.Avancer`, à chaque image, même sans morceau qui joue) ; la run y ouvre ses portes (`OuvrirLesPortes`,
    //     une ou deux) et y pose l'objet du seuil. Le héros qui franchit une porte ouverte sort de la salle (`Sortir`),
    //     une fois, et la salle dit laquelle (`PorteFranchie`) : la run de l'arène s'y branche ; sans elle, la scène se
    //     recharge. Une porte ouverte est repérée au bord de l'écran.
    //   - La fin de salle (`Fin`, fabriquée en jeu sur son objet) part à l'image où elle est nettoyée par la chute d'un
    //     ennemi, avant que le nettoyage soit signalé : le temps du jeu ralentit un instant et la caméra s'approche. Une salle
    //     nettoyée sans qu'aucun ennemi soit tombé depuis son ouverture (la halte) ne ralentit rien. La remise et la porte
    //     franchie, juste avant la sortie, lèvent le ralenti.
    //   - `Remettre` la ramène à son état de départ, sans relire son fichier : la relance s'en sert.
    //   - Le boss engagé retire le cercle de départ (`RetirerLeCercle`) : il ne se voit plus et n'ouvre plus la salle
    //     jusqu'à la remise.
    //   - La run la fait jouer salle après salle, sans recharger la scène : `AvantDOuvrir` lui fait charger sa première
    //     salle quand le héros entre dans le cercle ; `Charger` lui fait lire un autre fichier ; `Lancer` l'ouvre sans
    //     cercle, sur le temps qui suit le dernier lu (`LireLeTemps` le lit à l'image même) ; `OuvrirLaHalte` en fait une
    //     salle sans ennemi aux portes ouvertes, sa réserve vidée.
    //   - Les contraintes de la run (`Contraintes`) : le délai de chaque vague sauf la première est pressé par leur facteur
    //     de délai, calculé par le cœur, et chaque ennemi entre endurci de leur facteur de vie. Sans run, rien ne change.
    // Le temps de la salle se compte en temps du morceau, lus sur l'horloge audio, sans ceux passés combat suspendu (la
    // pause ouverte, le héros tombé) : aucune vague n'entre pendant une pause. Sans morceau qui joue, rien ne se lance.
    // Un fichier que le cœur refuse (illisible, un type que le catalogue ne connaît pas, une entrée que la salle n'a
    // pas) est dit au journal avec sa raison, et la salle ne se lance jamais. Les chiffres viennent de `reglages`.
    public sealed class ControleDeLaSalle : MonoBehaviour
    {
        // La moitié : d'une épaisseur à sa mi-hauteur.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ReglagesDeLaSalle reglages;
        [Tooltip("le fichier de la salle : ses vagues, une par ligne (docs/REGLES.md, « Les salles »)")]
        public TextAsset fichier;
        public CatalogueDesEnnemis catalogue;
        public ControleDuHeros heros;
        [Tooltip("le morceau sur lequel les vagues entrent ; sans lui, la salle ne se lance pas")]
        public HorlogeDuMorceau horloge;
        [Tooltip("le centre du cercle de départ, au sol")]
        public Transform depart;
        [Tooltip("les entrées de la salle, au sol ; chacune porte le nom par lequel le fichier la désigne")]
        public Transform[] entrees;
        public Porte porte;
        [Tooltip("la seconde porte : la run l'ouvre quand elle propose deux récompenses ; sans elle, une seule porte s'ouvre")]
        public Porte secondePorte;
        [Tooltip("le butin du seuil : ses réglages et l'équipement du héros disent les cases que les repères au bord laissent libres ; sans lui, aucune")]
        public ButinDuSeuil seuil;
        [Tooltip("la matière du cercle de départ : froide, jamais celle du danger")]
        public Material matiereDuCercle;
        [Tooltip("la matière des repères des entrées")]
        public Material matiereDesEntrees;

        // Ce que franchir la porte ouverte déclenche ; par défaut, recharger la scène active. Un test y met la sienne.
        public Action Sortir = RechargerLaScene;
        // Ce que la salle demande quand le héros entre dans son cercle, avant de s'ouvrir : la run y charge sa première
        // salle. Faux, la salle ne s'ouvre pas ; sans rien, elle s'ouvre sur son fichier.
        public Func<bool> AvantDOuvrir;
        // Une vague vient d'entrer.
        public event Action<DepartDeVague> UneVagueEstPartie;
        // La salle vient d'être nettoyée : la porte s'ouvre à cette image.
        public event Action EstNettoyee;

        readonly List<ControleDeLEnnemi> vivants = new List<ControleDeLEnnemi>();
        readonly List<ControleDeLEnnemi> tombes = new List<ControleDeLEnnemi>();
        TempsDeCombat temps = new TempsDeCombat();
        // Le numéro du morceau vu à la dernière lecture ; -1 avant la première.
        int morceauLu = -1;
        Salle donnees;
        DeroulementDeLaSalle deroulement;
        bool lue;
        bool sortie;
        int prochaineEntree;
        Mesh maillageDuCercle;
        MeshRenderer cercle;
        bool reperesPoses;
        // Le dernier temps de combat lu ; -1 tant qu'aucun ne l'est.
        long combatLu = -1;
        // Le dernier temps de combat lu, que la remise n'oublie pas : `Lancer` ouvre la salle sur le temps qui le suit.
        long dernierTempsLu = -1;
        // `Lancer` n'a pas encore trouvé de temps lu : la salle s'ouvre à l'image suivante.
        bool lancementDemande;
        readonly Dictionary<Transform, Renderer> reperes = new Dictionary<Transform, Renderer>();
        readonly List<Transform> allumees = new List<Transform>();
        readonly List<Transform> aReperer = new List<Transform>();
        readonly List<Transform> autresPoints = new List<Transform>();
        // Une meute par type qui va à plusieurs, vidée à la remise.
        readonly Dictionary<ReglagesDeLEnnemi, MeuteDesEnnemis> meutes = new Dictionary<ReglagesDeLEnnemi, MeuteDesEnnemis>();
        // Vrai quand un ennemi de la salle est tombé depuis son ouverture : seule cette chute fait partir la fin de salle.
        bool unEnnemiEstTombe;
        FinDeSalle fin;
        // Les ennemis préparés pour les vagues du fichier lu, par type, éteints sous la salle jusqu'à leur entrée.
        readonly Dictionary<string, List<ControleDeLEnnemi>> reserve = new Dictionary<string, List<ControleDeLEnnemi>>();

        public EtatDeLaSalle Etat { get; private set; } = EtatDeLaSalle.Attente;
        // Vrai quand le boss a retiré le cercle de départ : il ne se voit plus et n'ouvre plus la salle, jusqu'à la remise.
        public bool CercleRetire { get; private set; }
        public bool EnCombat => Etat == EtatDeLaSalle.Combat;
        // Vrai dans une halte : une salle sans ennemi, ses portes ouvertes, nettoyée d'avance.
        public bool EnHalte { get; private set; }
        // La porte que le héros a franchie : 0 la première, 1 la seconde ; -1 tant qu'aucune ne l'est.
        public int PorteFranchie { get; private set; } = -1;
        // Ce que le cœur a lu du fichier ; nul tant qu'il n'est pas lu, ou s'il est refusé.
        public Salle Donnees => donnees;
        // La raison du refus du fichier ; nulle s'il est accepté.
        public string Refus { get; private set; }
        public int NombreDeVagues => donnees != null ? donnees.Vagues.Count : 0;
        public int VaguesParties => deroulement != null ? deroulement.VaguesParties : 0;
        // Les ennemis en vie, dans l'ordre où ils sont entrés.
        public IReadOnlyList<ControleDeLEnnemi> Ennemis => vivants;
        public int EnnemisVivants => vivants.Count;
        // Le temps de combat où la salle s'est ouverte ; -1 tant qu'elle attend.
        public long TempsDOuverture => deroulement != null ? deroulement.TempsDOuverture : -1;
        // Les temps du morceau passés combat suspendu : ils ne comptent pas dans les instants des vagues.
        public long TempsSuspendus => temps.Suspendus;
        public MeshRenderer Cercle => cercle;
        // Les repères au bord de l'écran de ses ennemis et de ses entrées allumées, ajoutés à son objet en jeu.
        public ReperesAuBord Reperes { get; private set; }
        // La fin de la salle nettoyée : le ralenti et l'approche de la caméra, ajoutés à son objet en jeu à la première demande.
        public FinDeSalle Fin
        {
            get
            {
                if (fin != null) return fin;
                fin = GetComponent<FinDeSalle>();
                if (fin == null) fin = gameObject.AddComponent<FinDeSalle>();
                fin.salle = this;
                return fin;
            }
        }
        // Les réglages du butin du seuil ; nuls sans butin du seuil relié.
        public ReglagesDuButin ReglagesDuButin => seuil != null ? seuil.reglages : null;
        // Les réglages de la run à l'écran, que la run donne à la salle qu'elle joue : les repères au bord laissent la place
        // du compteur de la bourse ; nuls sans run reliée. Non sérialisés : la scène ne les porte pas.
        public ReglagesDeLaRun ReglagesDeLaRun { get; set; }
        // Les réglages du boss, que le boss donne à la salle pendant son combat : les repères au bord laissent la place de
        // sa barre ; nuls hors du combat. Non sérialisés : la scène ne les porte pas.
        public ReglagesDuBoss BarreDuBoss { get; set; }
        // Les chiffres des contraintes de la run qui la fait jouer : le facteur de délai presse ses vagues sauf la première,
        // le facteur de vie endurcit chaque ennemi à son entrée. Sans run, aucun. La run les donne avant `Charger` : le
        // déroulement les prend à la lecture et à la remise. Non sérialisés : la scène ne les porte pas.
        public ChiffresDesContraintes Contraintes
        {
            get => contraintes;
            set => contraintes = value ?? ChiffresDesContraintes.Aucune;
        }
        ChiffresDesContraintes contraintes = ChiffresDesContraintes.Aucune;
        // Le nombre d'emplacements de ce que porte le héros ; 0 sans butin du seuil relié, ou si le butin est refusé.
        public int Emplacements
        {
            get
            {
                var butin = seuil != null && seuil.equipement != null ? seuil.equipement.Butin : null;
                return butin != null ? butin.Emplacements.Count : 0;
            }
        }

        // Les temps de combat qui restent avant que la prochaine vague entre par ses temps, comptés depuis le dernier temps
        // lu (depuis l'ouverture, à l'image qui lance la salle) ; -1 hors du combat, ou quand la prochaine vague n'attend
        // que des ennemis tombés. La pause ne le fait pas avancer : il se lit en temps de combat.
        public long TempsAvantLaProchaineVague
        {
            get
            {
                if (Etat != EtatDeLaSalle.Combat || deroulement == null) return -1;
                long du = deroulement.TempsDuProchainDepart;
                return du < 0 ? -1 : du - Math.Max(combatLu, deroulement.TempsDOuverture);
            }
        }

        // Les entrées allumées : celles par où la vague due par ses temps va entrer, pendant ses `tempsDAllumageDesEntrees`
        // derniers temps ; aucune sinon.
        public IReadOnlyList<Transform> EntreesAllumees => allumees;

        // Ce que l'écran doit pouvoir montrer : chaque ennemi en vie, puis chaque entrée allumée, puis ce qui s'est fait
        // repérer (`Reperer`) : l'objet posé sur le seuil.
        public IReadOnlyList<Transform> PointsAReperer
        {
            get
            {
                aReperer.Clear();
                foreach (var ennemi in vivants)
                    if (ennemi != null) aReperer.Add(ennemi.transform);
                aReperer.AddRange(allumees);
                foreach (var point in autresPoints)
                    if (point != null) aReperer.Add(point);
                return aReperer;
            }
        }

        // Ajoute `point` à ce que l'écran doit pouvoir montrer, une seule fois, jusqu'à `NePlusReperer`.
        public void Reperer(Transform point)
        {
            if (point != null && !autresPoints.Contains(point)) autresPoints.Add(point);
        }

        public void NePlusReperer(Transform point) => autresPoints.Remove(point);

        void Update() => Actualiser();

        void OnDestroy()
        {
            if (maillageDuCercle == null) return;
            if (Application.isPlaying) Destroy(maillageDuCercle);
            else DestroyImmediate(maillageDuCercle);
            maillageDuCercle = null;
        }

        // Lit le fichier de la salle, une seule fois. Les types sont ceux du catalogue, les entrées celles de la scène :
        // un nom que l'un ou l'autre ne connaît pas refuse la salle. Faux si elle ne peut pas se jouer.
        public bool Preparer()
        {
            if (lue) return donnees != null;
            lue = true;
            if (reglages == null || fichier == null || catalogue == null || heros == null)
            {
                Refuser("il manque les réglages, le fichier, le catalogue ou le héros");
                return false;
            }
            try
            {
                donnees = Salle.Lire(fichier.text, catalogue.Noms(), NomsDesEntrees());
            }
            catch (SalleRefusee refus)
            {
                Refuser(refus.Message);
                return false;
            }
            deroulement = new DeroulementDeLaSalle(donnees, contraintes.FacteurDeDelai);
            RemplirLaReserve();
            return true;
        }

        void Refuser(string raison)
        {
            Refus = raison;
            Debug.LogError("SALLE : " + name + " ne peut pas se jouer : " + raison);
        }

        List<string> NomsDesEntrees()
        {
            var noms = new List<string>();
            foreach (var entree in entrees ?? Array.Empty<Transform>())
                if (entree != null) noms.Add(entree.name);
            return noms;
        }

        // Une image de la salle : elle retire les ennemis tombés, montre ou cache son cercle, puis attend, fait entrer ses
        // vagues ou guette la sortie du héros.
        public void Actualiser()
        {
            if (!Preparer()) return;
            Balayer();
            Decorer();
            Fin.Avancer();
            OublierLAncienMorceau();
            if (porte != null) porte.Avancer();
            if (secondePorte != null) secondePorte.Avancer();
            if (horloge == null || !horloge.Commence) return;
            bool suspendu = heros.CombatSuspendu;
            long combat = temps.Lire(Math.Max(0, horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues)), suspendu);
            combatLu = combat;
            dernierTempsLu = combat;
            if (suspendu) return;

            switch (Etat)
            {
                case EtatDeLaSalle.Attente:
                    if (lancementDemande)
                    {
                        Ouvrir(combat);
                        break;
                    }
                    if (CercleRetire || !HerosDansLeCercle()) break;
                    // La run charge ici sa première salle : la salle s'ouvre sur ce qu'elle a chargé.
                    if (AvantDOuvrir != null && (!AvantDOuvrir() || !Preparer())) break;
                    Ouvrir(combat);
                    break;
                case EtatDeLaSalle.Combat:
                    foreach (var depart in deroulement.Avancer(combat, vivants.Count)) FaireEntrer(depart);
                    if (!deroulement.Finie(vivants.Count)) break;
                    Etat = EtatDeLaSalle.Nettoyee;
                    OuvrirLesPortes(1);
                    if (unEnnemiEstTombe) Fin.Partir();
                    EstNettoyee?.Invoke();
                    break;
                case EtatDeLaSalle.Nettoyee:
                    if (sortie) break;
                    int franchie = Franchie(heros.transform.position);
                    if (franchie < 0) break;
                    sortie = true;
                    PorteFranchie = franchie;
                    Fin.Lever();
                    Sortir?.Invoke();
                    break;
            }
            // La salle lancée à cette image efface son cercle à cette image ; la vague entrée éteint ses entrées.
            MontrerLeCercle();
            Allumer();
        }

        // Remet la salle à son état de départ : plus aucun ennemi ni zone en jeu, aucune vague partie, les portes fermées,
        // le cercle de départ visible, en attente, hors d'une halte, le ralenti de la fin levé, et la réserve remplie pour
        // ses vagues. Son fichier n'est pas relu.
        public void Remettre()
        {
            RemettreLaSalle();
            RemplirLaReserve();
        }

        // La remise, sans toucher à la réserve : la salle qui lit un autre fichier la remplit ensuite pour ce qu'elle jouera,
        // celle qui devient une halte la vide.
        void RemettreLaSalle()
        {
            Fin.Lever();
            unEnnemiEstTombe = false;
            foreach (var ennemi in vivants)
            {
                if (ennemi == null) continue;
                ennemi.EstTombe -= Retirer;
                tombes.Add(ennemi);
            }
            vivants.Clear();
            meutes.Clear();
            Balayer(true);
            if (donnees != null) deroulement = new DeroulementDeLaSalle(donnees, contraintes.FacteurDeDelai);
            prochaineEntree = 0;
            sortie = false;
            PorteFranchie = -1;
            combatLu = -1;
            lancementDemande = false;
            EnHalte = false;
            CercleRetire = false;
            Etat = EtatDeLaSalle.Attente;
            OuvrirLesPortes(0);
            MontrerLeCercle();
            Allumer();
        }

        // Remet la salle à son départ et lui fait lire `fichierDeLaSalle` à la place du sien, par le cœur, sans recharger
        // la scène. Faux si le cœur le refuse : la salle ne se lance pas.
        public bool Charger(TextAsset fichierDeLaSalle)
        {
            RemettreLaSalle();
            fichier = fichierDeLaSalle;
            lue = false;
            donnees = null;
            deroulement = null;
            Refus = null;
            return Preparer();
        }

        // Remet la salle à son départ et l'ouvre sans passer par son cercle, sur le temps qui suit le dernier temps de
        // combat lu : la salle suivante d'une run part dès que le héros y entre. Sans temps lu, elle s'ouvre à l'image
        // suivante, sur le temps qui suit celui de cette image. Le cercle ne se montre pas.
        public void Lancer()
        {
            OublierLAncienMorceau();
            long lu = dernierTempsLu;
            Remettre();
            if (!Preparer()) return;
            if (lu >= 0) Ouvrir(lu);
            else lancementDemande = true;
            MontrerLeCercle();
            Allumer();
        }

        // Lit le temps de combat de cette image sur l'horloge audio, comme `Actualiser` le lit, sans rien faire d'autre : la
        // run s'en sert au plus noir d'un passage, avant `Lancer`, pour que la salle s'ouvre sur le temps qui suit cette
        // image même si elle n'a pas encore joué la sienne. Sans morceau qui joue, rien n'est lu.
        public void LireLeTemps()
        {
            OublierLAncienMorceau();
            if (horloge == null || !horloge.Commence || heros == null) return;
            long combat = temps.Lire(Math.Max(0, horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues)), heros.CombatSuspendu);
            combatLu = combat;
            dernierTempsLu = combat;
        }

        // Quand le morceau a changé depuis la dernière lecture, ses temps repartent de zéro : les temps de combat et le dernier
        // temps lu de l'ancien morceau sont oubliés, sans quoi la salle suivante s'ouvrirait des milliers de temps plus tard.
        // Elle se lit aussi avant le premier échantillon du nouveau morceau, et quand la salle est lancée, pour qu'aucun
        // temps de l'ancien ne serve. La première lecture n'oublie rien.
        void OublierLAncienMorceau()
        {
            if (horloge == null) return;
            int numero = horloge.NumeroDuMorceau;
            if (numero == morceauLu) return;
            bool change = morceauLu >= 0;
            morceauLu = numero;
            if (!change) return;
            temps = new TempsDeCombat();
            combatLu = -1;
            dernierTempsLu = -1;
        }

        // Le boss engagé retire le cercle de départ : il s'efface tout de suite et n'ouvre plus la salle. `Remettre` le rend.
        public void RetirerLeCercle()
        {
            CercleRetire = true;
            MontrerLeCercle();
        }

        // Fait de la salle une halte : remise à son départ, sans ennemi ni cercle, nettoyée d'avance, ses `portes` premières
        // portes ouvertes. Elle ne garde aucun ennemi préparé : la salle chargée après elle remplit la réserve. La franchir
        // sort de la salle, comme d'une salle nettoyée.
        public void OuvrirLaHalte(int portes)
        {
            RemettreLaSalle();
            ViderLaReserve();
            EnHalte = true;
            Etat = EtatDeLaSalle.Nettoyee;
            OuvrirLesPortes(portes);
            MontrerLeCercle();
            Allumer();
        }

        // Ouvre les `nombre` premières portes (la porte, puis la seconde) et ferme les autres. Une porte ouverte est
        // repérée au bord de l'écran ; fermée, plus.
        public void OuvrirLesPortes(int nombre)
        {
            Basculer(porte, nombre >= 1);
            Basculer(secondePorte, nombre > 1);
        }

        void Basculer(Porte cible, bool ouverte)
        {
            if (cible == null) return;
            if (ouverte)
            {
                cible.Ouvrir(horloge, reglages.tempsDOuvertureDeLaPorte);
                Reperer(cible.transform);
            }
            else
            {
                cible.Fermer();
                NePlusReperer(cible.transform);
            }
        }

        // La porte ouverte que `position` a franchie : 0 la porte, 1 la seconde ; -1 aucune.
        int Franchie(Vector3 position)
        {
            if (porte != null && porte.Franchie(position)) return 0;
            if (secondePorte != null && secondePorte.Franchie(position)) return 1;
            return -1;
        }

        // Ouvre la salle sur le temps qui suit `combat` : les temps de sa première vague se comptent depuis lui.
        void Ouvrir(long combat)
        {
            lancementDemande = false;
            unEnnemiEstTombe = false;
            combatLu = combat;
            deroulement.Ouvrir(combat + 1);
            Etat = EtatDeLaSalle.Combat;
        }

        // Vrai si le héros est dans le cercle de départ, à plat ; sans cercle posé, jamais.
        public bool HerosDansLeCercle()
        {
            if (depart == null) return false;
            var ecart = heros.transform.position - depart.position;
            ecart.y = 0;
            return ecart.magnitude <= reglages.rayonDuDepart;
        }

        // Les ennemis de la vague entrent : chacun par l'entrée qu'il nomme, sinon par la suivante à tour de rôle. Ceux qui
        // partagent une entrée s'écartent d'un cran de côté, pour ne pas naître l'un dans l'autre.
        void FaireEntrer(DepartDeVague depart)
        {
            var parEntree = new Dictionary<Transform, int>();
            foreach (var demande in depart.Vague.Ennemis)
            {
                var entree = Entree(demande.Entree);
                if (entree == null)
                {
                    Debug.LogError("SALLE : " + name + " n'a aucune entrée où poser l'ennemi " + demande);
                    continue;
                }
                parEntree.TryGetValue(entree, out int rang);
                parEntree[entree] = rang + 1;

                var versLeHeros = heros.transform.position - entree.position;
                versLeHeros.y = 0;
                if (versLeHeros == Vector3.zero) versLeHeros = entree.forward;
                var deCote = Vector3.Cross(Vector3.up, versLeHeros.normalized);
                var auSol = entree.position + deCote * (rang * reglages.ecartALEntree);

                // Un ennemi préparé entre ; sans lui (une réserve vidée par autre chose que ses vagues), le catalogue le fabrique.
                var ennemi = Prendre(demande.Type);
                if (ennemi != null)
                {
                    ennemi.heros = heros;
                    ennemi.horloge = horloge;
                    ennemi.Entrer(auSol, versLeHeros);
                }
                else ennemi = catalogue.Fabriquer(demande.Type, auSol, heros, horloge, versLeHeros, transform);
                if (contraintes.FacteurDeVie != 1m) ennemi.Endurcir(contraintes.FacteurDeVie);
                ennemi.Meute = MeuteDe(ennemi.reglages);
                ennemi.SortirDeLaNeige();
                ennemi.EstTombe += Retirer;
                vivants.Add(ennemi);
            }
            UneVagueEstPartie?.Invoke(depart);
        }

        // Remplit la réserve d'après le fichier lu : pour chaque type qu'il demande, autant d'ennemis préparés
        // (`CatalogueDesEnnemis.Preparer`, sous la salle, éteints) que ses vagues en font entrer ; les préparés d'un type de
        // trop, ou d'un type qu'il ne demande plus, sont retirés. Sans fichier lu, rien ne change.
        void RemplirLaReserve()
        {
            if (donnees == null || catalogue == null) return;
            var besoins = new Dictionary<string, int>();
            foreach (var vague in donnees.Vagues)
                foreach (var demande in vague.Ennemis)
                    besoins[demande.Type] = (besoins.TryGetValue(demande.Type, out int n) ? n : 0) + 1;
            foreach (var type in new List<string>(reserve.Keys))
            {
                besoins.TryGetValue(type, out int garder);
                var prepares = reserve[type];
                prepares.RemoveAll(e => e == null);
                while (prepares.Count > garder)
                {
                    RetirerDeLaReserve(prepares[prepares.Count - 1]);
                    prepares.RemoveAt(prepares.Count - 1);
                }
                if (prepares.Count == 0) reserve.Remove(type);
            }
            foreach (var besoin in besoins)
            {
                if (!reserve.TryGetValue(besoin.Key, out var prepares)) reserve[besoin.Key] = prepares = new List<ControleDeLEnnemi>();
                while (prepares.Count < besoin.Value) prepares.Add(catalogue.Preparer(besoin.Key, transform.position, heros, horloge, transform));
            }
        }

        // Un ennemi préparé du type `type`, sorti de la réserve ; nul si elle n'en a plus.
        ControleDeLEnnemi Prendre(string type)
        {
            if (!reserve.TryGetValue(type, out var prepares)) return null;
            while (prepares.Count > 0)
            {
                var ennemi = prepares[prepares.Count - 1];
                prepares.RemoveAt(prepares.Count - 1);
                if (ennemi != null) return ennemi;
            }
            return null;
        }

        // Retire tous les ennemis préparés de la réserve.
        void ViderLaReserve()
        {
            foreach (var prepares in reserve.Values)
                foreach (var ennemi in prepares) RetirerDeLaReserve(ennemi);
            reserve.Clear();
        }

        static void RetirerDeLaReserve(ControleDeLEnnemi ennemi)
        {
            if (ennemi == null) return;
            if (ennemi.Zone != null) Detruire(ennemi.Zone.gameObject);
            Detruire(ennemi.gameObject);
        }

        // Le nombre d'ennemis préparés du type `type` qui attendent dans la réserve.
        public int EnnemisEnReserve(string type)
        {
            if (!reserve.TryGetValue(type, out var prepares)) return 0;
            int n = 0;
            foreach (var ennemi in prepares)
                if (ennemi != null) n++;
            return n;
        }

        // La meute des ennemis du type de `reglagesDuType` dans la salle, posée à son premier ennemi ; nulle pour un type qui
        // va seul droit sur le héros.
        MeuteDesEnnemis MeuteDe(ReglagesDeLEnnemi reglagesDuType)
        {
            if (!MeuteDesEnnemis.VaAPlusieurs(reglagesDuType)) return null;
            if (!meutes.TryGetValue(reglagesDuType, out var meute)) meutes[reglagesDuType] = meute = new MeuteDesEnnemis(reglagesDuType);
            return meute;
        }

        // La meute du type `type` dans la salle ; nulle tant qu'aucun ennemi de ce type n'y est entré, ou pour un type qui
        // va seul.
        public MeuteDesEnnemis Meute(string type)
        {
            foreach (var paire in meutes)
                if (paire.Key != null && paire.Key.type == type) return paire.Value;
            return null;
        }

        // L'entrée nommée `nom` ; sans nom, la suivante à tour de rôle.
        Transform Entree(string nom) => Entree(nom, ref prochaineEntree);

        // L'entrée nommée `nom` ; sans nom, celle de rang `tour` à tour de rôle, et `tour` passe à la suivante.
        Transform Entree(string nom, ref int tour)
        {
            if (entrees == null || entrees.Length == 0) return null;
            if (nom != null)
            {
                foreach (var entree in entrees)
                    if (entree != null && entree.name == nom) return entree;
                return null;
            }
            var suivante = entrees[tour % entrees.Length];
            tour++;
            return suivante;
        }

        // Allume les entrées de la vague due par ses temps quand il lui en reste de 1 à `tempsDAllumageDesEntrees`, et
        // éteint les autres. Une entrée allumée prend la matière du cercle de départ, froide ; éteinte, celle des entrées.
        // Le tour de rôle des entrées est prévu sans être avancé : la vague prendra celles qui s'allument.
        void Allumer()
        {
            allumees.Clear();
            long reste = TempsAvantLaProchaineVague;
            if (reste >= 1 && reste <= reglages.tempsDAllumageDesEntrees && donnees != null && deroulement != null && !deroulement.ToutesLesVaguesSontParties)
            {
                int tour = prochaineEntree;
                foreach (var demande in donnees.Vagues[deroulement.VaguesParties].Ennemis)
                {
                    var entree = Entree(demande.Entree, ref tour);
                    if (entree != null && !allumees.Contains(entree)) allumees.Add(entree);
                }
            }
            foreach (var paire in reperes)
            {
                if (paire.Value == null) continue;
                var matiere = allumees.Contains(paire.Key) && matiereDuCercle != null ? matiereDuCercle : matiereDesEntrees;
                if (paire.Value.sharedMaterial != matiere) paire.Value.sharedMaterial = matiere;
            }
        }

        // Un ennemi vient de tomber : il ne compte plus parmi les vivants dès l'image du coup, et son corps est retiré
        // quand son temps à terre est passé, au plus tôt à l'image suivante, une fois le coup qui l'a fait tomber fini.
        void Retirer(ControleDeLEnnemi ennemi)
        {
            if (!vivants.Remove(ennemi)) return;
            unEnnemiEstTombe = true;
            ennemi.EstTombe -= Retirer;
            tombes.Add(ennemi);
        }

        // Retire les corps des tombés dont le temps à terre est passé sur l'horloge audio ; tous si `tous`, ou sans
        // morceau qui joue.
        void Balayer(bool tous = false)
        {
            double instant = !tous && horloge != null && horloge.Commence
                ? horloge.Horloge.Instant(horloge.EchantillonsJoues)
                : double.PositiveInfinity;
            for (int i = tombes.Count - 1; i >= 0; i--)
            {
                var ennemi = tombes[i];
                if (ennemi != null && ennemi.Automate.CorpsATerre(instant)) continue;
                tombes.RemoveAt(i);
                if (ennemi == null) continue;
                // Sa zone part avec lui : elle ne reste pas au sol jusqu'à la fin de l'image.
                if (ennemi.Zone != null) Detruire(ennemi.Zone.gameObject);
                Detruire(ennemi.gameObject);
            }
        }

        static void Detruire(GameObject objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }

        // Pose une fois le cercle de départ, les repères des entrées et ceux du bord de l'écran, puis montre le cercle tant
        // que la salle attend.
        void Decorer()
        {
            if (!reperesPoses)
            {
                reperesPoses = true;
                PoserLeCercle();
                foreach (var entree in entrees ?? Array.Empty<Transform>())
                    if (entree != null) PoserUnRepere(entree);
                Reperes = GetComponent<ReperesAuBord>();
                if (Reperes == null) Reperes = gameObject.AddComponent<ReperesAuBord>();
                Reperes.salle = this;
            }
            MontrerLeCercle();
        }

        void MontrerLeCercle()
        {
            if (cercle != null) cercle.enabled = Etat == EtatDeLaSalle.Attente && !lancementDemande && !CercleRetire;
        }

        void PoserLeCercle()
        {
            float interieur = reglages.rayonDuDepart - reglages.epaisseurDuCercle;
            if (depart == null || matiereDuCercle == null || reglages.segmentsDuCercle <= 0 || interieur <= 0 || reglages.epaisseurDuCercle <= 0) return;
            maillageDuCercle = FormesPlates.Anneau("Cercle de départ", reglages.segmentsDuCercle, reglages.rayonDuDepart, interieur);
            var objet = new GameObject("Cercle de départ", typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(depart, false);
            objet.transform.localPosition = new Vector3(0, reglages.hauteurDuCercle, 0);
            objet.GetComponent<MeshFilter>().sharedMesh = maillageDuCercle;
            cercle = objet.GetComponent<MeshRenderer>();
            cercle.sharedMaterial = matiereDuCercle;
            cercle.shadowCastingMode = ShadowCastingMode.Off;
            cercle.receiveShadows = false;
        }

        // Un disque plat sous l'entrée, sans collision : on voit d'où les ennemis viennent.
        void PoserUnRepere(Transform entree)
        {
            if (matiereDesEntrees == null || !(reglages.rayonDUneEntree > 0) || !(reglages.epaisseurDUneEntree > 0)) return;
            var repere = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            repere.name = "Repère";
            var collision = repere.GetComponent<Collider>();
            if (collision != null)
            {
                collision.enabled = false;
                if (Application.isPlaying) Destroy(collision);
                else DestroyImmediate(collision);
            }
            repere.transform.SetParent(entree, false);
            // Un cylindre de base fait deux mètres de haut et un de large : son échelle le ramène à l'épaisseur et au rayon.
            repere.transform.localScale = new Vector3(reglages.rayonDUneEntree + reglages.rayonDUneEntree, reglages.epaisseurDUneEntree * MOITIE, reglages.rayonDUneEntree + reglages.rayonDUneEntree);
            repere.transform.localPosition = new Vector3(0, reglages.epaisseurDUneEntree * MOITIE, 0);
            var rendu = repere.GetComponent<Renderer>();
            rendu.sharedMaterial = matiereDesEntrees;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            reperes[entree] = rendu;
        }

        static void RechargerLaScene() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // Les formes plates que plusieurs dessins au sol partagent.
    public static class FormesPlates
    {
        // Un anneau plat dans le plan XZ, normales vers le haut : deux sommets par pan (le bord extérieur et le bord
        // intérieur), deux triangles par pan, dans le sens des aiguilles d'une montre vu d'en haut.
        public static Mesh Anneau(string nom, int segments, float exterieur, float interieur)
        {
            var sommets = new List<Vector3>();
            var normales = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                float angle = i * (Mathf.PI + Mathf.PI) / segments;
                var sens = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                sommets.Add(sens * exterieur);
                sommets.Add(sens * interieur);
                normales.Add(Vector3.up);
                normales.Add(Vector3.up);

                int e0 = i + i;
                int i0 = e0 + 1;
                int suivant = (i + 1) % segments;
                int e1 = suivant + suivant;
                int i1 = e1 + 1;
                triangles.Add(e0);
                triangles.Add(i0);
                triangles.Add(e1);
                triangles.Add(e1);
                triangles.Add(i0);
                triangles.Add(i1);
            }
            var maillage = new Mesh { name = nom };
            maillage.SetVertices(sommets);
            maillage.SetNormals(normales);
            maillage.SetTriangles(triangles, 0);
            maillage.RecalculateBounds();
            return maillage;
        }
    }
}
