using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Les gestes du boss, sur l'habit de son corps : il lit ce que le contrôle du boss montre de ses coups, sur l'horloge
    // audio, et pose l'habit à chaque image, après que l'image a joué.
    //   - Chaque coup annoncé a sa zone, et sa zone son attaque : la pose armée du boss suit le coup le plus avancé, de rien
    //     au début de son annonce à son plein à l'échantillon de sa frappe, comme sa zone se remplit. Après la frappe, la pose
    //     se détend jusqu'au repos en `tempsDeDetente` temps ; un coup abandonné avant sa frappe (part vidée, renvoi,
    //     suspension) rend le repos.
    //   - Étourdi (la fin de son étourdissement est devant le temps en cours), il vacille.
    //   - L'inclinaison du chancellement, que le contrôle pose sur la racine du corps, s'ajoute à la pose sans changer :
    //     seuls les enfants de l'habit bougent.
    //   - Hors du combat, vaincu, ou sans morceau qui joue, il est au repos.
    // Il ne pose l'habit que le jeu lancé, ou quand un test l'actualise. Tous les chiffres viennent de `reglages`, sinon des
    // réglages livrés, sous le nom du boss au catalogue.
    [DisallowMultipleComponent]
    public sealed class GestesDuBoss : MonoBehaviour
    {
        [Tooltip("les réglages des corps ; ceux du jeu si vide")]
        public ReglagesDesCorps reglages;

        CorpsDuBoss corpsDuBoss;
        ControleDuBoss controle;
        HabitDuCorps habit;
        // Le dernier coup suivi : sa pose se détend après sa frappe, même quand sa zone est partie.
        AttaqueDeLEnnemi suivie;
        bool suit;
        double debutDuVacillement = -1;

        public CorpsDuBoss Corps => corpsDuBoss != null ? corpsDuBoss : (corpsDuBoss = GetComponent<CorpsDuBoss>());
        public ControleDuBoss Controle => controle != null ? controle : (controle = GetComponentInParent<ControleDuBoss>());
        public ReglagesDesCorps Reglages => reglages != null ? reglages : (reglages = ReglagesDesCorps.Livres());
        public HabitDuCorps Habit => habit ?? (habit = Corps != null ? new HabitDuCorps(transform, Corps.CorpsDuControleur) : null);
        public PoseDuCorps Pose => Habit != null ? Habit.Pose : PoseDuCorps.Repos;
        // La part de l'annonce suivie : de 0 au début à 1 à la frappe, puis la détente ; 0 sans coup suivi.
        public float Part { get; private set; }
        public float Ecart => Habit != null ? PoseDuCorps.Ecart(Pose, Habit.Hauteur, Habit.Rayon) : 0;
        public float Debord => Habit != null ? Habit.Debord : 0;

        void LateUpdate() => Actualiser(Time.deltaTime);

        // Une image : l'habit prend la pose que les coups du boss tiennent à l'échantillon que l'horloge dit joué. `dt` n'y
        // change rien : le temps du boss se lit sur l'horloge audio.
        public void Actualiser(float dt)
        {
            var c = Controle;
            var corps = Reglages;
            if (Corps == null || Habit == null) return;
            Part = 0;
            var pose = PoseDuCorps.Repos;
            var morceau = c != null ? c.horloge : null;
            var horloge = morceau != null && morceau.Commence ? morceau.Horloge : null;
            bool enCombat = c != null && c.Combat != null && !c.Vaincu && horloge != null && Corps.reglages != null;
            if (enCombat && corps != null && corps.Trouver(Corps.reglages.type, out var gestes))
            {
                long echantillons = morceau.EchantillonsJoues;
                double instant = horloge.Instant(echantillons);
                Suivre(c, instant, gestes, horloge.Carte);
                if (suit)
                {
                    double detente = PoseDuCorps.DureeDesTemps(horloge.Carte, suivie.Frappe, gestes.tempsDeDetente);
                    Part = PoseDuCorps.PartDeLAnnonce(suivie, instant, detente);
                    pose = PoseDuCorps.DeLAnnonce(suivie, instant, gestes, detente);
                    if (instant >= suivie.InstantDeLaFrappe && !(Part > 0)) suit = false;
                }
                long temps = horloge.TempsEnCours(echantillons);
                if (c.Combat.FinDeLEtourdissement > temps)
                {
                    if (debutDuVacillement < 0) debutDuVacillement = instant;
                    double periode = PoseDuCorps.DureeDesTemps(horloge.Carte, temps, gestes.tempsDuVacillement);
                    pose += PoseDuCorps.Vaciller(gestes.vacillement, instant - debutDuVacillement, periode);
                }
                else debutDuVacillement = -1;
            }
            else
            {
                suit = false;
                debutDuVacillement = -1;
            }
            Habit.Poser(pose, corps);
        }

        // Le coup que la pose suit : parmi les zones du boss, celui dont la pose est la plus avancée, détente comprise ; il
        // prend la place du coup suivi dès que son annonce a commencé. Le coup suivi garde sa détente après sa frappe, même
        // sa zone partie ; il est lâché si sa zone part avant sa frappe : le coup a été abandonné.
        void Suivre(ControleDuBoss c, double instant, GestesDUnEnnemi gestes, CarteDesTemps carte)
        {
            bool trouve = false;
            bool encore = false;
            var meilleure = default(AttaqueDeLEnnemi);
            float meilleurePart = -1;
            foreach (var zone in c.Zones)
            {
                if (zone == null) continue;
                var attaque = zone.Attaque;
                if (suit && attaque.Debut == suivie.Debut && attaque.Frappe == suivie.Frappe) encore = true;
                float part = PoseDuCorps.PartDeLAnnonce(attaque, instant, PoseDuCorps.DureeDesTemps(carte, attaque.Frappe, gestes.tempsDeDetente));
                if (part <= meilleurePart) continue;
                meilleure = attaque;
                meilleurePart = part;
                trouve = true;
            }
            if (suit && !encore && instant < suivie.InstantDeLaFrappe) suit = false;
            if (trouve && (meilleurePart > 0 || !suit))
            {
                suivie = meilleure;
                suit = true;
            }
        }
    }
}