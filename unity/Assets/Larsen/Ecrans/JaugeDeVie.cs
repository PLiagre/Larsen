using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La jauge de vie du héros : le mot « Vie » puis une rangée de marques carrées dans le coin haut gauche, sur une toile
    // posée par-dessus le jeu, fabriquée par script au démarrage et jamais posée dans la scène.
    //   - Une marque par point de vie de départ du héros ; les `PointsDeVie` premières prennent la couleur d'un point
    //     de vie, les autres celle d'un point perdu.
    //   - Le mot « Vie » est posé à la marge du coin, de la hauteur d'une marque et centré sur elles ; la rangée de marques
    //     commence après la largeur qu'il se réserve et son écart. Il n'est pas une marque : il ne compte pas dans `Marques`.
    //   - Les couleurs sont froides, jamais rouges : le rouge est celui du danger, réservé aux attaques ennemies.
    // Tailles, écarts, marge et couleurs viennent des réglages du héros ; la jauge ne lit ni le temps ni l'horloge.
    public sealed class JaugeDeVie : MonoBehaviour
    {
        public ControleDuHeros heros;

        readonly List<Image> marques = new List<Image>();
        GameObject toile;
        Text motVie;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public IReadOnlyList<Image> Marques => marques;
        // Le mot « Vie », devant les marques ; nul avant la fabrication.
        public Text MotVie => motVie;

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
            motVie = null;
            marques.Clear();
        }

        // La gauche de la première marque, en pixels depuis le bord gauche : après la largeur réservée au mot « Vie » et son
        // écart.
        static float DebutDesMarques(ReglagesDuHeros r) => r.margeDeLaJauge + r.largeurDuMotVie + r.ecartDuMotVie;

        // Le rectangle de la jauge en pixels d'écran depuis le coin bas gauche, sur un écran de `hauteur` pixels de haut :
        // du mot « Vie » au bout de la dernière marque, sur la hauteur d'une marque, à la marge du coin haut gauche. Il se
        // calcule des réglages, comme `Fabriquer` pose le mot et les marques, jamais du texte mesuré.
        public static Rect Rectangle(ReglagesDuHeros r, float hauteur)
        {
            float finDesMarques = DebutDesMarques(r) + r.pointsDeVie * r.tailleDUneMarque + Mathf.Max(0, r.pointsDeVie - 1) * r.ecartEntreLesMarques;
            float droite = Mathf.Max(r.margeDeLaJauge + r.largeurDuMotVie, finDesMarques);
            return Rect.MinMaxRect(r.margeDeLaJauge, hauteur - r.margeDeLaJauge - r.tailleDUneMarque, droite, hauteur - r.margeDeLaJauge);
        }

        // Fabrique la toile une seule fois : le mot « Vie » au coin haut gauche, puis une image carrée par point de vie,
        // alignées de gauche à droite après lui. Aucun EventSystem : la jauge ne reçoit aucune entrée.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var reglages = heros.reglages;

            toile = new GameObject("Toile de la vie", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            motVie = new GameObject("Mot Vie", typeof(Text)).GetComponent<Text>();
            motVie.transform.SetParent(toile.transform, false);
            var rectDuMot = motVie.rectTransform;
            rectDuMot.anchorMin = rectDuMot.anchorMax = rectDuMot.pivot = new Vector2(0, 1);
            rectDuMot.sizeDelta = new Vector2(reglages.largeurDuMotVie, reglages.tailleDUneMarque);
            rectDuMot.anchoredPosition = new Vector2(reglages.margeDeLaJauge, -reglages.margeDeLaJauge);
            motVie.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            motVie.fontSize = reglages.tailleDuMotVie;
            motVie.alignment = TextAnchor.MiddleLeft;
            motVie.horizontalOverflow = HorizontalWrapMode.Overflow;
            motVie.verticalOverflow = VerticalWrapMode.Overflow;
            motVie.text = "Vie";
            motVie.color = reglages.couleurDuMotVie;
            motVie.raycastTarget = false;

            float debutDesMarques = DebutDesMarques(reglages);
            var cote = new Vector2(reglages.tailleDUneMarque, reglages.tailleDUneMarque);
            for (int i = 0; i < reglages.pointsDeVie; i++)
            {
                var marque = new GameObject("Marque " + i, typeof(Image)).GetComponent<Image>();
                marque.transform.SetParent(toile.transform, false);
                var rect = marque.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.sizeDelta = cote;
                rect.anchoredPosition = new Vector2(debutDesMarques + i * (reglages.tailleDUneMarque + reglages.ecartEntreLesMarques), -reglages.margeDeLaJauge);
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
