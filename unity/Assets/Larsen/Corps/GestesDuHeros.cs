using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Les gestes du héros : il lit son automate et pose son corps à chaque image, après que l'image a joué.
    //   - Avec un corps à squelette (`corps`, et les réglages des modèles `modeles`), tous deux sans faute, l'automate mène
    //     et l'animation suit (`AnimationDuHeros`) : au premier passage, le corps s'instancie sous la racine, sans
    //     collision, ramené à la hauteur du CharacterController, les pieds au bas du corps qui touche ; la silhouette de la
    //     capsule (et ce qui la suit) se cache, et l'éclat d'impact reste dehors ; un corps qui ne tient rien dans sa main
    //     droite y reçoit l'arme du corps (`ArmeTenue`), à la taille du corps ramené. À chaque image, l'animation reçoit l'état
    //     de l'automate et le temps passé dedans, le pas de jeu (nul pendant l'arrêt sur image), le déplacement horizontal
    //     de la racine, les coups reçus et la chute ; la relance se lit à l'automate qui change. Le lecteur
    //     (`LecteurDuSquelette`) pose le squelette ; l'habit ne se pose plus. Un corps fautif est dit au journal, une fois, et
    //     l'habit garde ses poses. Un autre corps donné au héros est jugé à l'image suivante : sans faute, l'ancien corps
    //     posé et son lecteur partent et le nouveau est posé ; fautif, le corps posé part et la silhouette revient.
    //   - Sans corps à squelette, l'état de l'automate et le temps passé dedans donnent le geste et sa part
    //     (`PoseDuCorps.DuHeros`), en secondes de jeu : l'arrêt sur image les fige, donc la pose aussi. L'attaque prend le
    //     geste de l'arme figée à sa pression (`AttaqueEnCours`) : l'estoc se fend loin, la masse se dresse pendant l'élan
    //     puis s'abat. Le coup reçu (le compte des coups reçus qui monte) ajoute son recul, et la chute remplace tout geste
    //     tant que le héros est tombé. La relance (les compteurs remis à zéro, le héros relevé) rend le repos. Seul l'habit
    //     bouge (`HabitDuCorps`).
    //   - L'action part toujours à la pression : le geste suit l'automate, il ne retarde rien et ne change rien à ce qu'il
    //     fait. Le CharacterController, les portées et le regard du héros restent les siens.
    // Il ne pose rien que le jeu lancé, ou quand un test l'actualise. Tous les chiffres viennent de `reglages` (ceux du jeu
    // si vide), de `modeles` et du calage du corps.
    [DisallowMultipleComponent]
    public sealed class GestesDuHeros : MonoBehaviour
    {
        public const string NOM_DU_CORPS = "Corps du héros";

        [Tooltip("les réglages des corps ; ceux du jeu si vide")]
        public ReglagesDesCorps reglages;
        [Tooltip("le corps à squelette que le héros porte ; sans lui, ou s'il est fautif, l'habit joue ses poses")]
        public CorpsDuHeros corps;
        [Tooltip("les réglages des modèles : les fondus du héros sur son squelette")]
        public ReglagesDesModeles modeles;

        ControleDuHeros heros;
        HabitDuCorps habit;
        int coupsRecusVus;
        // Les secondes de jeu depuis le dernier coup reçu, et depuis la chute ; négatives quand rien ne court.
        float depuisLeCoupRecu = -1;
        float depuisLaChute = -1;

        // Le corps jugé, et s'il mène le squelette ; le corps posé, son lecteur et son animation.
        CorpsDuHeros corpsJuge;
        ReglagesDesModeles modelesJuges;
        bool juge;
        bool squelette;
        GameObject corpsPose;
        // Le corps d'où vient le corps posé.
        CorpsDuHeros corpsDuPose;
        LecteurDuSquelette lecteur;
        AnimationDuHeros animation;
        Vector3 dernierePosition;

        public ControleDuHeros Heros => heros != null ? heros : (heros = GetComponent<ControleDuHeros>());
        public ReglagesDesCorps Reglages => reglages != null ? reglages : (reglages = ReglagesDesCorps.Livres());
        public HabitDuCorps Habit => habit ?? (habit = Heros != null ? HabitDuCorps.DuHeros(transform, Heros.Corps, Heros.eclat) : null);
        // La pose posée à la dernière image, bornée ; le repos quand le squelette mène.
        public PoseDuCorps Pose => Habit != null ? Habit.Pose : PoseDuCorps.Repos;
        // La part du geste en cours : celui de l'état, ou la chute ; 0 au repos, 1 au plein ou, pour la masse dressée, à
        // l'opposé du plein. 0 quand le squelette mène.
        public float Part { get; private set; }
        // Le plus grand déplacement de l'enveloppe de l'habit depuis son repos.
        public float Ecart => Habit != null ? PoseDuCorps.Ecart(Pose, Habit.Hauteur, Habit.Rayon) : 0;
        // Ce que l'habit déborde de son corps : jamais plus que le débord maximal.
        public float Debord => Habit != null ? Habit.Debord : 0;

        // Vrai si le corps à squelette mène : `corps` et `modeles` sont là et sans faute.
        public bool MeneUnSquelette
        {
            get
            {
                Juger();
                return squelette;
            }
        }
        // L'animation du squelette (le geste, l'instant, le fondu en cours), son lecteur, le corps posé et son animateur ;
        // nuls tant que le squelette n'a pas été posé.
        public AnimationDuHeros Animation => animation;
        public LecteurDuSquelette Lecteur => lecteur;
        public GameObject CorpsPose => corpsPose;
        public Animator Animateur => lecteur != null ? lecteur.Animateur : null;

        void LateUpdate() => Actualiser(Time.deltaTime);

        void OnDestroy() => Liberer();

        // Détruit le graphe du lecteur : un composant détruit hors du jeu n'appelle pas `OnDestroy`, un test le rend à la
        // main.
        public void Liberer()
        {
            lecteur?.Dispose();
            lecteur = null;
        }

        // Une image : `dt` secondes ont passé ; le corps prend la pose que l'automate tient maintenant.
        public void Actualiser(float dt)
        {
            var h = Heros;
            if (h == null || h.reglages == null) return;
            if (MeneUnSquelette)
            {
                ActualiserLeSquelette(h, dt);
                return;
            }
            if (corpsPose != null) RetirerLeCorps();
            var corpsDesPoses = Reglages;
            if (corpsDesPoses == null || Habit == null) return;
            float jeu = h.Arret.EnCours ? 0 : dt;

            if (h.CoupsRecus != coupsRecusVus)
            {
                depuisLeCoupRecu = h.CoupsRecus > coupsRecusVus ? 0 : -1;
                coupsRecusVus = h.CoupsRecus;
            }
            else if (depuisLeCoupRecu >= 0)
            {
                depuisLeCoupRecu += jeu;
                if (depuisLeCoupRecu >= corpsDesPoses.coupRecu.duree) depuisLeCoupRecu = -1;
            }

            if (!h.Tombe) depuisLaChute = -1;
            else if (depuisLaChute < 0) depuisLaChute = 0;
            else depuisLaChute += jeu;

            PoseDuCorps pose;
            if (h.Tombe)
            {
                Part = PoseDuCorps.Montee(depuisLaChute, corpsDesPoses.chute.duree);
                pose = PoseDuCorps.Chute(depuisLaChute, corpsDesPoses);
            }
            else
            {
                var automate = h.Automate;
                var attaque = automate.AttaqueEnCours;
                Part = Mathf.Abs(PoseDuCorps.PartDuHeros(automate.Etat, automate.TempsDansLEtat, h.reglages, corpsDesPoses, attaque));
                pose = PoseDuCorps.DuHeros(automate.Etat, automate.TempsDansLEtat, h.reglages, corpsDesPoses, attaque);
                if (depuisLeCoupRecu >= 0) pose += PoseDuCorps.CoupRecu(depuisLeCoupRecu, corpsDesPoses);
            }
            Habit.Poser(pose, corpsDesPoses);
        }

        // Juge le corps quand il change : il mène s'il est là avec les réglages des modèles, tous deux sans faute. Un corps
        // fautif est dit au journal.
        void Juger()
        {
            if (juge && corpsJuge == corps && modelesJuges == modeles) return;
            juge = true;
            corpsJuge = corps;
            modelesJuges = modeles;
            squelette = false;
            if (corps == null) return;
            var fautes = new List<string>(corps.Fautes());
            if (modeles == null) fautes.Add("aucun réglage des modèles : les fondus ne sont pas dits");
            else fautes.AddRange(modeles.Fautes());
            if (fautes.Count > 0)
            {
                Debug.LogWarning("HÉROS : le corps « " + corps.nom + " » ne joue pas, l'habit garde ses poses :\n" + string.Join("\n", fautes));
                return;
            }
            squelette = true;
        }

        void ActualiserLeSquelette(ControleDuHeros h, float dt)
        {
            if (lecteur == null || corpsDuPose != corps) PoserLeCorps(h);
            float jeu = h.Arret.EnCours ? 0 : dt;
            var ici = transform.position;
            var deplacement = ici - dernierePosition;
            deplacement.y = 0;
            dernierePosition = ici;
            Part = 0;
            animation.Avancer(h.Automate, jeu, deplacement.magnitude, h.Tombe, h.CoupsRecus);
            lecteur.Poser(animation);
        }

        // Le corps s'instancie sous la racine, sans collision, ramené à la hauteur du CharacterController, le bas de son
        // corps aux pieds du corps qui touche. La silhouette de la capsule et le modèle du Studio se cachent.
        void PoserLeCorps(ControleDuHeros h)
        {
            Liberer();
            if (Habit != null) Habit.Parties();
            foreach (var nom in new[] { HabitDuCorps.SILHOUETTE_DU_HEROS, HabilleurStudio.NOM_MODELE })
            {
                var cache = transform.Find(nom);
                if (cache != null) cache.gameObject.SetActive(false);
            }
            var ancien = transform.Find(NOM_DU_CORPS);
            if (ancien != null) Detruire(ancien.gameObject);

            corpsPose = Instantiate(corps.corps);
            corpsPose.name = NOM_DU_CORPS;
            foreach (var collision in corpsPose.GetComponentsInChildren<Collider>(true))
            {
                collision.enabled = false;
                Detruire(collision);
            }
            var t = corpsPose.transform;
            t.position = Vector3.zero;
            t.rotation = Quaternion.identity;
            t.localScale = Vector3.one;
            float facteur = 1;
            float bas = 0;
            if (HabilleurStudio.Bornes(corpsPose, out var bornes) && bornes.size.y > 0)
            {
                facteur = h.Corps.height / bornes.size.y;
                bas = bornes.min.y;
            }
            t.SetParent(transform, false);
            t.localRotation = Quaternion.identity;
            t.localScale = Vector3.one * facteur;
            t.localPosition = (Habit != null ? Habit.Pieds : Vector3.zero) - Vector3.up * (bas * facteur);
            // Les bornes des rendus suivent la pose : un corps couché ou en plein tour n'est pas retranché de l'image sur
            // les bornes de sa pose de liaison.
            foreach (var rendu in corpsPose.GetComponentsInChildren<SkinnedMeshRenderer>(true)) rendu.updateWhenOffscreen = true;
            // Un corps qui ne tient rien reçoit sa pièce dans la main droite, à la taille du corps déjà ramené : elle suit
            // la main, ne touche rien, et reçoit l'éclair du coup reçu comme les autres rendus du héros.
            if (corps.arme != null) ArmeTenue.Tenir(corpsPose, corps.arme, modeles);

            lecteur = new LecteurDuSquelette(corpsPose.GetComponent<Animator>(), corps.Animations());
            animation = new AnimationDuHeros(h.reglages, modeles, corps);
            corpsDuPose = corps;
            dernierePosition = transform.position;
        }

        // Le corps posé part avec son lecteur et son animation ; la silhouette de la capsule et le modèle du Studio
        // reviennent, et l'habit reprend ses poses.
        void RetirerLeCorps()
        {
            Liberer();
            if (corpsPose != null) Detruire(corpsPose);
            corpsPose = null;
            corpsDuPose = null;
            animation = null;
            foreach (var nom in new[] { HabitDuCorps.SILHOUETTE_DU_HEROS, HabilleurStudio.NOM_MODELE })
            {
                var cache = transform.Find(nom);
                if (cache != null) cache.gameObject.SetActive(true);
            }
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
