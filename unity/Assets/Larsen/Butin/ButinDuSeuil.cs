using System;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le butin du seuil : l'objet qui attend le héros devant les portes de la salle nettoyée, et le bouton qui l'équipe.
    //   - À l'image où la salle est nettoyée, la run lui donne l'objet que la porte prise promettait (`Poser`), et il le
    //     pose sur le seuil : au sol, `distanceDuSeuil` devant les portes (au milieu des deux quand la salle en a deux),
    //     dans la salle (l'axe z de la porte va vers l'extérieur). Sans objet donné, rien n'est posé. L'objet est une
    //     forme simple, de `tailleDeLObjet` de côté, son centre à `hauteurDeLObjet` du sol, teinte de la couleur de sa
    //     rareté ; la salle le repère au bord de l'écran tant qu'il est posé. Il est posé, repéré et équipable dès cette
    //     image, mais sa forme sort de la neige : elle part entièrement sous le sol, son sommet au niveau du seuil, et monte
    //     en ligne droite jusqu'à son centre pendant `TempsDApparitionDeLaRecompense` temps de l'horloge audio, ralentie ou
    //     non (`Avancer`, à chaque image). Sans morceau qui joue, sans réglages de la salle, ou avec 0 temps, elle se montre
    //     sortie tout de suite. Un objet rendu au sol par un échange suit la même sortie, sans la recommencer.
    //   - À chaque image, le héros à `rayonDuButin` du seuil, à plat, qui presse le bouton d'équipement à cette image
    //     échange ce qui est au sol avec ce que porte son emplacement : l'ancien prend sa place au sol, et rien s'il était
    //     vide. Le même bouton échange de nouveau, tant que l'objet est là. Hors de portée, entrées coupées (un écran a la
    //     main) ou combat suspendu (la pause, le héros tombé), le bouton ne fait rien. Il n'est ni un geste, ni jugé sur le
    //     temps : il ne nourrit ni le combo ni l'ultime.
    //   - L'échange fait sonner tout de suite la note de la rareté de l'objet équipé, ou de celui reposé au sol quand on
    //     reprend rien ; le morceau fait entendre ce que l'équipement ouvre (`ComboDuHeros`).
    //   - `Retirer` enlève ce qui reste sur le seuil : la run s'en sert quand une porte est franchie, la relance quand le
    //     héros est tombé.
    // Les chiffres et les couleurs viennent de `reglages` ; les portes et le sol, de `salle`.
    public sealed class ButinDuSeuil : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");
        // La moitié : le milieu de deux portes.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ReglagesDuButin reglages;
        public EquipementDuHeros equipement;
        public ControleDeLaSalle salle;
        public ControleDuHeros heros;
        [Tooltip("le morceau : sa fréquence est celle de la note")]
        public HorlogeDuMorceau horloge;
        [Tooltip("la matière de l'objet posé, teinte par la couleur de sa rareté : froide, jamais celle du danger")]
        public Material matiere;

        GameObject forme;
        // L'instant audio de la pose et la durée de la sortie ; une durée nulle veut dire que rien ne sort.
        double instantDeLaPose;
        double dureeDeLaSortie;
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
        // La part de la sortie de la neige faite, de 0 (sous le sol) à 1 (sortie) ; 1 quand rien ne sort.
        public float PartDeLaSortie { get; private set; } = 1;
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

        void OnDestroy()
        {
            if (forme != null) Detruire(forme);
            foreach (var note in notes)
                if (note != null) Detruire(note);
        }

        void Update() => Actualiser();

        // Vrai si le héros est à portée du seuil, à plat ; sans place posée, jamais.
        public bool HerosAPortee()
        {
            if (!Pose || heros == null) return false;
            var ecart = heros.transform.position - Seuil;
            ecart.y = 0;
            return ecart.magnitude <= reglages.rayonDuButin;
        }

        // Le point du seuil : `distanceDuSeuil` devant la porte, ou devant le milieu des deux portes quand la salle en a
        // deux, du côté de la salle, au sol du cercle de départ.
        public Vector3 PointDuSeuil()
        {
            var porte = salle.porte.transform;
            var devant = porte.forward;
            devant.y = 0;
            var milieu = salle.secondePorte != null ? (porte.position + salle.secondePorte.transform.position) * MOITIE : porte.position;
            var point = milieu - devant.normalized * reglages.distanceDuSeuil;
            point.y = salle.depart != null ? salle.depart.position.y : salle.transform.position.y;
            return point;
        }

        // La salle vient d'être nettoyée : `objet` est posé sur le seuil. Une place déjà posée est retirée d'abord ; rien
        // ne se pose sans porte, ou sans objet.
        public void Poser(Objet objet)
        {
            if (!Pret || salle.porte == null) return;
            Retirer();
            if (objet == null) return;
            Pose = true;
            Emplacement = objet.Emplacement;
            AuSol = objet;
            Seuil = PointDuSeuil();
            DemarrerLaSortie();
            Montrer();
        }

        // Note l'instant audio de la pose et la durée des `TempsDApparitionDeLaRecompense` temps qui suivent, sur la carte
        // du morceau. Sans morceau qui joue, sans réglages de la salle, ou sans temps, la durée est nulle : la forme se
        // montre sortie tout de suite.
        void DemarrerLaSortie()
        {
            dureeDeLaSortie = 0;
            PartDeLaSortie = 1;
            if (horloge == null || !horloge.Commence || salle.reglages == null) return;
            int temps = salle.reglages.TempsDApparitionDeLaRecompense;
            if (temps <= 0) return;
            double duree = Porte.DureeDesTemps(horloge, temps);
            if (!(duree > 0)) return;
            instantDeLaPose = horloge.Horloge.Instant(horloge.EchantillonsJoues);
            dureeDeLaSortie = duree;
            PartDeLaSortie = 0;
        }

        // Relit la part de la sortie sur l'horloge audio, jamais sur les images. Sortie finie, ou horloge à l'arrêt, la
        // forme est sortie ; une part déjà faite ne recule pas.
        void LirePartDeLaSortie()
        {
            if (!(dureeDeLaSortie > 0)) return;
            if (horloge == null || !horloge.Commence)
            {
                PartDeLaSortie = 1;
                return;
            }
            double instant = horloge.Horloge.Instant(horloge.EchantillonsJoues);
            PartDeLaSortie = Mathf.Max(PartDeLaSortie, Mathf.Clamp01((float)((instant - instantDeLaPose) / dureeDeLaSortie)));
        }

        // Place la forme sur sa droite de sortie : du centre de départ, entièrement sous le sol, son sommet au niveau du
        // seuil, au centre habituel, selon la part de la sortie.
        void PlacerLaForme()
        {
            var depart = Seuil - Vector3.up * (reglages.tailleDeLObjet * MOITIE);
            var arrivee = Seuil + Vector3.up * reglages.hauteurDeLObjet;
            forme.transform.position = Vector3.Lerp(depart, arrivee, PartDeLaSortie);
        }

        // Fait avancer la sortie jusqu'à l'instant de l'horloge audio, à chaque image ; appelée deux fois à la même image,
        // elle donne le même résultat. Sans objet montré, rien ne se passe.
        public void Avancer()
        {
            if (!Pret || !Pose || !FormeVisible) return;
            LirePartDeLaSortie();
            PlacerLaForme();
        }

        // Enlève ce qui reste sur le seuil : la forme se cache et la salle ne la repère plus.
        public void Retirer()
        {
            Pose = false;
            Emplacement = null;
            AuSol = null;
            dureeDeLaSortie = 0;
            PartDeLaSortie = 1;
            if (forme == null) return;
            forme.SetActive(false);
            if (salle != null) salle.NePlusReperer(forme.transform);
        }

        // Une image du seuil : la forme avance dans sa sortie, puis le bouton d'équipement pressé à cette image, à portée,
        // échange ce qui est au sol.
        public void Actualiser()
        {
            Avancer();
            if (!Pret || !Pose || heros.EntreesCoupees || heros.CombatSuspendu) return;
            if (!heros.Entrees.Equiper.WasPressedThisFrame()) return;
            Equiper();
        }

        // Le seul geste du seuil, pour le contrôle de la manette : équiper, par l'action que `Actualiser` lit. Aucun sans
        // héros.
        public GesteDuJoueur[] Gestes => heros != null
            ? new[] { new GesteDuJoueur("équiper l'objet du seuil", heros.Entrees.Equiper) }
            : new GesteDuJoueur[0];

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
            LirePartDeLaSortie();
            PlacerLaForme();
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
        // lancé, elle se compte sans s'entendre. L'étal de la halte la fait sonner aussi : la même note qu'au seuil. Sa source
        // est rangée dans l'interface dès la première note.
        public void Sonner(Rarete rarete)
        {
            NotesJouees++;
            DerniereNote = rarete;
            if (voix == null) voix = SourceDuMixage.Ranger(gameObject, FamilleDuSon.Interface);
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
            voix.PlayOneShot(notes[i]);
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
