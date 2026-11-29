using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Larsen.Captures
{
    // L'exemple d'un scénario de capture (groupe « exemple » : il ne joue qu'avec `-larsenScenario exemple`).
    // Un scénario s'écrit dans ce dossier, dans un fichier nommé d'après ce qu'il montre : il y pose ce qu'on
    // veut voir (un ennemi, une zone au sol, un écran) ou joue un geste, et place la caméra pour que la photo le
    // montre. Une photo identique au plan fixe ne prouve rien.
    static class ScenarioExemple
    {
        const float DISTANCE_M = 9f;
        const float INCLINAISON = 35f;
        const float CAP = 20f;
        const int IMAGES_DE_POSE = 10;
        const int TAILLE_DU_TEXTE = 64;

        // La caméra descend vers le centre de l'arène et le regarde de plus près.
        [ScenarioDeCapture("exemple", "camera")]
        static IEnumerator Approcher(Camera camera)
        {
            var regard = Quaternion.Euler(INCLINAISON, CAP, 0f);
            camera.transform.SetPositionAndRotation(regard * new Vector3(0f, 0f, -DISTANCE_M) + Vector3.up, regard);
            // Quelques images : les ombres se recalculent à la nouvelle place.
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }

        // Un écran posé par-dessus le jeu se photographie aussi : la capture confie sa toile à la caméra le
        // temps de la photo. Ce qu'un scénario pose reste dans la scène, pour sa photo et pour les scénarios
        // suivants du groupe : celui-ci passe le dernier.
        [ScenarioDeCapture("exemple", "interface")]
        static IEnumerator Ecran(Camera camera)
        {
            var toile = new GameObject("Toile de l'exemple", typeof(Canvas), typeof(CanvasScaler));
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var texte = new GameObject("Texte", typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(toile.transform, false);
            texte.rectTransform.anchorMin = Vector2.zero;
            texte.rectTransform.anchorMax = Vector2.one;
            texte.rectTransform.offsetMin = texte.rectTransform.offsetMax = Vector2.zero;
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = TAILLE_DU_TEXTE;
            texte.alignment = TextAnchor.MiddleCenter;
            texte.color = Color.white;
            texte.text = "Un écran se photographie aussi";
            for (int i = 0; i < IMAGES_DE_POSE; i++)
                yield return null;
        }
    }
}
