using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le combo du héros, et les couches qu'il ouvre dans le morceau.
    //   - Un geste jugé sur le temps (`UnGesteEstJuge`) le fait monter d'un ; un geste hors du temps ne change rien.
    //   - Un coup reçu (`UnCoupEstRecu`) le fait retomber de la chute.
    //   - À chaque image, il s'érode d'après le temps du morceau atteint, lu sur l'horloge audio une fois le morceau
    //     recalé : jamais d'après les images, donc au même compte quelle que soit leur cadence. Sans morceau qui joue,
    //     ou avant son premier échantillon, rien ne s'érode.
    //   - Les temps du morceau qui passent tant que le combat du héros est suspendu (la pause ouverte, le héros tombé) ne
    //     comptent pas (`TempsDeCombat`) : ils sont retirés des temps donnés au cœur. À la reprise, le combo vaut ce
    //     qu'il valait, et le délai de l'érosion reprend où il en était, au temps près.
    //   - À la halte de la run (`run`), ses temps ne comptent pas non plus, comme sous la pause : rien ne s'érode, un geste
    //     sur le temps n'y fait pas monter le combo, et l'érosion reprend à la porte, sur le délai qui restait. Le morceau,
    //     lui, continue : les couches demandées et l'aperçu d'un objet se lisent sur l'horloge audio, halte comprise.
    //   - Quand le morceau change (`NumeroDuMorceau`), ses temps repartent de zéro : à la première lecture qui le voit, les
    //     temps de combat de l'ancien morceau sont oubliés, le délai de l'érosion repart entier et l'aperçu s'arrête. Le
    //     combo garde sa valeur et son meilleur.
    //   - Quand les couches que le combo ouvre ne sont plus celles que le plan attend, il les demande au plan du
    //     morceau, qui les fait entendre au début de la mesure suivante.
    //   - Le héros tombé, le morceau retombe à sa première couche, quel que soit le combo : la chute s'entend.
    //   - Il retient son meilleur : le plus haut qu'il soit monté depuis le départ ou la dernière remise. `Remettre` le
    //     ramène à zéro, son meilleur aussi.
    //   - Il dit les temps qui restent avant l'érosion (`TempsAvantLErosion`), lus par le cœur au dernier temps de combat
    //     qu'il a lu : comme le combo, ils ne bougent pas tant que le combat est suspendu.
    //   - Le plafond des couches suit ce que le héros porte (`equipement`) : `couchesDisponibles`, le nombre de couches du
    //     morceau, borne celui que l'équipement donne ; sans équipement relié, le plafond vaut `couchesDisponibles`. Il
    //     change à l'image où l'équipement change, sans toucher la valeur du combo ni son érosion, et la remise le garde.
    //   - L'équipement échangé fait entendre son aperçu (`ApercuDesCouches`) : toutes les couches du nouveau plafond
    //     pendant les mesures d'aperçu du butin, à partir du début de mesure suivant, puis ce que le combo ouvre.
    //     L'équipement vidé et la remise arrêtent l'aperçu en cours : il ne rouvre pas un plafond perdu. Un équipement qui
    //     change avant le premier échantillon du morceau (l'objet gardé porté au lancement, ou à la relance qui revient au
    //     morceau des salles) fait entendre son aperçu dès que le morceau a commencé, depuis l'échantillon alors lu.
    // Les règles du combo viennent de `reglages`, le même asset que les couches du morceau.
    public sealed class ComboDuHeros : MonoBehaviour
    {
        public ControleDuHeros heros;
        public HorlogeDuMorceau horloge;
        public ReglagesDesCouches reglages;
        [Tooltip("ce que le héros porte : il fixe le plafond des couches ; sans lui, le plafond vaut couchesDisponibles")]
        public EquipementDuHeros equipement;
        [Tooltip("la run : à sa halte, les temps ne comptent pas pour le combo ; sans elle, seule la suspension du combat les retire")]
        public ControleDeLaRun run;

        // Ce que le morceau joue quand le héros est tombé, et au départ.
        const int PREMIERE_COUCHE = 1;

        Combo combo;
        int meilleur;
        ControleDuHeros herosBranche;
        EquipementDuHeros equipementBranche;
        ApercuDesCouches apercu;
        TempsDeCombat temps = new TempsDeCombat();
        // Le dernier temps de combat lu sur l'horloge audio ; -1 avant la première lecture.
        long tempsLu = -1;
        // Le numéro du morceau vu à la dernière lecture ; -1 avant la première.
        int morceauLu = -1;
        // L'équipement a changé avant le premier échantillon du morceau : son aperçu part dès que le morceau a commencé.
        bool apercuEnAttente;

        public Combo Combo => combo ?? (combo = Nouveau());
        public int Valeur => Combo.Valeur;
        // Le plafond des couches que le combo peut ouvrir, d'après ce que le héros porte.
        public int Plafond => Combo.Plafond;
        // L'aperçu des couches en cours, ou le dernier ; nul sans équipement relié ou sans plan des couches.
        public ApercuDesCouches Apercu => apercu;
        // Les temps qui restent avant que l'érosion retire son premier pas, au dernier temps de combat lu ; 0 avant la
        // première lecture, et quand rien ne s'érode.
        public int TempsAvantLErosion => tempsLu < 0 ? 0 : Combo.TempsAvantLErosionRestants(tempsLu);
        public int CouchesOuvertes => Combo.CouchesOuvertes;
        // Le plus haut que le combo soit monté depuis le départ ou la dernière remise.
        public int Meilleur => Math.Max(meilleur, Combo.Valeur);

        void Awake()
        {
            if (heros == null || horloge == null || reglages == null)
            {
                Debug.LogError("COMBO : il manque le héros, le morceau ou les réglages des couches sur " + name);
                enabled = false;
            }
        }

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void OnDestroy() => Debrancher();

        void Update() => Actualiser();

        // S'abonne aux gestes et aux coups du héros, et aux changements de l'équipement, une seule fois même si on
        // l'appelle deux fois. Le plafond se cale sur l'équipement relié.
        public void Brancher()
        {
            Debrancher();
            if (equipement != null)
            {
                equipementBranche = equipement;
                equipementBranche.EstEchange += Equiper;
                equipementBranche.EstVide += Vider;
            }
            if (combo != null) AppliquerLePlafond();
            if (heros == null) return;
            herosBranche = heros;
            herosBranche.UnGesteEstJuge += Noter;
            herosBranche.UnCoupEstRecu += RecevoirUnCoup;
        }

        void Debrancher()
        {
            if (equipementBranche != null)
            {
                equipementBranche.EstEchange -= Equiper;
                equipementBranche.EstVide -= Vider;
                equipementBranche = null;
            }
            if (herosBranche == null) return;
            herosBranche.UnGesteEstJuge -= Noter;
            herosBranche.UnCoupEstRecu -= RecevoirUnCoup;
            herosBranche = null;
        }

        // L'équipement vient d'être échangé, à cette image : le plafond le suit tout de suite, et le plan reçoit l'aperçu
        // du nouveau plafond pour le début de mesure suivant, l'échantillon lu sur l'horloge recalée. Ni la valeur du combo,
        // ni son érosion, ni l'ultime ne bougent : équiper n'est pas un geste.
        public void Equiper()
        {
            if (horloge != null) horloge.Actualiser();
            AppliquerLePlafond();
            if (horloge == null) return;
            if (!horloge.Commence)
            {
                apercuEnAttente = true;
                return;
            }
            apercuEnAttente = false;
            OublierLAncienMorceau();
            LancerLApercu();
        }

        // Donne au plan l'aperçu du plafond porté, depuis l'échantillon lu ; sans aperçu possible, les couches du combo.
        void LancerLApercu()
        {
            var plan = horloge.PlanDesCouches;
            var suivi = ApercuDu(plan);
            if (suivi == null)
            {
                Demander();
                return;
            }
            suivi.Equiper(Math.Min(Combo.Plafond, plan.NombreDeCouches), horloge.EchantillonsJoues);
            Demander();
        }

        // L'équipement vient d'être vidé : le plafond revient à celui d'un héros qui ne porte rien, et l'aperçu en cours
        // s'arrête.
        public void Vider()
        {
            AppliquerLePlafond();
            ArreterLApercu();
            apercuEnAttente = false;
            Demander();
        }

        // Le combo de départ, au plafond de ce que le héros porte.
        Combo Nouveau()
        {
            var nouveau = new Combo(reglages.Regles());
            Plafonner(nouveau);
            return nouveau;
        }

        void AppliquerLePlafond() => Plafonner(Combo);

        // Cale le plafond de `cible` sur ce que le héros porte, borné à `couchesDisponibles`. Un plafond que le combo
        // refuse (une couche qui ne s'ouvrirait jamais) est dit au journal, et l'ancien reste.
        void Plafonner(Combo cible)
        {
            int plafond = equipement != null ? equipement.PlafondDesCouches(reglages.couchesDisponibles) : reglages.couchesDisponibles;
            if (plafond == cible.Plafond) return;
            try
            {
                cible.ChangerLePlafond(plafond);
            }
            catch (ArgumentOutOfRangeException refus)
            {
                Debug.LogError("COMBO : le plafond de " + plafond + " couches est refusé sur " + name + " : " + refus.Message);
            }
        }

        // L'aperçu qui suit `plan`, refait quand le morceau a changé de plan ; nul sans équipement au butin lu, ou sans plan.
        ApercuDesCouches ApercuDu(CouchesDuMorceau plan)
        {
            var butin = equipement != null ? equipement.Butin : null;
            if (plan == null || butin == null) return null;
            if (apercu == null || apercu.Plan != plan) apercu = new ApercuDesCouches(plan, butin.MesuresDApercu);
            return apercu;
        }

        // Oublie l'aperçu en cours : le plan suit de nouveau ce que le combo ouvre, dès la demande suivante.
        void ArreterLApercu() => apercu = null;

        // Un geste du héros : sur le temps, le combo monte d'un, rapporté au temps du geste ; sinon rien, et rien à la halte,
        // dont les temps ne comptent pas. L'érosion due au temps que le morceau a atteint à l'échantillon du geste passe
        // d'abord : le combo ne dépend pas de ce qu'une image a lu ou non avant la pression, ni de l'ordre des objets à
        // l'image.
        public void Noter(GesteDuHeros geste)
        {
            if (!geste.SurLeTemps || horloge == null || !horloge.Commence || ALaHalte) return;
            long atteint = Lire();
            Combo.GesteJuste(geste.Jugement.Indice - temps.Suspendus, atteint);
            meilleur = Meilleur;
            Demander();
        }

        // Un coup reçu : le combo retombe de la chute.
        public void RecevoirUnCoup(int degats) => RecevoirUnCoup();

        public void RecevoirUnCoup()
        {
            meilleur = Meilleur;
            Combo.CoupRecu();
            Demander();
        }

        // Érode le combo jusqu'au temps du morceau atteint, puis demande les couches qu'il ouvre. Le morceau se recale
        // d'abord sur la musique entendue : quel que soit l'ordre des objets à l'image, le combo ne lit pas une horloge
        // d'avant son recalage. Un deuxième recalage dans la même image ne bouge rien.
        public void Actualiser()
        {
            if (horloge == null) return;
            horloge.Actualiser();
            if (!horloge.Commence) return;
            meilleur = Meilleur;
            Combo.Avancer(Lire());
            if (apercuEnAttente)
            {
                apercuEnAttente = false;
                LancerLApercu();
                return;
            }
            Demander();
        }

        // Remet le combo à son état de départ : zéro, son meilleur aussi, au plafond de ce que le héros porte. L'aperçu en
        // cours s'arrête, et le morceau retombe à sa première couche au début de la mesure suivante.
        public void Remettre()
        {
            combo = null;
            meilleur = 0;
            ArreterLApercu();
            apercuEnAttente = false;
            Demander();
        }

        // Vrai tant que la run est à sa halte.
        bool ALaHalte => run != null && run.EnHalte;

        // Le temps de combat à l'échantillon joué : le temps du morceau atteint, sans ceux passés combat suspendu ni à la
        // halte. Le morceau a changé depuis la dernière lecture : ses temps sont oubliés d'abord.
        long Lire()
        {
            OublierLAncienMorceau();
            return tempsLu = temps.Lire(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), (heros != null && heros.CombatSuspendu) || ALaHalte);
        }

        // Quand la lecture voit un autre morceau que la précédente, les temps de l'ancien ne valent plus rien : les temps de
        // combat repartent de zéro avec ceux du nouveau morceau, le délai de l'érosion repart entier depuis son temps 0, et
        // l'aperçu en cours s'arrête. La valeur du combo, son meilleur et son plafond ne bougent pas. La première lecture
        // n'oublie rien.
        void OublierLAncienMorceau()
        {
            int numero = horloge.NumeroDuMorceau;
            if (numero == morceauLu) return;
            bool change = morceauLu >= 0;
            morceauLu = numero;
            if (!change) return;
            temps = new TempsDeCombat();
            tempsLu = -1;
            combo?.RepartirDe(0);
            ArreterLApercu();
        }

        // Demande au plan du morceau les couches que le combo ouvre, si le plan en attend d'autres : la première couche si
        // le héros est tombé, le plafond tant que l'aperçu dure, sinon ce que le combo ouvre.
        void Demander()
        {
            if (horloge == null || !horloge.Commence) return;
            var plan = horloge.PlanDesCouches;
            if (plan == null) return;
            bool tombe = heros != null && heros.Tombe;
            int duCombo = Math.Min(Combo.CouchesOuvertes, plan.NombreDeCouches);
            var suivi = ApercuDu(plan);
            if (suivi != null)
            {
                suivi.Suivre(duCombo, tombe, horloge.EchantillonsJoues);
                return;
            }
            int voulues = tombe ? Math.Min(PREMIERE_COUCHE, plan.NombreDeCouches) : duCombo;
            if (voulues != plan.CouchesVoulues) plan.Vouloir(voulues, horloge.EchantillonsJoues);
        }
    }
}
