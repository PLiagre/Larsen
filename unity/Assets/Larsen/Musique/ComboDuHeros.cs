using System;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Le combo du héros, et l'intensité du combat qui ouvre les couches du morceau.
    //   - Un geste jugé sur le temps (`UnGesteEstJuge`) fait monter le combo d'un ; un geste hors du temps ne change rien.
    //   - Un coup reçu (`UnCoupEstRecu`) fait retomber le combo de la chute.
    //   - À chaque image, le combo s'érode d'après le temps du morceau atteint, lu sur l'horloge audio une fois le morceau
    //     recalé : jamais d'après les images, donc au même compte quelle que soit leur cadence. Sans morceau qui joue, ou
    //     avant son premier échantillon, rien ne s'érode.
    //   - Les temps du morceau qui passent tant que le combat du héros est suspendu (la pause ouverte, le héros tombé) ne
    //     comptent pas (`TempsDeCombat`) : ils sont retirés des temps donnés au cœur. À la reprise, le combo vaut ce
    //     qu'il valait, et le délai de l'érosion reprend où il en était, au temps près.
    //   - À la halte de la run (`run`), ses temps ne comptent pas non plus pour le combo, comme sous la pause : rien ne
    //     s'érode, un geste sur le temps n'y fait pas monter le combo, et l'érosion reprend à la porte, sur le délai qui
    //     restait.
    //   - L'intensité du combat (`Intensite`) monte à chaque événement du combat, quel que soit le tempo : chaque cible
    //     qu'un coup du héros touche (`UneCibleEstTouchee`), un coup bloqué ou renvoyé (`UnImpactEstRendu`), un coup reçu,
    //     un ennemi abattu (`UneCibleEstAbattue`). Le mannequin ne compte pas. Elle retombe sur les temps du morceau, lus
    //     comme ceux du combo, sauf à la halte : le combat suspendu la fige, la halte la laisse retomber d'elle-même.
    //   - Quand le morceau change (`NumeroDuMorceau`), ses temps repartent de zéro : à la première lecture qui le voit, les
    //     temps de l'ancien morceau sont oubliés, et les délais de l'érosion et de la retombée repartent entiers. Le combo
    //     garde sa valeur et son meilleur, l'intensité sa valeur.
    //   - Quand les couches que l'intensité ouvre ne sont plus celles que le plan attend, il les demande au plan du
    //     morceau, qui les fait entendre au début de la mesure suivante.
    //   - Le héros tombé, le morceau retombe à sa première couche, quelle que soit l'intensité : la chute s'entend.
    //   - La salle nettoyée ramène l'intensité à 0 (`Retomber`) : le morceau retombe à sa première couche au début de la
    //     mesure suivante.
    //   - Il retient le meilleur combo : le plus haut qu'il soit monté depuis le départ ou la dernière remise. `Remettre`
    //     ramène le combo à zéro, son meilleur aussi, et l'intensité à zéro.
    //   - Il dit les temps qui restent avant l'érosion (`TempsAvantLErosion`), lus par le cœur au dernier temps de combat
    //     qu'il a lu : comme le combo, ils ne bougent pas tant que le combat est suspendu.
    //   - Ce que le héros porte ne change rien à ce que le morceau joue.
    // Les règles du combo et de l'intensité viennent de `reglages`, le même asset que les couches du morceau.
    public sealed class ComboDuHeros : MonoBehaviour
    {
        public ControleDuHeros heros;
        public HorlogeDuMorceau horloge;
        public ReglagesDesCouches reglages;
        [Tooltip("la run : à sa halte, les temps ne comptent pas pour le combo ; sans elle, seule la suspension du combat les retire")]
        public ControleDeLaRun run;

        // Ce que le morceau joue quand le héros est tombé.
        const int PREMIERE_COUCHE = 1;

        Combo combo;
        Intensite intensite;
        int meilleur;
        ControleDuHeros herosBranche;
        // Les temps du combo, sans ceux du combat suspendu ni de la halte ; ceux de l'intensité, sans ceux du combat
        // suspendu.
        TempsDeCombat temps = new TempsDeCombat();
        TempsDeCombat tempsDeLIntensite = new TempsDeCombat();
        // Le dernier temps de combat lu sur l'horloge audio, pour le combo ; -1 avant la première lecture.
        long tempsLu = -1;
        // Le dernier temps lu pour l'intensité ; -1 avant la première lecture.
        long tempsDeLIntensiteLu = -1;
        // Le numéro du morceau vu à la dernière lecture ; -1 avant la première.
        int morceauLu = -1;

        public Combo Combo => combo ?? (combo = new Combo(reglages.Regles()));
        public int Valeur => Combo.Valeur;
        // L'intensité du combat, qui ouvre les couches.
        public Intensite Intensite => intensite ?? (intensite = new Intensite(reglages.ReglesDeLIntensite()));
        // Les temps qui restent avant que l'érosion retire son premier pas, au dernier temps de combat lu ; 0 avant la
        // première lecture, et quand rien ne s'érode.
        public int TempsAvantLErosion => tempsLu < 0 ? 0 : Combo.TempsAvantLErosionRestants(tempsLu);
        // Les couches que l'intensité ouvre, bornées comme la demande au plan : aux couches du morceau quand il a son plan,
        // sinon à celles de ses seuils.
        public int CouchesOuvertes => Intensite.CouchesOuvertes(NombreDeCouches);

        // Le nombre de couches qui borne les couches ouvertes : celles du plan du morceau, ou, sans plan, celles des seuils.
        int NombreDeCouches => horloge != null && horloge.PlanDesCouches != null ? horloge.PlanDesCouches.NombreDeCouches : Intensite.Regles.Seuils.Count;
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

        // S'abonne aux gestes, aux coups et aux cibles du héros, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            Debrancher();
            if (heros == null) return;
            herosBranche = heros;
            herosBranche.UnGesteEstJuge += Noter;
            herosBranche.UnCoupEstRecu += RecevoirUnCoup;
            herosBranche.UnImpactEstRendu += Defendu;
            herosBranche.UneCibleEstTouchee += Toucher;
            herosBranche.UneCibleEstAbattue += Abattre;
        }

        void Debrancher()
        {
            if (herosBranche == null) return;
            herosBranche.UnGesteEstJuge -= Noter;
            herosBranche.UnCoupEstRecu -= RecevoirUnCoup;
            herosBranche.UnImpactEstRendu -= Defendu;
            herosBranche.UneCibleEstTouchee -= Toucher;
            herosBranche.UneCibleEstAbattue -= Abattre;
            herosBranche = null;
        }

        // Un geste du héros : sur le temps, le combo monte d'un, rapporté au temps du geste ; sinon rien, et rien à la halte,
        // dont les temps ne comptent pas. L'érosion due au temps que le morceau a atteint à l'échantillon du geste passe
        // d'abord : le combo ne dépend pas de ce qu'une image a lu ou non avant la pression, ni de l'ordre des objets à
        // l'image. Le geste seul ne change pas l'intensité : c'est le coup qui touche.
        public void Noter(GesteDuHeros geste)
        {
            if (!geste.SurLeTemps || horloge == null || !horloge.Commence || ALaHalte) return;
            Lire();
            Combo.GesteJuste(geste.Jugement.Indice - temps.Suspendus, tempsLu);
            meilleur = Meilleur;
            Demander();
        }

        // Un coup reçu : le combo retombe de la chute, et l'intensité monte.
        public void RecevoirUnCoup(int degats) => RecevoirUnCoup();

        public void RecevoirUnCoup()
        {
            meilleur = Meilleur;
            Combo.CoupRecu();
            Signaler(EvenementDuCombat.CoupRecu);
        }

        // Un impact rendu : un coup ennemi bloqué ou renvoyé fait monter l'intensité ; les autres passent par leur cible.
        void Defendu(CoupRendu coup, ImpactDUnCoup ligne)
        {
            if (coup == CoupRendu.Bloque) Signaler(EvenementDuCombat.CoupBloque);
            else if (coup == CoupRendu.Renvoye) Signaler(EvenementDuCombat.CoupRenvoye);
        }

        // Une cible touchée par un coup du héros fait monter l'intensité, sauf le mannequin : frapper à l'entraînement ne
        // fait pas monter le morceau.
        void Toucher(Cible cible)
        {
            if (!(cible is Mannequin)) Signaler(EvenementDuCombat.CibleTouchee);
        }

        // Une cible abattue (un ennemi tombé, le boss vaincu) fait monter l'intensité.
        void Abattre(Cible cible)
        {
            if (!(cible is Mannequin)) Signaler(EvenementDuCombat.EnnemiTombe);
        }

        // Un événement du combat, au temps que le morceau a atteint à l'échantillon lu : la retombée due à ce temps passe
        // d'abord, puis l'intensité monte du gain de la règle, et le plan reçoit les couches qu'elle ouvre. Sans morceau qui
        // joue, ou avant son premier échantillon, il n'y a pas de temps où le compter : rien ne change.
        public void Signaler(EvenementDuCombat evenement)
        {
            if (horloge == null) return;
            horloge.Actualiser();
            if (!horloge.Commence) return;
            Lire();
            Intensite.Noter(evenement, tempsDeLIntensiteLu);
            Demander();
        }

        // Érode le combo et fait retomber l'intensité jusqu'au temps du morceau atteint, puis demande les couches qu'elle
        // ouvre. Le morceau se recale d'abord sur la musique entendue : quel que soit l'ordre des objets à l'image, rien ne
        // lit une horloge d'avant son recalage. Un deuxième recalage dans la même image ne bouge rien.
        public void Actualiser()
        {
            if (horloge == null) return;
            horloge.Actualiser();
            if (!horloge.Commence) return;
            meilleur = Meilleur;
            Lire();
            Combo.Avancer(tempsLu);
            Intensite.Avancer(tempsDeLIntensiteLu);
            Demander();
        }

        // La salle est nettoyée : l'intensité retombe à 0 d'un coup, et le plan reçoit la première couche, qui s'entend au
        // premier début de mesure qui suit. Le combo ne change pas.
        public void Retomber()
        {
            Intensite.Retomber();
            Demander();
        }

        // Remet le combo à son état de départ, zéro et son meilleur aussi, et l'intensité à zéro : le morceau retombe à sa
        // première couche au début de la mesure suivante.
        public void Remettre()
        {
            combo = null;
            intensite = null;
            meilleur = 0;
            Demander();
        }

        // Vrai tant que la run est à sa halte.
        bool ALaHalte => run != null && run.EnHalte;

        // Lit le temps du morceau atteint à l'échantillon joué : pour le combo, sans les temps passés combat suspendu ni à la
        // halte ; pour l'intensité, sans ceux passés combat suspendu. Le morceau a changé depuis la dernière lecture : ses
        // temps sont oubliés d'abord.
        void Lire()
        {
            OublierLAncienMorceau();
            long atteint = horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues);
            bool suspendu = heros != null && heros.CombatSuspendu;
            tempsLu = temps.Lire(atteint, suspendu || ALaHalte);
            tempsDeLIntensiteLu = tempsDeLIntensite.Lire(atteint, suspendu);
        }

        // Quand la lecture voit un autre morceau que la précédente, les temps de l'ancien ne valent plus rien : les temps
        // repartent de zéro avec ceux du nouveau morceau, et les délais de l'érosion et de la retombée repartent entiers
        // depuis son temps 0. La valeur du combo, son meilleur et la valeur de l'intensité ne bougent pas. La première
        // lecture n'oublie rien.
        void OublierLAncienMorceau()
        {
            int numero = horloge.NumeroDuMorceau;
            if (numero == morceauLu) return;
            bool change = morceauLu >= 0;
            morceauLu = numero;
            if (!change) return;
            temps = new TempsDeCombat();
            tempsDeLIntensite = new TempsDeCombat();
            tempsLu = -1;
            tempsDeLIntensiteLu = -1;
            combo?.RepartirDe(0);
            intensite?.RepartirDe(0);
        }

        // Demande au plan du morceau les couches que l'intensité ouvre, si le plan en attend d'autres : la première couche si
        // le héros est tombé.
        void Demander()
        {
            if (horloge == null || !horloge.Commence) return;
            var plan = horloge.PlanDesCouches;
            if (plan == null) return;
            bool tombe = heros != null && heros.Tombe;
            int voulues = tombe ? Math.Min(PREMIERE_COUCHE, plan.NombreDeCouches) : CouchesOuvertes;
            if (voulues != plan.CouchesVoulues) plan.Vouloir(voulues, horloge.EchantillonsJoues);
        }
    }
}
