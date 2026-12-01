using System;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le butin du seuil : l'objet qui attend le héros devant la porte de la salle nettoyée, et le bouton qui l'équipe.
    //   - À l'image où la salle est nettoyée, un objet est tiré (`EquipementDuHeros.Tirer`), la graine étant le nombre
    //     d'échantillons joués à cet instant sur l'horloge audio, et posé sur le seuil : au sol, `distanceDuSeuil` devant
    //     la porte, dans la salle (l'axe z de la porte va vers l'extérieur). Quand rien ne convient au tirage, rien n'est
    //     posé. L'objet est une forme simple, de `tailleDeLObjet` de côté, son centre à `hauteurDeLObjet` du sol, teinte de
    //     la couleur de sa rareté ; la salle le repère au bord de l'écran tant qu'il est posé.
    //   - À chaque image, le héros à `rayonDuButin` du seuil, à plat, qui presse le bouton d'équipement à cette image
    //     échange ce qui est au sol avec ce que porte son emplacement : l'ancien prend sa place au sol, et rien s'il était
    //     vide. Le même bouton échange de nouveau, tant que l'objet est là. Hors de portée, entrées coupées (un écran a la
    //     main) ou combat suspendu (la pause, le héros tombé), le bouton ne fait rien. Il n'est ni un geste, ni jugé sur le
    //     temps : il ne nourrit ni le combo ni l'ultime.
    //   - L'échange fait sonner tout de suite la note de la rareté de l'objet équipé, ou de celui reposé au sol quand on
    //     reprend rien ; le morceau fait entendre ce que l'équipement ouvre (`ComboDuHeros`).
    //   - `Retirer` enlève ce qui reste sur le seuil : la relance s'en sert, que la porte soit franchie ou le héros tombé.
    // Les chiffres et les couleurs viennent de `reglages` ; la porte, le sol et le moment du nettoyage, de `salle`.
    public sealed class ButinDuSeuil : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public ReglagesDuButin reglages;
        public EquipementDuHeros equipement;
        public ControleDeLaSalle salle;
        public ControleDuHeros heros;
        [Tooltip("le morceau : ses échantillons joués donnent la graine du tirage, sa fréquence celle de la note")]
        public HorlogeDuMorceau horloge;
        [Tooltip("la matière de l'objet posé, teinte par la couleur de sa rareté : froide, jamais celle du danger")]
        public Material matiere;

        ControleDeLaSalle salleBranchee;
        GameObject forme;
        MeshRenderer rendu;
        MaterialPropertyBlock teinte;
        AudioSource voix;
        readonly AudioClip[] notes = new AudioClip[Enum.GetValues(typeof(Rarete)).Length];

        // Vrai tant qu'une place est posée sur le seuil, qu'elle porte un objet ou rien.
        public bool Pose { get; private set; }
        // L'emplacement de la place posée ; nul sans place.
        public string Emplacement { get; private set; }
        // L'objet au sol ; nul sans place, ou quand le héros y a laissé rien.
        public Objet AuSol { get; private set; }
        // Le point du sol où la place est posée.
        public Vector3 Seuil { get; private set; }
        // La forme posée au sol ; nulle tant qu'aucun objet n'a été posé.
        public GameObject Forme => forme;
        public bool FormeVisible => forme != null && forme.activeSelf;
        public int Echanges { get; private set; }
        public int NotesJouees { get; private set; }
        // La rareté de la dernière note jouée.
        public Rarete DerniereNote { get; private set; }

        bool Pret => reglages != null && equipement != null && salle != null && heros != null;

        void Awake()
        {
            if (!Pret)
            {
                Debug.LogError("BUTIN : il manque les réglages, l'équipement, la salle ou le héros sur " + name);
                enabled = false;
            }
        }

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void OnDestroy()
        {
            Debrancher();
            if (forme != null) Detruire(forme);
            foreach (var note in notes)
                if (note != null) Detruire(note);
        }

        void Update() => Actualiser();

        // S'abonne au nettoyage de la salle, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            Debrancher();
            if (salle == null) return;
            salleBranchee = salle;
            salleBranchee.EstNettoyee += Poser;
        }

        void Debrancher()
        {
            if (salleBranchee == null) return;
            salleBranchee.EstNettoyee -= Poser;
            salleBranchee = null;
        }

        // Vrai si le héros est à portée du seuil, à plat ; sans place posée, jamais.
        public bool HerosAPortee()
        {
            if (!Pose || heros == null) return false;
            var ecart = heros.transform.position - Seuil;
            ecart.y = 0;
            return ecart.magnitude <= reglages.rayonDuButin;
        }

        // Le point du seuil : `distanceDuSeuil` devant la porte, du côté de la salle, au sol du cercle de départ.
        public Vector3 PointDuSeuil()
        {
            var porte = salle.porte.transform;
            var devant = porte.forward;
            devant.y = 0;
            var point = porte.position - devant.normalized * reglages.distanceDuSeuil;
            point.y = salle.depart != null ? salle.depart.position.y : salle.transform.position.y;
            return point;
        }

        // La salle vient d'être nettoyée : un objet est tiré sur les échantillons joués et posé sur le seuil. Une place déjà
        // posée est retirée d'abord ; rien ne se pose sans porte, sans morceau, ou quand le tirage ne rend rien.
        public void Poser()
        {
            if (!Pret || salle.porte == null) return;
            Retirer();
            if (horloge == null || !horloge.Commence) return;
            var objet = equipement.Tirer((ulong)horloge.EchantillonsJoues);
            if (objet == null) return;
            Pose = true;
            Emplacement = objet.Emplacement;
            AuSol = objet;
            Seuil = PointDuSeuil();
            Montrer();
        }

        // Enlève ce qui reste sur le seuil : la forme se cache et la salle ne la repère plus.
        public void Retirer()
        {
            Pose = false;
            Emplacement = null;
            AuSol = null;
            if (forme == null) return;
            forme.SetActive(false);
            if (salle != null) salle.NePlusReperer(forme.transform);
        }

        // Une image du seuil : le bouton d'équipement pressé à cette image, à portée, échange ce qui est au sol.
        public void Actualiser()
        {
            if (!Pret || !Pose || heros.EntreesCoupees || heros.CombatSuspendu) return;
            if (!heros.Entrees.Equiper.WasPressedThisFrame()) return;
            Equiper();
        }

        // Échange ce qui est au sol avec ce que porte son emplacement, si le héros est à portée. Vrai si l'échange a lieu.
        public bool Equiper()
        {
            if (!Pret || !Pose || !HerosAPortee()) return false;
            var pose = AuSol;
            var ancien = equipement.Echanger(Emplacement, pose);
            AuSol = ancien;
            Echanges++;
            var sonne = pose ?? ancien;
            if (sonne != null) Sonner(sonne.Rarete);
            Montrer();
            return true;
        }

        // Montre la forme de l'objet au sol, teinte de sa rareté, et la fait repérer ; la cache quand le sol porte rien.
        void Montrer()
        {
            if (AuSol == null)
            {
                if (forme != null)
                {
                    forme.SetActive(false);
                    salle.NePlusReperer(forme.transform);
                }
                return;
            }
            Fabriquer();
            forme.transform.position = Seuil + Vector3.up * reglages.hauteurDeLObjet;
            forme.SetActive(true);
            if (teinte == null) teinte = new MaterialPropertyBlock();
            teinte.SetColor(COULEUR, CouleurDe(AuSol.Rarete));
            rendu.SetPropertyBlock(teinte);
            salle.Reperer(forme.transform);
        }

        // La couleur d'une rareté ; transparente si les réglages ne la donnent pas.
        public Color CouleurDe(Rarete rarete)
        {
            var couleurs = reglages.couleursDesRaretes;
            return couleurs != null && (int)rarete < couleurs.Length ? couleurs[(int)rarete] : Color.clear;
        }

        // Fabrique la forme une seule fois : un cube, sans collision ni ombre portée.
        void Fabriquer()
        {
            if (forme != null) return;
            forme = GameObject.CreatePrimitive(PrimitiveType.Cube);
            forme.name = "Objet du seuil";
            var collision = forme.GetComponent<Collider>();
            if (collision != null)
            {
                collision.enabled = false;
                Detruire(collision);
            }
            forme.transform.SetParent(transform, true);
            forme.transform.localScale = Vector3.one * reglages.tailleDeLObjet;
            rendu = forme.GetComponent<MeshRenderer>();
            if (matiere != null) rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
        }

        // La note d'une rareté, fabriquée une fois à la fréquence de la sortie audio. Sans morceau qui joue, ou hors du jeu
        // lancé, elle se compte sans s'entendre.
        void Sonner(Rarete rarete)
        {
            NotesJouees++;
            DerniereNote = rarete;
            if (!Application.isPlaying || horloge == null || horloge.Horloge == null || !(reglages.dureeDeLaNote > 0)) return;
            var frequences = reglages.frequencesDesRaretes;
            if (frequences == null || (int)rarete >= frequences.Length) return;
            int i = (int)rarete;
            if (notes[i] == null)
            {
                int sortie = horloge.Horloge.Frequence;
                var donnees = SonDeReussite.Fabriquer(new RecetteDuSonDeReussite
                {
                    Frequence = frequences[i],
                    RapportDuPartiel = reglages.rapportDuPartielDeLaNote,
                    Duree = reglages.dureeDeLaNote,
                    Volume = reglages.volumeDeLaNote,
                }, sortie);
                notes[i] = AudioClip.Create("Note " + Butin.Nom(rarete), donnees.Length, 1, sortie, false);
                notes[i].SetData(donnees, 0);
            }
            if (voix == null)
            {
                voix = GetComponent<AudioSource>();
                if (voix == null) voix = gameObject.AddComponent<AudioSource>();
                voix.playOnAwake = false;
            }
            voix.PlayOneShot(notes[i]);
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
