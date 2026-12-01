using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La jauge de l'ultime : le mot « Ultime » puis une rangée de crans, sous la jauge de vie, sur une toile posée
    // par-dessus le jeu, fabriquée par script au démarrage et jamais posée dans la scène.
    //   - Un cran par cran de charge qu'il faut à l'ultime ; les premiers, autant que la charge du héros, prennent la
    //     couleur d'un cran chargé, les autres celle d'un cran vide.
    //   - Quand l'ultime est prêt, tous les crans prennent la couleur de l'ultime prêt, et le mot « prêt » s'écrit après eux.
    //   - Les couleurs sont froides, jamais rouges : le rouge est celui du danger, réservé aux attaques ennemies.
    // Tailles, écarts et couleurs viennent des réglages du héros ; la jauge ne lit ni le temps ni l'horloge.
    public sealed class JaugeDeLUltime : MonoBehaviour
    {
        public const string MOT = "Ultime";
        public const string MOT_PRET = "prêt";

        public ControleDuHeros heros;

        readonly List<Image> crans = new List<Image>();
        GameObject toile;
        Text mot;
        Text motPret;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public IReadOnlyList<Image> Crans => crans;
        public Text Mot => mot;
        // Le mot « prêt », après les crans ; il ne se voit que l'ultime chargé à plein.
        public Text MotPret => motPret;

        // Le nombre de crans qui ne sont pas à la couleur d'un cran vide.
        public int CransAllumes
        {
            get
            {
                if (!Pret) return 0;
                int allumes = 0;
                foreach (var cran in crans)
                    if (cran.color != heros.reglages.couleurDUnCranVide) allumes++;
                return allumes;
            }
        }

        bool Pret => heros != null && heros.reglages != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("JAUGE DE L'ULTIME : aucun héros, ou aucun réglage sur le héros, pour " + name);
            enabled = false;
        }

        void Start() => Fabriquer();

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            mot = null;
            motPret = null;
            crans.Clear();
        }

        // Le haut de la jauge, en pixels sous le haut de l'écran : sous la jauge de vie, à son écart.
        public static float Haut(ReglagesDuHeros r) => r.margeDeLaJauge + r.tailleDUneMarque + r.ecartDeLaJaugeDeLUltime;

        // La gauche du premier cran, en pixels depuis le bord gauche : sous la première marque de vie, les deux jauges
        // s'alignent.
        static float DebutDesCrans(ReglagesDuHeros r) => r.margeDeLaJauge + Mathf.Max(r.largeurDuMotUltime, r.largeurDuMotVie) + r.ecartDuMotVie;

        // La gauche du mot « prêt » : après le dernier cran, à l'écart du mot « Vie ».
        static float GaucheDuMotPret(ReglagesDuHeros r) =>
            DebutDesCrans(r) + r.chargeMaximaleDeLUltime * (r.tailleDUnCran + r.ecartEntreLesCrans) + r.ecartDuMotVie - r.ecartEntreLesCrans;

        // Le rectangle de la jauge en pixels d'écran depuis le coin bas gauche, sur un écran de `hauteur` pixels de haut :
        // du mot « Ultime » au bout de la place du mot « prêt », montré ou non, sur la hauteur d'un cran. Il se calcule des
        // réglages, comme `Fabriquer` pose les mots et les crans, jamais du texte mesuré.
        public static Rect Rectangle(ReglagesDuHeros r, float hauteur)
        {
            float haut = Haut(r);
            return Rect.MinMaxRect(r.margeDeLaJauge, hauteur - haut - r.tailleDUnCran, GaucheDuMotPret(r) + r.largeurDuMotUltime, hauteur - haut);
        }

        // Fabrique la toile une seule fois : le mot à la marge gauche, puis un cran par cran de charge, de gauche à droite.
        // Aucun EventSystem : la jauge ne reçoit aucune entrée.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var r = heros.reglages;

            toile = new GameObject("Toile de l'ultime", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            float haut = Haut(r);
            mot = Ecrire("Mot Ultime", MOT, r.margeDeLaJauge, haut, r);

            float debut = DebutDesCrans(r);
            var cote = new Vector2(r.tailleDUnCran, r.tailleDUnCran);
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++)
            {
                var cran = new GameObject("Cran " + i, typeof(Image)).GetComponent<Image>();
                cran.transform.SetParent(toile.transform, false);
                var rect = cran.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.sizeDelta = cote;
                rect.anchoredPosition = new Vector2(debut + i * (r.tailleDUnCran + r.ecartEntreLesCrans), -haut);
                cran.raycastTarget = false;
                crans.Add(cran);
            }
            motPret = Ecrire("Mot prêt", MOT_PRET, GaucheDuMotPret(r), haut, r);
            Colorier();
        }

        // Un mot de la jauge, son coin haut gauche à `gauche` du bord et `haut` sous le haut de l'écran, de la hauteur d'un
        // cran et centré sur eux.
        Text Ecrire(string nom, string contenu, float gauche, float haut, ReglagesDuHeros r)
        {
            var texte = new GameObject(nom, typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(toile.transform, false);
            var rect = texte.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(r.largeurDuMotUltime, r.tailleDUnCran);
            rect.anchoredPosition = new Vector2(gauche, -haut);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = r.tailleDuMotUltime;
            texte.alignment = TextAnchor.MiddleLeft;
            texte.horizontalOverflow = HorizontalWrapMode.Overflow;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.text = contenu;
            texte.color = r.couleurDuMotVie;
            texte.raycastTarget = false;
            return texte;
        }

        // Colorie chaque cran selon la charge de l'ultime du héros.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            Colorier();
        }

        void Colorier()
        {
            var r = heros.reglages;
            var automate = heros.Automate;
            bool pret = automate.UltimePret;
            if (motPret != null) motPret.enabled = pret;
            for (int i = 0; i < crans.Count; i++)
                crans[i].color = pret ? r.couleurDeLUltimePret : i < automate.ChargeDeLUltime ? r.couleurDUnCranCharge : r.couleurDUnCranVide;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
