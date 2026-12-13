using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Ce que le coup du héros peut toucher, et dont le corps s'écarte pendant son dash. Chaque cible active est au
    // registre (`Toutes`) ; son corps est son collider, et son rayon au sol se lit sur lui. Une cible sans corps
    // n'a pas de rayon : elle n'est touchée qu'à son centre. Le registre tient aussi hors du jeu, dans l'éditeur :
    // les tests EditMode et les outils y voient les cibles posées.
    [ExecuteAlways]
    public class Cible : MonoBehaviour
    {
        static readonly List<Cible> toutes = new List<Cible>();

        public static IReadOnlyList<Cible> Toutes => toutes;

        public Collider Corps => GetComponent<Collider>();

        // Faux tant que le coup du héros ne peut pas la toucher : un ennemi tombé, par exemple.
        public virtual bool Touchable => true;

        // Le rayon du corps dans le plan du sol.
        public float Rayon
        {
            get
            {
                var corps = Corps;
                if (corps == null) return 0;
                var etendue = corps.bounds.extents;
                return Mathf.Max(etendue.x, etendue.z);
            }
        }

        // Le registre se vide quand le jeu démarre : sans rechargement du domaine, d'anciennes cibles y
        // resteraient.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Vider() => toutes.Clear();

        protected virtual void OnEnable()
        {
            if (!toutes.Contains(this)) toutes.Add(this);
        }

        protected virtual void OnDisable() => toutes.Remove(this);

        // Le coup du héros vient de toucher cette cible, pour `degats` points : ceux du coup, avec le bonus d'un geste
        // sur le temps s'il y en a un. `surLeTemps` est le jugement de la pression du coup ; nul quand aucun morceau
        // ne l'a jugé. `force` est celle de la ligne d'impact du coup ; `sens`, la direction au sol du héros vers la cible
        // à l'image du coup, de longueur 1 (nulle quand le coup ne vient pas du héros).
        public virtual void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps = null, ForceDuCoup force = ForceDuCoup.SansForce, Vector2 sens = default) { }

        // Le même coup, avec ce qu'il fait au corps de la cible (`coup` : sa force, son sens, la part du recul et l'arrêt sur
        // image de sa ligne). Une cible qui n'a ni recul ni arrêt (le mannequin, le boss) l'encaisse comme ci-dessus.
        public virtual void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps, CoupPorte coup) =>
            Encaisser(reglage, degats, surLeTemps, coup.force, coup.sens);
    }
}
