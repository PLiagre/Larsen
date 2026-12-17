using System.Collections.Generic;
using UnityEngine;

namespace Larsen
{
    // Pose autour du sol le décor de la salle en cours, lu dans `DecorDesSalles`, et retire celui d'avant.
    //   - La salle en cours : `boss` tant que le combat du boss est là ; sinon `halte` quand la salle ou la run est à la
    //     halte ; sinon la salle du départ de la donnée (`salleDuDepart`) quand aucune run n'est partie (avant le cercle,
    //     après la relance) ; sinon le nom du fichier que la salle a chargé. La salle du départ est la première de la run :
    //     entrer dans le cercle ne change pas la salle voulue, et le décor posé au lancement reste.
    //   - Elle se lit à chaque image, après la salle et la run (qui chargent la salle suivante dans leur image) et avant
    //     l'ambiance : le décor change à l'image où la salle se charge.
    //   - Chaque place se pose au sol de la salle (`MarchandDeLaHalte.SolDe`), à x et z du pivot de la salle, tournée de son
    //     angle, dans la boîte de sa clé (côté × hauteur × épaisseur) fois sa taille : le modèle du catalogue du Studio, ramené dans la boîte
    //     (`HabilleurStudio.Ramener`), ou sinon sa forme simple (`FormesDuDecor`). Rien n'a de collision.
    //   - Un feu porte en plus une lumière ponctuelle, sans ombre, à la portée, l'intensité et la hauteur de la donnée.
    //   - Au plus `decorsParSalleAuPlus` places et `feuxParSalleAuPlus` feux se posent ; les suivants non.
    //   - Une salle qui a un enclos (`DecorDesSalles.EnclosDe`) porte en plus ses murets, sous leur propre racine : chaque
    //     enfant de `bords` qui n'est pas une porte a son corps (sa boîte de collision, ou sinon son maillage) découpé le
    //     long de son grand axe en n = ⌈longueur ÷ (côté × taille)⌉ tronçons de `decor:muret`, qui remplissent toute la
    //     longueur. Le bord se lit d'après le pivot de la salle (nord, est, sud, ouest) et donne la taille des tronçons ;
    //     chacun est haut et épais de la boîte de la clé fois cette taille, posé au sol, sa face intérieure sur celle du
    //     corps, épaissi vers l'extérieur. Chaque tronçon prend le modèle du catalogue dans sa boîte, ou sa forme simple,
    //     sans collision : le modèle prend la hauteur et l'épaisseur de la boîte, en gardant leurs proportions entre elles,
    //     et se resserre ou s'allonge à la longueur du tronçon (`HabilleurStudio.RamenerALaLongueur`). Au plus
    //     `muretsAuPlus` tronçons se posent ; au-delà, une phrase le dit une fois au journal.
    //   - Tant que l'enclos est posé, les rendus des bords (hors des portes) sont éteints et leurs corps restent : ils
    //     arrêtent le héros comme avant ; le rendu `sol` prend la matière du sol de l'enclos. Au retrait, les rendus
    //     éteints se rallument et le sol reprend sa matière.
    //   - Une salle sans décor se dit une fois au journal, et rien ne se pose.
    //   - `SalleImposee`, quand elle n'est pas nulle, est la salle voulue avant toute autre : son décor reste posé quelle
    //     que soit la run. Une mesure ou un scénario s'en sert pour garder un décor précis.
    [DefaultExecutionOrder(1)]
    public sealed class PoseurDuDecor : MonoBehaviour
    {
        public const string PREFIXE_RACINE = "Décor de la salle ";
        public const string NOM_LUMIERE = "Lumière du feu";
        public const string PHRASE_SANS_DECOR = "DÉCOR : la salle n'a pas de décor : ";
        public const string PREFIXE_RACINE_DES_MURETS = "Murets de la salle ";
        public const string PHRASE_MURETS_AU_PLUS = "DÉCOR : les murets dépassent muretsAuPlus, les suivants ne se posent pas : ";

        [Tooltip("le décor de chaque salle")]
        public DecorDesSalles decor;
        [Tooltip("les modèles du Studio ; sans lui, chaque clé garde sa forme simple")]
        public CatalogueDesAssetsStudio catalogue;
        [Tooltip("la salle de la scène : son sol, son pivot, le fichier qu'elle a chargé, sa halte")]
        public ControleDeLaSalle salle;
        [Tooltip("la run : sans run partie, c'est le départ")]
        public ControleDeLaRun run;
        [Tooltip("le boss : son combat a son décor")]
        public ControleDuBoss boss;
        [Tooltip("la racine des bords de la salle : un enclos habille de murets chacun de ses enfants qui n'est pas une porte")]
        public Transform bords;
        [Tooltip("le rendu du sol de la salle : un enclos lui donne sa matière")]
        public Renderer sol;

        readonly List<PlaceDuDecor> places = new List<PlaceDuDecor>();
        readonly List<TronconDeMuret> murets = new List<TronconDeMuret>();
        readonly List<Renderer> bordsEteints = new List<Renderer>();
        readonly HashSet<string> muretsAuPlusDits = new HashSet<string>();
        Material matiereDuSolDOrigine;
        readonly List<Transform> poses = new List<Transform>();
        readonly List<Renderer> rendusDesFeux = new List<Renderer>();
        readonly List<Light> lumieresDesFeux = new List<Light>();
        readonly HashSet<string> sansDecorDites = new HashSet<string>();
        bool pose;

        // La salle dont le décor doit rester posé, quelle que soit la run ; nulle, le décor suit la salle en cours.
        public string SalleImposee { get; set; }
        // La salle dont le décor est posé ; nulle avant la première pose.
        public string SalleEnCours { get; private set; }
        // La racine du décor posé ; nulle sans décor.
        public GameObject Racine { get; private set; }
        // Les places posées, dans l'ordre de la donnée, et l'objet de chacune.
        public IReadOnlyList<PlaceDuDecor> Places => places;
        public IReadOnlyList<Transform> Poses => poses;
        // Les rendus des feux posés et leurs lumières.
        public IReadOnlyList<Renderer> RendusDesFeux => rendusDesFeux;
        public IReadOnlyList<Light> LumieresDesFeux => lumieresDesFeux;
        // La racine des murets posés ; nulle sans enclos.
        public GameObject RacineDesMurets { get; private set; }
        // Les tronçons de muret posés, bord par bord dans l'ordre des enfants de `bords`, puis le long de chaque bord.
        public IReadOnlyList<TronconDeMuret> Murets => murets;
        // L'enclos posé ; nul sans enclos.
        public EnclosDUneSalle EnclosPose { get; private set; }
        // La matière du sol hors d'un enclos, celle que le champ de neige continue : celle d'avant l'enclos quand un enclos est
        // posé, sinon celle que le sol porte.
        public Material MatiereDuSolHorsDeLEnclos => matiereDuSolDOrigine != null ? matiereDuSolDOrigine : (sol != null ? sol.sharedMaterial : null);

        void LateUpdate() => Actualiser();

        void OnDestroy() => Retirer();

        // Le nom de la salle dont le décor doit être posé ; nul quand la salle de la run n'a pas de fichier.
        public string SalleVoulue()
        {
            if (SalleImposee != null) return SalleImposee;
            if (boss != null && boss.Combat != null) return DecorDesSalles.BOSS;
            if ((salle != null && salle.EnHalte) || (run != null && run.EnHalte)) return DecorDesSalles.HALTE;
            if (run == null || !run.Partie) return decor != null ? decor.salleDuDepart : null;
            return salle != null && salle.fichier != null ? salle.fichier.name : null;
        }

        // Pose le décor de la salle voulue s'il n'est pas déjà posé.
        public void Actualiser()
        {
            string voulue = SalleVoulue();
            if (pose && voulue == SalleEnCours) return;
            Poser(voulue);
        }

        // Retire le décor posé et pose celui de la salle `nom`. Faux, rien de posé, sans donnée, sans salle, ou quand la
        // salle n'a pas de décor.
        public bool Poser(string nom)
        {
            Retirer();
            pose = true;
            SalleEnCours = nom;
            var decorDeLaSalle = decor != null ? decor.DecorDe(nom) : null;
            if (decorDeLaSalle == null || decorDeLaSalle.places == null || salle == null)
            {
                if (decor != null && salle != null && sansDecorDites.Add(nom ?? "")) Debug.LogWarning(PHRASE_SANS_DECOR + (nom ?? "(aucun fichier)"));
                return false;
            }

            Racine = new GameObject(PREFIXE_RACINE + nom);
            Racine.transform.SetParent(transform, false);
            var pivot = salle.transform.position;
            float niveauDuSol = MarchandDeLaHalte.SolDe(salle);
            int feux = 0;
            foreach (var place in decorDeLaSalle.places)
            {
                if (places.Count >= decor.decorsParSalleAuPlus) break;
                if (place == null) continue;
                var gabarit = decor.GabaritDe(place.cle);
                if (gabarit == null || !(place.taille > 0)) continue;
                bool feu = place.cle == FormesDuDecor.CLE_FEU;
                if (feu && feux >= decor.feuxParSalleAuPlus) continue;

                var objet = new GameObject(place.cle + " " + (places.Count + 1)).transform;
                objet.SetParent(Racine.transform, false);
                objet.position = new Vector3(pivot.x + place.x, niveauDuSol, pivot.z + place.z);
                objet.rotation = Quaternion.Euler(0, place.angle, 0);
                Habiller(objet, place.cle, place.taille, decor, catalogue, out var lumiere);
                places.Add(place);
                poses.Add(objet);
                if (!feu) continue;

                feux++;
                rendusDesFeux.AddRange(objet.GetComponentsInChildren<Renderer>(true));
                lumieresDesFeux.Add(lumiere);
            }
            PoserLEnclos(nom, pivot, niveauDuSol);
            return true;
        }

        // Pose l'enclos de la salle `nom`, s'il en a un : la matière du sol, les rendus des bords éteints, et les murets de
        // chaque bord qui n'est pas une porte.
        void PoserLEnclos(string nom, Vector3 pivot, float niveauDuSol)
        {
            var enclos = decor.EnclosDe(nom);
            if (enclos == null) return;
            EnclosPose = enclos;
            if (sol != null && enclos.matiereDuSol != null)
            {
                matiereDuSolDOrigine = sol.sharedMaterial;
                sol.sharedMaterial = enclos.matiereDuSol;
            }
            var gabarit = decor.GabaritDe(FormesDuDecor.CLE_MURET);
            if (bords == null || gabarit == null) return;

            RacineDesMurets = new GameObject(PREFIXE_RACINE_DES_MURETS + nom);
            RacineDesMurets.transform.SetParent(transform, false);
            bool plafondAtteint = false;
            foreach (Transform enfant in bords)
            {
                if (enfant.GetComponentInChildren<Porte>(true) != null) continue;
                foreach (var rendu in enfant.GetComponentsInChildren<Renderer>(true))
                {
                    if (!rendu.enabled) continue;
                    rendu.enabled = false;
                    bordsEteints.Add(rendu);
                }
                if (!BoiteDuCorps(enfant, out var corps)) continue;

                bool leLongDeX = corps.size.x >= corps.size.z;
                var bord = leLongDeX ? (corps.center.z > pivot.z ? BordDeLEnclos.Nord : BordDeLEnclos.Sud)
                                     : (corps.center.x > pivot.x ? BordDeLEnclos.Est : BordDeLEnclos.Ouest);
                float taille = DecorDesSalles.TailleDuBord(enclos, bord);
                if (!(taille > 0)) continue;
                float longueur = leLongDeX ? corps.size.x : corps.size.z;
                var nominale = gabarit.Boite(taille);
                int n = Mathf.Max(1, Mathf.CeilToInt(longueur / nominale.x - TOLERANCE_DU_DECOUPAGE));
                var boite = new Vector3(longueur / n, nominale.y, nominale.z);
                // La face intérieure du corps, celle qui regarde le pivot, et le sens qui va vers l'extérieur.
                float interieure, versLExterieur;
                switch (bord)
                {
                    case BordDeLEnclos.Nord: interieure = corps.min.z; versLExterieur = 1; break;
                    case BordDeLEnclos.Sud: interieure = corps.max.z; versLExterieur = -1; break;
                    case BordDeLEnclos.Est: interieure = corps.min.x; versLExterieur = 1; break;
                    default: interieure = corps.max.x; versLExterieur = -1; break;
                }
                float travers = interieure + versLExterieur * boite.z / 2;
                float debut = leLongDeX ? corps.min.x : corps.min.z;
                for (int i = 0; i < n; i++)
                {
                    if (murets.Count >= decor.muretsAuPlus)
                    {
                        plafondAtteint = true;
                        break;
                    }
                    float le = debut + (i + 0.5f) * boite.x;
                    var objet = new GameObject(FormesDuDecor.CLE_MURET + " " + (murets.Count + 1)).transform;
                    objet.SetParent(RacineDesMurets.transform, false);
                    objet.position = leLongDeX ? new Vector3(le, niveauDuSol, travers) : new Vector3(travers, niveauDuSol, le);
                    objet.rotation = leLongDeX ? Quaternion.identity : Quaternion.Euler(0, ANGLE_D_UN_BORD_LE_LONG_DE_Z, 0);
                    Habiller(objet, FormesDuDecor.CLE_MURET, boite, decor, catalogue, out _);
                    murets.Add(new TronconDeMuret { objet = objet, bord = bord, corps = enfant, boite = boite });
                }
            }
            if (plafondAtteint && muretsAuPlusDits.Add(nom ?? "")) Debug.LogWarning(PHRASE_MURETS_AU_PLUS + nom);
        }

        // La boîte, dans le monde, du corps d'un bord : sa boîte de collision, même éteinte, ou sinon son maillage. Faux sans
        // l'une ni l'autre.
        public static bool BoiteDuCorps(Transform bord, out Bounds boite)
        {
            boite = default;
            Bounds locale;
            var collision = bord.GetComponent<BoxCollider>();
            var maillage = bord.GetComponent<MeshFilter>();
            if (collision != null) locale = new Bounds(collision.center, collision.size);
            else if (maillage != null && maillage.sharedMesh != null) locale = maillage.sharedMesh.bounds;
            else return false;
            for (int i = 0; i < 8; i++)
            {
                var signe = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                var coin = bord.TransformPoint(locale.center + Vector3.Scale(locale.extents, signe));
                if (i == 0) boite = new Bounds(coin, Vector3.zero);
                else boite.Encapsulate(coin);
            }
            return true;
        }

        // Habille `objet`, posé au sol, de la clé `cle` dans la boîte de son gabarit fois `taille` : le modèle du catalogue
        // du Studio ramené dans la boîte, ou sinon sa forme simple. Un feu porte en plus sa lumière ponctuelle, sans ombre, à
        // la portée, l'intensité et la hauteur de `decor`, rendue dans `lumiere` (nulle hors d'un feu). Faux, rien de posé,
        // sans gabarit pour la clé ou sans taille au-dessus de 0. Le poseur et le marchand de la halte la partagent.
        public static bool Habiller(Transform objet, string cle, float taille, DecorDesSalles decor, CatalogueDesAssetsStudio catalogue, out Light lumiere)
        {
            lumiere = null;
            var gabarit = decor != null ? decor.GabaritDe(cle) : null;
            if (gabarit == null || !(taille > 0)) return false;
            return Habiller(objet, cle, gabarit.Boite(taille), decor, catalogue, out lumiere);
        }

        // Habille `objet`, posé au sol, de la clé `cle` dans la boîte `boite` (en mètres, x × y × z dans le repère de
        // l'objet) : le modèle du catalogue ramené dans la boîte, ou sinon la forme simple de la clé dans la matière de son
        // gabarit ; un feu porte en plus sa lumière. Faux, rien de posé, sans gabarit pour la clé ou sans boîte au-dessus de
        // 0 sur chaque axe. Un tronçon de muret, dont la boîte suit le bord qu'il habille, la prend.
        public static bool Habiller(Transform objet, string cle, Vector3 boite, DecorDesSalles decor, CatalogueDesAssetsStudio catalogue, out Light lumiere)
        {
            lumiere = null;
            var gabarit = decor != null ? decor.GabaritDe(cle) : null;
            if (objet == null || gabarit == null || !(boite.x > 0) || !(boite.y > 0) || !(boite.z > 0)) return false;
            var modele = catalogue != null ? catalogue.ModeleObjet(cle) : null;
            // Un tronçon de muret prend la hauteur et l'épaisseur de sa boîte, et se resserre à la longueur du tronçon ; une
            // place garde les proportions de son modèle.
            var pose = modele == null ? null
                : cle == FormesDuDecor.CLE_MURET ? HabilleurStudio.RamenerALaLongueur(objet, modele, boite, Vector3.zero)
                : HabilleurStudio.Ramener(objet, modele, boite, Vector3.zero);
            if (pose == null) FormesDuDecor.Fabriquer(cle, objet, boite, gabarit.matiere);
            if (cle != FormesDuDecor.CLE_FEU) return true;

            var porteur = new GameObject(NOM_LUMIERE).transform;
            porteur.SetParent(objet, false);
            porteur.localPosition = new Vector3(0, decor.hauteurDeLaLumiereDUnFeu, 0);
            lumiere = porteur.gameObject.AddComponent<Light>();
            lumiere.type = LightType.Point;
            lumiere.shadows = LightShadows.None;
            lumiere.range = decor.porteeDUnFeu;
            lumiere.intensity = decor.intensiteDUnFeu;
            if (gabarit.matiere != null && gabarit.matiere.HasProperty("_EmissionColor")) lumiere.color = gabarit.matiere.GetColor("_EmissionColor");
            return true;
        }

        // Retire le décor posé, ses places et ses murets : les rendus des bords éteints se rallument et le sol reprend sa
        // matière. En jeu, la destruction attend la fin de l'image : une racine est d'abord cachée.
        void Retirer()
        {
            places.Clear();
            poses.Clear();
            rendusDesFeux.Clear();
            lumieresDesFeux.Clear();
            murets.Clear();
            foreach (var rendu in bordsEteints)
                if (rendu != null) rendu.enabled = true;
            bordsEteints.Clear();
            if (sol != null && matiereDuSolDOrigine != null) sol.sharedMaterial = matiereDuSolDOrigine;
            matiereDuSolDOrigine = null;
            EnclosPose = null;
            Detruire(RacineDesMurets);
            RacineDesMurets = null;
            Detruire(Racine);
            Racine = null;
        }

        static void Detruire(GameObject racine)
        {
            if (racine == null) return;
            if (Application.isPlaying)
            {
                racine.SetActive(false);
                Destroy(racine);
            }
            else DestroyImmediate(racine);
        }

        // Le découpage d'un bord : une longueur à un millième près d'un multiple de la longueur d'un tronçon n'en demande
        // pas un de plus.
        const float TOLERANCE_DU_DECOUPAGE = 1e-3f;
        // L'angle d'un tronçon posé le long d'un bord dirigé selon z : sa longueur, en x dans son repère, suit le bord.
        const float ANGLE_D_UN_BORD_LE_LONG_DE_Z = 90f;
    }

    // Un tronçon de muret posé : son objet, le bord de l'enclos qu'il habille, le corps de ce bord, et sa boîte (longueur
    // en x, hauteur, épaisseur en z, dans son repère).
    public sealed class TronconDeMuret
    {
        public Transform objet;
        public BordDeLEnclos bord;
        public Transform corps;
        public Vector3 boite;
    }
}
