using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Larsen
{
    // La zone que le coup de l'ennemi va frapper, dessinée au sol : un contour fixe et un remplissage qui grandit
    // jusqu'au contour, sur le temps de la frappe.
    //   - Elle suit l'horloge audio à travers l'ennemi, jamais les images : elle lit à chaque `Actualiser` ce que
    //     l'automate de l'ennemi a calculé sur l'horloge du morceau (`ZoneVisible`, `PartRemplie`, `Attaque`), et ne lit
    //     ni le temps du jeu ni l'horloge du système. Les images qui passent sans que l'horloge bouge ne la changent pas.
    //   - Ce n'est pas un enfant de l'ennemi : posée à part, elle se place sur le centre de l'attaque, au sol. Elle ne
    //     change jamais sa hauteur ; ses deux dessins sont à `hauteurDeLaZone` au-dessus d'elle.
    //   - Cachée hors de l'annonce : les deux rendus sont éteints.
    // Les deux maillages sont fabriqués une fois, à la première utilisation, et détruits avec elle. Tous les chiffres
    // viennent des réglages de l'ennemi.
    public sealed class ZoneDuDanger : MonoBehaviour
    {
        public ControleDeLEnnemi ennemi;
        [Tooltip("la matière du danger : la seule couleur des attaques ennemies")]
        public Material matiere;

        Mesh maillageDuContour;
        Mesh maillageDuRemplissage;
        MeshRenderer renduDuContour;
        MeshRenderer renduDuRemplissage;
        float part;

        // La zone se voit : l'annonce a commencé et le coup n'est pas résolu.
        public bool Visible { get; private set; }
        // Le rayon du remplissage : la part remplie de l'attaque, fois le rayon de la zone ; 0 si la zone est cachée.
        public float RayonDuRemplissage => Visible && ennemi != null && ennemi.reglages != null ? part * ennemi.reglages.rayonDeLaZone : 0;
        public Mesh MaillageDuContour => maillageDuContour;
        public Mesh MaillageDuRemplissage => maillageDuRemplissage;
        public MeshRenderer RenduDuContour => renduDuContour;
        public MeshRenderer RenduDuRemplissage => renduDuRemplissage;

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
            renduDuContour.enabled = Visible;
            renduDuRemplissage.enabled = Visible;
            if (!Visible) return;

            var centre = automate.Attaque.Centre;
            var ici = transform.position;
            transform.position = new Vector3(centre.x, ici.y, centre.y);
            renduDuRemplissage.transform.localScale = new Vector3(part, 1, part);
            renduDuContour.transform.localScale = Vector3.one;
        }

        // Fabrique les deux enfants une seule fois.
        void Preparer()
        {
            if (renduDuContour != null && renduDuRemplissage != null) return;
            var r = ennemi.reglages;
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
        static Mesh FabriquerLeContour(int segments, float exterieur, float interieur)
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
        static Mesh FabriquerLeRemplissage(int segments, float rayon)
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
