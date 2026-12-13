using UnityEngine;
using UnityEngine.Rendering;

namespace Larsen
{
    // Le rendu de la traînée de lame et des éclats du combat (`ControleDuHeros.Lame`, `ControleDuHeros.Eclats`), posé à part
    // dans le monde : ni enfant du héros, ni peint par son éclair.
    //   - La traînée est un ruban plat à `hauteurDeLaLame` au-dessus des pieds du héros, de `largeurDeLaTraineeDeLame`, le
    //     long du chemin parcouru par la pointe ; son opacité croît de la queue (0) à la pointe, à la couleur de la lame
    //     sous le plafond des traces, réduite par son extinction. Son rayon ne dépasse jamais la taille maximale des effets.
    //   - Chaque éclat vivant est un carré face à la caméra, de sa taille sous son plafond, à sa couleur sous le plafond
    //     des traces.
    //   - Ses deux maillages ont des tableaux fabriqués une fois, au plus grand qu'ils puissent servir : le ruban à
    //     `segmentsDesEffets` pans, les éclats à la capacité de la réserve. Dessiner n'alloue rien.
    //   - Les deux rendus prennent `matiereDesTraces`, dessinée avant la matière du danger : la traînée et les éclats ne
    //     masquent jamais une attaque ennemie.
    // Il dessine après le héros à chaque image du jeu ; un test l'appelle à la main (`Dessiner`). Détruit, il rend ses
    // maillages (`Liberer`).
    [ExecuteAlways]
    [DefaultExecutionOrder(1)]
    public sealed class TracesDuCoup : MonoBehaviour
    {
        public ControleDuHeros heros;

        Mesh ruban;
        Mesh eclats;
        MeshRenderer renduDuRuban;
        MeshRenderer renduDesEclats;
        Vector3[] sommetsDuRuban;
        Color[] couleursDuRuban;
        Vector3[] sommetsDesEclats;
        Color[] couleursDesEclats;
        int segments;

        // Le ruban se voit, son opacité la plus forte, sa plus grande distance aux pieds du héros, au sol, et sa largeur.
        public bool RubanVisible { get; private set; }
        public float OpaciteDuRuban { get; private set; }
        public float RayonDuRuban { get; private set; }
        public float LargeurDuRuban { get; private set; }
        // Les éclats dessinés, le plus grand et le plus opaque.
        public int EclatsDessines { get; private set; }
        public float PlusGrandEclat { get; private set; }
        public float OpaciteDesEclats { get; private set; }
        public MeshRenderer RenduDuRuban => renduDuRuban;
        public MeshRenderer RenduDesEclats => renduDesEclats;
        public Mesh MaillageDuRuban => ruban;
        public Mesh MaillageDesEclats => eclats;

        void LateUpdate()
        {
            if (Application.isPlaying) Dessiner();
        }

        void OnDestroy() => Liberer();

        // Pose la traînée et les éclats tels que le héros les tient à cette image.
        public void Dessiner()
        {
            if (heros == null || heros.reglages == null || heros.reglages.matiereDesTraces == null) return;
            Preparer();
            DessinerLeRuban(heros.reglages);
            DessinerLesEclats(heros.reglages);
        }

        // Rend les maillages ; les objets qui les portent, ses enfants, partent avec lui.
        public void Liberer()
        {
            Detruire(ruban);
            Detruire(eclats);
            ruban = null;
            eclats = null;
        }

        // Les quatre coins d'un carré, et les six sommets de ses deux triangles.
        static readonly int COINS = 1 + 1 + 1 + 1;
        static readonly int TRIANGLES_PAR_CARRE = COINS + 1 + 1;

        // Fabrique une fois les deux maillages, leurs tableaux et leurs triangles, qui ne changent plus.
        void Preparer()
        {
            if (ruban != null && eclats != null) return;
            var r = heros.reglages;
            segments = Mathf.Max(1, r.segmentsDesEffets);
            int points = segments + 1;
            sommetsDuRuban = new Vector3[points + points];
            couleursDuRuban = new Color[points + points];
            var trianglesDuRuban = new int[segments * TRIANGLES_PAR_CARRE];
            for (int k = 0; k < segments; k++)
                Carre(trianglesDuRuban, k * TRIANGLES_PAR_CARRE, k + k, k + k + 1, k + k + 1 + 1 + 1, k + k + 1 + 1);
            ruban = Fabriquer("Traînée de lame", sommetsDuRuban, couleursDuRuban, trianglesDuRuban);
            renduDuRuban = Poser("Traînée de lame", ruban, r.matiereDesTraces);

            int capacite = heros.Eclats.Capacite;
            sommetsDesEclats = new Vector3[capacite * COINS];
            couleursDesEclats = new Color[capacite * COINS];
            var trianglesDesEclats = new int[capacite * TRIANGLES_PAR_CARRE];
            for (int i = 0; i < capacite; i++)
            {
                int s = i * COINS;
                Carre(trianglesDesEclats, i * TRIANGLES_PAR_CARRE, s, s + 1, s + 1 + 1, s + 1 + 1 + 1);
            }
            eclats = Fabriquer("Éclats du combat", sommetsDesEclats, couleursDesEclats, trianglesDesEclats);
            renduDesEclats = Poser("Éclats du combat", eclats, r.matiereDesTraces);
        }

        // Les deux triangles du carré de coins `a`, `b`, `c`, `d` dans l'ordre du tour, à la place `ici` de `triangles`.
        static void Carre(int[] triangles, int ici, int a, int b, int c, int d)
        {
            triangles[ici] = a;
            triangles[ici + 1] = b;
            triangles[ici + 1 + 1] = c;
            triangles[ici + COINS - 1] = a;
            triangles[ici + COINS] = c;
            triangles[ici + COINS + 1] = d;
        }

        // Le ruban le long du chemin parcouru par la pointe : deux sommets par point, de part et d'autre du chemin, au plan de
        // la lame. Éteinte, la traînée se cache.
        void DessinerLeRuban(ReglagesDuHeros r)
        {
            var lame = heros.Lame;
            RubanVisible = lame.Visible && r.largeurDeLaTraineeDeLame > 0;
            renduDuRuban.enabled = RubanVisible;
            OpaciteDuRuban = 0;
            RayonDuRuban = 0;
            LargeurDuRuban = 0;
            if (!RubanVisible) return;

            var tourne = Quaternion.LookRotation(new Vector3(lame.Regard.x, 0, lame.Regard.y), Vector3.up);
            var origine = lame.Origine + Vector3.up * r.hauteurDeLaLame;
            float demi = r.largeurDeLaTraineeDeLame / (1f + 1f);
            var couleur = r.couleurDeLaLame;
            float opacite = Mathf.Clamp01(Mathf.Min(couleur.a, r.opaciteMaximaleDesTraces)) * lame.Extinction;
            float pas = lame.Part / segments;
            for (int k = 0; k <= segments; k++)
            {
                float s = pas * k;
                var ici = tourne * TraineeDeLame.Pointe(lame.Coup, s, r.tailleMaximaleDesEffets);
                // Le travers du chemin : sa tangente tournée d'un quart de tour au sol ; sur un chemin qui ne bouge pas, le
                // rayon.
                var avant = tourne * TraineeDeLame.Pointe(lame.Coup, Mathf.Max(0, s - pas), r.tailleMaximaleDesEffets);
                var apres = tourne * TraineeDeLame.Pointe(lame.Coup, Mathf.Min(lame.Part, s + pas), r.tailleMaximaleDesEffets);
                var tangente = apres - avant;
                var travers = tangente.sqrMagnitude > 0 ? Vector3.Cross(Vector3.up, tangente).normalized : ici.normalized;
                sommetsDuRuban[k + k] = origine + ici - travers * demi;
                sommetsDuRuban[k + k + 1] = origine + ici + travers * demi;
                var c = couleur;
                c.a = opacite * k / segments;
                couleursDuRuban[k + k] = c;
                couleursDuRuban[k + k + 1] = c;
                OpaciteDuRuban = Mathf.Max(OpaciteDuRuban, c.a);
                RayonDuRuban = Mathf.Max(RayonDuRuban, new Vector2(ici.x, ici.z).magnitude + demi);
            }
            LargeurDuRuban = demi + demi;
            Remplir(ruban, sommetsDuRuban, couleursDuRuban);
        }

        // Un carré face à la caméra par éclat vivant ; un éclat éteint se replie sur un point transparent.
        void DessinerLesEclats(ReglagesDuHeros r)
        {
            var reserve = heros.Eclats;
            var camera = heros.vue != null ? heros.vue : Camera.main;
            var droite = camera != null ? camera.transform.right : Vector3.right;
            var haut = camera != null ? camera.transform.up : Vector3.up;
            EclatsDessines = 0;
            PlusGrandEclat = 0;
            OpaciteDesEclats = 0;
            for (int i = 0; i < reserve.Capacite; i++)
            {
                int s = i * COINS;
                if (!reserve.Vivant(i))
                {
                    for (int k = 0; k < COINS; k++)
                    {
                        sommetsDesEclats[s + k] = Vector3.zero;
                        couleursDesEclats[s + k] = Color.clear;
                    }
                    continue;
                }
                float demi = Mathf.Min(reserve.Taille(i), r.tailleMaximaleDUnEclat) / (1f + 1f);
                var ici = reserve.Position(i);
                var c = reserve.Couleur(i);
                c.a = Mathf.Min(c.a, r.opaciteMaximaleDesTraces);
                sommetsDesEclats[s] = ici - droite * demi - haut * demi;
                sommetsDesEclats[s + 1] = ici - droite * demi + haut * demi;
                sommetsDesEclats[s + 1 + 1] = ici + droite * demi + haut * demi;
                sommetsDesEclats[s + 1 + 1 + 1] = ici + droite * demi - haut * demi;
                for (int k = 0; k < COINS; k++) couleursDesEclats[s + k] = c;
                EclatsDessines++;
                PlusGrandEclat = Mathf.Max(PlusGrandEclat, demi + demi);
                OpaciteDesEclats = Mathf.Max(OpaciteDesEclats, c.a);
            }
            renduDesEclats.enabled = EclatsDessines > 0;
            Remplir(eclats, sommetsDesEclats, couleursDesEclats);
        }

        static Mesh Fabriquer(string nom, Vector3[] sommets, Color[] couleurs, int[] triangles)
        {
            var maillage = new Mesh { name = nom };
            maillage.MarkDynamic();
            maillage.vertices = sommets;
            maillage.colors = couleurs;
            maillage.triangles = triangles;
            return maillage;
        }

        static void Remplir(Mesh maillage, Vector3[] sommets, Color[] couleurs)
        {
            maillage.SetVertices(sommets);
            maillage.SetColors(couleurs);
            maillage.RecalculateBounds();
        }

        // Un objet enfant de celui-ci, au repère du monde, qui porte `maillage` avec `matiere`, sans ombre, éteint.
        MeshRenderer Poser(string nom, Mesh maillage, Material matiere)
        {
            var objet = new GameObject(nom, typeof(MeshFilter), typeof(MeshRenderer));
            objet.transform.SetParent(transform, false);
            objet.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            objet.GetComponent<MeshFilter>().sharedMesh = maillage;
            var rendu = objet.GetComponent<MeshRenderer>();
            rendu.sharedMaterial = matiere;
            rendu.shadowCastingMode = ShadowCastingMode.Off;
            rendu.receiveShadows = false;
            rendu.enabled = false;
            return rendu;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
