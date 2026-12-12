using System;
using System.Collections;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Un personnage que le Studio a livré dans `Modeles/<nom>/` (groupe « studio-personnage » :
    // `-larsenScenario studio-personnage -larsenModele <nom>`), deux photos dans l'ordre de leur nom :
    //   - « un-geste » : le personnage debout au sol de l'arène, à côté du mannequin, dans le geste de son coup (l'attaque
    //     d'un héros, l'annonce d'un ennemi) au milieu de son coup, la caméra de trois quarts et de près : son corps entier,
    //     peint à contours, joue un geste de son dossier.
    //   - « un-geste-frappe » : le même, à la même place, frappé : chacun de ses rendus porte l'éclair du coup reçu
    //     (`EclairDuCoup`, ce que tout corps touché pose), texture comprise ; la photo se compare à la précédente.
    // Le scénario échoue sans `-larsenModele`, sans corps, sans avatar humanoïde valide, sur une matière qui n'est pas celle
    // du rendu à contours (`PersonnageEnScene.Fautes`), ou si le geste ne change pas la pose du début de l'animation : la
    // photo ne montrerait pas un personnage qui joue ses gestes.
    static class ScenarioPersonnage
    {
        const float ECART_AU_MANNEQUIN_M = 1.5f;
        const float TOURNE_AU_MOINS_DEG = 5f;
        const int IMAGES_DE_POSE = 10;

        // Le personnage que « un-geste » a posé, et son nom ; « un-geste-frappe » le reprend.
        static PersonnageEnScene.Personnage personnagePose;
        static string nomDuPose;

        [ScenarioDeCapture("studio-personnage", "un-geste")]
        static IEnumerator UnGeste(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            var arguments = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(arguments, "-larsenModele");
            string nom = i >= 0 && i + 1 < arguments.Length ? arguments[i + 1] : null;
            if (string.IsNullOrWhiteSpace(nom)) throw new InvalidOperationException("-larsenModele <nom> manque : le scénario ne sait pas quel personnage montrer");

            var mannequin = Object.FindFirstObjectByType<Mannequin>();
            if (mannequin == null) throw new InvalidOperationException("la scène n'a pas de Mannequin");
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var versLaCamera = -Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            var position = mannequin.transform.position + droite * ECART_AU_MANNEQUIN_M;
            position.y = mannequin.Corps != null ? mannequin.Corps.bounds.min.y : mannequin.transform.position.y;
            float cap = Quaternion.LookRotation(versLaCamera, Vector3.up).eulerAngles.y;

            var personnage = PersonnageEnScene.Poser(nom, position, cap);
            var animateur = personnage.corps.GetComponent<Animator>();
            personnage.lecteur.Poser(0);
            var debut = SautDePose.LirePose(animateur);
            personnage.lecteur.Poser(personnage.instant);
            var pose = SautDePose.LirePose(animateur);
            float tourne = SautDePose.Ecart(debut, pose);
            if (!(tourne > TOURNE_AU_MOINS_DEG))
                throw new InvalidOperationException("« " + personnage.geste + " » ne change pas la pose : à " + personnage.instant.ToString("0.00") + " s, aucun os n'a tourné de plus de " + TOURNE_AU_MOINS_DEG + "° depuis le début");
            for (int k = 0; k < IMAGES_DE_POSE; k++)
                yield return null;

            ScenarioCorps.CadrerLeCorps(camera, personnage.corps.transform, personnage.Enveloppe);
            for (int k = 0; k < IMAGES_DE_POSE; k++)
                yield return null;
            ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "le personnage « " + nom + " »", personnage.Enveloppe);
            Debug.Log("CAPTURE : le personnage « " + nom + " » joue « " + personnage.geste + " » à " + personnage.instant.ToString("0.00") + " s");
            personnagePose = personnage;
            nomDuPose = nom;
        }

        // Le même personnage, frappé : l'éclair du coup reçu sur chacun de ses rendus.
        [ScenarioDeCapture("studio-personnage", "un-geste-frappe")]
        static IEnumerator UnGesteFrappe(Camera camera)
        {
            if (camera == null) throw new InvalidOperationException("la caméra manque");
            if (personnagePose == null || personnagePose.corps == null) throw new InvalidOperationException("« un-geste » n'a posé aucun personnage");
            var rendus = personnagePose.Rendus;
            if (rendus.Length == 0) throw new InvalidOperationException("le personnage « " + nomDuPose + " » n'a aucun rendu");
            var eclair = new MaterialPropertyBlock();
            foreach (var rendu in rendus)
                EclairDuCoup.Peindre(rendu, true, eclair);
            for (int k = 0; k < IMAGES_DE_POSE; k++)
                yield return null;

            foreach (var rendu in rendus)
                if (!EclairDuCoup.Porte(rendu))
                    throw new InvalidOperationException("le rendu « " + rendu.name + " » du personnage « " + nomDuPose + " » ne porte pas l'éclair du coup reçu");
            ScenarioCorps.VerifierQueLeCorpsSeVoit(camera, "le personnage « " + nomDuPose + " » frappé", personnagePose.Enveloppe);
        }
    }
}
