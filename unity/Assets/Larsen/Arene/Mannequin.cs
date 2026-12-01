using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le mannequin d'entraînement : il encaisse sans riposter, compte les coups et les dégâts reçus, et s'éclaire en blanc le
    // temps de son éclair (`dureeDeLEclairDuMannequin`). L'éclair ne s'arrête pas avec l'image : il se voit pendant
    // l'arrêt sur image. Il s'inscrit au registre des cibles dans l'éditeur aussi, comme toute cible.
    // Au-dessus de lui reste écrit son nom (« Mannequin : frappez-le pour essayer vos gestes ») avant le premier coup et
    // après la relance de la salle, puis le nombre de coups reçus, ce qu'a valu le dernier et si ce coup était sur le
    // temps (« 2 coups · dernier : 15, sur le temps », « 1 coup · dernier : 10, hors du temps »). Quand aucun morceau
    // n'a jugé le coup, la trace n'en dit rien de plus (« 1 coup · dernier : 10 »). Le texte est sur une toile posée
    // par-dessus le jeu, fabriquée au démarrage du jeu ou, à défaut, au premier coup, et jamais posée dans la scène : en
    // édition, la scène ne reçoit aucune toile. Le texte suit le mannequin à l'écran (`hauteurDuTexteDuMannequin` au-dessus
    // de son milieu). Sa toile passe sous celle de la pause et ne reçoit aucune entrée. La relance de la salle remet les
    // compteurs à zéro et réécrit le nom.
    // Taille, hauteur et couleur viennent des réglages du héros posés sur le mannequin ; sans eux, la toile n'est
    // fabriquée qu'au premier coup, avec le réglage du héros qui frappe.
    [ExecuteAlways]
    public sealed class Mannequin : Cible
    {
        public const string NOM = "Mannequin : frappez-le pour essayer vos gestes";
        public const string PHRASE_D_UN_COUP = "{0} coup · dernier : {1}";
        public const string PHRASE_DES_COUPS = "{0} coups · dernier : {1}";
        public const string SUR_LE_TEMPS = ", sur le temps";
        public const string HORS_DU_TEMPS = ", hors du temps";

        [Tooltip("taille, hauteur et couleur du texte ; sans eux, le texte n'apparaît qu'au premier coup, avec le réglage du héros qui frappe")]
        public ReglagesDuHeros reglages;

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
        // Le jugement du dernier coup : vrai s'il était sur le temps, faux hors du temps ; nul si aucun morceau ne l'a
        // jugé, ou à zéro coup.
        public bool? DernierSurLeTemps { get; private set; }
        // Le texte montré : vide tant que rien n'est écrit, puis le nom à zéro coup, puis la trace du dernier coup.
        public string Ecrit { get; private set; } = "";

        // Ce que le texte dit après `coups` coups reçus, le dernier de `derniers` points (arrondis à l'entier) : le nom
        // à zéro coup, puis le singulier à un, le pluriel au-delà, suivis de « sur le temps » ou « hors du temps » si le
        // coup a été jugé, de rien s'il ne l'a pas été.
        public static string Trace(int coups, float derniers, bool? surLeTemps)
        {
            if (coups <= 0) return NOM;
            string phrase = string.Format(coups == 1 ? PHRASE_D_UN_COUP : PHRASE_DES_COUPS, coups, Mathf.RoundToInt(derniers));
            if (!surLeTemps.HasValue) return phrase;
            return phrase + (surLeTemps.Value ? SUR_LE_TEMPS : HORS_DU_TEMPS);
        }

        public override void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps = null)
        {
            CoupsRecus++;
            DegatsRecus += degats;
            DerniersDegats = degats;
            DernierSurLeTemps = surLeTemps;
            eclair = reglage.dureeDeLEclairDuMannequin;
            Peindre();
            hauteurDuTexte = reglage.hauteurDuTexteDuMannequin;
            Fabriquer(reglages != null ? reglages : reglage);
            Ecrire(Trace(CoupsRecus, DerniersDegats, DernierSurLeTemps));
            Placer();
        }

        // Fabrique la toile avec les réglages posés sur le mannequin, si elle manque, puis écrit le nom tant qu'aucun coup
        // n'est reçu (la trace en cours sinon) et pose le texte. Sans réglages posés, ne fabrique rien : la toile attend
        // le premier coup.
        public void Fabriquer()
        {
            if (reglages == null) return;
            Fabriquer(reglages);
            Ecrire(CoupsRecus == 0 ? Trace(0, 0, null) : Ecrit);
            Placer();
        }

        // Remet les compteurs à zéro, éteint l'éclair et réécrit le nom. Fabrique la toile si elle manque et que les
        // réglages sont posés ; sans eux, le nom est retenu et s'écrira avec la toile, au premier coup.
        public void Remettre()
        {
            CoupsRecus = 0;
            DegatsRecus = 0;
            DerniersDegats = 0;
            DernierSurLeTemps = null;
            eclair = 0;
            Peindre();
            if (reglages != null) Fabriquer(reglages);
            Ecrire(Trace(0, 0, null));
            Placer();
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

        // En édition, la scène ne reçoit aucune toile : elle n'est fabriquée que dans le jeu.
        void Start()
        {
            Brancher();
            if (Application.isPlaying) Fabriquer();
        }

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

        // Pose le texte sur l'écran, au point du monde situé à la hauteur des réglages posés sur le mannequin (celle du
        // dernier coup, sans eux) au-dessus de lui. Sans caméra principale, ou si ce point est derrière elle, le texte
        // reste où il est.
        void Placer()
        {
            if (texte == null) return;
            var camera = Camera.main;
            if (camera == null) return;
            float hauteur = reglages != null ? reglages.hauteurDuTexteDuMannequin : hauteurDuTexte;
            var point = camera.WorldToScreenPoint(transform.position + Vector3.up * hauteur);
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
