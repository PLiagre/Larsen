using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La jauge de vie du héros : une rangée de marques carrées dans le coin haut gauche, sur une toile posée par-dessus
    // le jeu, fabriquée par script au démarrage et jamais posée dans la scène.
    //   - Une marque par point de vie de départ du héros ; les `PointsDeVie` premières prennent la couleur d'un point
    //     de vie, les autres celle d'un point perdu.
    //   - Les deux couleurs sont froides, jamais rouges : le rouge est celui du danger, réservé aux attaques ennemies.
    // Tailles, écarts, marge et couleurs viennent des réglages du héros ; la jauge ne lit ni le temps ni l'horloge.
    public sealed class JaugeDeVie : MonoBehaviour
    {
        public ControleDuHeros heros;

        readonly List<Image> marques = new List<Image>();
        GameObject toile;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public IReadOnlyList<Image> Marques => marques;

        // Le nombre de marques à la couleur d'un point de vie.
        public int MarquesAllumees
        {
            get
            {
                if (!Pret) return 0;
                int allumees = 0;
                foreach (var marque in marques)
                    if (marque.color == heros.reglages.couleurDUnPointDeVie) allumees++;
                return allumees;
            }
        }

        bool Pret => heros != null && heros.reglages != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("JAUGE DE VIE : aucun héros, ou aucun réglage sur le héros, pour " + name);
            enabled = false;
        }

        void Start() => Fabriquer();

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            marques.Clear();
        }

        // Fabrique la toile une seule fois : une image carrée par point de vie, alignées de gauche à droite depuis le
        // coin haut gauche. Aucun EventSystem : la jauge ne reçoit aucune entrée.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var reglages = heros.reglages;

            toile = new GameObject("Toile de la vie", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var cote = new Vector2(reglages.tailleDUneMarque, reglages.tailleDUneMarque);
            for (int i = 0; i < reglages.pointsDeVie; i++)
            {
                var marque = new GameObject("Marque " + i, typeof(Image)).GetComponent<Image>();
                marque.transform.SetParent(toile.transform, false);
                var rect = marque.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.sizeDelta = cote;
                rect.anchoredPosition = new Vector2(reglages.margeDeLaJauge + i * (reglages.tailleDUneMarque + reglages.ecartEntreLesMarques), -reglages.margeDeLaJauge);
                marque.raycastTarget = false;
                marques.Add(marque);
            }
            Colorier();
        }

        // Colorie chaque marque selon les points de vie restants du héros.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            Colorier();
        }

        void Colorier()
        {
            var reglages = heros.reglages;
            int restants = heros.PointsDeVie;
            for (int i = 0; i < marques.Count; i++)
                marques[i].color = i < restants ? reglages.couleurDUnPointDeVie : reglages.couleurDUnPointPerdu;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
