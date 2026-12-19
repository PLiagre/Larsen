using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Un chiffre des dégâts tel qu'il vit à l'écran : ce qui a été touché (une cible, ou le héros), le point du monde d'où il
    // part, son texte, sa taille en points, sa couleur, son décalage de côté en pixels et son âge en secondes de jeu. La
    // dernière pose dit s'il se montre et où.
    public sealed class ChiffreALEcran
    {
        public readonly object cible;
        public readonly Vector3 depart;
        public readonly string texte;
        public readonly int taille;
        public readonly Color couleur;
        public readonly float decalage;

        public float Age { get; internal set; }
        // La dernière pose lui a trouvé une place libre : il s'écrit. Faux, il vit sans s'écrire.
        public bool Montre { get; internal set; }
        // Son rectangle à la dernière pose, en pixels d'écran depuis le coin bas gauche, et le centre qu'il voulait avant
        // d'éviter les zones et l'interface.
        public Rect Rectangle { get; internal set; }
        public Vector2 Voulu { get; internal set; }

        public ChiffreALEcran(object cible, Vector3 depart, string texte, int taille, Color couleur, float decalage)
        {
            this.cible = cible;
            this.depart = depart;
            this.texte = texte;
            this.taille = taille;
            this.couleur = couleur;
            this.decalage = decalage;
        }
    }

    // Les chiffres des dégâts, sans scène ni écran.
    //   - `Ajouter` en pose un : sa taille est celle des réglages fois l'échelle du coup, chacune sous son plafond. Deux
    //     chiffres vivants de suite sur la même cible s'écartent de côté, sans hasard : le premier au milieu, puis un pas à
    //     droite, un pas à gauche, deux pas à droite… Au-delà du nombre maximal, le plus ancien laisse sa place.
    //   - `Avancer` les vieillit de secondes de jeu : un chiffre monte de sa montée pendant sa durée, en ligne droite, reste
    //     plein la première moitié, s'efface sur la seconde, puis disparaît.
    //   - `Placer` dit où va son rectangle : à sa place voulue s'il tient dans l'écran sans couper aucun obstacle (une zone
    //     d'attaque à l'écran, un rectangle de l'interface), sinon à la place libre la plus proche (`Mannequin.AuPlusPres`) si
    //     elle est à la distance maximale au plus ; sinon nulle part, et il ne s'écrit pas.
    // Tous les chiffres viennent des réglages du héros.
    public sealed class ChiffresALEcran
    {
        // Le milieu d'une taille, d'une durée.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        readonly ReglagesDuHeros reglages;
        readonly List<ChiffreALEcran> vivants = new List<ChiffreALEcran>();

        public ChiffresALEcran(ReglagesDuHeros reglages)
        {
            this.reglages = reglages ?? throw new ArgumentNullException(nameof(reglages));
        }

        // Les chiffres vivants, du plus ancien au plus récent.
        public IReadOnlyList<ChiffreALEcran> Vivants => vivants;

        // Le nombre de chiffres posés depuis la création, vivants ou non : la mesure en lit la différence entre deux instants.
        public long Poses { get; private set; }

        // Le texte d'un coup porté : ses dégâts arrondis à l'entier.
        public static string TexteDUnCoupPorte(float degats) => Mathf.RoundToInt(degats).ToString();

        // Le texte d'un coup reçu : « −N », N étant les points de vie perdus fois ce qu'un point vaut à l'écran.
        public static string TexteDUnCoupRecu(int pointsPerdus, int valeurDUnPoint) => "−" + (pointsPerdus * valeurDUnPoint);

        // Le décalage de côté du chiffre de rang `rang` parmi ceux qui vivent sur la même cible : 0, +1, −1, +2, −2… pas.
        public static float Decalage(int rang, float pas)
        {
            int pasDeCote = (rang + 1) >> 1;
            return ((rang & 1) == 1 ? pasDeCote : -pasDeCote) * pas;
        }

        // Pose un chiffre de `texte` sur `cible`, parti de `depart`, à l'échelle `echelle` et de `couleur`.
        public ChiffreALEcran Ajouter(object cible, Vector3 depart, string texte, float echelle, Color couleur)
        {
            int rang = 0;
            foreach (var chiffre in vivants)
                if (ReferenceEquals(chiffre.cible, cible)) rang++;
            int taille = Mathf.RoundToInt(reglages.TailleDuChiffre * reglages.EchelleDuChiffreBornee(echelle));
            while (vivants.Count >= Mathf.Max(1, reglages.chiffresMaximaux)) vivants.RemoveAt(0);
            var nouveau = new ChiffreALEcran(cible, depart, texte, taille, couleur, Decalage(rang, reglages.decalageDeCoteDuChiffre));
            vivants.Add(nouveau);
            Poses++;
            return nouveau;
        }

        // Vieillit chaque chiffre de `secondes` de jeu ; celui qui a passé sa durée disparaît.
        public void Avancer(float secondes)
        {
            float duree = reglages.DureeDuChiffre;
            foreach (var chiffre in vivants) chiffre.Age += secondes;
            vivants.RemoveAll(c => c.Age >= duree);
        }

        public void Vider() => vivants.Clear();

        // La part de sa durée qu'un chiffre a vécue, de 0 à 1.
        public float Part(ChiffreALEcran chiffre) => Mathf.Clamp01(chiffre.Age / reglages.DureeDuChiffre);

        // Le point du monde où le chiffre est maintenant : son départ, monté de sa part de la montée.
        public Vector3 PointDuMonde(ChiffreALEcran chiffre) => chiffre.depart + Vector3.up * (reglages.MonteeDuChiffre * Part(chiffre));

        // Son opacité : pleine la première moitié de sa durée, puis elle descend à zéro en ligne droite.
        public float Opacite(ChiffreALEcran chiffre)
        {
            float part = Part(chiffre);
            return part <= MOITIE ? 1 : Mathf.Clamp01((1 - part) / MOITIE);
        }

        // Où va un rectangle de `taille` voulu centré en `voulu`, sur un écran de `largeur` × `hauteur` : à sa place s'il y
        // tient sans couper aucun `obstacles`, sinon à la place libre la plus proche à `deplacementMaximal` pixels au plus.
        // Faux s'il n'y en a pas : le chiffre ne s'écrit pas. `proches` est une liste de travail.
        public static bool Placer(Vector2 voulu, Vector2 taille, int largeur, int hauteur, IReadOnlyList<Rect> obstacles, float deplacementMaximal,
            List<Rect> proches, out Rect place)
        {
            place = new Rect(voulu - taille * MOITIE, taille);
            bool dansLEcran = place.xMin >= 0 && place.yMin >= 0 && place.xMax <= largeur && place.yMax <= hauteur;
            if (dansLEcran && !Mannequin.Coupe(place, obstacles)) return true;
            // Une place à la distance maximale au plus ne peut couper qu'un obstacle de ce voisinage.
            var marge = Vector2.one * deplacementMaximal;
            var voisinage = new Rect(place.position - marge, taille + marge + marge);
            proches.Clear();
            if (obstacles != null)
                foreach (var obstacle in obstacles)
                    if (obstacle.Overlaps(voisinage)) proches.Add(obstacle);
            place = Mannequin.AuPlusPres(voulu, taille, largeur, hauteur, proches, out bool libre);
            return libre && Vector2.Distance(place.center, voulu) <= deplacementMaximal;
        }

        // Le rectangle à l'écran de `largeur` × `hauteur` que couvre la boîte `boite` du monde vue par `camera` : celui de ses
        // huit coins projetés. Nul si un coin est derrière la caméra.
        public static Rect? RectangleALEcran(Camera camera, int largeur, int hauteur, Bounds boite)
        {
            var min = boite.min;
            var max = boite.max;
            float[] xs = { min.x, max.x }, ys = { min.y, max.y }, zs = { min.z, max.z };
            var bas = Vector2.positiveInfinity;
            var haut = Vector2.negativeInfinity;
            foreach (float x in xs)
                foreach (float y in ys)
                    foreach (float z in zs)
                    {
                        var coin = new Vector3(x, y, z);
                        // La caméra regarde vers ses z négatifs.
                        if (!(camera.worldToCameraMatrix.MultiplyPoint(coin).z < -camera.nearClipPlane)) return null;
                        var ecran = PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, coin);
                        bas = Vector2.Min(bas, ecran);
                        haut = Vector2.Max(haut, ecran);
                    }
            return Rect.MinMaxRect(bas.x, bas.y, haut.x, haut.y);
        }

        // Les fautes de rectangles de chiffres : chacun qui coupe une zone d'attaque ou un rectangle de l'interface. Aucun
        // chiffre ne prouve rien : c'est une faute.
        public static List<string> Fautes(IReadOnlyList<Rect> chiffres, IReadOnlyList<Rect> zones, IReadOnlyList<Rect> interfaceDeLEcran)
        {
            var fautes = new List<string>();
            if (chiffres == null || chiffres.Count == 0)
            {
                fautes.Add("aucun chiffre : le contrôle ne prouve rien");
                return fautes;
            }
            foreach (var chiffre in chiffres)
            {
                if (zones != null)
                    foreach (var zone in zones)
                        if (Mannequin.Coupe(chiffre, new[] { zone })) fautes.Add("le chiffre " + chiffre + " coupe la zone " + zone);
                if (interfaceDeLEcran != null)
                    foreach (var rectangle in interfaceDeLEcran)
                        if (Mannequin.Coupe(chiffre, new[] { rectangle })) fautes.Add("le chiffre " + chiffre + " coupe l'interface " + rectangle);
            }
            return fautes;
        }
    }

    // Les chiffres des dégâts à l'écran : chaque coup que le héros porte écrit un instant ses dégâts au-dessus de la cible
    // touchée, chaque coup qu'il reçoit écrit « −N » au-dessus de lui. Le héros les pose (`Porter`, `Recevoir`) ; ce composant
    // les vieillit en secondes de jeu et les place à chaque image (`ChiffresALEcran`).
    //   - Un chiffre part de `hauteurDuChiffre` au-dessus de la tête de ce qui est touché (le haut de son corps), monte et
    //     s'efface ; la taille et l'or viennent du coup, la couleur d'un coup reçu est un rouge clair. Aucune n'est celle du
    //     danger.
    //   - Son rectangle ne coupe ni la zone à l'écran d'une attaque qui n'est pas tombée (le contour de chaque zone visible
    //     d'un ennemi ou du boss, projeté), ni un rectangle de l'interface (`ReperesAuBord.RectanglesDeLInterface` sur la
    //     salle de la scène, plus le panneau des commandes entier quand il se montre et la carte du butin quand elle se
    //     montre). Sinon il va à la place libre la plus proche, à `deplacementMaximalDuChiffre` au plus ; sinon il ne
    //     s'écrit pas à cette image.
    //   - Sa toile et ses `chiffresMaximaux` textes, chacun avec son contour sombre, sont fabriqués d'avance avec le héros
    //     (`Preparer`), par script, jamais posés dans la scène, et les glyphes des chiffres demandés à chaque taille qu'un coup
    //     peut prendre : écrire un chiffre en combat ne fabrique rien. La toile passe sous la pause et ne reçoit aucune
    //     entrée. Le texte de rang i écrit le chiffre vivant de rang i.
    //   - Les préférences du joueur qui cachent les chiffres les effacent à l'image suivante ; le héros n'en pose plus.
    // Après la caméra du héros et les zones des ennemis, qui se posent dans leur LateUpdate à l'ordre par défaut.
    [DefaultExecutionOrder(1)]
    public sealed class ChiffresDesDegats : MonoBehaviour
    {
        // Sous la pause et l'écran de mort, comme les repères au bord.
        const int ORDRE_DE_LA_TOILE = 0;
        // Les caractères qu'un chiffre peut écrire : les dégâts portés, et le signe d'un coup reçu.
        const string CARACTERES_DES_CHIFFRES = "0123456789−";
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ControleDuHeros heros;
        [Tooltip("la caméra dont l'écran est jugé ; sans elle, celle du héros, sinon la principale")]
        public Camera vue;

        ChiffresALEcran chiffres;
        GameObject toile;
        readonly List<Text> textes = new List<Text>();
        readonly List<Rect> obstacles = new List<Rect>();
        readonly List<Rect> proches = new List<Rect>();
        ControleDeLaSalle salle;
        PanneauDesCommandes panneau;
        CarteDuButin carte;
        EmplacementsDuHeros emplacements;

        public ChiffresALEcran Chiffres => chiffres ?? (chiffres = new ChiffresALEcran(heros.reglages));
        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // Les textes fabriqués, montrés ou non ; le texte de rang i écrit le chiffre vivant de rang i.
        public IReadOnlyList<Text> Textes => textes;
        // Les obstacles de la dernière pose : les zones d'attaque à l'écran, puis les rectangles de l'interface.
        public IReadOnlyList<Rect> Obstacles => obstacles;

        // La salle, le panneau, la carte et les cases de la scène du héros, retrouvés à la première demande ou posés.
        public ControleDeLaSalle SalleDeLaScene
        {
            get => salle != null ? salle : (salle = DeLaScene<ControleDeLaSalle>());
            set => salle = value;
        }
        public PanneauDesCommandes PanneauDeLaScene
        {
            get => panneau != null ? panneau : (panneau = DeLaScene<PanneauDesCommandes>());
            set => panneau = value;
        }
        public CarteDuButin CarteDeLaScene
        {
            get => carte != null ? carte : (carte = DeLaScene<CarteDuButin>());
            set => carte = value;
        }
        public EmplacementsDuHeros EmplacementsDeLaScene
        {
            get => emplacements != null ? emplacements : (emplacements = DeLaScene<EmplacementsDuHeros>());
            set => emplacements = value;
        }

        // Le coup du héros vient de toucher `cible` pour `degats` points : son chiffre, à l'échelle et dans l'or du coup. Rien
        // pour un coup sans échelle : son style se déclare (`ReglagesDuHeros.FautesDesChiffres`), il ne se devine pas.
        public ChiffreALEcran Porter(Cible cible, float degats, float echelle, bool dore)
        {
            if (cible == null || !(echelle > 0)) return null;
            var r = heros.reglages;
            return Ajouter(cible, Tete(cible.Corps, cible.transform), ChiffresALEcran.TexteDUnCoupPorte(degats), echelle, dore ? r.couleurDuChiffreDore : r.couleurDuChiffre);
        }

        // Le héros vient de perdre `pointsPerdus` points de vie : « −N » au-dessus de lui, à l'échelle 1. Rien sans perte.
        public ChiffreALEcran Recevoir(int pointsPerdus)
        {
            if (pointsPerdus <= 0) return null;
            var r = heros.reglages;
            return Ajouter(heros, Tete(heros.Corps, heros.transform), ChiffresALEcran.TexteDUnCoupRecu(pointsPerdus, r.valeurDUnPointDeVie), 1, r.couleurDuChiffreRecu);
        }

        ChiffreALEcran Ajouter(object cible, Vector3 tete, string texte, float echelle, Color couleur)
        {
            Fabriquer();
            return Chiffres.Ajouter(cible, tete + Vector3.up * heros.reglages.hauteurDuChiffre, texte, echelle, couleur);
        }

        // Le haut du corps, au-dessus de son milieu au sol ; sa place sans corps.
        static Vector3 Tete(Collider corps, Transform ou)
        {
            var ici = ou.position;
            return corps != null && corps.enabled ? new Vector3(ici.x, corps.bounds.max.y, ici.z) : ici;
        }

        // Efface tous les chiffres.
        public void Vider()
        {
            chiffres?.Vider();
            foreach (var texte in textes) texte.enabled = false;
            var canvas = Toile;
            if (canvas != null) canvas.enabled = false;
        }

        void Update() => Avancer(Time.deltaTime);

        // Vieillit les chiffres de `secondes` de jeu.
        public void Avancer(float secondes) => chiffres?.Avancer(secondes);

        void LateUpdate()
        {
            var camera = vue != null ? vue : heros != null && heros.vue != null ? heros.vue : Camera.main;
            if (camera != null) Placer(camera, camera.pixelWidth, camera.pixelHeight);
        }

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            textes.Clear();
        }

        // Pose chaque chiffre vivant sur un écran de `largeur` × `hauteur` vu par `camera` : au point du monde où il est
        // monté, décalé de côté, hors des zones d'attaque et de l'interface, ou nulle part. Les préférences qui cachent les
        // chiffres les effacent.
        public void Placer(Camera camera, int largeur, int hauteur)
        {
            if (toile == null || chiffres == null || heros == null || camera == null || largeur <= 0 || hauteur <= 0) return;
            if (!heros.ChiffresAffiches) chiffres.Vider();
            var vivants = chiffres.Vivants;
            if (vivants.Count > 0) RemplirLesObstacles(camera, largeur, hauteur);
            var r = heros.reglages;
            float contour = r.epaisseurDuContourDuChiffre;
            for (int i = 0; i < vivants.Count; i++)
            {
                var chiffre = vivants[i];
                var texte = TexteDeRang(i);
                texte.text = chiffre.texte;
                texte.fontSize = chiffre.taille;
                var couleur = chiffre.couleur;
                float opacite = chiffres.Opacite(chiffre);
                couleur.a *= opacite;
                texte.color = couleur;
                var ombre = texte.GetComponent<Outline>();
                var couleurDuContour = r.couleurDuContourDuChiffre;
                couleurDuContour.a *= opacite;
                ombre.effectColor = couleurDuContour;
                ombre.effectDistance = new Vector2(contour, -contour);
                var taille = new Vector2(texte.preferredWidth + contour + contour, texte.preferredHeight + contour + contour);

                var point = chiffres.PointDuMonde(chiffre);
                bool montre = false;
                var place = new Rect(Vector2.zero, taille);
                var voulu = place.center;
                // La caméra regarde vers ses z négatifs.
                if (camera.worldToCameraMatrix.MultiplyPoint(point).z < -camera.nearClipPlane)
                {
                    voulu = PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, point) + Vector2.right * chiffre.decalage;
                    montre = ChiffresALEcran.Placer(voulu, taille, largeur, hauteur, obstacles, r.deplacementMaximalDuChiffre, proches, out place);
                }
                chiffre.Voulu = voulu;
                chiffre.Montre = montre;
                chiffre.Rectangle = place;
                texte.enabled = montre;
                texte.rectTransform.sizeDelta = taille;
                texte.rectTransform.anchoredPosition = place.center;
            }
            for (int i = vivants.Count; i < textes.Count; i++) textes[i].enabled = false;
            Toile.enabled = vivants.Count > 0;
        }

        // Les zones à l'écran des attaques qui ne sont pas tombées, puis les rectangles de l'interface.
        void RemplirLesObstacles(Camera camera, int largeur, int hauteur)
        {
            obstacles.Clear();
            foreach (var cible in Cible.Toutes)
                if (cible is ControleDeLEnnemi ennemi && ennemi.Zone != null && ennemi.Zone.Visible && ennemi.Zone.RenduDuContour != null)
                    AjouterLaZone(camera, largeur, hauteur, ennemi.Zone.RenduDuContour.bounds);
            foreach (var zone in FindObjectsByType<ZoneDuBoss>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (zone.Visible && zone.RenduDuContour != null) AjouterLaZone(camera, largeur, hauteur, zone.RenduDuContour.bounds);

            var r = heros.reglages;
            var couches = heros.horloge != null ? heros.horloge.couches : null;
            var s = SalleDeLaScene;
            if (s != null)
                obstacles.AddRange(ReperesAuBord.RectanglesDeLInterface(r, couches, s.ReglagesDuButin, s.Emplacements, largeur, hauteur, s.ReglagesDeLaRun, s.BarreDuBoss));
            else
            {
                var cases = EmplacementsDeLaScene;
                obstacles.AddRange(ReperesAuBord.RectanglesDeLInterface(r, couches, cases != null ? cases.reglages : null, cases != null ? cases.Nombre : 0, largeur, hauteur));
            }
            var p = PanneauDeLaScene;
            if (p != null && p.Visible) obstacles.Add(p.RectangleALEcran);
            var c = CarteDeLaScene;
            if (c != null && c.Visible && c.reglages != null) obstacles.Add(CarteDuButin.Rectangle(c.reglages, largeur, hauteur));
        }

        void AjouterLaZone(Camera camera, int largeur, int hauteur, Bounds boite)
        {
            var rect = ChiffresALEcran.RectangleALEcran(camera, largeur, hauteur, boite);
            if (rect.HasValue) obstacles.Add(rect.Value);
        }

        // Fabrique d'avance la toile et ses `chiffresMaximaux` textes, et demande à la police les glyphes des chiffres à chaque
        // taille qu'un coup peut prendre : le premier chiffre écrit en combat ne fabrique ni texte ni glyphe. Rien ne se
        // refabrique à un second appel.
        public void Preparer()
        {
            Fabriquer();
            var r = heros.reglages;
            var texte = TexteDeRang(Mathf.Max(1, r.chiffresMaximaux) - 1);
            foreach (int taille in TaillesDesChiffres(r))
                texte.font.RequestCharactersInTexture(CARACTERES_DES_CHIFFRES, taille, FontStyle.Bold);
        }

        // Les tailles en points qu'un chiffre peut prendre, sans doublon : celle d'un coup reçu (échelle 1), puis celles de
        // chaque coup de la suite, du coup de dash, de la spéciale et de l'ultime, chacune sous ses plafonds.
        public static List<int> TaillesDesChiffres(ReglagesDuHeros r)
        {
            var echelles = new List<float> { 1, r.echelleDuChiffreDeLaSpeciale, r.echelleDuChiffreDeLUltime, r.coupDeDash.echelleDuChiffre };
            if (r.suiteDeLAttaque != null)
                foreach (var coup in r.suiteDeLAttaque) echelles.Add(coup.echelleDuChiffre);
            var tailles = new List<int>();
            foreach (float echelle in echelles)
            {
                int taille = Mathf.RoundToInt(r.TailleDuChiffre * r.EchelleDuChiffreBornee(echelle));
                if (taille > 0 && !tailles.Contains(taille)) tailles.Add(taille);
            }
            return tailles;
        }

        // Fabrique la toile une seule fois, dans la scène du héros.
        void Fabriquer()
        {
            if (toile != null) return;
            toile = new GameObject("Toile des chiffres des dégâts", typeof(Canvas));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ORDRE_DE_LA_TOILE;
            canvas.enabled = false;
        }

        // Le texte de rang `rang`, fabriqué s'il manque : centré, en gras, avec son contour, sans entrée.
        Text TexteDeRang(int rang)
        {
            while (textes.Count <= rang)
            {
                var texte = new GameObject("Chiffre " + textes.Count, typeof(Text), typeof(Outline)).GetComponent<Text>();
                texte.transform.SetParent(toile.transform, false);
                var rect = texte.rectTransform;
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.pivot = Vector2.one * MOITIE;
                texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                texte.fontStyle = FontStyle.Bold;
                texte.alignment = TextAnchor.MiddleCenter;
                texte.horizontalOverflow = HorizontalWrapMode.Overflow;
                texte.verticalOverflow = VerticalWrapMode.Overflow;
                texte.raycastTarget = false;
                texte.enabled = false;
                textes.Add(texte);
            }
            return textes[rang];
        }

        // Le premier composant `T` actif de la scène du héros ; nul s'il n'y en a pas.
        T DeLaScene<T>() where T : Component
        {
            var scene = gameObject.scene;
            foreach (var candidat in FindObjectsByType<T>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (candidat.gameObject.scene == scene) return candidat;
            return null;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
