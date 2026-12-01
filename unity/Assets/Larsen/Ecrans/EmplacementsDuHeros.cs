using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les cases de l'équipement du héros : une case carrée par emplacement du butin, de gauche à droite, sous la rangée du
    // combo, sur une toile posée par-dessus le jeu, fabriquée par script au premier `Actualiser` et jamais posée dans la
    // scène.
    //   - Une case vide a la couleur d'une case sans objet ; une case pleine, celle de la rareté de l'objet porté à son
    //     emplacement. Elles sont toujours là, comme la rangée du combo : un équipement vide se voit.
    //   - Elles commencent à la marge de la jauge, `ecartSousLaRangee` sous le bas de la rangée du combo, chacune de
    //     `coteDUneCase` de côté et à `ecartEntreLesCases` de la suivante. Leurs rectangles se calculent des réglages
    //     (`Rectangle`, `RectangleDUneCase`), jamais du texte mesuré : l'écran du bord et les contrôles de place les lisent.
    //   - La toile ne reçoit aucune entrée : aucun EventSystem, aucune image ne reçoit de rayon.
    // La place des cases vient des réglages du butin, des réglages du héros du combo (la marge de la jauge) et des
    // réglages des couches du combo (la rangée) ; ce qui est porté, de l'équipement.
    public sealed class EmplacementsDuHeros : MonoBehaviour
    {
        public EquipementDuHeros equipement;
        public ReglagesDuButin reglages;
        public ComboDuHeros combo;

        readonly List<Image> cases = new List<Image>();
        GameObject toile;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // Les cases, de gauche à droite, dans l'ordre des emplacements du butin ; vide avant la fabrication.
        public IReadOnlyList<Image> Cases => cases;
        // Le nombre d'emplacements du butin, donc de cases ; 0 sans équipement relié, ou si le butin est refusé.
        public int Nombre => equipement != null && equipement.Butin != null ? equipement.Butin.Emplacements.Count : 0;

        bool Pret => equipement != null && reglages != null && combo != null && combo.reglages != null && combo.heros != null && combo.heros.reglages != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("EMPLACEMENTS : il manque l'équipement, les réglages du butin, le combo, ses réglages des couches ou les réglages de son héros, pour " + name);
            enabled = false;
        }

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            cases.Clear();
        }

        // Le rectangle de la case de rang `rang`, en pixels d'écran depuis le coin bas gauche, sur un écran de `hauteur`
        // pixels de haut : sous le bas de la rangée du combo, à l'écart des réglages, à la marge de la jauge plus les
        // cases qui la précèdent et leurs écarts.
        public static Rect RectangleDUneCase(ReglagesDuButin reglages, ReglagesDuHeros heros, ReglagesDesCouches couches, int rang, float hauteur)
        {
            var rangee = CompteurDuCombo.RectangleDeLaRangee(heros, couches, hauteur);
            float haut = rangee.yMin - reglages.ecartSousLaRangee;
            float gauche = heros.margeDeLaJauge + rang * (reglages.coteDUneCase + reglages.ecartEntreLesCases);
            return new Rect(gauche, haut - reglages.coteDUneCase, reglages.coteDUneCase, reglages.coteDUneCase);
        }

        // Le rectangle qui borde les `emplacements` cases, de la gauche de la première à la droite de la dernière, sur un
        // écran de `hauteur` pixels de haut.
        public static Rect Rectangle(ReglagesDuButin reglages, ReglagesDuHeros heros, ReglagesDesCouches couches, int emplacements, float hauteur)
        {
            var premiere = RectangleDUneCase(reglages, heros, couches, 0, hauteur);
            var derniere = RectangleDUneCase(reglages, heros, couches, Mathf.Max(0, emplacements - 1), hauteur);
            return Rect.MinMaxRect(premiere.xMin, premiere.yMin, derniere.xMax, premiere.yMax);
        }

        // Fabrique la toile une seule fois : une image carrée par emplacement du butin, ancrées au coin haut gauche. À une
        // hauteur d'écran nulle, le haut d'un rectangle est déjà son décalage sous le haut de l'écran : la position ne
        // dépend pas de la hauteur de la fenêtre. Sans butin lu, rien n'est fabriqué et la prochaine image réessaie.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var butin = equipement.Butin;
            if (butin == null) return;

            toile = new GameObject("Toile des emplacements", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var cote = new Vector2(reglages.coteDUneCase, reglages.coteDUneCase);
            for (int i = 0; i < butin.Emplacements.Count; i++)
            {
                var place = RectangleDUneCase(reglages, combo.heros.reglages, combo.reglages, i, 0);
                var image = new GameObject("Case " + butin.Emplacements[i], typeof(Image)).GetComponent<Image>();
                image.transform.SetParent(toile.transform, false);
                var rect = image.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.sizeDelta = cote;
                rect.anchoredPosition = new Vector2(place.x, place.yMax);
                image.raycastTarget = false;
                cases.Add(image);
            }
            Colorier();
        }

        // Colorie chaque case : celle de la rareté de l'objet porté à son emplacement, ou celle d'une case vide.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            Colorier();
        }

        void Colorier()
        {
            var butin = equipement.Butin;
            if (butin == null) return;
            for (int i = 0; i < cases.Count; i++)
            {
                var porte = equipement.Porte(butin.Emplacements[i]);
                cases[i].color = porte != null ? CouleurDeLaRarete(porte.Rarete) : reglages.couleurDUneCaseVide;
            }
        }

        // La couleur d'une rareté ; transparente si les réglages ne la donnent pas.
        Color CouleurDeLaRarete(Rarete rarete)
        {
            var couleurs = reglages.couleursDesRaretes;
            return couleurs != null && (int)rarete < couleurs.Length ? couleurs[(int)rarete] : Color.clear;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
