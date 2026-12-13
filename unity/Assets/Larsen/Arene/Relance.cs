using System;
using System.Diagnostics;
using UnityEngine;

namespace Larsen
{
    // La relance après une mort, sur place : la scène ne se recharge pas, il n'y a donc aucun chargement à attendre. L'écran
    // de mort l'appelle quand le joueur valide (`Relancer`). Elle remet à leur état de départ :
    //   - la run : elle est close, sa bourse et ce que le héros porte se vident, sauf l'objet choisi, que la run garde ; la
    //     suivante attend le cercle de la première salle, sur une graine neuve ;
    //   - ce que le héros porte : l'équipement se vide, l'objet laissé sur le seuil disparaît, puis l'objet gardé revient
    //     dans sa case ;
    //   - la salle : en attente, sans ennemi ni zone, les portes fermées, le cercle de départ visible ;
    //   - le héros : à sa place de départ, la vie pleine, libre, l'ultime vide ;
    //   - le boss, une fois la salle et le héros remis : son corps et ses zones retirés, le morceau des salles revenu s'il
    //     l'avait quitté (il repart `delaiDuDepart` plus loin, compris dans les cinq secondes), son cercle de nouveau
    //     visible dès la fin de la relance ;
    //   - le combo et l'intensité du combat : zéro, donc la première couche du morceau. Le morceau ne s'arrête pas : ses
    //     couches retombent au début de mesure qui suit.
    // La place de départ du héros est celle où la scène l'a posé, notée une fois. `DureeDeLaDerniereRelance` dit, en
    // secondes réelles, ce que la dernière a coûté ; -1 tant qu'aucune n'a eu lieu.
    public sealed class Relance : MonoBehaviour
    {
        public ControleDuHeros heros;
        public ControleDeLaSalle salle;
        public ComboDuHeros combo;
        [Tooltip("ce que le héros porte : la mort le vide ; sans lui, rien ne se porte")]
        public EquipementDuHeros equipement;
        [Tooltip("le butin du seuil : ce qui y reste disparaît à la relance")]
        public ButinDuSeuil seuil;
        [Tooltip("la run : la mort la clôt, et la suivante repart de la première salle")]
        public ControleDeLaRun run;
        [Tooltip("le boss : la relance le retire et revient au morceau des salles ; son cercle se revoit")]
        public ControleDuBoss boss;

        // La salle vient d'être relancée.
        public event Action EstRelancee;

        Vector3 place;
        Quaternion regard;
        bool placeNotee;

        public int Relances { get; private set; }
        public double DureeDeLaDerniereRelance { get; private set; } = -1;
        // La place de départ du héros ; celle de la scène tant qu'elle n'est pas notée.
        public Vector3 PlaceDeDepart => placeNotee || heros == null ? place : heros.transform.position;

        void Awake() => Brancher();

        // Note la place de départ du héros, une seule fois.
        public void Brancher()
        {
            if (heros == null || placeNotee) return;
            place = heros.transform.position;
            regard = heros.transform.rotation;
            placeNotee = true;
        }

        // Après une mort : clôt la run, vide ce que le héros porte, remet la salle, le héros et le combo à leur état de
        // départ, puis lui rend l'objet gardé, tout de suite.
        public void Relancer()
        {
            Brancher();
            var chrono = Stopwatch.StartNew();
            if (run != null) run.Abandonner();
            if (seuil != null) seuil.Retirer();
            if (equipement != null) equipement.Vider();
            if (salle != null) salle.Remettre();
            if (heros != null && placeNotee) heros.Relever(place, regard);
            // Le boss se remet une fois la salle en attente et le héros debout : son cercle se montre selon la règle dès la
            // fin de la relance, sans attendre une image. Avant le combo, pour que le combo reparte du morceau du lieu.
            if (boss != null) boss.Remettre();
            if (combo != null) combo.Remettre();
            if (equipement != null && run != null && run.EtatDuJoueurLu != null) equipement.PorterLesGardes(run.EtatDuJoueurLu);
            Physics.SyncTransforms();
            chrono.Stop();
            DureeDeLaDerniereRelance = chrono.Elapsed.TotalSeconds;
            Relances++;
            EstRelancee?.Invoke();
        }

        // Rejoue la première salle, comme le banc de réglage le demande : la relance sur place, puis la première salle ouverte
        // sans passer par le cercle, sur le temps qui suit le dernier lu. La run reliée repart avec elle, comme au cercle ;
        // sans run, la salle s'ouvre sur son fichier. Aucune donnée n'est relue : les chiffres changés restent. Faux si la
        // salle ne s'ouvre pas (la run ne peut pas partir) : elle reste en attente, son cercle visible.
        public bool Rejouer()
        {
            Relancer();
            if (salle == null) return false;
            if (run != null)
            {
                if (run.PartirSansLeCercle()) return true;
                UnityEngine.Debug.LogWarning("RELANCE : la run ne repart pas sans le cercle ; la salle attend le cercle");
                return false;
            }
            salle.LireLeTemps();
            salle.Lancer();
            return salle.Refus == null;
        }
    }
}
