using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le bandeau de l'arène : une phrase sur un fond plein, dans le coin haut droit de l'écran, sur une toile posée par-dessus
    // le jeu, fabriquée par script au démarrage et jamais posée dans la scène. Il dit ce que l'écran ne montre pas seul. Le
    // milieu du haut de l'écran reste libre : c'est là que se voit l'ennemi qui attend.
    //   - Tant que l'ennemi attend à sa place : qu'il attend qu'on l'approche, et à quoi sert le mannequin.
    //   - Quand le héros est tombé : qu'il est tombé, et que l'arène recommence. Cette phrase passe avant l'autre.
    //   - Sinon, et tant qu'un écran a pris la main (la pause ouverte), il est caché.
    // Le fond est opaque, dans les couleurs froides du panneau des commandes, hors de la famille du danger. Il ne reçoit
    // aucune entrée. Sa toile passe sous celle de la pause. Son rectangle se calcule de ses réglages et de la taille de
    // l'écran, jamais du texte mesuré : `Rectangle` le dit, et `PanneauDesCommandes.Fautes` liste ce qui passerait dessous.
    // Tailles, marges et couleurs viennent des réglages du héros.
    public sealed class BandeauDeLArene : MonoBehaviour
    {
        public const string PHRASE_DE_L_ATTENTE =
            "L'ennemi attend qu'on l'approche. Le mannequin clair encaisse sans riposter : il sert à essayer ses gestes.";
        public const string PHRASE_DE_LA_CHUTE = "Le héros est tombé : l'arène recommence, la vie pleine.";

        // Le coin haut droit de l'écran : là où le bandeau s'ancre et pivote.
        static readonly Vector2 HAUT_A_DROITE = Vector2.one;

        public ControleDuHeros heros;
        [Tooltip("l'ennemi dont le bandeau dit l'attente")]
        public ControleDeLEnnemi ennemi;

        GameObject toile;
        Image fond;
        Text texte;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Fond => fond;
        public Text Texte => texte;
        // La phrase montrée ; vide quand le bandeau est caché.
        public string Phrase { get; private set; } = "";
        public bool Visible => Phrase.Length > 0;

        bool Pret => heros != null && heros.reglages != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("BANDEAU : aucun héros, ou aucun réglage sur le héros, pour " + name);
            enabled = false;
        }

        void Start() => Fabriquer();

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            fond = null;
            texte = null;
        }

        // Ce que le bandeau dit : la chute d'abord, puis l'attente de l'ennemi ; rien sinon, ni quand un écran a pris la
        // main.
        public static string PhraseAMontrer(bool ecranOuvert, bool herosTombe, bool ennemiEnAttente)
        {
            if (ecranOuvert) return "";
            if (herosTombe) return PHRASE_DE_LA_CHUTE;
            return ennemiEnAttente ? PHRASE_DE_L_ATTENTE : "";
        }

        // Fabrique la toile une seule fois : le fond dans le coin haut droit, et son texte dedans.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var reglages = heros.reglages;

            toile = new GameObject("Toile du bandeau", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1;

            var taille = Taille(reglages);
            fond = new GameObject("Fond", typeof(Image)).GetComponent<Image>();
            fond.transform.SetParent(toile.transform, false);
            var rectDuFond = fond.rectTransform;
            rectDuFond.anchorMin = rectDuFond.anchorMax = rectDuFond.pivot = HAUT_A_DROITE;
            rectDuFond.anchoredPosition = new Vector2(-reglages.margeDuBandeau, -reglages.margeDuBandeau);
            rectDuFond.sizeDelta = taille;
            fond.color = reglages.couleurDuFondDuPanneau;
            fond.raycastTarget = false;

            texte = new GameObject("Phrase", typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(fond.transform, false);
            var rect = texte.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(reglages.rembourrageDuBandeau, reglages.rembourrageDuBandeau);
            rect.offsetMax = new Vector2(-reglages.rembourrageDuBandeau, -reglages.rembourrageDuBandeau);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = reglages.tailleDuTexteDuBandeau;
            texte.alignment = TextAnchor.MiddleCenter;
            texte.horizontalOverflow = HorizontalWrapMode.Wrap;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.color = reglages.couleurDuTexteDuPanneau;
            texte.raycastTarget = false;
            Actualiser();
        }

        // Choisit la phrase d'après le héros et l'ennemi, la pose dans la toile, et cache le bandeau quand il n'a rien à
        // dire.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            bool attente = ennemi != null && ennemi.isActiveAndEnabled && ennemi.reglages != null && !ennemi.Eveille;
            Phrase = PhraseAMontrer(heros.EntreesCoupees, heros.Tombe, attente);
            if (texte != null) texte.text = Phrase;
            var canvas = Toile;
            if (canvas != null) canvas.enabled = Visible;
        }

        // La largeur et la hauteur du bandeau, en pixels de la toile : la largeur du réglage, et le rembourrage en haut et en
        // bas autour de ses rangées de texte.
        public static Vector2 Taille(ReglagesDuHeros reglages) => new Vector2(
            reglages.largeurDuBandeau,
            reglages.rembourrageDuBandeau + reglages.rembourrageDuBandeau + reglages.rangeesDuBandeau * reglages.hauteurDUneRangeeDuBandeau);

        // Le rectangle du bandeau en pixels d'écran depuis le coin bas gauche, sur un écran de `largeur` × `hauteur` pixels :
        // à sa marge du bord droit et du haut.
        public static Rect Rectangle(ReglagesDuHeros reglages, float largeur, float hauteur)
        {
            var taille = Taille(reglages);
            return new Rect(largeur - reglages.margeDuBandeau - taille.x, hauteur - reglages.margeDuBandeau - taille.y, taille.x, taille.y);
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
