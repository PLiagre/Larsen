using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le bandeau de l'arène : une phrase sur un fond plein, dans le coin haut droit de l'écran, sur une toile posée par-dessus
    // le jeu, fabriquée par script au démarrage et jamais posée dans la scène. Il dit ce que l'écran ne montre pas seul. Le
    // milieu de l'écran reste libre : c'est là que le combat se joue.
    //   - Tant que la salle attend : qu'entrer dans le cercle la lance, et à quoi sert le mannequin.
    //   - Pendant le combat : la vague où l'on en est, sur combien.
    //   - La salle nettoyée : que la porte est ouverte, et ce que la franchir fait.
    //   - Quand le héros est tombé : qu'il est tombé, et que la salle recommence. Cette phrase passe avant les autres.
    //   - Sans salle, et tant qu'un écran a pris la main (la pause ouverte), il est caché.
    // Le fond est opaque, dans les couleurs froides du panneau des commandes, hors de la famille du danger. Il ne reçoit
    // aucune entrée. Sa toile passe sous celle de la pause. Son rectangle se calcule de ses réglages et de la taille de
    // l'écran, jamais du texte mesuré : `Rectangle` le dit, et `PanneauDesCommandes.Fautes` liste ce qui passerait dessous.
    // Tailles, marges et couleurs viennent des réglages du héros.
    public sealed class BandeauDeLArene : MonoBehaviour
    {
        public const string PHRASE_DE_L_ATTENTE =
            "Entrer dans le cercle lance la salle. Le mannequin clair encaisse sans riposter : il sert à essayer ses gestes.";
        public const string PHRASE_DU_DEPART = "La salle est lancée : la première vague arrive.";
        public const string PHRASE_DE_LA_VAGUE = "Vague {0} sur {1}.";
        public const string PHRASE_DE_LA_FIN = "Salle nettoyée : la porte est ouverte. La franchir relance la salle.";
        public const string PHRASE_DE_LA_CHUTE = "Le héros est tombé : la salle recommence, la vie pleine.";

        // Le coin haut droit de l'écran : là où le bandeau s'ancre et pivote.
        static readonly Vector2 HAUT_A_DROITE = Vector2.one;

        public ControleDuHeros heros;
        [Tooltip("la salle dont le bandeau dit l'état")]
        public ControleDeLaSalle salle;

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

        // Ce que le bandeau dit : rien quand un écran a pris la main ; la chute d'abord ; puis l'état de la salle, s'il y en
        // a une (`etat` nul sinon) : son attente, sa première vague qui arrive, la vague où l'on en est, sa fin.
        public static string PhraseAMontrer(bool ecranOuvert, bool herosTombe, EtatDeLaSalle? etat, int vaguesParties, int nombreDeVagues)
        {
            if (ecranOuvert) return "";
            if (herosTombe) return PHRASE_DE_LA_CHUTE;
            if (!etat.HasValue) return "";
            if (etat.Value == EtatDeLaSalle.Attente) return PHRASE_DE_L_ATTENTE;
            if (etat.Value == EtatDeLaSalle.Nettoyee) return PHRASE_DE_LA_FIN;
            return vaguesParties <= 0 ? PHRASE_DU_DEPART : string.Format(PHRASE_DE_LA_VAGUE, vaguesParties, nombreDeVagues);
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

        // Choisit la phrase d'après le héros et la salle, la pose dans la toile, et cache le bandeau quand il n'a rien à
        // dire.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            // Une salle refusée ne se joue pas : le bandeau ne promet rien d'elle.
            bool jouable = salle != null && salle.enabled && salle.gameObject.activeInHierarchy && salle.Preparer();
            Phrase = PhraseAMontrer(heros.EntreesCoupees, heros.Tombe, jouable ? salle.Etat : (EtatDeLaSalle?)null,
                jouable ? salle.VaguesParties : 0, jouable ? salle.NombreDeVagues : 0);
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
