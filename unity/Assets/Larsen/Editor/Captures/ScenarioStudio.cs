using System;
using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Captures
{
    // Prises de vue dédiées à la validation visuelle des assets importés par la chaîne secondaire (Studio) :
    //   - `-larsenScenario studio-heros` : gros plan 3/4 sur le héros habillé dans l'arène, éclairage URP réel ;
    //   - `-larsenScenario studio-ennemis` : les types d'ennemis côte à côte dans l'arène, habillés par le catalogue Studio.
    static class ScenarioStudio
    {
        const string CHEMIN_CATALOGUE_ENNEMIS = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        static readonly string[] TYPES = { "contact", "tireur", "lourd" };
        const int IMAGES_DE_POSE = 8;
        const float RECUL_HEROS_M = 8.5f;
        const float ECART_RANG_M = 3f;
        const float RECUL_RANG_M = 13f;

        static readonly List<ControleDeLEnnemi> fabriques = new List<ControleDeLEnnemi>();

        [ScenarioDeCapture("studio-heros", "vue-proche")]
        static IEnumerator VueProcheDuHeros(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            var heros = Object.FindFirstObjectByType<ControleDuHeros>();
            if (heros == null) throw new InvalidOperationException("la scène n'a pas de ControleDuHeros");

            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            if (habilleur != null) habilleur.AppliquerDansLaScene();

            var versCamera = -Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            if (versCamera != Vector3.zero)
                heros.transform.rotation = Quaternion.LookRotation(versCamera + droite * 0.35f, Vector3.up);

            camera.transform.position = heros.transform.position + Vector3.up * 0.4f - camera.transform.forward * RECUL_HEROS_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        [ScenarioDeCapture("studio-ennemis", "cote-a-cote")]
        static IEnumerator EnnemisCoteACote(Camera camera)
        {
            ScenarioEnnemi.MettreLEnnemiDeCote();
            foreach (var e in fabriques)
                if (e != null) Object.Destroy(e.gameObject);
            fabriques.Clear();

            Time.timeScale = 0f;
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_CATALOGUE_ENNEMIS);
            if (catalogue == null) throw new InvalidOperationException("le catalogue des ennemis est introuvable");
            var heros = Object.FindFirstObjectByType<ControleDuHeros>();
            var horloge = Object.FindFirstObjectByType<HorlogeDuMorceau>();
            if (heros == null || horloge == null) throw new InvalidOperationException("héros ou horloge absent de la scène");

            var droite = Vector3.ProjectOnPlane(camera.transform.right, Vector3.up).normalized;
            var versCamera = -Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
            var milieu = new Vector3(heros.transform.position.x, 0, heros.transform.position.z) + droite * 1.5f;
            heros.Placer(heros.transform.position + versCamera * (RECUL_RANG_M * 2f));
            Physics.SyncTransforms();

            for (int i = 0; i < TYPES.Length; i++)
            {
                var auSol = milieu + droite * ((i - (TYPES.Length - 1) / 2f) * ECART_RANG_M);
                fabriques.Add(catalogue.Fabriquer(TYPES[i], auSol, heros, horloge, versCamera + droite * 0.4f));
            }

            var habilleur = Object.FindFirstObjectByType<HabilleurStudio>();
            if (habilleur != null) habilleur.AppliquerDansLaScene();

            camera.transform.position = milieu + Vector3.up - camera.transform.forward * RECUL_RANG_M;
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;

            foreach (var ennemi in fabriques)
            {
                if (ennemi.GetComponentsInChildren<Renderer>().Length == 0)
                    throw new InvalidOperationException("l'ennemi " + ennemi.reglages.type + " n'a aucun rendu actif");
            }
        }
    }
}
