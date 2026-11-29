using System;
using System.Collections;
using UnityEngine;

namespace Larsen.Captures
{
    // L'ennemi qui annonce son coup (groupe « ennemi » : `-larsenScenario ennemi`) : un ennemi de contact, fabriqué par
    // le catalogue de la salle, à portée du héros, sa zone au sol à demi remplie, couleur du danger, et le héros dedans.
    // L'horloge audio est figée à mi-annonce : la zone, qui ne lit que l'horloge audio, reste à moitié quelle que soit la
    // cadence de la capture, et le coup ne frappe pas. La salle, elle, attend : le héros n'entre pas dans son cercle.
    static class ScenarioEnnemi
    {
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le milieu héros-ennemi :
        // à cette distance, l'ennemi, le héros et toute la zone remplissent le milieu de l'image.
        const float DISTANCE_M = 11f;
        const int IMAGES_DE_POSE = 10;
        // Le temps du morceau où l'annonce commence, et la fréquence de l'horloge audio figée.
        const int TEMPS_DU_DEBUT = 8;
        const int FREQUENCE = 48000;
        // L'ennemi se pose à cette part de sa portée de déclenchement : il frappe sans approcher, et sa zone couvre le héros.
        const float PART_DE_LA_PORTEE = 0.8f;
        const float TOLERANCE = 0.01f;

        // Une horloge audio arrêtée là où le scénario la pose.
        sealed class SourceAudioFigee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        [ScenarioDeCapture("ennemi", "zone")]
        static IEnumerator Zone(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var horloge = Retrouver<HorlogeDuMorceau>();

            // Le temps du jeu se fige : le héros ne bouge plus, et l'ennemi, planté pendant son annonce, ne lit que
            // l'horloge audio.
            Time.timeScale = 0f;

            // Le morceau repart sur une horloge audio figée, avec les préférences de départ : le fichier du joueur ne
            // déplace pas la fenêtre de la photo.
            var source = new SourceAudioFigee { TempsDsp = 1 };
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(horloge.reglages, null));
            if (!horloge.Demarrer(source)) throw new InvalidOperationException("le morceau ne part pas");
            // La musique se tait : l'horloge figée ne doit pas se recaler sur une source qui, elle, avancerait.
            horloge.Taire();
            double duree = 60.0 / horloge.reglages.tempo;

            // L'ennemi, frais, à portée du héros ; il décide son attaque au milieu du temps qui précède le début.
            var versLaCamera = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var ennemi = PoserUnContact(controle, horloge, versLaCamera, PART_DE_LA_PORTEE);
            var zone = ennemi.Zone;
            if (zone == null || zone.ennemi != ennemi) throw new InvalidOperationException("l'ennemi fabriqué n'a pas sa zone du danger");
            Physics.SyncTransforms();
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT - 0.5) * duree;
            yield return null;
            if (ennemi.Automate.Etat != EtatDeLEnnemi.Annonce) throw new InvalidOperationException("l'ennemi n'annonce pas son coup : " + ennemi.Automate.Etat);
            if (ennemi.Automate.Attaque.Debut != TEMPS_DU_DEBUT) throw new InvalidOperationException("l'annonce ne commence pas au temps " + TEMPS_DU_DEBUT);

            // Mi-annonce : la zone est à moitié remplie.
            source.TempsDsp = horloge.Depart + (TEMPS_DU_DEBUT + ennemi.reglages.tempsDAnnonce / 2.0) * duree;
            camera.transform.position = (controle.transform.position + ennemi.transform.position) / 2f - camera.transform.forward * DISTANCE_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            if (!zone.Visible) throw new InvalidOperationException("la zone ne se voit pas à mi-annonce");
            float moitie = ennemi.reglages.rayonDeLaZone / 2f;
            if (Mathf.Abs(zone.RayonDuRemplissage - moitie) > TOLERANCE)
                throw new InvalidOperationException("la zone n'est pas à moitié remplie : " + zone.RayonDuRemplissage + " m au lieu de " + moitie);
            var ou = controle.transform.position;
            if (!ennemi.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius)) throw new InvalidOperationException("le héros n'est pas dans la zone");
            if (ennemi.CoupsResolus != 0) throw new InvalidOperationException("le coup a frappé pendant la pose");
        }

        const string TYPE_DU_CONTACT = "contact";

        // Fabrique un ennemi de contact avec le catalogue de la salle, au sol, dans la direction `vers` du héros, à `part`
        // de sa portée de déclenchement : il frappe sans approcher, et sa zone couvre le héros. La scène ne pose aucun
        // ennemi : en jeu, ils n'entrent que par les vagues.
        internal static ControleDeLEnnemi PoserUnContact(ControleDuHeros controle, HorlogeDuMorceau horloge, Vector3 vers, float part)
        {
            var salle = Retrouver<ControleDeLaSalle>();
            if (salle.catalogue == null) throw new InvalidOperationException("la salle de la scène n'a pas de catalogue des ennemis");
            var reglages = salle.catalogue.Trouver(TYPE_DU_CONTACT);
            if (reglages == null) throw new InvalidOperationException("le catalogue ne connaît pas le type « " + TYPE_DU_CONTACT + " »");
            var ici = controle.transform.position;
            var auSol = new Vector3(ici.x, 0, ici.z) + vers.normalized * (reglages.porteeDeDeclenchement * part);
            return salle.catalogue.Fabriquer(reglages, auSol, controle, horloge, -vers);
        }

        // Met de côté les ennemis qu'un scénario a fabriqués et leurs zones, pour les scénarios qui montrent autre chose :
        // ils ne viennent ni frapper le héros ni dessiner leur zone dans leur photo. Ce qu'un scénario pose reste dans la
        // scène pour les suivants du groupe.
        internal static void MettreLEnnemiDeCote()
        {
            foreach (var ennemi in UnityEngine.Object.FindObjectsByType<ControleDeLEnnemi>(FindObjectsSortMode.None))
                ennemi.gameObject.SetActive(false);
            foreach (var zone in UnityEngine.Object.FindObjectsByType<ZoneDuDanger>(FindObjectsSortMode.None))
                zone.gameObject.SetActive(false);
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }
    }
}
