using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // Les gestes d'un ennemi, sur son habit : il lit l'annonce de son automate sur l'horloge audio, et pose l'habit à chaque
    // image, après que l'image a joué.
    //   - Pendant l'annonce, la pose armée de son type va de rien au début de l'annonce à son plein à l'échantillon de la
    //     frappe, comme sa zone se remplit ; le recul du tir part en entier à l'échantillon du départ. Pendant la
    //     récupération, la pose se détend jusqu'au repos en `tempsDeDetente` temps comptés depuis la frappe.
    //   - Étourdi, il vacille, de la première image où il l'est, en une période de `tempsDuVacillement` temps.
    //   - Attente, approche, chute, ou sans morceau qui joue : il est au repos. Des images qui passent sans que l'horloge
    //     bouge ne changent pas sa pose.
    //   - Seul l'habit bouge (`HabitDuCorps`) : son CharacterController, sa zone et sa portée restent les siens.
    // Il ne pose l'habit que le jeu lancé, ou quand un test l'actualise. Tous les chiffres viennent de `reglages`, sinon des
    // réglages livrés ; un type sans gestes reste au repos.
    [DisallowMultipleComponent]
    public sealed class GestesDeLEnnemi : MonoBehaviour
    {
        [Tooltip("les réglages des corps ; ceux du jeu si vide")]
        public ReglagesDesCorps reglages;

        ControleDeLEnnemi ennemi;
        HabitDuCorps habit;
        // L'instant du morceau où l'étourdissement en cours a été vu pour la première fois ; négatif hors de lui.
        double debutDuVacillement = -1;

        public ControleDeLEnnemi Ennemi => ennemi != null ? ennemi : (ennemi = GetComponent<ControleDeLEnnemi>());
        public ReglagesDesCorps Reglages => reglages != null ? reglages : (reglages = ReglagesDesCorps.Livres());
        public HabitDuCorps Habit => habit ?? (habit = Ennemi != null ? new HabitDuCorps(transform, Ennemi.CorpsDeLEnnemi) : null);
        public PoseDuCorps Pose => Habit != null ? Habit.Pose : PoseDuCorps.Repos;
        // La part de l'annonce : de 0 au début à 1 à la frappe, puis la détente ; 0 hors de l'annonce et de la détente.
        public float Part { get; private set; }
        public float Ecart => Habit != null ? PoseDuCorps.Ecart(Pose, Habit.Hauteur, Habit.Rayon) : 0;
        public float Debord => Habit != null ? Habit.Debord : 0;

        void LateUpdate() => Actualiser(Time.deltaTime);

        // Une image : l'habit prend la pose que l'annonce tient à l'échantillon que l'horloge dit joué. `dt` n'y change rien :
        // le temps des ennemis se lit sur l'horloge audio.
        public void Actualiser(float dt)
        {
            var e = Ennemi;
            var corps = Reglages;
            if (e == null || e.reglages == null || Habit == null) return;
            Part = 0;
            var pose = PoseDuCorps.Repos;
            var morceau = e.horloge;
            var horloge = morceau != null && morceau.Commence ? morceau.Horloge : null;
            if (corps != null && horloge != null && corps.Trouver(e.reglages.type, out var gestes))
            {
                long echantillons = morceau.EchantillonsJoues;
                double instant = horloge.Instant(echantillons);
                var automate = e.Automate;
                var etat = automate.Etat;
                if (etat != EtatDeLEnnemi.Etourdi) debutDuVacillement = -1;
                if (etat == EtatDeLEnnemi.Annonce || etat == EtatDeLEnnemi.Recuperation)
                {
                    var attaque = automate.Attaque;
                    double detente = PoseDuCorps.DureeDesTemps(horloge.Carte, attaque.Frappe, gestes.tempsDeDetente);
                    Part = PoseDuCorps.PartDeLAnnonce(attaque, instant, detente);
                    pose = PoseDuCorps.DeLAnnonce(attaque, instant, gestes, detente);
                }
                else if (etat == EtatDeLEnnemi.Etourdi)
                {
                    if (debutDuVacillement < 0) debutDuVacillement = instant;
                    double periode = PoseDuCorps.DureeDesTemps(horloge.Carte, horloge.TempsEnCours(echantillons), gestes.tempsDuVacillement);
                    pose = PoseDuCorps.Vaciller(gestes.vacillement, instant - debutDuVacillement, periode);
                }
            }
            else debutDuVacillement = -1;
            Habit.Poser(pose, corps);
        }
    }
}
