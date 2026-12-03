using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La barre du boss : une part par phase de son plan, côte à côte au bas de l'écran, au milieu, sur une toile posée
    // par-dessus le jeu, fabriquée par script à la première image où le boss est engagé et jamais posée dans la scène.
    //   - Chaque part a la largeur de sa vie dans la vie totale du plan : la largeur de la barre, moins les écarts entre les
    //     parts, se partage à la mesure des vies. Chaque part a un fond et un remplissage qui se vide depuis la droite.
    //   - La part de la phase entendue est allumée : son fond a la couleur du fond d'une part, et son remplissage, de la
    //     couleur de la part, couvre ce qui lui reste de vie. Une part vidée (une phase passée, ou la phase en cours quand le
    //     boss chancelle) et une part qui attend sa phase sont éteintes : leur fond a la couleur d'une part éteinte, sans
    //     remplissage. Avant la première phase, toutes le sont ; la suivante s'allume à l'entrée de sa phase.
    //   - La barre ne se voit que pendant le combat : avant l'entrée, boss tombé et après la remise, la toile est éteinte.
    //   - Les couleurs sont froides, jamais rouges : le rouge est celui du danger, réservé aux attaques ennemies.
    //   - La toile ne reçoit aucune entrée : aucun EventSystem, aucune image ne reçoit de rayon. Elle passe sous la pause et
    //     l'écran de mort, comme celle des autres écrans.
    // La place, les tailles et les couleurs viennent des réglages du boss ; les largeurs des parts, des vies du plan du
    // boss ; ce qui reste à la part entendue, du combat du cœur, rapporté à la vie de sa phase au départ du combat (celle du
    // plan, endurcie quand la run a pris la contrainte de vie). La barre ne lit ni le temps ni l'horloge.
    public sealed class BarreDuBoss : MonoBehaviour
    {
        // Le milieu : de l'écran, d'une barre.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ControleDuBoss boss;

        readonly List<Image> fonds = new List<Image>();
        readonly List<Image> remplissages = new List<Image>();
        readonly List<bool> allumees = new List<bool>();
        readonly List<float> parts = new List<float>();
        GameObject toile;
        bool visible;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // La barre se montre : le boss est engagé, et la toile est fabriquée et allumée.
        public bool Visible => visible;
        // Le fond de chaque part, dans l'ordre des phases ; vide avant la fabrication.
        public IReadOnlyList<Image> Fonds => fonds;
        // Le remplissage de chaque part, dans l'ordre des phases ; vide avant la fabrication.
        public IReadOnlyList<Image> Remplissages => remplissages;

        // La part `rang` est allumée : c'est celle de la phase entendue, et elle n'est pas vidée.
        public bool Allumee(int rang) => rang >= 0 && rang < allumees.Count && allumees[rang];

        // Ce qui reste à la part `rang`, de 0 (vide ou éteinte) à 1 (pleine) : la part de sa largeur que son remplissage couvre.
        public float Remplissage(int rang) => rang >= 0 && rang < parts.Count ? parts[rang] : 0;

        bool Engage => boss != null && boss.Engage && boss.Reglages != null && boss.Combat != null && boss.Plan != null;

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            fonds.Clear();
            remplissages.Clear();
            allumees.Clear();
            parts.Clear();
            visible = false;
        }

        // Le rectangle de la barre en pixels d'écran depuis le coin bas gauche, sur un écran de `largeur` pixels de large :
        // au milieu de la largeur, à `margeDeLaBarre` du bas, de la taille des réglages. La hauteur de l'écran n'y entre pas,
        // la barre étant posée depuis le bas.
        public static Rect Rectangle(ReglagesDuBoss r, float largeur, float hauteur) =>
            new Rect((largeur - r.largeurDeLaBarre) * MOITIE, r.margeDeLaBarre, r.largeurDeLaBarre, r.hauteurDeLaBarre);

        // Le rectangle de la part `rang` sur le même écran : sa largeur est la part de la vie `vies[rang]` dans la vie
        // totale, prise sur la largeur de la barre moins les écarts ; elle suit la précédente à `ecartEntreLesParts`. Vide
        // hors de `vies`.
        public static Rect RectangleDUnePart(ReglagesDuBoss r, IReadOnlyList<int> vies, int rang, float largeur, float hauteur)
        {
            if (vies == null || rang < 0 || rang >= vies.Count) return Rect.zero;
            var barre = Rectangle(r, largeur, hauteur);
            float total = 0;
            foreach (int vie in vies) total += vie;
            float utile = Mathf.Max(0, r.largeurDeLaBarre - (vies.Count - 1) * r.ecartEntreLesParts);
            float x = barre.x;
            for (int i = 0; i < rang; i++) x += LargeurDeLaPart(utile, vies[i], total) + r.ecartEntreLesParts;
            return new Rect(x, barre.y, LargeurDeLaPart(utile, vies[rang], total), barre.height);
        }

        static float LargeurDeLaPart(float utile, int vie, float total) => total > 0 ? utile * vie / total : 0;

        // Une image : la barre se fabrique et se montre quand le boss est engagé, colore chaque part selon la phase entendue
        // et ce qui lui reste, et s'éteint sinon.
        public void Actualiser()
        {
            visible = false;
            if (Engage)
            {
                Fabriquer();
                Colorier();
                visible = toile != null;
            }
            var canvas = Toile;
            if (canvas != null) canvas.enabled = visible;
        }

        // Fabrique la toile une seule fois : un fond par part, posé depuis le bas du milieu de l'écran, et son remplissage
        // dedans. Les parts sont ancrées au milieu de la largeur, pour que la barre y reste quelle que soit la fenêtre ;
        // une largeur d'écran nulle donne leur décalage du milieu.
        void Fabriquer()
        {
            if (toile != null) return;
            var reglages = boss.Reglages;
            var vies = new List<int>();
            foreach (var phase in boss.Plan.Phases) vies.Add(phase.Vie);

            toile = new GameObject("Toile de la barre du boss", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var basDuMilieu = new Vector2(MOITIE, 0);
            for (int i = 0; i < vies.Count; i++)
            {
                var place = RectangleDUnePart(reglages, vies, i, 0, 0);
                var fond = new GameObject("Part " + i, typeof(Image)).GetComponent<Image>();
                fond.transform.SetParent(toile.transform, false);
                var rect = fond.rectTransform;
                rect.anchorMin = rect.anchorMax = basDuMilieu;
                rect.pivot = Vector2.zero;
                rect.sizeDelta = place.size;
                rect.anchoredPosition = place.position;
                fond.raycastTarget = false;
                fonds.Add(fond);

                var remplissage = new GameObject("Remplissage " + i, typeof(Image)).GetComponent<Image>();
                remplissage.transform.SetParent(fond.transform, false);
                var dedans = remplissage.rectTransform;
                dedans.anchorMin = Vector2.zero;
                dedans.anchorMax = Vector2.one;
                dedans.offsetMin = dedans.offsetMax = Vector2.zero;
                remplissage.color = reglages.couleurDeLaPart;
                remplissage.raycastTarget = false;
                remplissages.Add(remplissage);

                allumees.Add(false);
                parts.Add(0);
            }
        }

        // Colore chaque part : la part de la phase entendue, pas vidée, allumée et remplie de ce qui lui reste ; les autres
        // éteintes, sans remplissage.
        void Colorier()
        {
            var reglages = boss.Reglages;
            var combat = boss.Combat;
            for (int i = 0; i < fonds.Count; i++)
            {
                bool allumee = i == combat.Phase && !combat.Chancelle;
                // Ce qui reste se mesure à la vie de la phase au départ du combat, endurcie par les contraintes de la run :
                // une phase endurcie part pleine, et se vide à la mesure de ce qu'elle perd.
                int vie = allumee ? combat.VieDeLaPhase(i) : 0;
                float reste = vie > 0 ? Mathf.Clamp01((float)combat.VieDeLaPart / vie) : 0;
                allumees[i] = allumee;
                parts[i] = reste;
                fonds[i].color = allumee ? reglages.couleurDuFondDeLaPart : reglages.couleurDUnePartEteinte;
                remplissages[i].enabled = allumee;
                remplissages[i].color = reglages.couleurDeLaPart;
                var dedans = remplissages[i].rectTransform;
                dedans.anchorMax = new Vector2(reste, Vector2.one.y);
            }
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
