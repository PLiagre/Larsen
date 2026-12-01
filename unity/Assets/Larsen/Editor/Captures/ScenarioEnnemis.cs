using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Les trois ennemis (groupe « ennemis » : `-larsenScenario ennemis`), fabriqués par le catalogue :
    //   - « cote-a-cote » : le contact, le tireur et le lourd en rang, face à la caméra, pour comparer leurs silhouettes ;
    //   - « annonce-du-contact », « annonce-du-lourd » : l'ennemi à portée du héros, sa zone en disque à moitié remplie ;
    //   - « annonce-du-tireur » : le tireur à distance, son couloir vers le héros presque plein, et le trait du tir à
    //     mi-course, parti sur le contretemps.
    // L'horloge audio est figée : la zone et le trait, qui ne lisent qu'elle, ne dépendent pas de la cadence de la
    // capture, et aucun coup ne frappe. Chaque scénario range les ennemis du scénario d'avant.
    static class ScenarioEnnemis
    {
        const string CHEMIN_DU_CATALOGUE = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        static readonly string[] TYPES = { "contact", "tireur", "lourd" };
        const int IMAGES_DE_POSE = 10;
        const int FREQUENCE = 48000;
        // Le temps du morceau au milieu duquel l'ennemi décide son attaque.
        const int TEMPS_DE_LA_DECISION = 8;
        // L'écart entre deux ennemis du rang, et le recul de la caméra devant lui.
        const float ECART_DU_RANG_M = 3f;
        const float DECALAGE_DU_RANG_M = 2f;
        const float RECUL_DU_RANG_M = 15f;
        // La caméra vise à gauche du rang : il se voit à droite du panneau des commandes.
        const float DECALAGE_DE_LA_CAMERA_M = 1.5f;
        const float RECUL_DE_L_ANNONCE_M = 13f;
        // Un ennemi de mêlée se pose à cette part de sa portée de déclenchement ; le tireur, à cette distance du héros.
        const float PART_DE_LA_PORTEE = 0.8f;
        const float DISTANCE_DU_TIREUR_M = 6f;
        const float TOLERANCE = 0.01f;

        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        static readonly List<ControleDeLEnnemi> fabriques = new List<ControleDeLEnnemi>();

        static CatalogueDesEnnemis Catalogue()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            if (catalogue == null) throw new InvalidOperationException("le catalogue des ennemis n'est pas à " + CHEMIN_DU_CATALOGUE);
            var fautes = catalogue.Fautes();
            if (fautes.Count > 0) throw new InvalidOperationException("le catalogue des ennemis est incomplet :\n" + string.Join("\n", fautes));
            return catalogue;
        }

        // Range les ennemis qu'un scénario précédent a fabriqués.
        static void Ranger()
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var ennemi in fabriques)
                if (ennemi != null) Object.Destroy(ennemi.gameObject);
            fabriques.Clear();
        }

        [ScenarioDeCapture("ennemis", "cote-a-cote")]
        static IEnumerator CoteACote(Camera camera)
        {
            Ranger();
            Time.timeScale = 0f;
            var catalogue = Catalogue();
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var versLaCamera = -Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            // Le rang se pose au milieu de l'arène, là où se tenait le héros, décalé vers la droite pour sortir du panneau
            // des commandes ; le héros passe derrière la caméra : seules les trois silhouettes se comparent.
            var milieu = new Vector3(controle.transform.position.x, 0, controle.transform.position.z) + droite * DECALAGE_DU_RANG_M;
            controle.Placer(controle.transform.position + versLaCamera * (RECUL_DU_RANG_M + RECUL_DU_RANG_M));
            Physics.SyncTransforms();
            for (int i = 0; i < TYPES.Length; i++)
            {
                var auSol = milieu + droite * ((i - (TYPES.Length - 1) / 2f) * ECART_DU_RANG_M);
                fabriques.Add(catalogue.Fabriquer(TYPES[i], auSol, controle, horloge, versLaCamera + droite / 2));
            }
            camera.transform.position = milieu - droite * DECALAGE_DE_LA_CAMERA_M + Vector3.up - camera.transform.forward * RECUL_DU_RANG_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (fabriques.Count != TYPES.Length) throw new InvalidOperationException("le rang n'a pas ses " + TYPES.Length + " ennemis");
            foreach (var ennemi in fabriques)
            {
                if (ennemi.Eveille) throw new InvalidOperationException("l'ennemi " + ennemi.reglages.type + " du rang s'est éveillé");
                bool modeleStudio = ennemi.transform.Find(HabilleurStudio.NOM_MODELE) != null;
                int rendusActifs = ennemi.GetComponentsInChildren<Renderer>().Length;
                if (modeleStudio ? rendusActifs == 0 : rendusActifs != ennemi.reglages.silhouette.Length)
                    throw new InvalidOperationException("la silhouette du " + ennemi.reglages.type + " n'a pas toutes ses formes");
                var ecran = camera.WorldToViewportPoint(ennemi.transform.position);
                if (ecran.z <= 0 || ecran.x < 0 || ecran.x > 1 || ecran.y < 0 || ecran.y > 1)
                    throw new InvalidOperationException("l'ennemi " + ennemi.reglages.type + " est hors de la photo : " + ecran);
            }
        }

        [ScenarioDeCapture("ennemis", "annonce-du-contact")]
        static IEnumerator AnnonceDuContact(Camera camera) => Annonce(camera, "contact");

        [ScenarioDeCapture("ennemis", "annonce-du-lourd")]
        static IEnumerator AnnonceDuLourd(Camera camera) => Annonce(camera, "lourd");

        [ScenarioDeCapture("ennemis", "annonce-du-tireur")]
        static IEnumerator AnnonceDuTireur(Camera camera) => Annonce(camera, "tireur");

        // L'ennemi du type `type`, éveillé, à portée du héros, photographié pendant son annonce : à mi-annonce pour un coup
        // de mêlée, à mi-course du trait pour un tir.
        static IEnumerator Annonce(Camera camera, string type)
        {
            Ranger();
            Time.timeScale = 0f;
            var catalogue = Catalogue();
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();

            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            var reglages = catalogue.Trouver(type);
            bool tir = reglages.avanceDuDepart > 0;
            float distance = tir ? DISTANCE_DU_TIREUR_M : reglages.porteeDeDeclenchement * PART_DE_LA_PORTEE;
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var ici = controle.transform.position;
            var auSol = new Vector3(ici.x, 0, ici.z) + droite * distance;
            var ennemi = catalogue.Fabriquer(type, auSol, controle, horloge, -droite);
            fabriques.Add(ennemi);
            ennemi.Automate.Eveiller();
            Physics.SyncTransforms();

            source.TempsDsp = horloge.Depart + (TEMPS_DE_LA_DECISION + 0.5) * duree;
            yield return null;
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("le " + type + " n'annonce pas son coup : " + ennemi.Automate.Etat);
            var attaque = ennemi.Automate.Attaque;
            if (!MotifDeLEnnemi.Contient(attaque.Frappe, reglages.periodeDuMotif, reglages.tempsDuMotif))
                throw new InvalidOperationException("le " + type + " frappe au temps " + attaque.Frappe + ", hors de son motif");

            double instant = tir ? attaque.Frappe - reglages.avanceDuDepart / 2 : (attaque.Debut + attaque.Frappe) / 2.0;
            source.TempsDsp = horloge.Depart + instant * duree;
            camera.transform.position = (ici + ennemi.transform.position) / 2f - camera.transform.forward * RECUL_DE_L_ANNONCE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            var zone = ennemi.Zone;
            if (!zone.Visible) throw new InvalidOperationException("la zone du " + type + " ne se voit pas pendant son annonce");
            if (!attaque.Touche(new Vector2(ici.x, ici.z), controle.Corps.radius)) throw new InvalidOperationException("le héros n'est pas dans la zone du " + type);
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("le coup du " + type + " a frappé pendant la pose");
            if (zone.RenduDuContour.sharedMaterial != catalogue.matiereDuDanger) throw new InvalidOperationException("la zone du " + type + " n'a pas la couleur du danger");
            if (tir)
            {
                if (!zone.TraitVisible) throw new InvalidOperationException("le trait du tir ne se voit pas entre son départ et sa frappe");
                if (Mathf.Abs(zone.AvanceeDuTrait - reglages.longueurDeLaZone / 2f) > TOLERANCE)
                    throw new InvalidOperationException("le trait n'est pas à mi-course : " + zone.AvanceeDuTrait + " m");
            }
            else if (Mathf.Abs(zone.RayonDuRemplissage - reglages.rayonDeLaZone / 2f) > TOLERANCE)
                throw new InvalidOperationException("la zone du " + type + " n'est pas à moitié remplie : " + zone.RayonDuRemplissage + " m");
        }

        static T Retrouver<T>() where T : Object
        {
            var trouve = Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
