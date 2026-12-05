using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Larsen
{
    // La zone que le coup de l'ennemi va frapper, dessinée au sol : un contour fixe et un remplissage qui grandit
    // jusqu'au contour, sur le temps de la frappe. Sa forme est celle des réglages de l'ennemi : un disque, qui se
    // remplit depuis son centre, ou un couloir droit, qui se remplit depuis l'ennemi vers son bout. Un tir se voit en
    // plus : un trait court le long du couloir, de l'instant où il part de l'ennemi à sa frappe.
    //   - Elle suit l'horloge audio à travers l'ennemi, jamais les images : elle lit à chaque `Actualiser` ce que
    //     l'automate de l'ennemi a calculé sur l'horloge du morceau (`ZoneVisible`, `PartRemplie`, `Attaque`), et ne lit
    //     ni le temps du jeu ni l'horloge du système. Les images qui passent sans que l'horloge bouge ne la changent pas.
    //   - Ce n'est pas un enfant de l'ennemi : posée à part, elle se place sur le centre de l'attaque (le départ d'un
    //     couloir), au sol, tournée dans sa direction. Elle ne change jamais sa hauteur ; ses dessins sont à
    //     `hauteurDeLaZone` au-dessus d'elle.
    //   - Cachée hors de l'annonce : ses rendus sont éteints. Le trait ne se voit qu'entre le départ du tir et sa frappe.
    // Les maillages sont fabriqués une fois, à la première utilisation, et détruits avec elle. Tous les chiffres
    // viennent des réglages de l'ennemi.
    public sealed class ZoneDuDanger : MonoBehaviour
    {
        public ControleDeLEnnemi ennemi;
        [Tooltip("la matière du danger : la seule couleur des attaques ennemies")]
        public Material matiere;

        Mesh maillageDuContour;
        Mesh maillageDuRemplissage;
        Mesh maillageDuTrait;
        MeshRenderer renduDuContour;
        MeshRenderer renduDuRemplissage;
        MeshRenderer renduDuTrait;
        float part;

        // La zone se voit : l'annonce a commencé et le coup n'est pas résolu.
        public bool Visible { get; private set; }
        // Le rayon du remplissage : la part remplie de l'attaque, fois le rayon de la zone ; 0 si la zone est cachée.
        public float RayonDuRemplissage => Visible && ennemi != null && ennemi.reglages != null ? part * ennemi.reglages.rayonDeLaZone : 0;
        // La longueur remplie d'un couloir : la part remplie de l'attaque, fois sa longueur ; 0 si la zone est cachée.
        public float LongueurDuRemplissage => Visible && ennemi != null && ennemi.reglages != null ? part * ennemi.reglages.longueurDeLaZone : 0;
        // Le trait d'un tir se voit : il est parti de l'ennemi et n'a pas encore frappé.
        public bool TraitVisible { get; private set; }
        // La distance que le trait a parcourue le long du couloir ; 0 s'il ne se voit pas.
        public float AvanceeDuTrait { get; private set; }
        public Mesh MaillageDuContour => maillageDuContour;
        public Mesh MaillageDuRemplissage => maillageDuRemplissage;
        public MeshRenderer RenduDuContour => renduDuContour;
        public MeshRenderer RenduDuRemplissage => renduDuRemplissage;
        // Le rendu du trait ; nul pour un ennemi dont la zone n'est pas un couloir.
        public MeshRenderer RenduDuTrait => renduDuTrait;

        void Awake()
        {
            if (ennemi == null || matiere == null)
            {
                Debug.LogError("ZONE DU DANGER : il manque l'ennemi ou la matière sur " + name);
                enabled = false;
            }
        }

        void OnDestroy()
        {
            Detruire(maillageDuContour);
            maillageDuContour = null;
            Detruire(maillageDuRemplissage);
            maillageDuRemplissage = null;
            Detruire(maillageDuTrait);
            maillageDuTrait = null;
        }

        // Après l'ennemi, qui a fait avancer son automate dans son `Update`.
        void LateUpdate() => Actualiser();

        // Pose la zone sur le centre de l'attaque, avec la part remplie de l'automate, ou l'éteint s'il n'y a rien à montrer.
        public void Actualiser()
        {
            if (ennemi == null || ennemi.reglages == null || matiere == null) return;
            Preparer();
            if (renduDuContour == null || renduDuRemplissage == null) return;

            var automate = ennemi.Automate;
            Visible = automate.ZoneVisible;
            part = Visible ? automate.PartRemplie : 0;
            bool couloir = ennemi.reglages.formeDeLaZone == FormeDeLaZone.Couloir;
            TraitVisible = Visible && couloir && automate.TirParti && automate.PartDuTir < 1;
            AvanceeDuTrait = TraitVisible ? automate.PartDuTir * ennemi.reglages.longueurDeLaZone : 0;
            renduDuContour.enabled = Visible;
            renduDuRemplissage.enabled = Visible;
            if (renduDuTrait != null) renduDuTrait.enabled = TraitVisible;
            if (!Visible) return;

            var attaque = automate.Attaque;
            var ici = transform.position;
            transform.position = new Vector3(attaque.Centre.x, ici.y, attaque.Centre.y);
            renduDuContour.transform.localScale = Vector3.one;
            if (!couloir)
            {
                transform.rotation = Quaternion.identity;
                renduDuRemplissage.transform.localScale = new Vector3(part, 1, part);
                return;
            }
            // Le couloir s'étend le long de l'axe z de la zone : elle se tourne vers la direction de l'attaque.
            transform.rotation = Quaternion.LookRotation(new Vector3(attaque.Direction.x, 0, attaque.Direction.y), Vector3.up);
            renduDuRemplissage.transform.localScale = new Vector3(1, 1, part);
            if (renduDuTrait != null) renduDuTrait.transform.localPosition = new Vector3(0, ennemi.reglages.hauteurDeLaZone, AvanceeDuTrait);
        }

        // Fabrique les enfants une seule fois : le contour et le remplissage, et pour un couloir le trait du tir.
        void Preparer()
        {
            if (renduDuContour != null && renduDuRemplissage != null) return;
            var r = ennemi.reglages;
            if (r.formeDeLaZone == FormeDeLaZone.Couloir)
            {
                PreparerLeCouloir(r);
                return;
            }
            float exterieur = r.rayonDeLaZone;
            float interieur = r.rayonDeLaZone - r.epaisseurDuContour;
            if (r.segmentsDeLaZone <= 0 || interieur <= 0 || r.epaisseurDuContour <= 0)
            {
                Debug.LogError("ZONE DU DANGER : réglages de zone incohérents (segments, rayon, épaisseur) sur " + name);
                return;
            }

            maillageDuContour = FabriquerLeContour(r.segmentsDeLaZone, exterieur, interieur);
            maillageDuRemplissage = FabriquerLeRemplissage(r.segmentsDeLaZone, exterieur);
            renduDuContour = Poser("Contour", maillageDuContour, r.hauteurDeLaZone);
            renduDuRemplissage = Poser("Remplissage", maillageDuRemplissage, r.hauteurDeLaZone);
        }

        // Le couloir : un cadre rectangulaire fixe, un rectangle plein qui s'allonge depuis l'ennemi, et le trait du tir.
        void PreparerLeCouloir(ReglagesDeLEnnemi r)
        {
            float demiLargeur = r.largeurDeLaZone * MOITIE;
            if (r.longueurDeLaZone <= r.epaisseurDuContour + r.epaisseurDuContour || demiLargeur <= r.epaisseurDuContour || r.epaisseurDuContour <= 0 || r.segmentsDeLaZone <= 0 || r.rayonDuTrait <= 0)
            {
                Debug.LogError("ZONE DU DANGER : réglages de couloir incohérents (longueur, largeur, épaisseur, segments, trait) sur " + name);
                return;
            }
            maillageDuContour = FabriquerLeCadre(demiLargeur, r.longueurDeLaZone, r.epaisseurDuContour);
            maillageDuRemplissage = FabriquerLeRectangle(demiLargeur, r.longueurDeLaZone);
            maillageDuTrait = FabriquerLeRemplissage(r.segmentsDeLaZone, r.rayonDuTrait);
            maillageDuTrait.name = "Trait du tir";
            renduDuContour = Poser("Contour", maillageDuContour, r.hauteurDeLaZone);
            renduDuRemplissage = Poser("Remplissage", maillageDuRemplissage, r.hauteurDeLaZone);
            renduDuTrait = Poser("Trait", maillageDuTrait, r.hauteurDeLaZone);
        }

        // La moitié : d'une largeur à la demi-largeur.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        // Un rectangle plat dans le plan XZ, normales vers le haut, de x = −`demiLargeur` à +`demiLargeur` et de z = 0 à
        // `longueur` : son origine est le départ du couloir.
        internal static Mesh FabriquerLeRectangle(float demiLargeur, float longueur)
        {
            var sommets = new List<Vector3>();
            var normales = new List<Vector3>();
            var triangles = new List<int>();
            AjouterUnRectangle(sommets, normales, triangles, -demiLargeur, demiLargeur, 0, longueur);
            return Assembler("Remplissage du couloir du danger", sommets, normales, triangles);
        }

        // Le cadre du couloir : quatre bandes de `epaisseur` de large, à l'intérieur de son rectangle.
        internal static Mesh FabriquerLeCadre(float demiLargeur, float longueur, float epaisseur)
        {
            var sommets = new List<Vector3>();
            var normales = new List<Vector3>();
            var triangles = new List<int>();
            AjouterUnRectangle(sommets, normales, triangles, -demiLargeur, -demiLargeur + epaisseur, 0, longueur);
            AjouterUnRectangle(sommets, normales, triangles, demiLargeur - epaisseur, demiLargeur, 0, longueur);
            AjouterUnRectangle(sommets, normales, triangles, -demiLargeur + epaisseur, demiLargeur - epaisseur, 0, epaisseur);
            AjouterUnRectangle(sommets, normales, triangles, -demiLargeur + epaisseur, demiLargeur - epaisseur, longueur - epaisseur, longueur);
            return Assembler("Contour du couloir du danger", sommets, normales, triangles);
        }

        // Un rectangle de (x0, z0) à (x1, z1), deux triangles dans le sens des aiguilles d'une montre vu d'en haut.
        static void AjouterUnRectangle(List<Vector3> sommets, List<Vector3> normales, List<int> triangles, float x0, float x1, float z0, float z1)
        {
            int a = sommets.Count;
            int b = a + 1;
            int c = b + 1;
            int d = c + 1;
            foreach (var sommet in new[] { new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), new Vector3(x1, 0, z0) })
            {
                sommets.Add(sommet);
                normales.Add(Vector3.up);
            }
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
            triangles.Add(a);
            triangles.Add(c);
            triangles.Add(d);
        }

        // Un enfant à la hauteur de la zone, avec son maillage et la matière du danger, éteint tant que rien ne se montre.
        MeshRenderer Poser(string nom, Mesh maillage, float hauteur)
        {
            var objet = new GameObject(nom, typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(transform, false);
            objet.transform.localPosition = new Vector3(0, hauteur, 0);
            objet.GetComponent<MeshFilter>().sharedMesh = maillage;
            var rendu = objet.GetComponent<MeshRenderer>();
            rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            rendu.receiveShadows = false;
            rendu.enabled = false;
            return rendu;
        }

        // Un anneau plat dans le plan XZ, normales vers le haut : deux sommets par segment (le bord extérieur et le
        // bord intérieur), deux triangles par pan, dans le sens des aiguilles d'une montre vu d'en haut.
        internal static Mesh FabriquerLeContour(int segments, float exterieur, float interieur)
        {
            var sommets = new List<Vector3>();
            var normales = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                var sens = Sens(i, segments);
                sommets.Add(sens * exterieur);
                sommets.Add(sens * interieur);
                normales.Add(Vector3.up);
                normales.Add(Vector3.up);

                int e0 = i + i;
                int i0 = e0 + 1;
                int suivant = (i + 1) % segments;
                int e1 = suivant + suivant;
                int i1 = e1 + 1;
                triangles.Add(e0);
                triangles.Add(i0);
                triangles.Add(e1);
                triangles.Add(e1);
                triangles.Add(i0);
                triangles.Add(i1);
            }
            return Assembler("Contour de la zone du danger", sommets, normales, triangles);
        }

        // Un disque plat dans le plan XZ, normales vers le haut : le centre (sommet 0) et un sommet par segment, un
        // triangle par pan, dans le sens des aiguilles d'une montre vu d'en haut.
        internal static Mesh FabriquerLeRemplissage(int segments, float rayon)
        {
            var sommets = new List<Vector3> { Vector3.zero };
            var normales = new List<Vector3> { Vector3.up };
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                sommets.Add(Sens(i, segments) * rayon);
                normales.Add(Vector3.up);

                int bord = i + 1;
                int suivant = (i + 1) % segments + 1;
                triangles.Add(0);
                triangles.Add(suivant);
                triangles.Add(bord);
            }
            return Assembler("Remplissage de la zone du danger", sommets, normales, triangles);
        }

        // La direction du segment `i` dans le plan XZ, sur le tour complet.
        static Vector3 Sens(int i, int segments)
        {
            float angle = i * (Mathf.PI + Mathf.PI) / segments;
            return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        }

        static Mesh Assembler(string nom, List<Vector3> sommets, List<Vector3> normales, List<int> triangles)
        {
            var maillage = new Mesh { name = nom };
            maillage.SetVertices(sommets);
            maillage.SetNormals(normales);
            maillage.SetTriangles(triangles, 0);
            maillage.RecalculateBounds();
            return maillage;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
