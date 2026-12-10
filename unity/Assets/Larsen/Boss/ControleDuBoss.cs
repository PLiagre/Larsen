using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le boss en scène : il joue ce que le cœur décide (`CombatDuBoss`, sur le plan du fichier de boss) et ne décide ni
    // une attaque, ni un temps, ni une phase.
    //   - Un boss par lieu : le premier (`fichier`, `morceau`, le boss du catalogue), puis ceux des autres lieux
    //     (`autresBoss` : chacun son fichier, son morceau et son type parmi les autres boss du catalogue). Chacun a son
    //     plan, lu une fois avec les sections de son morceau et ses attaques. Le boss choisi est celui que nomme le lieu
    //     choisi de la run, par le nom de son fichier ; le premier sans run lue, ou pour un lieu qui n'en nomme aucun.
    //     Engagé, il le reste jusqu'à la remise : ses réglages, son plan, son morceau et son répit sont ceux qu'on lit.
    //   - Le cercle du boss, dessiné au sol à la mesure et à la matière froide du cercle de départ de la salle, se voit
    //     tant que la run n'est pas partie et que son lieu choisi a un boss (sans run lue : tant que la salle attend). Y
    //     entrer change de morceau (celui du boss), pose le corps du boss au point d'arrivée, tourné vers le héros, et
    //     retire le cercle de départ de la salle ; le mannequin relié se retire avec son nom.
    //     La porte du boss de la run l'engage de même (`Engager`), le cercle caché.
    //   - Chaque lecture (`Synchroniser`) donne au cœur le temps de l'horloge audio, la section que le morceau fait
    //     entendre et le premier temps de la mesure où elle a commencé. Elle passe avant tout appel au cœur, le coup du héros
    //     compris : le cœur voit la nouvelle section avant de traiter le temps où elle s'entend.
    //   - Le répit : le cœur est suspendu dès l'entrée et repris au temps `tempsAvantLePremierCoup` − 1 − la plus courte
    //     annonce du plan ; aucun coup ne frappe donc avant `tempsAvantLePremierCoup`, la borne des salles. La pause et le
    //     héros tombé suspendent aussi le cœur, et le rendent.
    //   - La part vidée, la section suivante est demandée au morceau une seule fois ; le boss chancelle, et son corps penche
    //     de `inclinaisonDuChancellement` en `tempsDeLInclinaison` temps, lus sur l'horloge audio.
    //   - Chaque coup que le cœur annonce a sa zone (`ZoneDuBoss`), posée à la première image qui voit l'annonce : la
    //     frappe et la salve visent le héros à cet instant, l'onde est centrée sur le boss, puis plus rien ne bouge. Sa note
    //     sonne quand elle apparaît et quand le coup part. Un coup abandonné par le cœur (part vidée, renvoi, suspension)
    //     efface sa zone.
    //   - Un coup frappé se résout à sa frappe plus le retard de résolution des ennemis, par la même défense
    //     (`Defense.Juger`) : touché, le héros perd les dégâts de l'attaque ; renvoyé, le cœur retire le renvoi au boss et
    //     l'étourdit. Bloqué, ou renvoyé et repris par le cœur, le coup s'annonce au héros (`ControleDuHeros.Defendre`), qui
    //     en rend l'impact. Le combat suspendu au moment de la résolution, le coup est perdu.
    //   - Il marche droit sur le héros, à `vitesseDeMarche`, tant qu'aucune attaque n'est annoncée, qu'il n'est ni étourdi
    //     ni chancelant, jusqu'au contact des deux corps. Seule sa marche compte en secondes de jeu.
    //   - Pendant le combat, la salle laisse la place de sa barre aux repères du bord (`BarreDuBoss`) et repère le boss
    //     hors de l'écran.
    //   - Tombé, ses zones s'effacent et son corps disparaît. La durée du combat se compte en échantillons du morceau du
    //     boss, sans ceux passés combat suspendu.
    //   - `Remettre` retire le corps et les zones et revient au morceau du lieu ; le cercle du boss se revoit selon la
    //     règle, et le mannequin revient. La salle rend son cercle de départ à sa propre remise.
    // Un premier boss que le cœur refuse est dit au journal (`BOSS : …`), et le cercle ne se montre jamais ; un boss d'un
    // autre lieu refusé est dit de même, et la run qui le nomme est refusée. Tous les chiffres viennent des réglages du
    // boss, de son plan, et des réglages de la salle.
    [DefaultExecutionOrder(1)]
    public sealed class ControleDuBoss : MonoBehaviour
    {
        [Tooltip("le catalogue des ennemis : il porte le boss, sa matière du corps et celle du danger")]
        public CatalogueDesEnnemis catalogue;
        [Tooltip("le fichier du premier boss du jeu (docs/REGLES.md, « Le boss »)")]
        public TextAsset fichier;
        [Tooltip("le morceau du premier boss, en sections")]
        public ReglagesDuMorceauEnSections morceau;
        [Tooltip("les boss des autres lieux : chacun son fichier, son morceau et son type au catalogue")]
        public BossDUnLieu[] autresBoss;
        public ControleDuHeros heros;
        public HorlogeDuMorceau horloge;
        [Tooltip("la salle de l'arène : son cercle de départ donne la mesure du cercle du boss, et le boss le retire")]
        public ControleDeLaSalle salle;
        [Tooltip("la run : le cercle du boss ne se voit que tant qu'elle n'est pas partie, et que son lieu choisi a un boss")]
        public ControleDeLaRun run;
        [Tooltip("le centre du cercle du boss, au sol")]
        public Transform cercle;
        [Tooltip("là où le boss arrive, au sol")]
        public Transform arrivee;
        [Tooltip("le mannequin de l'arène : il se retire avec son nom à l'entrée du boss, et revient à la remise")]
        public Mannequin mannequin;

        // Le héros vient d'entrer dans le cercle : le boss est posé.
        public event Action EstEntre;
        // Un coup du boss vient de se résoudre : le nom de son attaque, et son issue.
        public event Action<string, IssueDuCoup> UnCoupEstResolu;
        // Le boss vient de tomber.
        public event Action EstVaincu;

        // Un boss que la scène relie : son fichier, son morceau, ses réglages, et son plan, ou la raison de son refus.
        sealed class BossEnScene
        {
            public TextAsset fichier;
            public ReglagesDuMorceauEnSections morceau;
            public ReglagesDuBoss reglages;
            public PlanDuBoss plan;
            public string refus;
        }

        // Les boss que la scène relie : le premier, puis ceux des autres lieux, dans l'ordre.
        readonly List<BossEnScene> lesBoss = new List<BossEnScene>();
        bool lu;
        bool premierSeJoue;
        // Le boss du combat, de l'entrée à la remise.
        BossEnScene engage;
        CombatDuBoss combat;
        CorpsDuBoss corps;
        readonly List<ZoneDuBoss> zones = new List<ZoneDuBoss>();
        Mesh maillageDuCercle;
        MeshRenderer renduDuCercle;
        bool cerclePose;
        int numeroDuMorceau = -1;
        bool repitFini;
        // Le dernier temps donné au cœur ; -1 avant la première lecture du combat.
        long dernierTempsDonne = -1;
        int recitLu;
        int phaseDemandee = -1;
        double debutDuChancellement = -1;
        Quaternion regard = Quaternion.identity;
        long dernierEchantillon = -1;
        AudioSource voix;
        readonly Dictionary<string, AudioClip> notes = new Dictionary<string, AudioClip>();

        // Les réglages du boss engagé, sinon du boss choisi ; ceux du premier boss du catalogue tant que rien n'est lu : les
        // lire ne prépare rien.
        public ReglagesDuBoss Reglages
        {
            get
            {
                var choisi = lu ? Choisi : null;
                if (choisi != null) return choisi.reglages;
                return catalogue != null ? catalogue.boss : null;
            }
        }
        // Le plan du boss engagé, sinon du boss choisi ; nul si le premier boss ne se joue pas.
        public PlanDuBoss Plan => Choisi?.plan;
        // Le morceau et le fichier du boss engagé, sinon du boss choisi ; nuls si le premier boss ne se joue pas.
        public ReglagesDuMorceauEnSections Morceau => Choisi?.morceau;
        public TextAsset Fichier => Choisi?.fichier;
        // La raison du refus du premier boss ; nulle s'il se joue.
        public string Refus { get; private set; }

        // Le boss engagé ; hors du combat, celui que nomme le lieu choisi de la run, par le nom de son fichier, et le premier
        // sans run lue ou pour un lieu qui n'en nomme aucun qui se joue. Nul si le premier boss ne se joue pas.
        BossEnScene Choisi
        {
            get
            {
                if (!Preparer()) return null;
                if (engage != null) return engage;
                string nom = run != null && run.Plan != null && run.LieuChoisi != null ? run.LieuChoisi.Boss : null;
                return (nom != null ? QuiSeJoue(nom) : null) ?? lesBoss[0];
            }
        }

        // Le boss relié dont le fichier porte le nom `nom` et qui se joue ; nul sinon.
        BossEnScene QuiSeJoue(string nom)
        {
            foreach (var b in lesBoss)
                if (b.plan != null && b.fichier != null && b.fichier.name == nom) return b;
            return null;
        }

        // Vrai si la scène relie un boss qui se joue dont le fichier porte le nom `nom`.
        public bool SeJoue(string nom) => Preparer() && QuiSeJoue(nom) != null;

        // Pourquoi le boss nommé `nom` (le nom de son fichier) ne se joue pas ; nul s'il se joue.
        public string PourquoiIlNeSeJouePas(string nom)
        {
            if (SeJoue(nom)) return null;
            if (!premierSeJoue) return "le premier boss ne se joue pas (" + Refus + ")";
            foreach (var b in lesBoss)
                if (b.fichier != null && b.fichier.name == nom) return "il ne se joue pas (" + b.refus + ")";
            return "la scène ne relie aucun boss de ce nom";
        }

        // Le combat du cœur ; nul tant que le héros n'est pas entré dans le cercle, et après la remise.
        public CombatDuBoss Combat => combat;
        public CorpsDuBoss Corps => corps;
        // Les zones des coups annoncés, ou frappés et pas encore résolus.
        public IReadOnlyList<ZoneDuBoss> Zones => zones;
        public bool Engage => combat != null && !Vaincu;
        public bool Vaincu { get; private set; }
        public MeshRenderer RenduDuCercle => renduDuCercle;
        public int Entrees { get; private set; }
        public int CoupsResolus { get; private set; }
        public IssueDuCoup DerniereIssue { get; private set; }
        // Les notes que le boss a fait entendre : une par zone apparue, une de plus par coup parti en avance.
        public int SonsJoues { get; private set; }
        // L'angle dont le corps penche : 0 hors du chancellement.
        public float Inclinaison { get; private set; }
        // Les échantillons du morceau du boss joués depuis l'entrée, sans ceux passés combat suspendu, jusqu'à la chute.
        public long EchantillonsDuCombat { get; private set; }
        public double DureeDuCombat => horloge != null && horloge.Horloge != null ? EchantillonsDuCombat / (double)horloge.Horloge.Frequence : 0;

        // Le temps où le cœur reprend après l'entrée : la première annonce commence au temps suivant, et le coup le plus
        // court frappe au plus tôt à `tempsAvantLePremierCoup`.
        public long FinDuRepit
        {
            get
            {
                var plan = Plan;
                if (plan == null) return 0;
                int plusCourte = int.MaxValue;
                foreach (var attaque in plan.Attaques) plusCourte = Math.Min(plusCourte, attaque.Annonce);
                return Math.Max(0, salle.reglages.tempsAvantLePremierCoup - 1 - plusCourte);
            }
        }

        // Le cercle peut se voir et s'ouvrir : aucun combat, la run pas partie et son lieu choisi a un boss (sans run lue, la
        // salle en attente), le héros debout.
        public bool CercleOuvert
        {
            get
            {
                if (!Preparer() || combat != null || heros.Tombe) return false;
                bool avecRun = run != null && run.Plan != null;
                return avecRun ? !run.Partie && run.BossDuLieuSeJoue : salle.Etat == EtatDeLaSalle.Attente;
            }
        }

        // Le morceau du combat joue et a commencé.
        bool EnSonMorceau => combat != null && horloge != null && horloge.NumeroDuMorceau == numeroDuMorceau && horloge.Commence
            && horloge.PlanDesSections != null && horloge.MorceauEnSections != null;

        float Sol => arrivee != null ? arrivee.position.y : 0;

        void Update()
        {
            if (!Application.isPlaying) return;
            Actualiser(Time.deltaTime);
        }

        // Lit une seule fois le fichier de chaque boss relié, avec les sections de son morceau et les attaques qu'il sait
        // dessiner. Vrai si le premier se joue ; un boss d'un autre lieu refusé est dit au journal sans rien retirer au
        // premier.
        public bool Preparer()
        {
            if (lu) return premierSeJoue;
            lu = true;
            if (catalogue == null || catalogue.boss == null || fichier == null || morceau == null || heros == null || horloge == null
                || salle == null || salle.reglages == null || cercle == null || arrivee == null)
            {
                Refuser("il manque le catalogue et son boss, le fichier, le morceau, le héros, l'horloge, la salle et ses réglages, le cercle ou l'arrivée");
                return false;
            }
            var premier = Lire(fichier, morceau, catalogue.boss);
            if (premier.plan == null)
            {
                Refuser(premier.refus);
                return false;
            }
            lesBoss.Add(premier);
            var autres = autresBoss ?? Array.Empty<BossDUnLieu>();
            for (int i = 0; i < autres.Length; i++)
            {
                var autre = autres[i];
                BossEnScene relie;
                if (autre == null || autre.fichier == null || autre.morceau == null || string.IsNullOrEmpty(autre.type))
                    relie = new BossEnScene { fichier = autre != null ? autre.fichier : null, refus = "il lui manque le fichier, le morceau ou le type" };
                else if (catalogue.TrouverLeBoss(autre.type) == null || catalogue.TrouverLeBoss(autre.type) == catalogue.boss)
                    relie = new BossEnScene { fichier = autre.fichier, refus = "le catalogue n'a pas d'autre boss de type « " + autre.type + " »" };
                else if (lesBoss.Exists(b => b.fichier != null && b.fichier.name == autre.fichier.name))
                    relie = new BossEnScene { fichier = autre.fichier, refus = "un autre boss relié a déjà un fichier nommé « " + autre.fichier.name + " »" };
                else
                    relie = Lire(autre.fichier, autre.morceau, catalogue.TrouverLeBoss(autre.type));
                if (relie.plan == null)
                    Debug.LogError("BOSS : " + name + " ne peut pas jouer le boss d'un autre lieu de rang " + i + " : " + relie.refus);
                lesBoss.Add(relie);
            }
            premierSeJoue = true;
            return true;
        }

        // Le boss de `fichierDuBoss`, de son morceau et de ses réglages : son plan lu par le cœur, ou la raison du refus.
        static BossEnScene Lire(TextAsset fichierDuBoss, ReglagesDuMorceauEnSections morceauDuBoss, ReglagesDuBoss reglages)
        {
            var lecture = new BossEnScene { fichier = fichierDuBoss, morceau = morceauDuBoss, reglages = reglages };
            var fautes = reglages.Fautes();
            if (fautes.Count > 0)
            {
                lecture.refus = string.Join(" ; ", fautes);
                return lecture;
            }
            var sections = new List<string>();
            foreach (var section in morceauDuBoss.sections ?? Array.Empty<ReglagesDuMorceauEnSections.Section>())
                if (section != null) sections.Add(section.nom);
            try
            {
                lecture.plan = PlanDuBoss.Lire(fichierDuBoss.text, sections, reglages.NomsDesAttaques());
            }
            catch (BossRefuse refus)
            {
                lecture.refus = refus.Message;
            }
            return lecture;
        }

        void Refuser(string raison)
        {
            Refus = raison;
            Debug.LogError("BOSS : " + name + " ne peut pas se jouer : " + raison);
        }

        // Une image du boss : `dt` secondes de jeu passent, pour sa marche et rien d'autre.
        public void Actualiser(float dt)
        {
            if (!Preparer()) return;
            PoserLeCercle();
            if (combat == null)
            {
                MontrerLeCercle();
                if (CercleOuvert && HerosDansLeCercle()) Engager();
                return;
            }
            if (!Vaincu)
            {
                Synchroniser();
                Compter();
                LireLeRecit();
                PoserLesZones();
                double instant = EnSonMorceau ? horloge.Horloge.Instant(horloge.EchantillonsJoues) : double.NegativeInfinity;
                foreach (var zone in zones)
                    for (int n = zone.Actualiser(instant); n > 0; n--) Sonner(zone.Forme);
                Resoudre(instant);
                LireLeRecit();
                Marcher(dt);
                Pencher(instant);
            }
            MontrerLeCercle();
        }

        // Vrai si le héros est dans le cercle du boss, à plat.
        public bool HerosDansLeCercle()
        {
            if (cercle == null || heros == null || salle == null || salle.reglages == null) return false;
            var ecart = heros.transform.position - cercle.position;
            ecart.y = 0;
            return ecart.magnitude <= salle.reglages.rayonDuDepart;
        }

        // Le combat s'engage avec le boss choisi, par le cercle ou par la porte du boss de la run : son morceau part, son
        // corps est posé à l'arrivée, le cercle de départ se retire. Chaque phase part avec la vie de son plan fois
        // `facteurDeVie` (1 ou plus), arrondie au point supérieur : la run y donne celui de ses contraintes, le cercle n'en
        // donne aucun. Faux, et rien ne se fait, si le boss ne se joue pas, si un combat est déjà là, si le héros est tombé
        // ou si le morceau ne peut pas changer.
        public bool Engager(decimal facteurDeVie = 1m)
        {
            var choisi = Choisi;
            if (choisi == null || combat != null || heros.Tombe) return false;
            if (!horloge.Joue || !horloge.ChangerDeMorceau(choisi.morceau)) return false;
            engage = choisi;
            numeroDuMorceau = horloge.NumeroDuMorceau;
            var versLeHeros = heros.transform.position - arrivee.position;
            corps = catalogue.FabriquerLeBoss(Reglages, arrivee.position, versLeHeros, transform);
            regard = corps.transform.rotation;
            corps.UnCoupEstRecu += SurCoupRecu;
            combat = new CombatDuBoss(engage.plan, facteurDeVie);
            Vaincu = false;
            repitFini = false;
            dernierTempsDonne = -1;
            recitLu = 0;
            phaseDemandee = -1;
            debutDuChancellement = -1;
            Inclinaison = 0;
            EchantillonsDuCombat = 0;
            dernierEchantillon = -1;
            salle.RetirerLeCercle();
            salle.BarreDuBoss = Reglages;
            salle.Reperer(corps.transform);
            if (mannequin != null) mannequin.Retirer();
            Entrees++;
            EstEntre?.Invoke();
            return true;
        }

        // Donne au cœur le temps lu sur l'horloge audio, avec la section entendue et le début de sa mesure, puis la
        // suspension voulue (le répit, la pause, le héros tombé). Faux si le combat ne peut pas avancer : avant le premier
        // échantillon du morceau du boss, ou une fois le boss tombé.
        bool Synchroniser()
        {
            if (!EnSonMorceau || Vaincu) return false;
            long echantillons = horloge.EchantillonsJoues;
            long temps = horloge.Horloge.TempsEnCours(echantillons);
            if (temps < 0) return false;
            if (dernierTempsDonne < 0)
            {
                // Le répit : le cœur est suspendu avant d'entrer dans sa première phase.
                combat.Suspendre(temps);
                dernierTempsDonne = temps;
            }
            long fin = FinDuRepit;
            if (!repitFini && temps >= fin)
            {
                long reprise = Math.Max(fin, dernierTempsDonne);
                Avancer(reprise, echantillons);
                repitFini = true;
                if (!heros.CombatSuspendu) combat.Reprendre(reprise);
            }
            Avancer(temps, echantillons);
            bool suspendu = !repitFini || heros.CombatSuspendu;
            if (suspendu && !combat.Suspendu) combat.Suspendre(temps);
            else if (!suspendu && combat.Suspendu) combat.Reprendre(temps);
            ApresLeCoeur();
            return true;
        }

        void Avancer(long temps, long echantillons)
        {
            var (section, debut) = SectionAuTemps(temps, echantillons);
            combat.Avancer(temps, section, debut);
            dernierTempsDonne = Math.Max(dernierTempsDonne, temps);
        }

        // La section que le morceau fait entendre au temps `temps`, `echantillons` joués, et le premier temps de la mesure où
        // elle a commencé : le dernier changement du plan des sections déjà entendu, et pas après ce temps. Le morceau part
        // sur sa première section, au temps 0.
        (string section, long debut) SectionAuTemps(long temps, long echantillons)
        {
            var sections = horloge.MorceauEnSections.Sections;
            int rang = 0;
            long debut = 0;
            foreach (var changement in horloge.PlanDesSections.Changements)
            {
                if (changement.Echantillon > echantillons) break;
                long temps0 = horloge.Horloge.TempsEnCours(changement.Echantillon);
                if (temps0 > temps) break;
                rang = changement.Section;
                debut = temps0;
            }
            return (sections[rang].Nom, debut);
        }

        // Après tout appel au cœur : la section suivante demandée une seule fois par part vidée, et la chute.
        void ApresLeCoeur()
        {
            string demandee = combat.SectionDemandee;
            if (demandee != null && phaseDemandee != combat.Phase)
            {
                phaseDemandee = combat.Phase;
                var sections = horloge.MorceauEnSections.Sections;
                for (int i = 0; i < sections.Count; i++)
                    if (sections[i].Nom == demandee) horloge.DemanderLaSection(i);
            }
            if (combat.Tombe && !Vaincu) Tomber();
        }

        // Le coup du héros touche le corps : ses points, arrondis à l'entier que le cœur compte, mordent sur la part entendue.
        void SurCoupRecu(float degats)
        {
            if (!Synchroniser()) return;
            combat.Blesser(dernierTempsDonne, Mathf.RoundToInt(Mathf.Max(0, degats)));
            ApresLeCoeur();
        }

        // Le compte des échantillons du combat, combat suspendu exclu.
        void Compter()
        {
            if (!EnSonMorceau || Vaincu) return;
            long joues = horloge.EchantillonsJoues;
            if (dernierEchantillon >= 0 && !heros.CombatSuspendu) EchantillonsDuCombat += Math.Max(0, joues - dernierEchantillon);
            dernierEchantillon = joues;
        }

        // Ce que le cœur a raconté depuis la dernière lecture : un coup frappé attend sa résolution ; un coup abandonné, une
        // part vidée, une suspension ou la chute effacent les zones qu'ils touchent.
        void LireLeRecit()
        {
            if (combat == null) return;
            var evenements = combat.Recit.Evenements;
            for (; recitLu < evenements.Count; recitLu++)
            {
                var e = evenements[recitLu];
                switch (e.Sorte)
                {
                    case SorteDEvenementDuBoss.CoupFrappe:
                        var frappee = Trouver(e.Attaque, e.DebutDeLAnnonce, e.Temps);
                        if (frappee != null) frappee.Frappee = true;
                        break;
                    case SorteDEvenementDuBoss.CoupAbandonne:
                        Retirer(Trouver(e.Attaque, e.DebutDeLAnnonce, e.Frappe));
                        break;
                    case SorteDEvenementDuBoss.PartVidee:
                    case SorteDEvenementDuBoss.Suspendu:
                    case SorteDEvenementDuBoss.Tombe:
                        EffacerLesZones();
                        break;
                }
            }
        }

        ZoneDuBoss Trouver(string attaque, long debut, long frappe)
        {
            foreach (var zone in zones)
                if (zone != null && zone.Nom == attaque && zone.Attaque.Debut == debut && zone.Attaque.Frappe == frappe) return zone;
            return null;
        }

        // Pose la zone de chaque coup annoncé qui n'en a pas : la frappe et la salve visent le héros maintenant, l'onde
        // reste sur le boss. Le boss se tourne vers le héros en décidant.
        void PoserLesZones()
        {
            if (!EnSonMorceau || corps == null) return;
            foreach (var coup in combat.CoupsAnnonces)
            {
                if (Trouver(coup.Attaque, coup.DebutDeLAnnonce, coup.Frappe) != null) continue;
                if (!Reglages.Attaque(coup.Attaque, out var forme)) continue;
                var ici = corps.transform.position;
                var cible = heros.transform.position;
                var vers = new Vector2(cible.x - ici.x, cible.z - ici.z);
                var devant = regard * Vector3.forward;
                var direction = vers.sqrMagnitude > 0 ? vers.normalized : new Vector2(devant.x, devant.z).normalized;
                var centre = new Vector2(ici.x, ici.z) + direction * forme.avanceeDeLaZone;
                if (!AttaqueDeLEnnemi.Poser(horloge.Horloge, coup.DebutDeLAnnonce, coup.Frappe, forme.avanceDuDepart, ControleDeLEnnemi.RetardDe(horloge),
                        forme.formeDeLaZone, centre, direction, forme.rayonDeLaZone, forme.longueurDeLaZone, forme.largeurDeLaZone, out var attaque))
                    continue;
                var objet = new GameObject("Zone du boss " + forme.nom);
                objet.transform.SetParent(transform, false);
                var zone = objet.AddComponent<ZoneDuBoss>();
                zone.Poser(Reglages, forme, attaque, catalogue.matiereDuDanger, Sol);
                zones.Add(zone);
                regard = Quaternion.LookRotation(new Vector3(direction.x, 0, direction.y), Vector3.up);
            }
        }

        // Chaque coup frappé dont l'instant de résolution est passé : sa zone part, et la défense du héros se juge, sauf
        // combat suspendu.
        void Resoudre(double instant)
        {
            foreach (var zone in new List<ZoneDuBoss>(zones))
            {
                if (zone == null || !zone.Frappee || !zone.Attaque.Resolue(instant)) continue;
                Retirer(zone);
                if (Vaincu || heros.CombatSuspendu) continue;
                var ou = heros.transform.position;
                bool dedans = zone.Attaque.Touche(new Vector2(ou.x, ou.z), heros.Corps.radius);
                var issue = Defense.Juger(zone.Attaque.Frappe, heros.TempsDeLaDerniereParade, heros.TempsDuDernierDash, heros.Automate.Bloque, dedans);
                if (issue == IssueDuCoup.Touche) heros.Recevoir(zone.Forme.degatsDuCoup, Reglages.nomALEcran);
                if (issue == IssueDuCoup.Bloque) heros.Defendre(issue, corps);
                if (issue == IssueDuCoup.Renvoye && Synchroniser())
                {
                    corps.Eclairer();
                    combat.Renvoyer(dernierTempsDonne);
                    ApresLeCoeur();
                    heros.Defendre(issue, corps);
                }
                CoupsResolus++;
                DerniereIssue = issue;
                UnCoupEstResolu?.Invoke(zone.Nom, issue);
            }
        }

        // La marche : droit sur le héros, jusqu'au contact des corps, tant que rien n'est annoncé et qu'il n'est ni étourdi,
        // ni chancelant, ni suspendu.
        void Marcher(float dt)
        {
            if (corps == null || !corps.Visible || !(dt > 0) || heros.CombatSuspendu || combat.Chancelle) return;
            if (combat.CoupsAnnonces.Count > 0 || zones.Count > 0) return;
            if (EnSonMorceau && combat.FinDeLEtourdissement > horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues)) return;
            var vers = heros.transform.position - corps.transform.position;
            vers.y = 0;
            float distance = vers.magnitude;
            if (!(distance > 0)) return;
            regard = Quaternion.LookRotation(vers, Vector3.up);
            float contact = Reglages.rayonDuCorps + heros.Corps.radius;
            if (distance <= contact) return;
            float pas = Mathf.Min(Reglages.vitesseDeMarche * dt, distance - contact);
            corps.CorpsDuControleur.Move(vers / distance * pas);
        }

        // Le corps penche quand le boss chancelle, de l'angle des réglages, en la part de temps des réglages, sur l'horloge
        // audio ; droit sinon.
        void Pencher(double instant)
        {
            if (corps == null) return;
            float angle = 0;
            if (combat.Chancelle && EnSonMorceau)
            {
                if (debutDuChancellement < 0) debutDuChancellement = instant;
                var carte = horloge.Horloge.Carte;
                long temps = Math.Max(0, horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues));
                double duree = Reglages.tempsDeLInclinaison * (carte.InstantDuTemps(temps + 1) - carte.InstantDuTemps(temps));
                float part = duree > 0 ? Mathf.Clamp01((float)((instant - debutDuChancellement) / duree)) : 1;
                angle = Reglages.inclinaisonDuChancellement * part;
            }
            else
            {
                debutDuChancellement = -1;
            }
            Inclinaison = angle;
            corps.transform.rotation = regard * Quaternion.Euler(-angle, 0, 0);
        }

        void Tomber()
        {
            Compter();
            Vaincu = true;
            EffacerLesZones();
            QuitterLaSalle();
            if (corps != null) corps.Montrer(false);
            EstVaincu?.Invoke();
        }

        // Hors du combat, la salle ne laisse plus la place de la barre et ne repère plus le boss.
        void QuitterLaSalle()
        {
            if (salle == null) return;
            salle.BarreDuBoss = null;
            if (corps != null) salle.NePlusReperer(corps.transform);
        }

        // Retire le corps et les zones et revient au morceau du lieu, si c'est le boss qui l'avait quitté. Plus aucun boss
        // n'est engagé : le choisi redevient celui du lieu, et le cercle du boss se revoit selon la règle.
        public void Remettre()
        {
            EffacerLesZones();
            QuitterLaSalle();
            if (corps != null)
            {
                corps.UnCoupEstRecu -= SurCoupRecu;
                Detruire(corps.gameObject);
                corps = null;
            }
            bool engageAuMorceau = combat != null && engage != null && horloge != null && horloge.ReglagesEnSections == engage.morceau;
            combat = null;
            engage = null;
            Vaincu = false;
            numeroDuMorceau = -1;
            Inclinaison = 0;
            if (engageAuMorceau) horloge.RevenirAuMorceauDuLieu();
            if (mannequin != null) mannequin.Rendre();
            MontrerLeCercle();
        }

        void Retirer(ZoneDuBoss zone)
        {
            if (zone == null) return;
            zones.Remove(zone);
            Detruire(zone.gameObject);
        }

        void EffacerLesZones()
        {
            foreach (var zone in zones)
                if (zone != null) Detruire(zone.gameObject);
            zones.Clear();
        }

        // Fait entendre la note de l'attaque, fabriquée une fois à la fréquence de la sortie. Hors du jeu lancé, elle se
        // compte sans s'entendre.
        void Sonner(AttaqueDuBossEnScene forme)
        {
            SonsJoues++;
            if (!Application.isPlaying || horloge == null || horloge.Horloge == null || !(forme.dureeDuSon > 0)) return;
            // Une note par attaque de chaque boss : deux boss peuvent nommer une attaque de la même façon.
            string cle = (Reglages != null ? Reglages.type : "") + "/" + forme.nom;
            if (!notes.TryGetValue(cle, out var note) || note == null)
            {
                int frequence = horloge.Horloge.Frequence;
                var donnees = SonDeReussite.Fabriquer(forme.RecetteDuSon(), frequence);
                note = AudioClip.Create("Note du boss " + cle, donnees.Length, 1, frequence, false);
                note.SetData(donnees, 0);
                notes[cle] = note;
            }
            if (voix == null)
            {
                voix = GetComponent<AudioSource>();
                if (voix == null) voix = gameObject.AddComponent<AudioSource>();
                voix.playOnAwake = false;
            }
            voix.PlayOneShot(note);
        }

        // Pose une fois le cercle du boss, aux mesures et à la matière du cercle de départ de la salle.
        void PoserLeCercle()
        {
            if (cerclePose) return;
            cerclePose = true;
            var r = salle.reglages;
            float interieur = r.rayonDuDepart - r.epaisseurDuCercle;
            if (salle.matiereDuCercle == null || r.segmentsDuCercle <= 0 || interieur <= 0 || r.epaisseurDuCercle <= 0) return;
            maillageDuCercle = FormesPlates.Anneau("Cercle du boss", r.segmentsDuCercle, r.rayonDuDepart, interieur);
            var objet = new GameObject("Cercle du boss", typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(cercle, false);
            objet.transform.localPosition = new Vector3(0, r.hauteurDuCercle, 0);
            objet.GetComponent<MeshFilter>().sharedMesh = maillageDuCercle;
            renduDuCercle = objet.GetComponent<MeshRenderer>();
            renduDuCercle.sharedMaterial = salle.matiereDuCercle;
            renduDuCercle.shadowCastingMode = ShadowCastingMode.Off;
            renduDuCercle.receiveShadows = false;
        }

        void MontrerLeCercle()
        {
            if (renduDuCercle != null) renduDuCercle.enabled = CercleOuvert;
        }

        void OnDestroy()
        {
            // Le cercle est posé sous son centre, qui n'est pas un enfant du boss : il part avec lui.
            if (renduDuCercle != null) Detruire(renduDuCercle.gameObject);
            Detruire(maillageDuCercle);
            maillageDuCercle = null;
            foreach (var note in notes.Values) Detruire(note);
            notes.Clear();
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }

    // Le boss d'un autre lieu que le premier : son fichier de boss, que la run nomme par son nom ; son morceau, en
    // sections ; son type parmi les autres boss du catalogue des ennemis.
    [Serializable]
    public sealed class BossDUnLieu
    {
        [Tooltip("le fichier de boss de ce lieu : le fichier de run le nomme par son nom")]
        public TextAsset fichier;
        [Tooltip("son morceau, en sections")]
        public ReglagesDuMorceauEnSections morceau;
        [Tooltip("son type parmi les autres boss du catalogue des ennemis")]
        public string type;
    }
}
