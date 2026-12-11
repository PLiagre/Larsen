using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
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
    // édition, la scène ne reçoit aucune toile. Le texte suit le mannequin à l'écran, au plus près du point situé à
    // `hauteurDuTexteDuMannequin` au-dessus de son milieu, jamais hors de l'écran ni sous un rectangle de l'interface
    // (`RectanglesDeLInterface` : les deux jauges, la rangée du combo, les cases de l'équipement, le bandeau, le rappel
    // de la pause, plus le panneau des commandes entier quand il se montre et la carte du butin quand elle se montre),
    // chacun calculé par la fonction de son écran. Le panneau replié, pendant le combat de la salle, ne laisse que son
    // rappel : le texte reste alors près du mannequin, là où le panneau entier se trouvait. Sa toile passe sous celle de la pause et ne reçoit
    // aucune entrée. La relance de la salle remet les compteurs à zéro et réécrit le nom.
    //   - `AuPlusPres` dit où va un rectangle de la taille du texte : au point voulu s'il y tient, sinon à la position la
    //     plus proche, dans l'écran, qui ne coupe aucun rectangle (un côté peut toucher un rectangle, jamais le couper).
    //     Quand aucune ne convient, elle rend la plus proche dans l'écran et le dit (`libre` faux).
    //   - Le héros et le panneau se retrouvent dans la scène du mannequin, ou se posent par `HerosDeLaScene` et
    //     `PanneauDeLaScene`. Sans panneau fabriqué, ou panneau caché, il ne retient rien. Sans héros, aucun
    //     rectangle de l'interface.
    //   - Sa toile est posée dans la scène du mannequin, jamais sous lui : confiée à une caméra pour une photo, une toile
    //     hérite de l'échelle de son parent, et le texte ne serait plus où il est calculé.
    //   - Face au boss, il se retire (`Retirer`) : son objet s'éteint (il ne se voit plus, ne se touche plus, ne bloque
    //     plus) et la toile de son nom aussi, qui n'est pas son enfant. `Rendre` le rallume et réécrit son nom, comme la
    //     relance ; un mannequin déjà éteint par ailleurs au moment du retrait n'est pas rallumé.
    // Taille, hauteur et couleur viennent des réglages du héros posés sur le mannequin ; sans eux, la toile n'est
    // fabriquée qu'au premier coup, avec le réglage du héros qui frappe.
    // Après la caméra du héros, qui suit dans son LateUpdate à l'ordre par défaut.
    [ExecuteAlways]
    [DefaultExecutionOrder(1)]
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
        ControleDuHeros heros;
        PanneauDesCommandes panneau;
        EmplacementsDuHeros emplacements;
        CarteDuButin carte;
        readonly List<Rect> interfaceDeLEcran = new List<Rect>();
        // Retiré face au boss, et s'il était allumé au moment du retrait.
        bool retire;
        bool allumeAuRetrait;

        public int CoupsRecus { get; private set; }
        // Vrai entre `Retirer` et `Rendre` : le boss est dans l'arène.
        public bool Retire => retire;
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
        // Le rectangle du texte en pixels d'écran depuis le coin bas gauche, tel qu'il est posé ; nul avant la fabrication.
        public Rect? RectangleDuTexte => texte != null ? RectangleDe(texte.rectTransform) : (Rect?)null;
        // La dernière pose a trouvé une place qui ne coupe aucun rectangle de l'interface.
        public bool TexteLibre { get; private set; } = true;
        // Le héros de la scène du mannequin, dont il lit les réglages et le morceau pour les rectangles de l'interface.
        public ControleDuHeros HerosDeLaScene
        {
            get => heros != null ? heros : (heros = DeLaScene<ControleDuHeros>());
            set => heros = value;
        }
        // Le panneau des commandes de la scène du mannequin.
        public PanneauDesCommandes PanneauDeLaScene
        {
            get => panneau != null ? panneau : (panneau = DeLaScene<PanneauDesCommandes>());
            set => panneau = value;
        }
        // Les cases de l'équipement de la scène du mannequin ; nulles s'il n'y en a pas : elles ne retiennent rien.
        public EmplacementsDuHeros EmplacementsDeLaScene
        {
            get => emplacements != null ? emplacements : (emplacements = DeLaScene<EmplacementsDuHeros>());
            set => emplacements = value;
        }
        // La carte du butin de la scène du mannequin ; nulle s'il n'y en a pas. Montrée, elle retient le texte comme le
        // panneau des commandes.
        public CarteDuButin CarteDeLaScene
        {
            get => carte != null ? carte : (carte = DeLaScene<CarteDuButin>());
            set => carte = value;
        }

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

        public override void Encaisser(ReglagesDuHeros reglage, float degats, bool? surLeTemps = null, ForceDuCoup force = ForceDuCoup.SansForce, Vector2 sens = default)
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

        // Le boss entre : le mannequin s'éteint, et la toile de son nom avec lui. Il note s'il était allumé, pour que `Rendre`
        // ne rallume pas un mannequin éteint par ailleurs. Rien s'il est déjà retiré.
        public void Retirer()
        {
            if (retire) return;
            retire = true;
            allumeAuRetrait = gameObject.activeSelf;
            if (toile != null) toile.SetActive(false);
            gameObject.SetActive(false);
        }

        // Le boss est remis : le mannequin se rallume s'il l'était au retrait, sa toile aussi, et son nom est réécrit, les
        // compteurs à zéro. Rien s'il n'est pas retiré.
        public void Rendre()
        {
            if (!retire) return;
            retire = false;
            if (!allumeAuRetrait) return;
            gameObject.SetActive(true);
            if (toile != null) toile.SetActive(true);
            Remettre();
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

        void Update() => Avancer(Time.deltaTime);

        // Fait passer `secondes` sur l'éclair : à sa fin, les rendus reprennent leur couleur.
        public void Avancer(float secondes)
        {
            if (eclair <= 0) return;
            eclair -= secondes;
            Peindre();
        }

        void LateUpdate() => Placer();

        // Fabrique la toile une seule fois : un texte centré, que `Placer` pose sur l'écran.
        void Fabriquer(ReglagesDuHeros reglage)
        {
            if (toile != null) return;
            toile = new GameObject("Toile du mannequin", typeof(Canvas));
            var scene = gameObject.scene;
            if (scene.IsValid() && scene.isLoaded) SceneManager.MoveGameObjectToScene(toile, scene);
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

        // Pose le texte sur l'écran que rend la caméra principale. Sans elle, le texte reste où il est.
        void Placer()
        {
            var camera = Camera.main;
            if (camera == null) return;
            Placer(camera, camera.pixelWidth, camera.pixelHeight);
        }

        // Pose le texte sur un écran de `largeur` × `hauteur` pixels vu par `camera`, au plus près du point du monde situé à
        // la hauteur des réglages posés sur le mannequin (celle du dernier coup, sans eux) au-dessus de lui, hors des
        // rectangles de l'interface. Si ce point est derrière la caméra, le texte reste où il est.
        public void Placer(Camera camera, int largeur, int hauteur)
        {
            if (texte == null || camera == null || largeur <= 0 || hauteur <= 0) return;
            texte.rectTransform.sizeDelta = new Vector2(texte.preferredWidth, texte.preferredHeight);
            float haut = reglages != null ? reglages.hauteurDuTexteDuMannequin : hauteurDuTexte;
            RemplirLInterface(largeur, hauteur);
            var place = PlaceDuTexte(camera, largeur, hauteur, transform.position + Vector3.up * haut, texte.rectTransform.sizeDelta, interfaceDeLEcran, out bool libre);
            if (!place.HasValue) return;
            TexteLibre = libre;
            texte.rectTransform.anchoredPosition = place.Value.center;        }

        // Où va le rectangle du texte, de `taille` pixels, pour le point du monde `point` sur un écran de `largeur` ×
        // `hauteur` pixels vu par `camera` : voir `AuPlusPres`. Nul si le point est derrière la caméra.
        public static Rect? PlaceDuTexte(Camera camera, int largeur, int hauteur, Vector3 point, Vector2 taille,
            IReadOnlyList<Rect> interfaceDeLEcran, out bool libre)
        {
            libre = true;
            // La caméra regarde vers ses z négatifs.
            if (!(camera.worldToCameraMatrix.MultiplyPoint(point).z < -camera.nearClipPlane)) return null;
            return AuPlusPres(PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, point), taille, largeur, hauteur, interfaceDeLEcran, out libre);
        }

        // Le milieu d'une taille.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        // Le rectangle de `taille` pixels, dans l'écran de `largeur` × `hauteur`, dont le centre est le plus près de `voulu`
        // sans couper aucun des rectangles de `interfaceDeLEcran` : le centre au point voulu, ou collé à un côté d'un
        // rectangle, ou à un bord de l'écran, sur chaque axe ; le meilleur de ces candidats est le plus proche de tous.
        // `libre` est faux quand aucun ne convient : le rectangle rendu est alors le plus proche dans l'écran.
        public static Rect AuPlusPres(Vector2 voulu, Vector2 taille, int largeur, int hauteur, IReadOnlyList<Rect> interfaceDeLEcran, out bool libre)
        {
            var moitie = taille * MOITIE;
            var xs = new List<float> { voulu.x, moitie.x, largeur - moitie.x };
            var ys = new List<float> { voulu.y, moitie.y, hauteur - moitie.y };
            if (interfaceDeLEcran != null)
            {
                foreach (var r in interfaceDeLEcran)
                {
                    xs.Add(r.xMin - moitie.x);
                    xs.Add(r.xMax + moitie.x);
                    ys.Add(r.yMin - moitie.y);
                    ys.Add(r.yMax + moitie.y);
                }
            }
            var plusProche = Vector2.zero;
            var plusProcheLibre = Vector2.zero;
            float distance = float.PositiveInfinity, distanceLibre = float.PositiveInfinity;
            foreach (float x in xs)
            {
                float cx = Centrer(x, moitie.x, largeur);
                foreach (float y in ys)
                {
                    var centre = new Vector2(cx, Centrer(y, moitie.y, hauteur));
                    float ecart = (centre - voulu).sqrMagnitude;
                    if (ecart < distance)
                    {
                        distance = ecart;
                        plusProche = centre;
                    }
                    if (ecart < distanceLibre && !Coupe(new Rect(centre - moitie, taille), interfaceDeLEcran))
                    {
                        distanceLibre = ecart;
                        plusProcheLibre = centre;
                    }
                }
            }
            libre = distanceLibre < float.PositiveInfinity;
            return new Rect((libre ? plusProcheLibre : plusProche) - moitie, taille);
        }

        // Le centre `v` ramené pour que le rectangle de demi-taille `moitie` tienne dans `[0, bout]` ; au milieu s'il est
        // plus grand que l'écran.
        static float Centrer(float v, float moitie, float bout) =>
            moitie + moitie > bout ? bout * MOITIE : Mathf.Clamp(v, moitie, bout - moitie);

        // Vrai si `r` coupe un des rectangles de `interfaceDeLEcran` de plus que la tolérance.
        public static bool Coupe(Rect r, IReadOnlyList<Rect> interfaceDeLEcran)
        {
            if (interfaceDeLEcran == null) return false;
            foreach (var autre in interfaceDeLEcran)
            {
                if (!(autre.width > 0 && autre.height > 0)) continue;
                if (Chevauche(r.xMin, r.xMax, autre.xMin, autre.xMax) && Chevauche(r.yMin, r.yMax, autre.yMin, autre.yMax)) return true;
            }
            return false;
        }

        // Vrai si deux segments se recouvrent : se toucher, aux erreurs d'arrondi près, n'est pas se recouvrir.
        static bool Chevauche(float min, float max, float autreMin, float autreMax)
        {
            float debut = Mathf.Max(min, autreMin), fin = Mathf.Min(max, autreMax);
            return fin > debut && !Mathf.Approximately(fin, debut);
        }

        // Les rectangles de l'interface du héros de la scène sur un écran de `largeur` × `hauteur` pixels, de la fonction de
        // chaque écran (le rappel de la pause y est toujours), puis le panneau des commandes entier quand il se montre : replié,
        // il ne retient plus rien.
        void RemplirLInterface(int largeur, int hauteur)
        {
            interfaceDeLEcran.Clear();
            var h = HerosDeLaScene;
            if (h == null || h.reglages == null) return;
            var horloge = h.horloge;
            var cases = EmplacementsDeLaScene;
            interfaceDeLEcran.AddRange(ReperesAuBord.RectanglesDeLInterface(h.reglages, horloge != null ? horloge.couches : null,
                cases != null ? cases.reglages : null, cases != null ? cases.Nombre : 0, largeur, hauteur));
            var p = PanneauDeLaScene;
            if (p != null && p.Visible) interfaceDeLEcran.Add(p.RectangleALEcran);
            var carte = CarteDeLaScene;
            if (carte != null && carte.Visible && carte.reglages != null) interfaceDeLEcran.Add(CarteDuButin.Rectangle(carte.reglages, largeur, hauteur));
        }

        // Le rectangle d'un élément de toile ancré au coin bas gauche, en pixels d'écran.
        static Rect RectangleDe(RectTransform rect) =>
            new Rect(rect.anchoredPosition - Vector2.Scale(rect.pivot, rect.sizeDelta), rect.sizeDelta);

        // Le premier composant `T` actif de la scène du mannequin ; nul s'il n'y en a pas.
        T DeLaScene<T>() where T : Component
        {
            var scene = gameObject.scene;
            foreach (var candidat in FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (candidat.gameObject.scene == scene) return candidat;
            return null;
        }

        // Peint en blanc chacun de ses rendus, ceux de ses enfants compris (le modèle du Studio qui l'habille), le temps de
        // l'éclair ; hors de l'éclair, chacun reprend sa couleur.
        void Peindre()
        {
            if (Eclaire && eclaire == null)
            {
                eclaire = new MaterialPropertyBlock();
                eclaire.SetColor(COULEUR, Color.white);
            }
            foreach (var rendu in GetComponentsInChildren<Renderer>())
                rendu.SetPropertyBlock(Eclaire ? eclaire : null);
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
