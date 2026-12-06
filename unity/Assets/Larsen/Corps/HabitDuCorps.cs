using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // L'habit d'un corps : ce qui se voit de lui, et ce que ses gestes font bouger. Le corps qui touche (le
    // CharacterController de la racine, ses portées, ses zones) ne bouge jamais : seuls les enfants de l'habit changent de
    // place, dans le repère de la racine.
    //   - L'habit se trouve par son nom : le modèle du Studio (`HabilleurStudio.NOM_MODELE`) s'il est là, sinon les enfants
    //     de la racine dont le nom commence par « Silhouette ». Il se relit quand le modèle apparaît, change ou part : ce
    //     qu'il quitte retrouve sa place de repos.
    //   - Chaque partie garde sa place de repos ; la pose se compose autour des pieds du corps (le bas du
    //     CharacterController) : la place de la partie est écrasée, penchée, tournée et déplacée, sa rotation suit, et son
    //     échelle prend l'écrasement le long de ses propres axes.
    //   - Toute pose passe par la borne des réglages : l'enveloppe de l'habit ne déborde jamais de son corps de plus que
    //     `debordMaximal`.
    //   - Le héros a sa capsule sur la racine même, qui porte le CharacterController : au premier passage, une copie de la
    //     capsule devient l'enfant « Silhouette du héros », les enfants visibles de la racine (la visière) passent sous
    //     elle, hors l'éclat d'impact, et le rendu de la racine s'éteint. Quand le modèle du Studio est là, cette
    //     silhouette se cache. La hiérarchie des ennemis et du boss ne change pas.
    public sealed class HabitDuCorps
    {
        public const string PREFIXE_SILHOUETTE = "Silhouette";
        public const string SILHOUETTE_DU_HEROS = "Silhouette du héros";

        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;
        static readonly Vector3[] AXES = { Vector3.right, Vector3.up, Vector3.forward };

        struct Partie
        {
            public Transform transform;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 taille;
        }

        readonly Transform racine;
        readonly CharacterController corps;
        readonly bool estLeHeros;
        readonly Renderer eclat;
        readonly List<Partie> parties = new List<Partie>();
        Transform modele;
        bool lu;

        // L'habit d'un ennemi ou du boss : ses formes simples, ou son modèle.
        public HabitDuCorps(Transform racine, CharacterController corps) : this(racine, corps, false, null) { }

        HabitDuCorps(Transform racine, CharacterController corps, bool estLeHeros, Renderer eclat)
        {
            this.racine = racine;
            this.corps = corps;
            this.estLeHeros = estLeHeros;
            this.eclat = eclat;
        }

        // L'habit du héros : sa capsule, faite enfant au premier passage, ou son modèle ; l'éclat d'impact n'en est pas.
        public static HabitDuCorps DuHeros(Transform racine, CharacterController corps, Renderer eclat) => new HabitDuCorps(racine, corps, true, eclat);

        public float Hauteur => corps != null ? corps.height : 0;
        public float Rayon => corps != null ? corps.radius : 0;
        // Les pieds du corps, dans le repère de la racine.
        public Vector3 Pieds => corps != null ? corps.center - Vector3.up * (corps.height * MOITIE) : Vector3.zero;
        // La pose posée en dernier, bornée.
        public PoseDuCorps Pose { get; private set; }
        // Ce que la pose déborde du corps : jamais plus que le débord maximal des réglages.
        public float Debord => PoseDuCorps.Debord(Pose, Hauteur, Rayon);
        // Le modèle du Studio porte l'habit.
        public bool AUnModele => modele != null;

        // Les parties de l'habit, telles que la dernière lecture les a trouvées.
        public List<Transform> Parties()
        {
            Relire();
            var liste = new List<Transform>();
            foreach (var partie in parties)
                if (partie.transform != null) liste.Add(partie.transform);
            return liste;
        }

        // Pose l'habit dans `pose`, bornée par `reglages` ; sans réglages, l'habit reste au repos.
        public void Poser(PoseDuCorps pose, ReglagesDesCorps reglages)
        {
            Relire();
            Pose = reglages != null ? reglages.Borner(pose, Hauteur, Rayon) : PoseDuCorps.Repos;
            var pieds = Pieds;
            var echelle = Pose.Echelle;
            var tournure = Pose.Tournure;
            foreach (var partie in parties)
            {
                if (partie.transform == null) continue;
                partie.transform.localPosition = pieds + Pose.Appliquer(partie.position - pieds);
                partie.transform.localRotation = tournure * partie.rotation;
                partie.transform.localScale = Vector3.Scale(partie.taille, Allongement(partie.rotation, echelle));
            }
        }

        // L'habit retrouve sa place de repos.
        public void Remettre()
        {
            Pose = PoseDuCorps.Repos;
            foreach (var partie in parties)
            {
                if (partie.transform == null) continue;
                partie.transform.localPosition = partie.position;
                partie.transform.localRotation = partie.rotation;
                partie.transform.localScale = partie.taille;
            }
        }

        // Ce que l'écrasement `echelle`, posé dans le repère du corps, fait à chacun des axes d'une partie tournée de
        // `rotation` : exact pour une partie alignée sur le corps.
        static Vector3 Allongement(Quaternion rotation, Vector3 echelle)
        {
            var allongement = Vector3.one;
            for (int i = 0; i < AXES.Length; i++)
                allongement[i] = Vector3.Scale(echelle, rotation * AXES[i]).magnitude;
            return allongement;
        }

        // Retrouve l'habit si le modèle a changé depuis la dernière lecture, ou au premier passage.
        void Relire()
        {
            if (racine == null) return;
            var actuel = racine.Find(HabilleurStudio.NOM_MODELE);
            if (lu && ReferenceEquals(actuel, modele)) return;
            Remettre();
            lu = true;
            modele = actuel;
            parties.Clear();
            if (estLeHeros) HabillerLeHeros();
            if (modele != null)
            {
                Noter(modele);
                return;
            }
            for (int i = 0; i < racine.childCount; i++)
            {
                var enfant = racine.GetChild(i);
                if (enfant.name.StartsWith(PREFIXE_SILHOUETTE)) Noter(enfant);
            }
        }

        void Noter(Transform partie) => parties.Add(new Partie
        {
            transform = partie,
            position = partie.localPosition,
            rotation = partie.localRotation,
            taille = partie.localScale,
        });

        // La capsule du héros devient un enfant, une seule fois ; elle se cache sous le modèle du Studio.
        void HabillerLeHeros()
        {
            var silhouette = racine.Find(SILHOUETTE_DU_HEROS);
            if (silhouette == null) silhouette = CopierLaCapsule();
            if (silhouette != null) silhouette.gameObject.SetActive(modele == null);
        }

        Transform CopierLaCapsule()
        {
            var rendu = racine.GetComponent<MeshRenderer>();
            var filtre = racine.GetComponent<MeshFilter>();
            if (rendu == null || filtre == null || rendu == eclat) return null;
            var objet = new GameObject(SILHOUETTE_DU_HEROS, typeof(MeshFilter), typeof(MeshRenderer));
            var silhouette = objet.transform;
            silhouette.SetParent(racine, false);
            objet.GetComponent<MeshFilter>().sharedMesh = filtre.sharedMesh;
            var copie = objet.GetComponent<MeshRenderer>();
            copie.sharedMaterials = rendu.sharedMaterials;
            copie.shadowCastingMode = rendu.shadowCastingMode;
            copie.receiveShadows = rendu.receiveShadows;

            var visibles = new List<Transform>();
            for (int i = 0; i < racine.childCount; i++)
            {
                var enfant = racine.GetChild(i);
                if (enfant == silhouette || enfant.name == HabilleurStudio.NOM_MODELE || enfant.name.StartsWith(PREFIXE_SILHOUETTE)) continue;
                if (eclat != null && eclat.transform.IsChildOf(enfant)) continue;
                if (enfant.GetComponentInChildren<Renderer>(true) != null) visibles.Add(enfant);
            }
            // La silhouette est posée au repère même de la racine : un enfant qui passe sous elle garde sa place.
            foreach (var enfant in visibles) enfant.SetParent(silhouette, false);
            rendu.enabled = false;
            return silhouette;
        }
    }
}
