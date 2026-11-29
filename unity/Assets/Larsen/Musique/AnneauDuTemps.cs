using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;

namespace Larsen
{
    // L'anneau du temps sous le héros : un anneau plat qui le suit et bat sur chaque temps du morceau.
    //   - Il suit le héros en x et en z, et se tient juste au-dessus de ses pieds.
    //   - Il bat : sa taille grandit au temps puis revient au repos, selon la phase entre deux temps lue sur l'horloge
    //     audio du morceau, jamais sur les images. Sans morceau qui joue, ou avant le premier temps, il reste au repos.
    //   - Un geste jugé sur le temps (`UnGesteEstJuge`) le fait éclater, plus grand et blanchi le temps d'un éclat
    //     mesuré lui aussi sur l'horloge audio, et joue le son de réussite. Un geste hors du temps ne change rien.
    // Le maillage et le son sont fabriqués une fois, à la première image où l'horloge du morceau joue.
    // Tous les chiffres viennent des réglages du temps de `horloge`.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer), typeof(AudioSource))]
    public sealed class AnneauDuTemps : MonoBehaviour
    {
        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        public ControleDuHeros heros;
        public HorlogeDuMorceau horloge;

        Mesh maillage;
        AudioClip clip;
        ControleDuHeros herosBranche;
        MaterialPropertyBlock eclat;
        bool colore;
        double debutDeLEclat;

        // L'éclat est en cours entre le geste juste et `dureeDeLEclat` secondes d'horloge audio plus tard.
        public bool EclatEnCours { get; private set; }
        // Le facteur appliqué à l'échelle en x et en z : le battement, multiplié par l'éclat.
        public float Taille { get; private set; } = 1;
        public int SonsJoues { get; private set; }
        public AudioClip ClipDeReussite => clip;

        MeshRenderer rendu;
        MeshRenderer Rendu => rendu != null ? rendu : (rendu = GetComponent<MeshRenderer>());

        void Awake()
        {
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
            Detruire(clip);
            clip = null;
        }

        void Update() => Actualiser();

        // S'abonne aux gestes du héros, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            Debrancher();
            if (heros == null) return;
            Preparer();
            herosBranche = heros;
            herosBranche.UnGesteEstJuge += Recevoir;
        }

        void Debrancher()
        {
            if (herosBranche == null) return;
            herosBranche.UnGesteEstJuge -= Recevoir;
            herosBranche = null;
        }

        // Un geste sur le temps fait éclater l'anneau et sonner la réussite ; hors du temps, rien ne change.
        void Recevoir(GesteDuHeros geste)
        {
            if (!geste.SurLeTemps || horloge == null || !horloge.Commence) return;
            Preparer();
            debutDeLEclat = Instant();
            EclatEnCours = true;
            if (clip != null)
            {
                GetComponent<AudioSource>().PlayOneShot(clip);
                SonsJoues++;
            }
            Actualiser();
        }

        // Pose l'anneau sous le héros, lui donne la taille du battement et de l'éclat, et sa couleur.
        public void Actualiser()
        {
            if (heros == null || horloge == null || horloge.reglages == null) return;
            Preparer();
            var r = horloge.reglages;

            var ici = heros.transform.position;
            transform.position = new Vector3(ici.x, heros.Corps.bounds.min.y + r.hauteurDeLAnneau, ici.z);

            // L'horloge audio se lit une fois par image : le battement et l'éclat voient le même échantillon.
            bool commence = horloge.Commence;
            long echantillons = commence ? horloge.EchantillonsJoues : 0;
            double instant = commence ? horloge.Horloge.Instant(echantillons) : 0;
            float taille = 1 + r.amplitudeDuBattement * (commence ? Battement(horloge.Horloge, echantillons, r.dureeDuBattement) : 0);
            float reste = EclatEnCours ? RestantDeLEclat(instant, r) : 0;
            EclatEnCours = reste > 0;
            if (EclatEnCours) taille *= 1 + r.tailleDeLEclat * reste;
            Taille = taille;
            transform.localScale = new Vector3(taille, 1, taille);
            Peindre(reste);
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
        // entre ce temps et le suivant. Tant que le morceau n'a pas commencé, `Actualiser` ne l'appelle pas : l'anneau ne
        // bat pas. Le témoin de la pause bat de la même façon.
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

        // Fabrique le maillage tout de suite, et le son dès que l'horloge du morceau joue : sa fréquence est celle de
        // la sortie audio.
        void Preparer()
        {
            if (maillage == null && horloge != null && horloge.reglages != null) FabriquerLeMaillage(horloge.reglages);
            if (clip == null && horloge != null && horloge.Joue) FabriquerLeSon();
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

        void FabriquerLeSon()
        {
            int frequence = horloge.Horloge.Frequence;
            var donnees = SonDeReussite.Fabriquer(horloge.reglages.RecetteDeLaReussite(), frequence);
            clip = AudioClip.Create("Réussite", donnees.Length, 1, frequence, false);
            clip.SetData(donnees, 0);
            GetComponent<AudioSource>().playOnAwake = false;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
