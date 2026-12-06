using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La borne des lieux : dressée devant le cercle, elle mène au lieu suivant du fichier de run, et le bouton d'équipement y
    // change de lieu.
    //   - Elle se dresse tant que le joueur peut changer de lieu (`ControleDeLaRun.PeutChangerDeLieu` : le fichier a au moins
    //     deux lieux, la run n'est pas partie, aucun boss n'est engagé, vaincu compris jusqu'à sa remise), avec ou sans
    //     victoire. Elle se retire à l'image où la run part, ou où le boss s'engage, et revient à la relance.
    //   - Sa place : `distanceDeLaBorne` devant la place de départ du héros, vers les portes, et `decalageDeLaBorne` à droite
    //     pour qui regarde les portes, au sol du cercle de départ. C'est une forme simple, sans collision ni ombre portée :
    //     un fût de `largeurDeLaBorne` de côté et `hauteurDeLaBorne` de haut, coiffé d'une tête de `largeurDeLaTete` de côté
    //     et `hauteurDeLaTete` de haut, dans deux couleurs froides, jamais celle du danger.
    //   - Le héros à plat à `rayonDuButin` au plus (le rayon du seuil) l'a à portée. Le bouton d'équipement pressé à cette
    //     image passe au lieu suivant, par la run (`ChangerDeLieu`), qui l'enregistre tout de suite ; sa note sonne aussitôt.
    //     Hors de portée, entrées coupées, combat suspendu ou héros tombé, le bouton ne fait rien. Il n'est ni un geste, ni
    //     jugé sur le temps : il ne nourrit ni le combo ni l'ultime.
    // Les distances, les tailles, les couleurs et la note viennent de `reglages` ; le rayon, des réglages du butin du seuil ;
    // le sol et le côté des portes, de la salle.
    public sealed class BorneDesLieux : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        // La moitié : la mi-hauteur d'une forme.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ReglagesDeLaRun reglages;
        public ControleDeLaRun run;
        public ControleDuHeros heros;
        [Tooltip("le butin du seuil : ses réglages donnent le rayon où la borne est à portée")]
        public ButinDuSeuil seuil;
        [Tooltip("la salle : ses portes disent de quel côté la borne se pose, son départ la hauteur du sol")]
        public ControleDeLaSalle salle;
        [Tooltip("le boss : engagé, la borne se retire")]
        public ControleDuBoss boss;
        [Tooltip("le morceau : sa fréquence est celle de la note")]
        public HorlogeDuMorceau horloge;
        [Tooltip("la matière de la borne, teinte par forme : froide, jamais celle du danger")]
        public Material matiere;

        GameObject fut;
        GameObject tete;
        MaterialPropertyBlock teinte;
        AudioSource voix;
        AudioClip note;

        // Vrai tant que la borne est dressée.
        public bool Dressee { get; private set; }
        // Le point du sol où elle se tient ; celui de sa dernière pose.
        public Vector3 Position { get; private set; }
        // Les changements de lieu faits par le bouton depuis le début.
        public int Changements { get; private set; }
        // Les notes jouées depuis le début.
        public int NotesJouees { get; private set; }
        // Le fût et la tête ; nuls tant que la borne n'a pas été montrée.
        public GameObject Fut => fut;
        public GameObject Tete => tete;

        bool Pret => reglages != null && run != null && heros != null && seuil != null && seuil.reglages != null && salle != null;

        // La borne doit se dresser : le joueur peut changer de lieu.
        public bool DoitSeDresser => Pret && run.PeutChangerDeLieu;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("BORNE : il manque les réglages de la run, la run, le héros, le seuil et ses réglages, ou la salle sur " + name);
            enabled = false;
        }

        void OnDestroy()
        {
            if (fut != null) Detruire(fut);
            if (tete != null) Detruire(tete);
            if (note != null) Detruire(note);
        }

        void Update() => Actualiser();

        // Une image de la borne : elle se dresse ou se retire selon l'état, puis le bouton d'équipement pressé à cette image,
        // à portée, change de lieu.
        public void Actualiser()
        {
            if (!Pret) return;
            Suivre();
            if (!Dressee || heros.EntreesCoupees || heros.CombatSuspendu || heros.Tombe) return;
            if (!heros.Entrees.Equiper.WasPressedThisFrame()) return;
            Changer();
        }

        // Le seul geste de la borne, pour le contrôle de la manette : changer de lieu, par l'action que `Actualiser` lit.
        // Aucun sans héros.
        public GesteDuJoueur[] Gestes => heros != null
            ? new[] { new GesteDuJoueur("changer de lieu", heros.Entrees.Equiper) }
            : new GesteDuJoueur[0];

        // Dresse la borne quand elle doit l'être, la retire sinon.
        void Suivre()
        {
            bool voulue = DoitSeDresser;
            if (voulue && !Dressee) Dresser();
            else if (!voulue && Dressee) Retirer();
        }

        void Dresser()
        {
            Dressee = true;
            var depart = run.PlaceDeDepart;
            var portes = MarchandDeLaHalte.MilieuDesPortes(salle, depart);
            Position = Place(reglages, depart, portes, MarchandDeLaHalte.SolDe(salle));
            var versLesPortes = MarchandDeLaHalte.VersLesPortes(depart, portes);
            var regard = Quaternion.LookRotation(versLesPortes, Vector3.up);
            Montrer(ref fut, "Fût de la borne", new Vector3(reglages.largeurDeLaBorne, reglages.hauteurDeLaBorne, reglages.largeurDeLaBorne),
                Position + Vector3.up * (reglages.hauteurDeLaBorne * MOITIE), regard, reglages.couleurDeLaBorne);
            Montrer(ref tete, "Tête de la borne", new Vector3(reglages.largeurDeLaTete, reglages.hauteurDeLaTete, reglages.largeurDeLaTete),
                Position + Vector3.up * (reglages.hauteurDeLaBorne + reglages.hauteurDeLaTete * MOITIE), regard, reglages.couleurDeLaTete);
        }

        // Le point du sol de la borne : `distanceDeLaBorne` devant `depart`, vers `portes`, et `decalageDeLaBorne` à droite pour
        // qui regarde les portes, à la hauteur `sol`. Une fonction pure : la scène et les tests de place la partagent.
        public static Vector3 Place(ReglagesDeLaRun reglages, Vector3 depart, Vector3 portes, float sol)
        {
            var versLesPortes = MarchandDeLaHalte.VersLesPortes(depart, portes);
            var aDroite = Vector3.Cross(Vector3.up, versLesPortes);
            var place = depart + versLesPortes * reglages.distanceDeLaBorne + aDroite * reglages.decalageDeLaBorne;
            place.y = sol;
            return place;
        }

        // Retire la borne : ses formes se cachent.
        public void Retirer()
        {
            Dressee = false;
            if (fut != null) fut.SetActive(false);
            if (tete != null) tete.SetActive(false);
        }

        // Vrai si le héros, à plat, est à `rayonDuButin` au plus de la borne dressée.
        public bool APortee()
        {
            if (!Pret || !Dressee) return false;
            var ecart = heros.transform.position - Position;
            ecart.y = 0;
            return ecart.magnitude <= seuil.reglages.rayonDuButin;
        }

        // Passe au lieu suivant par la run, et fait sonner la note. Vrai si le lieu a changé ; faux hors de portée, ou si la
        // run refuse : rien ne change alors, ni note.
        public bool Changer()
        {
            if (!APortee() || !run.ChangerDeLieu()) return false;
            Changements++;
            Sonner();
            return true;
        }

        // Montre la forme `forme`, fabriquée une seule fois : un cube aux mesures `taille`, sans collision ni ombre portée, de la
        // matière de la borne, teint de `couleur`.
        void Montrer(ref GameObject forme, string nom, Vector3 taille, Vector3 centre, Quaternion regard, Color couleur)
        {
            if (forme == null)
            {
                forme = GameObject.CreatePrimitive(PrimitiveType.Cube);
                forme.name = nom;
                var collision = forme.GetComponent<Collider>();
                if (collision != null)
                {
                    collision.enabled = false;
                    Detruire(collision);
                }
                forme.transform.SetParent(transform, true);
                var rendu = forme.GetComponent<MeshRenderer>();
                if (matiere != null) rendu.sharedMaterial = matiere;
                rendu.shadowCastingMode = ShadowCastingMode.Off;
            }
            forme.transform.localScale = taille;
            forme.transform.rotation = regard;
            forme.transform.position = centre;
            forme.SetActive(true);
            if (teinte == null) teinte = new MaterialPropertyBlock();
            teinte.SetColor(COULEUR, couleur);
            forme.GetComponent<MeshRenderer>().SetPropertyBlock(teinte);
        }

        // La couleur que porte `forme`, lue sur son rendu ; transparente sans forme.
        public static Color CouleurDe(GameObject forme)
        {
            if (forme == null) return Color.clear;
            var lue = new MaterialPropertyBlock();
            forme.GetComponent<MeshRenderer>().GetPropertyBlock(lue);
            return lue.GetColor(COULEUR);
        }

        // La note du changement de lieu, fabriquée une fois à la fréquence de la sortie audio. Sans morceau qui joue, ou hors
        // du jeu lancé, elle se compte sans s'entendre.
        void Sonner()
        {
            NotesJouees++;
            if (!Application.isPlaying || horloge == null || horloge.Horloge == null || !(reglages.dureeDeLaNoteDeLaBorne > 0)) return;
            if (note == null)
            {
                int sortie = horloge.Horloge.Frequence;
                var donnees = SonDeReussite.Fabriquer(new RecetteDuSonDeReussite
                {
                    Frequence = reglages.frequenceDeLaNoteDeLaBorne,
                    RapportDuPartiel = reglages.rapportDuPartielDeLaBorne,
                    Duree = reglages.dureeDeLaNoteDeLaBorne,
                    Volume = reglages.volumeDeLaNoteDeLaBorne,
                }, sortie);
                note = AudioClip.Create("Note de la borne", donnees.Length, 1, sortie, false);
                note.SetData(donnees, 0);
            }
            if (voix == null)
            {
                voix = GetComponent<AudioSource>();
                if (voix == null) voix = gameObject.AddComponent<AudioSource>();
                voix.playOnAwake = false;
            }
            voix.PlayOneShot(note);
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
