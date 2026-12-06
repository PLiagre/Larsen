using UnityEngine;
using UnityEngine.Rendering;

namespace Larsen
{
    // La zone d'un coup annoncé du boss, dessinée au sol à la matière du danger : un contour fixe et un remplissage qui
    // grandit jusqu'au contour, sur le temps de la frappe. Sa forme est celle de l'attaque (`AttaqueDuBossEnScene`) : un
    // disque, qui se remplit depuis son centre, ou un couloir, qui se remplit depuis le boss vers son bout, avec un trait qui
    // le parcourt du départ du coup à sa frappe.
    //   - Le contrôle du boss la pose à la première image qui voit l'annonce, avec l'attaque déjà visée (`Attaque`) : elle
    //     ne bouge plus ensuite.
    //   - Elle ne lit que l'instant de l'horloge audio que le contrôle lui donne (`Actualiser`) : des images qui passent
    //     sans que l'horloge bouge ne la changent pas.
    //   - Elle se voit de l'instant du début de l'annonce à la résolution du coup ; le contrôle la détruit alors, ou quand le
    //     cœur abandonne le coup.
    // Les maillages sont ceux de la zone des ennemis, fabriqués une fois et détruits avec elle.
    public sealed class ZoneDuBoss : MonoBehaviour
    {
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        Mesh maillageDuContour, maillageDuRemplissage, maillageDuTrait;
        MeshRenderer renduDuContour, renduDuRemplissage, renduDuTrait;
        ReglagesDuBoss reglages;

        // L'attaque du fichier de boss et sa forme en scène.
        public string Nom => Forme.nom;
        public AttaqueDuBossEnScene Forme { get; private set; }
        // L'attaque posée sur la carte : ses temps, ses instants et sa zone.
        public AttaqueDeLEnnemi Attaque { get; private set; }
        // Le cœur a fait frapper le coup : il attend sa résolution.
        public bool Frappee { get; set; }
        public bool Visible { get; private set; }
        public float PartRemplie { get; private set; }
        public bool TraitVisible { get; private set; }
        public float AvanceeDuTrait { get; private set; }
        public MeshRenderer RenduDuContour => renduDuContour;
        public MeshRenderer RenduDuRemplissage => renduDuRemplissage;
        // Le rendu du trait ; nul pour un disque.
        public MeshRenderer RenduDuTrait => renduDuTrait;

        bool EstUnCouloir => Forme.formeDeLaZone == FormeDeLaZone.Couloir;

        // Fabrique ses dessins pour l'attaque `attaque` de forme `forme`, au sol à la hauteur `sol`, et la pose sur son
        // centre (le départ d'un couloir), tournée dans sa direction. Faux si les réglages ne dessinent rien.
        public bool Poser(ReglagesDuBoss reglagesDuBoss, AttaqueDuBossEnScene forme, AttaqueDeLEnnemi attaque, Material matiere, float sol)
        {
            reglages = reglagesDuBoss;
            Forme = forme;
            Attaque = attaque;
            transform.position = new Vector3(attaque.Centre.x, sol, attaque.Centre.y);
            transform.rotation = EstUnCouloir ? Quaternion.LookRotation(new Vector3(attaque.Direction.x, 0, attaque.Direction.y), Vector3.up) : Quaternion.identity;
            var r = reglages;
            if (r.epaisseurDuContour <= 0 || r.segmentsDeLaZone <= 0)
            {
                Debug.LogError("ZONE DU BOSS : réglages de zone incohérents (épaisseur, segments) sur " + name);
                return false;
            }
            if (EstUnCouloir)
            {
                float demiLargeur = forme.largeurDeLaZone * MOITIE;
                if (forme.longueurDeLaZone <= r.epaisseurDuContour + r.epaisseurDuContour || demiLargeur <= r.epaisseurDuContour || r.rayonDuTrait <= 0)
                {
                    Debug.LogError("ZONE DU BOSS : couloir incohérent (longueur, largeur, trait) pour l'attaque " + forme.nom);
                    return false;
                }
                maillageDuContour = ZoneDuDanger.FabriquerLeCadre(demiLargeur, forme.longueurDeLaZone, r.epaisseurDuContour);
                maillageDuRemplissage = ZoneDuDanger.FabriquerLeRectangle(demiLargeur, forme.longueurDeLaZone);
                maillageDuTrait = ZoneDuDanger.FabriquerLeRemplissage(r.segmentsDeLaZone, r.rayonDuTrait);
                renduDuTrait = Dessin("Trait", maillageDuTrait, matiere);
            }
            else
            {
                if (forme.rayonDeLaZone <= r.epaisseurDuContour)
                {
                    Debug.LogError("ZONE DU BOSS : disque incohérent (rayon, épaisseur) pour l'attaque " + forme.nom);
                    return false;
                }
                maillageDuContour = ZoneDuDanger.FabriquerLeContour(r.segmentsDeLaZone, forme.rayonDeLaZone, forme.rayonDeLaZone - r.epaisseurDuContour);
                maillageDuRemplissage = ZoneDuDanger.FabriquerLeRemplissage(r.segmentsDeLaZone, forme.rayonDeLaZone);
            }
            renduDuContour = Dessin("Contour", maillageDuContour, matiere);
            renduDuRemplissage = Dessin("Remplissage", maillageDuRemplissage, matiere);
            return true;
        }

        // Lit l'attaque à `instant` de l'horloge audio : visible dès le début de l'annonce, remplie en ligne droite jusqu'à
        // la frappe, le trait d'un couloir entre son départ et la frappe. Rend les notes à faire entendre à cette lecture :
        // une à la première qui la voit, une à la première qui voit le coup parti du boss.
        public int Actualiser(double instant)
        {
            Visible = Attaque.Visible(instant);
            PartRemplie = Visible ? Attaque.PartRemplie(instant) : 0;
            TraitVisible = Visible && EstUnCouloir && Attaque.TirParti(instant) && Attaque.PartDuTir(instant) < 1;
            AvanceeDuTrait = TraitVisible ? Attaque.PartDuTir(instant) * Forme.longueurDeLaZone : 0;
            int notes = 0;
            if (Visible && !vue)
            {
                vue = true;
                notes++;
            }
            if (Visible && Attaque.TirParti(instant) && !parti)
            {
                parti = true;
                notes++;
            }
            if (renduDuContour == null || renduDuRemplissage == null) return notes;
            renduDuContour.enabled = Visible;
            renduDuRemplissage.enabled = Visible;
            renduDuRemplissage.transform.localScale = EstUnCouloir ? new Vector3(1, 1, PartRemplie) : new Vector3(PartRemplie, 1, PartRemplie);
            if (renduDuTrait == null) return notes;
            renduDuTrait.enabled = TraitVisible;
            renduDuTrait.transform.localPosition = new Vector3(0, reglages.hauteurDeLaZone, AvanceeDuTrait);
            return notes;
        }

        // La zone s'est vue, et le coup est parti du boss : leur note a sonné.
        bool vue, parti;

        // Un enfant à la hauteur de la zone, avec son maillage et la matière du danger, éteint tant que rien ne se montre.
        MeshRenderer Dessin(string nom, Mesh maillage, Material matiere)
        {
            var objet = new GameObject(nom, typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(transform, false);
            objet.transform.localPosition = new Vector3(0, reglages.hauteurDeLaZone, 0);
            objet.GetComponent<MeshFilter>().sharedMesh = maillage;
            var rendu = objet.GetComponent<MeshRenderer>();
            rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            rendu.receiveShadows = false;
            rendu.enabled = false;
            return rendu;
        }

        void OnDestroy()
        {
            Detruire(maillageDuContour);
            Detruire(maillageDuRemplissage);
            Detruire(maillageDuTrait);
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
