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
    //   - Une salle sans décor se dit une fois au journal, et rien ne se pose.
    //   - `SalleImposee`, quand elle n'est pas nulle, est la salle voulue avant toute autre : son décor reste posé quelle
    //     que soit la run. Une mesure ou un scénario s'en sert pour garder un décor précis.
    [DefaultExecutionOrder(1)]
    public sealed class PoseurDuDecor : MonoBehaviour
    {
        public const string PREFIXE_RACINE = "Décor de la salle ";
        public const string NOM_LUMIERE = "Lumière du feu";
        public const string PHRASE_SANS_DECOR = "DÉCOR : la salle n'a pas de décor : ";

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

        readonly List<PlaceDuDecor> places = new List<PlaceDuDecor>();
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
            float sol = MarchandDeLaHalte.SolDe(salle);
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
                objet.position = new Vector3(pivot.x + place.x, sol, pivot.z + place.z);
                objet.rotation = Quaternion.Euler(0, place.angle, 0);
                Habiller(objet, place.cle, place.taille, decor, catalogue, out var lumiere);
                places.Add(place);
                poses.Add(objet);
                if (!feu) continue;

                feux++;
                rendusDesFeux.AddRange(objet.GetComponentsInChildren<Renderer>(true));
                lumieresDesFeux.Add(lumiere);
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
            if (modele == null || HabilleurStudio.Ramener(objet, modele, boite, Vector3.zero) == null)
                FormesDuDecor.Fabriquer(cle, objet, boite, gabarit.matiere);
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

        // Retire le décor posé. En jeu, la destruction attend la fin de l'image : la racine est d'abord cachée.
        void Retirer()
        {
            places.Clear();
            poses.Clear();
            rendusDesFeux.Clear();
            lumieresDesFeux.Clear();
            if (Racine == null) return;
            if (Application.isPlaying)
            {
                Racine.SetActive(false);
                Destroy(Racine);
            }
            else DestroyImmediate(Racine);
            Racine = null;
        }
    }
}
