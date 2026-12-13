using UnityEngine;
using UnityEngine.Rendering;

namespace Larsen
{
    // Les clés du décor des salles au catalogue du Studio, et la forme simple que le code fabrique pour chacune tant que le
    // Studio n'a pas livré son modèle. Chaque forme tient dans sa boîte (côté × hauteur × côté, dans le repère de sa place),
    // dans la matière de sa clé, sans collision :
    //   - `decor:tertre`, une butte de neige : le dôme d'une sphère aplatie, de la hauteur de la boîte, sa moitié basse sous
    //     le sol ;
    //   - `decor:feu-funeraire`, un foyer de braise : un disque bas, de la hauteur de la boîte, sans ombre portée ;
    //   - `decor:pilier-ampli`, la pierre dressée : une dalle de toute la hauteur de la boîte, moitié moins épaisse que
    //     large ;
    //   - `decor:muret`, un tronçon de muret de pierres sèches : un pavé qui remplit sa boîte, sa longueur en x, son
    //     épaisseur en z. Il n'est jamais posé sur une place : il habille les bords d'un enclos.
    public static class FormesDuDecor
    {
        public const string CLE_TERTRE = "decor:tertre";
        public const string CLE_FEU = "decor:feu-funeraire";
        public const string CLE_PIERRE = HabilleurStudio.CLE_PILIER;
        public const string CLE_MURET = "decor:muret";
        // Les clés que le décor des salles pose sur ses places.
        public static readonly string[] CLES_DES_PLACES = { CLE_TERTRE, CLE_FEU, CLE_PIERRE };
        // Les clés que le décor des salles pose : celles de ses places, et le muret de ses enclos.
        public static readonly string[] CLES = { CLE_TERTRE, CLE_FEU, CLE_PIERRE, CLE_MURET };
        public const string NOM_FORME = "Forme simple";

        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        // Fabrique sous `parent` la forme simple de `cle`, dans une boîte de `boite` mètres posée au sol du parent, de la
        // matière `matiere`. Nulle pour une clé inconnue.
        public static GameObject Fabriquer(string cle, Transform parent, Vector3 boite, Material matiere)
        {
            PrimitiveType type;
            Vector3 echelle;
            float milieu;
            if (cle == CLE_TERTRE)
            {
                type = PrimitiveType.Sphere;
                echelle = new Vector3(boite.x, boite.y + boite.y, boite.z);
                milieu = 0;
            }
            else if (cle == CLE_FEU)
            {
                // Un cylindre de base fait deux mètres de haut : son échelle le ramène à la hauteur de la boîte.
                type = PrimitiveType.Cylinder;
                echelle = new Vector3(boite.x, boite.y * MOITIE, boite.z);
                milieu = boite.y * MOITIE;
            }
            else if (cle == CLE_PIERRE)
            {
                type = PrimitiveType.Cube;
                echelle = new Vector3(boite.x, boite.y, boite.z * MOITIE);
                milieu = boite.y * MOITIE;
            }
            else if (cle == CLE_MURET)
            {
                type = PrimitiveType.Cube;
                echelle = boite;
                milieu = boite.y * MOITIE;
            }
            else return null;

            var forme = GameObject.CreatePrimitive(type);
            forme.name = NOM_FORME;
            var collision = forme.GetComponent<Collider>();
            if (collision != null)
            {
                collision.enabled = false;
                if (Application.isPlaying) Object.Destroy(collision);
                else Object.DestroyImmediate(collision);
            }
            forme.transform.SetParent(parent, false);
            forme.transform.localPosition = new Vector3(0, milieu, 0);
            forme.transform.localRotation = Quaternion.identity;
            forme.transform.localScale = echelle;
            var rendu = forme.GetComponent<MeshRenderer>();
            if (matiere != null) rendu.sharedMaterial = matiere;
            if (cle == CLE_FEU) rendu.shadowCastingMode = ShadowCastingMode.Off;
            return forme;
        }
    }
}
