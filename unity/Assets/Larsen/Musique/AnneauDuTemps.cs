using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // L'anneau du temps sous le héros : un anneau plat qui le suit, et qui ne se montre qu'à la réussite.
    //   - Il suit le héros en x et en z, et se tient juste au-dessus de ses pieds.
    //   - Un geste jugé sur le temps (`UnGesteEstJuge`) l'allume dans l'appel même qui le juge, donc à l'image de la
    //     pression : à la taille de l'éclat, blanchi, pendant un éclat mesuré sur l'horloge audio du morceau, jamais sur
    //     les images ; l'éclat fini, il s'éteint. Un geste hors du temps ne montre rien. L'anneau n'a pas de son : celui
    //     du geste juste est la banque du Studio (`HabilleurStudio`).
    //   - Le battement au sol (`PreferencesDuTemps.BattementAuSol`, caché sans préférences) : affiché, l'anneau se
    //     montre toujours et bat sur chaque temps, sa taille grandit au temps puis revient au repos, selon la phase entre
    //     deux temps lue sur l'horloge audio, sans le décalage calibré ; l'éclat s'y ajoute. Sans morceau qui joue, ou
    //     avant le premier temps, il reste à sa taille de repos.
    // Le maillage est fabriqué une fois. Tous les chiffres viennent des réglages du temps de `horloge`.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class AnneauDuTemps : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public ControleDuHeros heros;
        public HorlogeDuMorceau horloge;

        Mesh maillage;
        ControleDuHeros herosBranche;
        MaterialPropertyBlock eclat;
        bool colore;
        double debutDeLEclat;

        // L'éclat est en cours entre le geste juste et `dureeDeLEclat` secondes d'horloge audio plus tard.
        public bool EclatEnCours { get; private set; }
        // Le facteur appliqué à l'échelle en x et en z : le battement, multiplié par l'éclat.
        public float Taille { get; private set; } = 1;
        // Le battement au sol, d'après les préférences du joueur que lit le morceau ; caché sans elles.
        public bool BattementAffiche
        {
            get
            {
                var preferences = horloge != null ? horloge.Preferences : null;
                return preferences != null && preferences.BattementAuSol;
            }
        }
        // L'anneau se dessine : l'éclat d'un geste juste est en cours, ou le battement est affiché.
        public bool Allume => Rendu.enabled;

        MeshRenderer rendu;
        MeshRenderer Rendu => rendu != null ? rendu : (rendu = GetComponent<MeshRenderer>());

        void Awake()
        {
            Rendu.enabled = false;
            if (heros == null || horloge == null)
            {
                Debug.LogError("ANNEAU : il manque le héros ou le morceau sur " + name);
                enabled = false;
            }
        }

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void OnDestroy()
        {
            Debrancher();
            Detruire(maillage);
            maillage = null;
        }

        void Update() => Actualiser();

        // S'abonne aux gestes du héros, une seule fois même si on l'appelle deux fois, et se pose sous lui : éteint tant
        // qu'aucun geste juste ne l'allume, sauf battement affiché.
        public void Brancher()
        {
            Debrancher();
            if (heros == null) return;
            Preparer();
            herosBranche = heros;
            herosBranche.UnGesteEstJuge += Recevoir;
            Actualiser();
        }

        void Debrancher()
        {
            if (herosBranche == null) return;
            herosBranche.UnGesteEstJuge -= Recevoir;
            herosBranche = null;
        }

        // Un geste sur le temps fait éclater l'anneau, qui s'allume tout de suite ; hors du temps, rien ne change.
        void Recevoir(GesteDuHeros geste)
        {
            if (!geste.SurLeTemps || horloge == null || !horloge.Commence) return;
            Preparer();
            debutDeLEclat = Instant();
            EclatEnCours = true;
            Actualiser();
        }

        // Pose l'anneau sous le héros, lui donne la taille du battement (affiché) et de l'éclat, sa couleur, et ne
        // l'allume que pendant l'éclat ou quand le battement est affiché.
        public void Actualiser()
        {
            if (heros == null || horloge == null || horloge.reglages == null)
            {
                Rendu.enabled = false;
                return;
            }
            Preparer();
            var r = horloge.reglages;
            bool affiche = BattementAffiche;

            var ici = heros.transform.position;
            transform.position = new Vector3(ici.x, heros.Corps.bounds.min.y + r.hauteurDeLAnneau, ici.z);

            // L'horloge audio se lit une fois par image : le battement et l'éclat voient le même échantillon.
            bool commence = horloge.Commence;
            long echantillons = commence ? horloge.EchantillonsJoues : 0;
            double instant = commence ? horloge.Horloge.Instant(echantillons) : 0;
            float battement = affiche && commence ? Battement(horloge.Horloge, echantillons, r.dureeDuBattement) : 0;
            float taille = 1 + r.amplitudeDuBattement * battement;
            float reste = EclatEnCours ? RestantDeLEclat(instant, r) : 0;
            EclatEnCours = reste > 0;
            if (EclatEnCours) taille *= 1 + r.tailleDeLEclat * reste;
            Taille = taille;
            transform.localScale = new Vector3(taille, 1, taille);
            Peindre(reste);
            Rendu.enabled = affiche || EclatEnCours;
        }

        // L'instant du morceau, lu sur l'horloge audio.
        double Instant() => horloge.Horloge.Instant(horloge.EchantillonsJoues);

        // La part de l'éclat qui reste, de 1 au geste à 0 à la fin ; 0 aussi si l'horloge audio est repartie en arrière.
        float RestantDeLEclat(double instant, ReglagesDuTemps r)
        {
            double ecoule = instant - debutDeLEclat;
            if (ecoule < 0 || ecoule >= r.dureeDeLEclat) return 0;
            return (float)(1 - ecoule / r.dureeDeLEclat);
        }

        // Le battement du temps en cours sur l'horloge `h`, après `echantillons` échantillons joués : 1 pile sur le temps,
        // 0 au bout de `dureeDuBattement` (une part du temps), et 0 avant le premier temps. La phase est la part parcourue
        // entre ce temps et le suivant. Tant que le morceau n'a pas commencé, ou le battement caché, `Actualiser` ne
        // l'appelle pas : l'anneau ne bat pas. Le témoin de la pause bat toujours de cette façon.
        public static float Battement(Horloge h, long echantillons, float dureeDuBattement)
        {
            if (h == null || echantillons < 0 || !(dureeDuBattement > 0)) return 0;
            long k = h.TempsEnCours(echantillons);
            if (k < 0) return 0;
            var carte = h.Carte;
            if (carte.NombreDeTemps >= 0 && k + 1 >= carte.NombreDeTemps) return 0;
            double debut = carte.InstantDuTemps(k);
            double phase = (h.Instant(echantillons) - debut) / (carte.InstantDuTemps(k + 1) - debut);
            if (phase >= dureeDuBattement) return 0;
            float reste = (float)(1 - phase / dureeDuBattement);
            return reste * reste;
        }

        // La couleur de l'éclat va de celle de la matière vers le blanc, en proportion de ce qui reste de l'éclat.
        void Peindre(float reste)
        {
            var rendu = Rendu;
            if (reste <= 0)
            {
                if (!colore) return;
                rendu.SetPropertyBlock(null);
                colore = false;
                return;
            }
            var matiere = rendu.sharedMaterial;
            if (matiere == null) return;
            if (eclat == null) eclat = new MaterialPropertyBlock();
            eclat.SetColor(COULEUR, Color.Lerp(matiere.GetColor(COULEUR), Color.white, reste));
            rendu.SetPropertyBlock(eclat);
            colore = true;
        }

        // Fabrique le maillage une fois, dès que les réglages sont là.
        void Preparer()
        {
            if (maillage == null && horloge != null && horloge.reglages != null) FabriquerLeMaillage(horloge.reglages);
        }

        // Un anneau plat dans le plan XZ, normales vers le haut : deux sommets par segment (le bord extérieur et le
        // bord intérieur), deux triangles par pan, dans le sens des aiguilles d'une montre vu d'en haut.
        void FabriquerLeMaillage(ReglagesDuTemps r)
        {
            int segments = r.segmentsDeLAnneau;
            float exterieur = r.rayonDeLAnneau;
            float interieur = r.rayonDeLAnneau - r.epaisseurDeLAnneau;
            if (segments <= 0 || interieur <= 0 || r.epaisseurDeLAnneau <= 0)
            {
                Debug.LogError("ANNEAU : réglages d'anneau incohérents (segments, rayon, épaisseur) sur " + name);
                return;
            }

            var sommets = new List<Vector3>();
            var normales = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i < segments; i++)
            {
                float angle = i * (Mathf.PI + Mathf.PI) / segments;
                var sens = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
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

            maillage = new Mesh { name = "Anneau du temps" };
            maillage.SetVertices(sommets);
            maillage.SetNormals(normales);
            maillage.SetTriangles(triangles, 0);
            maillage.RecalculateBounds();
            GetComponent<MeshFilter>().sharedMesh = maillage;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
