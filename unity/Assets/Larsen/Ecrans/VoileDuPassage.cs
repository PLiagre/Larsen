using UnityEngine;
using UnityEngine.UI;

namespace Larsen
{
    // Le voile du passage d'une porte : un aplat qui couvre tout l'écran, de la couleur du voile des réglages de la run, dont
    // l'opacité suit celle du passage (`ControleDeLaRun.OpaciteDuVoile`, de 0 à 1) : il ferme l'écran, puis le rend.
    //   - Sa toile passe sous toute l'interface (la vie, l'ultime, le combo, les cases, la bourse, le bandeau, la barre du
    //     boss, le panneau des commandes, les mots des portes, les repères au bord) et sous la pause, la mort et la fin : il
    //     voile le jeu, jamais ce qu'on lit.
    //   - Elle ne reçoit aucune entrée : aucun `GraphicRaycaster`, et l'image ne reçoit aucun rayon.
    //   - Sa couleur est celle des réglages, jamais celle du danger : seul son alpha suit le passage.
    //   - Hors d'un passage, rien n'est fabriqué ; la toile déjà fabriquée est éteinte.
    //   - La run l'ajoute à son objet en jeu ; il n'est jamais posé dans la scène.
    // La couleur vient des réglages de la run ; l'opacité, de la run.
    public sealed class VoileDuPassage : MonoBehaviour
    {
        // Sous toutes les toiles de l'interface, dont les plus basses (les mots des portes, le bandeau, le panneau des
        // commandes) sont à l'ordre des mots des portes : le voile n'en couvre aucune.
        public const int ORDRE_DE_LA_TOILE = MotsDesPortes.ORDRE_DE_LA_TOILE - 1;

        public ReglagesDeLaRun reglages;
        [Tooltip("la run dont le passage donne l'opacité du voile")]
        public ControleDeLaRun run;

        GameObject toile;
        Image voile;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Voile => voile;
        // L'alpha de la couleur du voile à la dernière actualisation ; 0 quand la toile est éteinte.
        public float Opacite { get; private set; }
        // La toile est allumée.
        public bool Visible => Toile != null && Toile.enabled;

        void Update() => Actualiser();

        // Une image : la toile se fabrique et s'allume tant que le passage voile l'écran, à la couleur des réglages et à
        // l'alpha de la couleur fois l'opacité du passage ; hors d'un passage, elle est éteinte.
        public void Actualiser()
        {
            float opacite = run != null ? run.OpaciteDuVoile : 0f;
            if (opacite > 0 && reglages != null)
            {
                Fabriquer();
                var couleur = reglages.couleurDuVoile;
                couleur.a *= opacite;
                voile.color = couleur;
                Opacite = couleur.a;
                Toile.enabled = true;
                return;
            }
            Opacite = 0;
            var canvas = Toile;
            if (canvas != null) canvas.enabled = false;
        }

        // Fabrique la toile une seule fois : une image qui couvre tout l'écran, qui ne reçoit aucun rayon.
        public void Fabriquer()
        {
            if (toile != null) return;
            toile = new GameObject("Toile du voile du passage", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ORDRE_DE_LA_TOILE;

            voile = new GameObject("Voile", typeof(Image)).GetComponent<Image>();
            voile.transform.SetParent(toile.transform, false);
            var rect = voile.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            voile.color = reglages != null ? reglages.couleurDuVoile : Color.clear;
            voile.raycastTarget = false;
            // Éteinte jusqu'à la première actualisation d'un passage : une toile neuve ne voile rien.
            canvas.enabled = false;
        }
    }
}
