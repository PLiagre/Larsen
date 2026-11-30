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
    //   - Quand les couches que le combo ouvre ne sont plus celles que le plan attend, il les demande au plan du
    //     morceau, qui les fait entendre au début de la mesure suivante.
    //   - Le héros tombé, le morceau retombe à sa première couche, quel que soit le combo : la chute s'entend.
    //   - Il retient son meilleur : le plus haut qu'il soit monté depuis le départ ou la dernière remise. `Remettre` le
    //     ramène à zéro, son meilleur aussi.
    //   - Il dit les temps qui restent avant l'érosion (`TempsAvantLErosion`), lus par le cœur au dernier temps de combat
    //     qu'il a lu : comme le combo, ils ne bougent pas tant que le combat est suspendu.
    // Les règles du combo viennent de `reglages`, le même asset que les couches du morceau.
    public sealed class ComboDuHeros : MonoBehaviour
    {
        public ControleDuHeros heros;
        public HorlogeDuMorceau horloge;
        public ReglagesDesCouches reglages;

        // Ce que le morceau joue quand le héros est tombé, et au départ.
        const int PREMIERE_COUCHE = 1;

        Combo combo;
        int meilleur;
        ControleDuHeros herosBranche;
        readonly TempsDeCombat temps = new TempsDeCombat();
        // Le dernier temps de combat lu sur l'horloge audio ; -1 avant la première lecture.
        long tempsLu = -1;

        public Combo Combo => combo ?? (combo = new Combo(reglages.Regles()));
        public int Valeur => Combo.Valeur;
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

        // S'abonne aux gestes et aux coups du héros, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            Debrancher();
            if (heros == null) return;
            herosBranche = heros;
            herosBranche.UnGesteEstJuge += Noter;
            herosBranche.UnCoupEstRecu += RecevoirUnCoup;
        }

        void Debrancher()
        {
            if (herosBranche == null) return;
            herosBranche.UnGesteEstJuge -= Noter;
            herosBranche.UnCoupEstRecu -= RecevoirUnCoup;
            herosBranche = null;
        }

        // Un geste du héros : sur le temps, le combo monte d'un, rapporté au temps du geste ; sinon rien. L'érosion due au
        // temps que le morceau a atteint à l'échantillon du geste passe d'abord : le combo ne dépend pas de ce qu'une
        // image a lu ou non avant la pression, ni de l'ordre des objets à l'image.
        public void Noter(GesteDuHeros geste)
        {
            if (!geste.SurLeTemps || horloge == null || !horloge.Commence) return;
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
            Demander();
        }

        // Remet le combo à son état de départ : zéro, son meilleur aussi. Le morceau retombe à sa première couche au
        // début de la mesure suivante.
        public void Remettre()
        {
            combo = null;
            meilleur = 0;
            Demander();
        }

        // Le temps de combat à l'échantillon joué : le temps du morceau atteint, sans ceux passés combat suspendu.
        long Lire() => tempsLu = temps.Lire(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), heros != null && heros.CombatSuspendu);

        // Demande au plan du morceau les couches que le combo ouvre, si le plan en attend d'autres.
        void Demander()
        {
            if (horloge == null || !horloge.Commence) return;
            var plan = horloge.PlanDesCouches;
            if (plan == null) return;
            int ouvertes = heros != null && heros.Tombe ? PREMIERE_COUCHE : Combo.CouchesOuvertes;
            int voulues = Math.Min(ouvertes, plan.NombreDeCouches);
            if (voulues != plan.CouchesVoulues) plan.Vouloir(voulues, horloge.EchantillonsJoues);
        }
    }
}
