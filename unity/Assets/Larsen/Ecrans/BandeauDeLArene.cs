using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le bandeau de l'arène : une phrase sur un fond plein, dans le coin haut droit de l'écran, sur une toile posée par-dessus
    // le jeu, fabriquée par script au démarrage et jamais posée dans la scène. Il dit où l'on en est, sans phrase de règle :
    // les règles se disent à la page de la pause. Le milieu de l'écran reste libre : c'est là que le combat se joue.
    //   - Dans une run : le rang de la salle sur le nombre de salles de la run, puis, séparé par un point médian, l'état de
    //     la salle. Tant qu'elle attend, le rang seul ; pendant le compte des temps avant la première vague, ce compte ;
    //     en combat, la vague où l'on en est ; nettoyée, sa fin. À la halte, un seul mot.
    //   - Sans run : l'état de la salle seul (le compte, la vague, la fin), et rien tant qu'elle attend.
    //   - Pendant le combat du boss (le boss relié est engagé), le mot « Boss » seul, quel que soit l'état de la salle.
    //   - Sans salle, avec une salle ou une run que le cœur refuse, tant qu'un écran a pris la main (la pause ouverte),
    //     quand le héros est tombé (l'écran de mort le dit), quand la run reliée est finie (l'écran de fin le dit) et quand
    //     le boss relié est tombé (l'écran de sa défaite le dit), il est caché.
    //   - La phrase commence par une majuscule.
    // Le fond est opaque, dans les couleurs froides du panneau des commandes, hors de la famille du danger. Il ne reçoit
    // aucune entrée. Sa toile passe sous celle de la pause. Son rectangle se calcule de ses réglages et de la taille de
    // l'écran, jamais du texte mesuré : `Rectangle` le dit, et `PanneauDesCommandes.Fautes` liste ce qui passerait dessous.
    // Tailles, marges et couleurs viennent des réglages du héros.
    public sealed class BandeauDeLArene : MonoBehaviour
    {
        public const string PHRASE_DE_LA_SALLE = "Salle {0} sur {1}";
        public const string SEPARATEUR = " · ";
        public const string PHRASE_DU_COMPTE = "vague 1 dans {0} temps";
        public const string PHRASE_DE_LA_VAGUE = "vague {0} sur {1}";
        public const string PHRASE_DE_LA_FIN = "nettoyée";
        public const string PHRASE_DE_LA_HALTE = "Halte";
        public const string PHRASE_DU_BOSS = "Boss";

        // Le coin haut droit de l'écran : là où le bandeau s'ancre et pivote.
        static readonly Vector2 HAUT_A_DROITE = Vector2.one;

        public ControleDuHeros heros;
        [Tooltip("la salle dont le bandeau dit l'état")]
        public ControleDeLaSalle salle;
        [Tooltip("la run dont le bandeau dit le rang de la salle sur le nombre de salles ; sans run, il dit l'état de la salle seul")]
        public ControleDeLaRun run;
        [Tooltip("le boss dont le bandeau dit le combat ; sans lui, il ne le dit jamais")]
        public ControleDuBoss boss;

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

        // Ce que le bandeau dit : rien quand un écran a pris la main ni quand le héros est tombé ; pendant le combat du boss
        // (`auBoss`), « Boss » seul, quel que soit l'état de la salle, même sans salle (`etat` nul) ; sinon rien sans salle ;
        // « Halte » à la halte ; sinon le rang de la salle (`numeroDeLaSalle` sur `nombreDeSalles`, seulement quand la run
        // a au moins une salle, 0 sans run), puis l'état de la salle : rien tant qu'elle attend, le compte des temps de
        // combat qui restent avant sa première vague (`tempsAvantLaPremiere`, jamais sous 0), la vague où l'on en est, sa fin.
        // La phrase commence par une majuscule.
        public static string PhraseAMontrer(bool ecranOuvert, bool herosTombe, EtatDeLaSalle? etat, int vaguesParties, int nombreDeVagues,
            long tempsAvantLaPremiere, int numeroDeLaSalle, int nombreDeSalles, bool enHalte, bool auBoss = false)
        {
            if (ecranOuvert || herosTombe) return "";
            if (auBoss) return PHRASE_DU_BOSS;
            if (!etat.HasValue) return "";
            if (enHalte) return PHRASE_DE_LA_HALTE;
            var morceaux = new List<string>();
            if (nombreDeSalles >= 1) morceaux.Add(string.Format(PHRASE_DE_LA_SALLE, numeroDeLaSalle, nombreDeSalles));
            switch (etat.Value)
            {
                case EtatDeLaSalle.Nettoyee:
                    morceaux.Add(PHRASE_DE_LA_FIN);
                    break;
                case EtatDeLaSalle.Combat:
                    morceaux.Add(vaguesParties <= 0
                        ? string.Format(PHRASE_DU_COMPTE, Math.Max(0, tempsAvantLaPremiere))
                        : string.Format(PHRASE_DE_LA_VAGUE, vaguesParties, nombreDeVagues));
                    break;
            }
            if (morceaux.Count == 0) return "";
            string phrase = string.Join(SEPARATEUR, morceaux);
            return char.ToUpperInvariant(phrase[0]) + phrase.Substring(1);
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

        // Choisit la phrase d'après le héros, la salle et la run, la pose dans la toile, et cache le bandeau quand il n'a rien
        // à dire.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            // Une salle ou une run refusée ne se joue pas : le bandeau ne promet rien d'elle.
            bool avecRun = run != null && run.Plan != null;
            bool jouable = (run == null || avecRun) && salle != null && salle.enabled && salle.gameObject.activeInHierarchy && salle.Preparer();
            // La run finie et le boss tombé ont leur écran : il parle à la place du bandeau, comme une pause ouverte.
            bool ecranOuvert = heros.EntreesCoupees || (run != null && run.Finie) || (boss != null && boss.Vaincu);
            Phrase = PhraseAMontrer(ecranOuvert, heros.Tombe, jouable ? salle.Etat : (EtatDeLaSalle?)null,
                jouable ? salle.VaguesParties : 0, jouable ? salle.NombreDeVagues : 0,
                jouable ? salle.TempsAvantLaProchaineVague : 0,
                avecRun ? run.NumeroDeLaSalle : 0, avecRun ? run.NombreDeSalles : 0, jouable && salle.EnHalte,
                boss != null && boss.Engage);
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
