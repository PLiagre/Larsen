using UnityEngine;

namespace Larsen
{
    // Les gestes du héros, sur son habit : il lit son automate et pose l'habit à chaque image, après que l'image a joué.
    //   - L'état de l'automate et le temps passé dedans donnent le geste et sa part (`PoseDuCorps.DuHeros`) : ils sont en
    //     secondes de jeu, et l'arrêt sur image les fige, donc la pose aussi. L'action part toujours à la pression : la pose
    //     suit l'automate, elle ne retarde rien et ne change rien à ce qu'il fait. L'attaque prend le geste de l'arme figée à
    //     sa pression (`AttaqueEnCours`) : l'estoc se fend loin, la masse se dresse pendant l'élan puis s'abat.
    //   - Le coup reçu (le compte des coups reçus qui monte) ajoute son recul, et la chute remplace tout geste tant que le
    //     héros est tombé. Leur temps est en secondes de jeu et ne passe pas pendant l'arrêt sur image. La relance (les
    //     compteurs remis à zéro, le héros relevé) rend le repos.
    //   - Seul l'habit bouge (`HabitDuCorps`) : le CharacterController, les portées et le regard du héros restent les siens.
    // Il ne pose l'habit que le jeu lancé, ou quand un test l'actualise. Tous les chiffres viennent de `reglages`, sinon des
    // réglages livrés.
    [DisallowMultipleComponent]
    public sealed class GestesDuHeros : MonoBehaviour
    {
        [Tooltip("les réglages des corps ; ceux du jeu si vide")]
        public ReglagesDesCorps reglages;

        ControleDuHeros heros;
        HabitDuCorps habit;
        int coupsRecusVus;
        // Les secondes de jeu depuis le dernier coup reçu, et depuis la chute ; négatives quand rien ne court.
        float depuisLeCoupRecu = -1;
        float depuisLaChute = -1;

        public ControleDuHeros Heros => heros != null ? heros : (heros = GetComponent<ControleDuHeros>());
        public ReglagesDesCorps Reglages => reglages != null ? reglages : (reglages = ReglagesDesCorps.Livres());
        public HabitDuCorps Habit => habit ?? (habit = Heros != null ? HabitDuCorps.DuHeros(transform, Heros.Corps, Heros.eclat) : null);
        // La pose posée à la dernière image, bornée.
        public PoseDuCorps Pose => Habit != null ? Habit.Pose : PoseDuCorps.Repos;
        // La part du geste en cours : celui de l'état, ou la chute ; 0 au repos, 1 au plein ou, pour la masse dressée, à
        // l'opposé du plein.
        public float Part { get; private set; }
        // Le plus grand déplacement de l'enveloppe de l'habit depuis son repos.
        public float Ecart => Habit != null ? PoseDuCorps.Ecart(Pose, Habit.Hauteur, Habit.Rayon) : 0;
        // Ce que l'habit déborde de son corps : jamais plus que le débord maximal.
        public float Debord => Habit != null ? Habit.Debord : 0;

        void LateUpdate() => Actualiser(Time.deltaTime);

        // Une image : `dt` secondes ont passé ; l'habit prend la pose que l'automate tient maintenant.
        public void Actualiser(float dt)
        {
            var h = Heros;
            var corps = Reglages;
            if (h == null || h.reglages == null || corps == null || Habit == null) return;
            float jeu = h.Arret.EnCours ? 0 : dt;

            if (h.CoupsRecus != coupsRecusVus)
            {
                depuisLeCoupRecu = h.CoupsRecus > coupsRecusVus ? 0 : -1;
                coupsRecusVus = h.CoupsRecus;
            }
            else if (depuisLeCoupRecu >= 0)
            {
                depuisLeCoupRecu += jeu;
                if (depuisLeCoupRecu >= corps.coupRecu.duree) depuisLeCoupRecu = -1;
            }

            if (!h.Tombe) depuisLaChute = -1;
            else if (depuisLaChute < 0) depuisLaChute = 0;
            else depuisLaChute += jeu;

            PoseDuCorps pose;
            if (h.Tombe)
            {
                Part = PoseDuCorps.Montee(depuisLaChute, corps.chute.duree);
                pose = PoseDuCorps.Chute(depuisLaChute, corps);
            }
            else
            {
                var automate = h.Automate;
                var attaque = automate.AttaqueEnCours;
                Part = Mathf.Abs(PoseDuCorps.PartDuHeros(automate.Etat, automate.TempsDansLEtat, h.reglages, corps, attaque));
                pose = PoseDuCorps.DuHeros(automate.Etat, automate.TempsDansLEtat, h.reglages, corps, attaque);
                if (depuisLeCoupRecu >= 0) pose += PoseDuCorps.CoupRecu(depuisLeCoupRecu, corps);
            }
            Habit.Poser(pose, corps);
        }
    }
}
