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
    //     comptent pas : ils sont retirés des temps donnés au cœur. À la reprise, le combo vaut ce qu'il valait, et le
    //     délai de l'érosion reprend où il en était, au temps près.
    //   - Quand les couches que le combo ouvre ne sont plus celles que le plan attend, il les demande au plan du
    //     morceau, qui les fait entendre au début de la mesure suivante.
    // Les règles du combo viennent de `reglages`, le même asset que les couches du morceau.
    public sealed class ComboDuHeros : MonoBehaviour
    {
        public ControleDuHeros heros;
        public HorlogeDuMorceau horloge;
        public ReglagesDesCouches reglages;

        Combo combo;
        ControleDuHeros herosBranche;
        // Les temps du morceau passés combat suspendu, et le temps atteint quand la suspension en cours a commencé (-1 hors
        // d'une suspension).
        long tempsSuspendus;
        long debutDeLaSuspension = -1;

        public Combo Combo => combo ?? (combo = new Combo(reglages.Regles()));
        public int Valeur => Combo.Valeur;
        public int CouchesOuvertes => Combo.CouchesOuvertes;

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
            long atteint = TempsDeCombat(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues));
            Combo.GesteJuste(geste.Jugement.Indice - tempsSuspendus, atteint);
            Demander();
        }

        // Un coup reçu : le combo retombe de la chute.
        public void RecevoirUnCoup(int degats) => RecevoirUnCoup();

        public void RecevoirUnCoup()
        {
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
            Combo.Avancer(TempsDeCombat(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues)));
            Demander();
        }

        // Le temps du morceau `atteint`, sans ceux passés combat suspendu. Tant que le combat est suspendu, il reste celui
        // du début de la suspension : rien ne s'érode. À la reprise, les temps passés entre-temps sont retirés pour de bon.
        long TempsDeCombat(long atteint)
        {
            bool suspendu = heros != null && heros.CombatSuspendu;
            if (suspendu && debutDeLaSuspension < 0) debutDeLaSuspension = atteint;
            if (debutDeLaSuspension < 0) return atteint - tempsSuspendus;
            if (suspendu) return debutDeLaSuspension - tempsSuspendus;
            tempsSuspendus += Math.Max(0, atteint - debutDeLaSuspension);
            debutDeLaSuspension = -1;
            return atteint - tempsSuspendus;
        }

        // Demande au plan du morceau les couches que le combo ouvre, si le plan en attend d'autres.
        void Demander()
        {
            if (horloge == null || !horloge.Commence) return;
            var plan = horloge.PlanDesCouches;
            if (plan == null) return;
            int voulues = Math.Min(Combo.CouchesOuvertes, plan.NombreDeCouches);
            if (voulues != plan.CouchesVoulues) plan.Vouloir(voulues, horloge.EchantillonsJoues);
        }
    }
}
