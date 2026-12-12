using System;
using System.Collections;
using UnityEngine;

namespace Larsen.Captures
{
    // Le héros en scène (groupe « heros » : `-larsenScenario heros`) : l'arène vue en entier avec le héros face au
    // mannequin, puis le coup qui le touche. Les deux se jouent dans l'ordre de leur nom : « arene » pose le héros à
    // portée, « frappe » joue le coup à partir de là.
    static class ScenarioHeros
    {
        // La caméra garde sa rotation de la scène et recule le long de son axe de visée, vers le milieu héros-mannequin.
        // Champ de vision vertical de 30°, image de 16:9 : à cette distance, les quatre coins du sol de 20 × 20 m
        // tiennent dans l'image avec de la marge.
        const float DISTANCE_DE_L_ARENE_M = 58f;
        const float DISTANCE_DU_COUP_M = 12f;
        const int IMAGES_DE_POSE = 10;
        const int IMAGES_DE_RECUL = 5;
        const int IMAGES_MAX_POUR_TOUCHER = 300;
        // Le pas que le scénario donne au héros à chaque image, le temps du jeu figé : une image à soixante par
        // seconde.
        const float PAS_DU_HEROS_S = 1f / 60f;

        // Le héros face au mannequin, à portée de coup, et toute l'arène dans l'image.
        [ScenarioDeCapture("heros", "arene")]
        static IEnumerator Arene(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();
            var reglages = controle.reglages;
            if (reglages == null) throw new InvalidOperationException("le héros n'a pas de réglages");

            // De centre à centre : à mi-chemin entre le contact des deux corps et le bout de la portée du coup.
            float contact = controle.Corps.radius + mannequin.Rayon;
            float bout = AttaqueDuHeros.DeLaSuite(reglages, 0).portee + mannequin.Rayon;
            float distance = (contact + bout) / 2f;

            var versLeHeros = controle.transform.position - mannequin.transform.position;
            versLeHeros.y = 0f;
            if (versLeHeros == Vector3.zero) versLeHeros = -Vector3.forward;
            var position = mannequin.transform.position + versLeHeros.normalized * distance;
            position.y = controle.transform.position.y;
            controle.Placer(position);
            Physics.SyncTransforms();

            Reculer(camera, Milieu(controle, mannequin), DISTANCE_DE_L_ARENE_M);
            // Quelques images : les ombres se recalculent et la caméra suit le héros depuis sa nouvelle place.
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        // Le héros frappe le mannequin : la photo est celle de l'impact. La caméra se rapproche, puis le temps du jeu
        // se fige (`Time.timeScale = 0`, donc `Time.deltaTime` vaut zéro) et le scénario mène le héros lui-même, d'un
        // pas fixe par image, jusqu'au coup qui touche. La photo se prend trois images plus tard : à la cadence de la
        // capture, l'éclat du héros, l'éclair du mannequin et l'arrêt sur image seraient éteints d'ici là ; le temps
        // figé les garde tels qu'à l'impact, quelle que soit cette cadence. La capture sort du Play ensuite, ce qui
        // rend le temps au jeu.
        [ScenarioDeCapture("heros", "frappe")]
        static IEnumerator Frappe(Camera camera)
        {
            var controle = Retrouver<ControleDuHeros>();
            var mannequin = Retrouver<Mannequin>();

            Reculer(camera, Milieu(controle, mannequin), DISTANCE_DU_COUP_M);
            for (int i = 0; i < IMAGES_DE_RECUL; i++)
                yield return null;

            Time.timeScale = 0f;
            int avant = mannequin.CoupsRecus;
            var vers = mannequin.transform.position - controle.transform.position;
            if (!controle.Commander(ActionDuHeros.Attaque, new Vector2(vers.x, vers.z)))
                throw new InvalidOperationException("l'attaque du héros ne part pas");

            int images = 0;
            while (mannequin.CoupsRecus <= avant)
            {
                if (++images > IMAGES_MAX_POUR_TOUCHER)
                    throw new InvalidOperationException("le coup n'a pas touché le mannequin en " + IMAGES_MAX_POUR_TOUCHER + " images");
                controle.Avancer(PAS_DU_HEROS_S);
                yield return null;
            }

            if (!controle.Arret.EnCours) throw new InvalidOperationException("l'arrêt sur image du coup est déjà fini");
            if (!mannequin.Eclaire) throw new InvalidOperationException("le mannequin n'est pas éclairé");
            if (controle.eclat == null || !controle.eclat.enabled) throw new InvalidOperationException("l'éclat d'impact du héros est éteint");
        }

        static T Retrouver<T>() where T : UnityEngine.Object
        {
            var trouve = UnityEngine.Object.FindFirstObjectByType<T>();
            if (trouve == null) throw new InvalidOperationException("la scène n'a pas de " + typeof(T).Name);
            return trouve;
        }

        static Vector3 Milieu(ControleDuHeros controle, Mannequin mannequin)
        {
            return (controle.transform.position + mannequin.transform.position) / 2f;
        }

        // La caméra garde sa rotation et se place à `distance` du point, le long de son axe de visée.
        static void Reculer(Camera camera, Vector3 point, float distance)
        {
            camera.transform.position = point - camera.transform.forward * distance;
        }
    }
}
