using UnityEngine;

namespace Larsen
{
    // L'arme qu'un corps tient comme une pièce à part : un corps livré sans arme dans la main droite (un personnage de
    // Meshy, un seul maillage) la reçoit posée sur l'os de cette main, et elle en suit chaque pose.
    //   - `Tenir` instancie la pièce sous l'os de la main droite, nommée « Arme tenue », sans aucune collision : elle ne
    //     touche rien et ne change aucune portée, celles de l'automate restent les seules. Sa poignée (l'origine de la
    //     pièce) est à `priseDeLArme` mètres de la main, dans les axes de l'os ; elle est tournée de `angleDeLArme` degrés
    //     dans le repère de l'os, sa lame suivant son axe avant ; mise à l'échelle, sa pointe est à `longueurDeLArme`
    //     mètres du monde de sa poignée, quelle que soit l'échelle du corps. Elle se pose donc après la mise à l'échelle du
    //     corps. Une arme déjà tenue est remplacée.
    //   - `Pointe` rend le sommet de la pièce tenue le plus loin de la main, dans le repère de l'os : il suit l'os dans
    //     chaque pose.
    // Tous les chiffres viennent des réglages des modèles (`ReglagesDesModeles`) : ceux du héros, ou ceux du type d'ennemi
    // qui tient la pièce (`ReglagesDesModeles.DossierDUnType`), portés par une `Tenue`.
    public static class ArmeTenue
    {
        public const string NOM = "Arme tenue";

        // Comment une pièce se tient : sa longueur de la poignée à la pointe, en mètres du monde, la place de sa poignée et
        // sa rotation dans le repère de l'os de la main droite.
        public struct Tenue
        {
            public float longueur;
            public Vector3 prise;
            public Vector3 angle;
        }

        // La tenue de l'arme du héros, lue dans `reglages`.
        public static Tenue DuHeros(ReglagesDesModeles reglages) =>
            new Tenue { longueur = reglages.longueurDeLArme, prise = reglages.priseDeLArme, angle = reglages.angleDeLArme };

        // La pièce que tient l'os `main`, ou nulle.
        public static Transform PieceDe(Transform main) => main != null ? main.Find(NOM) : null;

        // L'os de la main droite du corps `corps` ; nul sans Animator humanoïde.
        public static Transform MainDroite(GameObject corps)
        {
            var animateur = corps != null ? corps.GetComponent<Animator>() : null;
            return animateur != null && animateur.isHuman ? animateur.GetBoneTransform(HumanBodyBones.RightHand) : null;
        }

        // Pose la pièce `piece` dans la main droite du corps `corps`, tenue comme l'arme du héros d'après `reglages` ; rend
        // l'arme posée, nulle si le corps n'a pas de main droite ou s'il manque la pièce ou les réglages.
        public static GameObject Tenir(GameObject corps, GameObject piece, ReglagesDesModeles reglages) =>
            reglages != null ? Tenir(corps, piece, DuHeros(reglages)) : null;

        // Pose la pièce `piece` dans la main droite du corps `corps`, tenue selon `tenue` ; rend l'arme posée, nulle si le
        // corps n'a pas de main droite ou s'il manque la pièce.
        public static GameObject Tenir(GameObject corps, GameObject piece, Tenue tenue)
        {
            var main = MainDroite(corps);
            if (main == null || piece == null) return null;
            var ancienne = PieceDe(main);
            if (ancienne != null)
            {
                // Détruite en jeu à la fin de l'image seulement : elle quitte la main tout de suite.
                ancienne.SetParent(null, false);
                ancienne.gameObject.SetActive(false);
                Detruire(ancienne.gameObject);
            }

            var arme = Object.Instantiate(piece);
            arme.name = NOM;
            foreach (var collision in arme.GetComponentsInChildren<Collider>(true))
            {
                collision.enabled = false;
                Detruire(collision);
            }
            var t = arme.transform;
            t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            t.localScale = Vector3.one;
            float propre = LongueurPropre(arme);
            t.SetParent(main, false);
            t.rotation = main.rotation * Quaternion.Euler(tenue.angle);
            t.position = main.position + main.rotation * tenue.prise;
            var e = main.lossyScale;
            float echelleDeLaMain = (Mathf.Abs(e.x) + Mathf.Abs(e.y) + Mathf.Abs(e.z)) / 3f;
            float voulue = propre > 0 ? tenue.longueur / propre : 1f;
            t.localScale = Vector3.one * (echelleDeLaMain > 0 ? voulue / echelleDeLaMain : voulue);
            return arme;
        }

        // La pointe de la pièce que tient l'os `main` : son sommet le plus loin de l'os, dans le repère de l'os. Faux si l'os
        // ne tient aucune pièce, ou si la pièce n'a aucun sommet.
        public static bool Pointe(Transform main, out Vector3 pointe)
        {
            pointe = Vector3.zero;
            var piece = PieceDe(main);
            if (piece == null) return false;
            float loin = -1;
            foreach (var filtre in piece.GetComponentsInChildren<MeshFilter>(true))
            {
                var maillage = filtre.sharedMesh;
                if (maillage == null) continue;
                foreach (var sommet in Sommets(maillage))
                {
                    var p = main.InverseTransformPoint(filtre.transform.TransformPoint(sommet));
                    if (p.sqrMagnitude > loin)
                    {
                        loin = p.sqrMagnitude;
                        pointe = p;
                    }
                }
            }
            return loin > 0;
        }

        // Ce que la pièce posée à l'origine, sans rotation ni échelle, mesure de son origine à son sommet le plus loin.
        static float LongueurPropre(GameObject arme)
        {
            var racine = arme.transform;
            float loin = 0;
            foreach (var filtre in arme.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filtre.sharedMesh == null) continue;
                foreach (var sommet in Sommets(filtre.sharedMesh))
                    loin = Mathf.Max(loin, racine.InverseTransformPoint(filtre.transform.TransformPoint(sommet)).magnitude);
            }
            return loin;
        }

        // Les sommets d'un maillage lisible ; les huit coins de ses bornes sinon (un maillage que le build ne garde pas en
        // mémoire ne se lit pas sommet par sommet).
        static Vector3[] Sommets(Mesh maillage)
        {
            if (maillage.isReadable) return maillage.vertices;
            var b = maillage.bounds;
            var coins = new Vector3[8];
            for (int i = 0; i < 8; i++)
                coins[i] = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            return coins;
        }

        static void Detruire(Object objet)
        {
            if (Application.isPlaying) Object.Destroy(objet);
            else Object.DestroyImmediate(objet);
        }
    }
}
