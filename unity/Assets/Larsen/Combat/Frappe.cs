using UnityEngine;

namespace Larsen
{
    // Où un coup touche, dans le plan du sol (la hauteur ne compte pas) : une part de disque devant le héros, de
    // rayon `portee` et de `demiAngle` degrés de part et d'autre de son regard. Une cible est un disque de
    // `rayonCible` : elle est touchée dès que son bord entre dans la part, et toujours si elle chevauche le héros.
    public static class Frappe
    {
        // `regard` est dans le plan du sol : x vers x, y vers z.
        public static bool Touche(Vector3 origine, Vector2 regard, Vector3 cible, float rayonCible, float portee, float demiAngle)
        {
            var versLaCible = new Vector2(cible.x - origine.x, cible.z - origine.z);
            float distance = versLaCible.magnitude;
            if (distance <= rayonCible) return true;
            if (distance - rayonCible > portee) return false;
            float elargi = demiAngle + Mathf.Asin(rayonCible / distance) * Mathf.Rad2Deg;
            return Vector2.Angle(regard, versLaCible) <= elargi;
        }
    }
}
