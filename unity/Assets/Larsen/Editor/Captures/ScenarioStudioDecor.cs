using System;
using System.Collections;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // `-larsenScenario studio-decor -larsenSlot <slot>` : le modèle que le catalogue du Studio range sous `<slot>` (un
    // décor, un objet ou une arme), posé au sol à côté du héros, à sa propre taille, de trois quarts, vu de près par la
    // caméra du jeu. Son rendu (son ton, sa texture, son contour) se compare à celui du héros, qui passe par le chemin
    // des modèles.
    static class ScenarioStudioDecor
    {
        const string ARGUMENT_DU_SLOT = "-larsenSlot";
        const int IMAGES_DE_POSE = 8;
        // L'écart au sol entre le héros et le modèle, et le recul de la caméra depuis le milieu des deux.
        const float ECART_M = 2.2f;
        const float RECUL_M = 7f;
        const float HAUSSE_DU_REGARD_M = 0.6f;
        // La part de la droite de la caméra dont le modèle tourne pour se montrer de trois quarts.
        const float TROIS_QUARTS = 0.6f;

        static GameObject pose;

        static string Argument(string nom)
        {
            var a = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(a, nom);
            return i >= 0 && i + 1 < a.Length ? a[i + 1] : null;
        }

        [ScenarioDeCapture("studio-decor", "a-cote-du-heros")]
        static IEnumerator ModeleACoteDuHeros(Camera camera)
        {
            string slot = (Argument(ARGUMENT_DU_SLOT) ?? string.Empty).Trim().ToLowerInvariant();
            if (slot.Length == 0)
                throw new InvalidOperationException(ARGUMENT_DU_SLOT + " manque : le scénario ne sait pas quel modèle montrer");
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            if (catalogue == null) throw new InvalidOperationException("le catalogue du Studio est introuvable");
            var modele = catalogue.ModeleObjet(slot);
            if (modele == null) throw new InvalidOperationException("le catalogue du Studio ne range aucun modèle sous " + slot);

            ScenarioEnnemi.MettreLEnnemiDeCote();
            var heros = Object.FindFirstObjectByType<ControleDuHeros>();
            if (heros == null) throw new InvalidOperationException("la scène n'a pas de ControleDuHeros");
            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            if (habilleur != null) habilleur.AppliquerDansLaScene();

            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var versCamera = -Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            if (versCamera != Vector3.zero)
                heros.transform.rotation = Quaternion.LookRotation(versCamera + droite * 0.35f, Vector3.up);

            if (pose != null) Object.Destroy(pose);
            pose = Object.Instantiate(modele);
            pose.name = "Modèle du Studio " + slot;
            pose.transform.rotation = Quaternion.LookRotation(versCamera + droite * TROIS_QUARTS, Vector3.up);
            var rendus = pose.GetComponentsInChildren<Renderer>();
            if (rendus.Length == 0) throw new InvalidOperationException("le modèle " + slot + " n'a aucun rendu");
            var bornes = rendus.Skip(1).Aggregate(rendus[0].bounds, (b, r) => { b.Encapsulate(r.bounds); return b; });
            var auSol = new Vector3(heros.transform.position.x, 0f, heros.transform.position.z) + droite * ECART_M;
            pose.transform.position += auSol - new Vector3(bornes.center.x, bornes.min.y, bornes.center.z);

            var milieu = Vector3.Lerp(new Vector3(heros.transform.position.x, 0f, heros.transform.position.z), auSol, 0.5f);
            camera.transform.position = milieu + Vector3.up * HAUSSE_DU_REGARD_M - camera.transform.forward * RECUL_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }
    }
}
