using System;
using System.Diagnostics;
using UnityEngine;

namespace Larsen
{
    // La relance de la salle, sur place : la scène ne se recharge pas, il n'y a donc aucun chargement à attendre. Elle
    // remet à leur état de départ la salle (en attente, sans ennemi ni zone, la porte fermée, le cercle de départ
    // visible), le héros (à sa place de départ, la vie pleine, libre, l'ultime vide) et le combo (zéro, donc la première
    // couche du morceau, au plafond de ce que le héros porte). Le morceau ne s'arrête pas : ses couches retombent au
    // début de mesure qui suit.
    //   - L'écran de mort l'appelle quand le joueur valide (`Relancer`) : ce que le héros porte est perdu, l'équipement se
    //     vide et une nouvelle tentative commence.
    //   - La porte franchie de la salle nettoyée l'appelle aussi (`PasserLaPorte`) : la salle repart de même, mais le héros
    //     garde ce qu'il porte.
    //   - Dans les deux cas, l'objet laissé sur le seuil disparaît.
    //   - La place de départ du héros est celle où la scène l'a posé, notée une fois.
    //   - `DureeDeLaDerniereRelance` dit, en secondes réelles, ce que la dernière a coûté ; -1 tant qu'aucune n'a eu
    //     lieu.
    public sealed class Relance : MonoBehaviour
    {
        public ControleDuHeros heros;
        public ControleDeLaSalle salle;
        public ComboDuHeros combo;
        [Tooltip("ce que le héros porte : la mort le vide, la porte le garde ; sans lui, rien ne se porte")]
        public EquipementDuHeros equipement;
        [Tooltip("le butin du seuil : ce qui y reste disparaît à la relance")]
        public ButinDuSeuil seuil;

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

        // Note la place de départ du héros, une seule fois, et fait de la relance la sortie de la salle.
        public void Brancher()
        {
            if (heros != null && !placeNotee)
            {
                place = heros.transform.position;
                regard = heros.transform.rotation;
                placeNotee = true;
            }
            if (salle != null) salle.Sortir = PasserLaPorte;
        }

        // Après une mort : remet la salle, le héros et le combo à leur état de départ, tout de suite, et vide ce que le
        // héros porte.
        public void Relancer() => Relancer(true);

        // La porte franchie : la salle repart de même, et le héros garde ce qu'il porte.
        public void PasserLaPorte() => Relancer(false);

        void Relancer(bool perdreLEquipement)
        {
            Brancher();
            var chrono = Stopwatch.StartNew();
            if (seuil != null) seuil.Retirer();
            if (perdreLEquipement && equipement != null) equipement.Vider();
            if (salle != null) salle.Remettre();
            if (heros != null && placeNotee) heros.Relever(place, regard);
            if (combo != null) combo.Remettre();
            Physics.SyncTransforms();
            chrono.Stop();
            DureeDeLaDerniereRelance = chrono.Elapsed.TotalSeconds;
            Relances++;
            EstRelancee?.Invoke();
        }
    }
}
