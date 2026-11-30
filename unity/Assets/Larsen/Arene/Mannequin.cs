using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le mannequin d'entraînement : il encaisse sans riposter, compte les coups et les dégâts reçus, et s'éclaire en blanc le
    // temps de son éclair (`dureeDeLEclairDuMannequin`). L'éclair ne s'arrête pas avec l'image : il se voit pendant
    // l'arrêt sur image. Il s'inscrit au registre des cibles dans l'éditeur aussi, comme toute cible.
    // Au-dessus de lui reste écrit le nombre de coups reçus et ce qu'a valu le dernier (« 2 coups · dernier : 15 ») :
    // une toile posée par-dessus le jeu, fabriquée au premier coup et jamais posée dans la scène, dont le texte suit
    // le mannequin à l'écran (`hauteurDuTexteDuMannequin` au-dessus de son milieu). Sa toile passe sous celle de la pause
    // et ne reçoit aucune entrée. La relance de la salle remet les compteurs à zéro et cache le texte jusqu'au coup suivant.
    // Taille, hauteur et couleur viennent des réglages du héros.
    [ExecuteAlways]
    public sealed class Mannequin : Cible
    {
        public const string PHRASE_D_UN_COUP = "{0} coup · dernier : {1}";
        public const string PHRASE_DES_COUPS = "{0} coups · dernier : {1}";

        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        MaterialPropertyBlock eclaire;
        float eclair;
        GameObject toile;
        Text texte;
        float hauteurDuTexte;
        Relance relance;

        public int CoupsRecus { get; private set; }
        // Les dégâts reçus, en tout et au dernier coup : le mannequin ne meurt pas, il les compte.
        public float DegatsRecus { get; private set; }
        public float DerniersDegats { get; private set; }
        public bool Eclaire => eclair > 0;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Text Texte => texte;
        // Le texte montré ; vide tant qu'aucun coup n'est reçu et après la relance.
        public string Ecrit { get; private set; } = "";

        // Ce que le texte dit après `coups` coups reçus, le dernier de `derniers` points (arrondis à l'entier) : rien
        // à zéro coup, le singulier à un, le pluriel au-delà.
        public static string Trace(int coups, float derniers)
        {
            if (coups <= 0) return "";
            return string.Format(coups == 1 ? PHRASE_D_UN_COUP : PHRASE_DES_COUPS, coups, Mathf.RoundToInt(derniers));
        }

        public override void Encaisser(ReglagesDuHeros reglage, float degats)
        {
            CoupsRecus++;
            DegatsRecus += degats;
            DerniersDegats = degats;
            eclair = reglage.dureeDeLEclairDuMannequin;
            Peindre();
            hauteurDuTexte = reglage.hauteurDuTexteDuMannequin;
            Fabriquer(reglage);
            Ecrire(Trace(CoupsRecus, DerniersDegats));
            Placer();
        }

        // Remet les compteurs à zéro, éteint l'éclair et cache le texte : le coup suivant le montre de nouveau.
        public void Remettre()
        {
            CoupsRecus = 0;
            DegatsRecus = 0;
            DerniersDegats = 0;
            eclair = 0;
            Peindre();
            Ecrire("");
        }

        // S'abonne à la relance de la même scène que le mannequin, une seule fois ; se désabonne de celle d'avant.
        public void Brancher()
        {
            var trouvee = Trouver();
            if (trouvee == null || trouvee == relance) return;
            if (relance != null) relance.EstRelancee -= Remettre;
            relance = trouvee;
            relance.EstRelancee += Remettre;
        }

        Relance Trouver()
        {
            var scene = gameObject.scene;
            foreach (var candidate in FindObjectsByType<Relance>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (candidate.gameObject.scene == scene) return candidate;
            return null;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            Brancher();
        }

        void Start() => Brancher();

        protected override void OnDisable()
        {
            if (relance != null) relance.EstRelancee -= Remettre;
            relance = null;
            base.OnDisable();
        }

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            texte = null;
        }

        void Update()
        {
            if (eclair <= 0) return;
            eclair -= Time.deltaTime;
            Peindre();
        }

        void LateUpdate() => Placer();

        // Fabrique la toile une seule fois : un texte centré, que `Placer` pose sur l'écran.
        void Fabriquer(ReglagesDuHeros reglage)
        {
            if (toile != null) return;
            toile = new GameObject("Toile du mannequin", typeof(Canvas));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1;

            texte = new GameObject("Coups reçus", typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(toile.transform, false);
            var rect = texte.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = reglage.tailleDuTexteDuMannequin;
            texte.alignment = TextAnchor.MiddleCenter;
            texte.horizontalOverflow = HorizontalWrapMode.Overflow;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.color = reglage.couleurDuTexteDuPanneau;
            texte.raycastTarget = false;
        }

        void Ecrire(string phrase)
        {
            Ecrit = phrase;
            if (texte != null) texte.text = phrase;
            var canvas = Toile;
            if (canvas != null) canvas.enabled = phrase.Length > 0;
        }

        // Pose le texte sur l'écran, au point du monde situé `hauteurDuTexte` au-dessus du mannequin. Sans caméra
        // principale, ou si ce point est derrière elle, le texte reste où il est.
        void Placer()
        {
            if (texte == null) return;
            var camera = Camera.main;
            if (camera == null) return;
            var point = camera.WorldToScreenPoint(transform.position + Vector3.up * hauteurDuTexte);
            if (point.z <= 0) return;
            texte.rectTransform.anchoredPosition = new Vector2(point.x, point.y);
        }

        void Peindre()
        {
            var rendu = GetComponentInChildren<Renderer>();
            if (rendu == null) return;
            if (!Eclaire)
            {
                rendu.SetPropertyBlock(null);
                return;
            }
            if (eclaire == null)
            {
                eclaire = new MaterialPropertyBlock();
                eclaire.SetColor(COULEUR, Color.white);
            }
            rendu.SetPropertyBlock(eclaire);
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
