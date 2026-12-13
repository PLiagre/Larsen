using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Larsen
{
    // Où un point du monde se montre : à l'écran, ou par un repère collé au bord, dans le sens où il est.
    public readonly struct PlaceAuBord
    {
        // Le point tient à l'écran, hors de l'interface : il n'a pas de repère.
        public bool Visible { get; }
        // La place du repère, en pixels d'écran depuis le coin bas gauche ; celle du point quand il se voit et qu'il est
        // devant la caméra.
        public Vector2 Position { get; }
        // Le sens du milieu de l'écran vers le point, en degrés depuis la droite, dans le sens inverse des aiguilles d'une
        // montre : la pointe du repère y va.
        public float Angle { get; }

        public PlaceAuBord(bool visible, Vector2 position, float angle)
        {
            Visible = visible;
            Position = position;
            Angle = angle;
        }
    }

    // Les repères au bord de l'écran : pour chaque ennemi en vie, chaque entrée allumée de la salle et le boss pendant son
    // combat que l'écran ne montre pas, un losange collé au bord, du côté où il est, la pointe tournée vers lui. Rien pour
    // ce qui se voit, ni pour une cible que le coup du héros ne peut pas toucher (un ennemi tombé, le boss tombé). Ils se
    // taisent quand un écran a pris la main (la pause ouverte) et quand le héros est tombé.
    //   - Un point se voit s'il tombe à l'écran hors des rectangles de l'interface (`RectanglesDeLInterface` : les deux
    //     jauges, la rangée du combo, les cases de l'équipement, le compteur de la bourse, le bandeau, le rappel de la
    //     pause, et la barre du boss tant que la salle la porte), chacun calculé de ses réglages par la fonction de son
    //     écran. Un point caché sous l'un d'eux se repère comme un point hors de l'écran.
    //   - Le repère se pose sur la droite qui va du milieu de l'écran vers le point, au premier bord rencontré : celui
    //     de l'écran ou celui d'un rectangle de l'interface, à la marge plus la moitié de sa taille. Il ne couvre donc
    //     jamais l'interface, et sa pointe va vers le point.
    //   - La salle les ajoute à son objet en jeu ; ils ne sont jamais posés dans la scène. Ils se placent après que la
    //     caméra a suivi le héros, sur la caméra principale, ou celle qu'on leur donne.
    //   - Leur toile passe par-dessus le jeu et le bandeau, sous la pause et l'écran de mort ; elle ne reçoit aucune
    //     entrée. Leur couleur est froide, jamais celle du danger.
    //   - `Placer` dit, sans rien toucher, où va le repère d'un point ; un point derrière la caméra est hors de l'écran,
    //     du côté où il est. L'écran est jugé à la taille qu'on lui donne, avec l'objectif de la caméra.
    // Taille, largeur, marge et couleur viennent des réglages de la salle ; les rectangles de l'interface, des réglages
    // du héros de la salle et des couches de son morceau ; les cases de l'équipement, des réglages et des emplacements du
    // butin du seuil de la salle ; le compteur de la bourse, des réglages de la run que la salle porte ; la barre du boss,
    // des réglages du boss que la salle porte pendant son combat.
    // Après la caméra du héros, qui suit dans son LateUpdate à l'ordre par défaut.
    [DefaultExecutionOrder(1)]
    public sealed class ReperesAuBord : MonoBehaviour
    {
        // Sous la pause et l'écran de mort, au-dessus du bandeau et du panneau des commandes.
        const int ORDRE_DE_LA_TOILE = 0;
        // Le milieu : de l'écran, d'une taille.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ControleDeLaSalle salle;
        [Tooltip("la caméra dont l'écran est jugé ; sans elle, la caméra principale")]
        public Camera vue;

        GameObject toile;
        readonly List<Losange> losanges = new List<Losange>();
        readonly List<(Vector3 point, PlaceAuBord place)> montres = new List<(Vector3 point, PlaceAuBord place)>();
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<Rect> rectangles = new List<Rect>();

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // Les points repérés à la dernière actualisation, chacun avec la place de son repère.
        public IReadOnlyList<(Vector3 point, PlaceAuBord place)> Montres => montres;
        // Les losanges fabriqués, montrés ou non.
        public IReadOnlyList<Losange> Losanges => losanges;

        ReglagesDeLaSalle Reglages => salle != null ? salle.reglages : null;

        void LateUpdate() => Actualiser();

        void OnDestroy()
        {
            if (toile != null)
            {
                if (Application.isPlaying) Destroy(toile);
                else DestroyImmediate(toile);
            }
            toile = null;
            losanges.Clear();
        }

        // Une image : les points de la salle que l'écran ne montre pas reçoivent leur repère, sur l'écran que la caméra
        // rend (la fenêtre, ou la cible qu'on lui a donnée).
        public void Actualiser()
        {
            var camera = vue != null ? vue : Camera.main;
            if (camera == null) Actualiser(null, 0, 0);
            else Actualiser(camera, camera.pixelWidth, camera.pixelHeight);
        }

        // Les repères des points de la salle sur un écran de `largeur` × `hauteur` pixels, vu par `camera`. Aucun sans
        // salle, sans caméra, la pause ouverte ou le héros tombé.
        public void Actualiser(Camera camera, int largeur, int hauteur)
        {
            points.Clear();
            var heros = salle != null ? salle.heros : null;
            if (salle != null && heros != null && !heros.EntreesCoupees && !heros.Tombe)
            {
                foreach (var cible in salle.PointsAReperer)
                {
                    if (cible == null) continue;
                    var touchable = cible.GetComponent<Cible>();
                    // Un ennemi qui sort de la neige ne se touche pas encore, mais il arrive : il a son repère.
                    if (touchable != null && !touchable.Touchable && !(touchable is ControleDeLEnnemi ennemi && ennemi.SortDuSol)) continue;
                    points.Add(cible.position);
                }
            }
            Montrer(camera, largeur, hauteur, points);
        }

        // Un repère pour chaque point de `aMontrer` que l'écran ne montre pas, hors de l'interface du héros de la salle ;
        // les autres losanges se cachent.
        public void Montrer(Camera camera, int largeur, int hauteur, IReadOnlyList<Vector3> aMontrer)
        {
            montres.Clear();
            var reglages = Reglages;
            if (camera != null && reglages != null && largeur > 0 && hauteur > 0)
            {
                var heros = salle != null ? salle.heros : null;
                var horloge = heros != null ? heros.horloge : null;
                Remplir(rectangles, heros != null ? heros.reglages : null, horloge != null ? horloge.couches : null, salle.ReglagesDuButin, salle.Emplacements, largeur, hauteur, salle.ReglagesDeLaRun, salle.BarreDuBoss);
                foreach (var point in aMontrer)
                {
                    var place = Placer(camera, largeur, hauteur, point, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord, rectangles);
                    if (!place.Visible) montres.Add((point, place));
                }
            }
            if (montres.Count > 0) Fabriquer();
            for (int i = 0; i < montres.Count; i++)
            {
                if (i >= losanges.Count) losanges.Add(NouveauLosange(reglages));
                var losange = losanges[i];
                losange.gameObject.SetActive(true);
                losange.rectTransform.anchoredPosition = montres[i].place.Position;
                losange.rectTransform.localRotation = Quaternion.Euler(0, 0, montres[i].place.Angle);
            }
            for (int i = montres.Count; i < losanges.Count; i++) losanges[i].gameObject.SetActive(false);
            var canvas = Toile;
            if (canvas != null) canvas.enabled = montres.Count > 0;
        }

        // Fabrique la toile une seule fois.
        void Fabriquer()
        {
            if (toile != null) return;
            toile = new GameObject("Toile des repères au bord", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ORDRE_DE_LA_TOILE;
        }

        Losange NouveauLosange(ReglagesDeLaSalle reglages)
        {
            var losange = new GameObject("Repère au bord", typeof(RectTransform), typeof(CanvasRenderer), typeof(Losange)).GetComponent<Losange>();
            losange.transform.SetParent(toile.transform, false);
            var rect = losange.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.one * MOITIE;
            rect.sizeDelta = new Vector2(reglages.tailleDUnRepereAuBord, reglages.largeurDUnRepereAuBord);
            losange.color = reglages.couleurDesReperesAuBord;
            losange.raycastTarget = false;
            return losange;
        }

        // Les rectangles de l'interface sur un écran de `largeur` × `hauteur` pixels, en pixels d'écran depuis le coin bas
        // gauche : la jauge de vie, la jauge de l'ultime, la rangée du combo, les cases de l'équipement sous elle, le
        // compteur de la bourse à leur droite, le bandeau et le rappel de la pause, chacun de la fonction de son écran, puis,
        // pendant le combat du boss (`boss` non nul), sa barre. Sans couches, le compteur du combo ne pose pas sa rangée :
        // elle n'y est pas, et les cases, placées sous elle, non plus. Sans réglages du butin ou sans emplacement, les cases
        // n'y sont pas ; sans elles, ou sans réglages de la run, le compteur de la bourse non plus. Sans `boss`, la barre n'y
        // est pas. Sans réglages du héros, aucun.
        public static List<Rect> RectanglesDeLInterface(ReglagesDuHeros heros, ReglagesDesCouches couches, ReglagesDuButin butin, int emplacements, int largeur, int hauteur,
            ReglagesDeLaRun run = null, ReglagesDuBoss boss = null)
        {
            var liste = new List<Rect>();
            Remplir(liste, heros, couches, butin, emplacements, largeur, hauteur, run, boss);
            return liste;
        }

        static void Remplir(List<Rect> liste, ReglagesDuHeros heros, ReglagesDesCouches couches, ReglagesDuButin butin, int emplacements, int largeur, int hauteur,
            ReglagesDeLaRun run, ReglagesDuBoss boss = null)
        {
            liste.Clear();
            if (heros == null) return;
            liste.Add(JaugeDeVie.Rectangle(heros, hauteur));
            liste.Add(JaugeDeLUltime.Rectangle(heros, hauteur));
            if (couches != null) liste.Add(CompteurDuCombo.RectangleDeLaRangee(heros, couches, hauteur));
            if (couches != null && butin != null && emplacements > 0)
            {
                liste.Add(EmplacementsDuHeros.Rectangle(butin, heros, couches, emplacements, hauteur));
                if (run != null) liste.Add(BourseDuHeros.Rectangle(run, butin, heros, couches, emplacements, hauteur));
            }
            liste.Add(BandeauDeLArene.Rectangle(heros, largeur, hauteur));
            liste.Add(PanneauDesCommandes.RectangleDuRappel(heros));
            if (boss != null) liste.Add(BarreDuBoss.Rectangle(boss, largeur, hauteur));
        }

        // Où va le repère de `point` sur un écran de `largeur` × `hauteur` pixels vu par `camera` : rien s'il tient à
        // l'écran, devant la caméra, hors de tous les rectangles de `interfaceDeLEcran` ; sinon sur la droite qui va du
        // milieu de l'écran vers le point, au premier bord rencontré : celui de l'écran, ou celui d'un rectangle de
        // l'interface, à `marge` pixels plus la moitié de `taille` de lui. Un point derrière la caméra se repère du côté où
        // il est dans le plan de la caméra.
        public static PlaceAuBord Placer(Camera camera, int largeur, int hauteur, Vector3 point, float taille, float marge,
            IReadOnlyList<Rect> interfaceDeLEcran)
        {
            var centre = new Vector2(largeur, hauteur) * MOITIE;
            var dansLaCamera = camera.worldToCameraMatrix.MultiplyPoint(point);
            // La caméra regarde vers ses z négatifs.
            bool devant = dansLaCamera.z < -camera.nearClipPlane;
            Vector2 sens;
            if (devant)
            {
                var ecran = PointALEcran(camera, largeur, hauteur, point);
                if (new Rect(0, 0, largeur, hauteur).Contains(ecran) && !SousLInterface(ecran, interfaceDeLEcran)) return new PlaceAuBord(true, ecran, 0);
                sens = ecran - centre;
            }
            else
            {
                sens = new Vector2(dansLaCamera.x, dansLaCamera.y);
            }
            if (sens.sqrMagnitude <= 0) sens = Vector2.down;
            float retrait = marge + taille * MOITIE;
            var demi = new Vector2(Mathf.Max(0, centre.x - retrait), Mathf.Max(0, centre.y - retrait));
            float parX = Mathf.Abs(sens.x) > 0 ? demi.x / Mathf.Abs(sens.x) : float.PositiveInfinity;
            float parY = Mathf.Abs(sens.y) > 0 ? demi.y / Mathf.Abs(sens.y) : float.PositiveInfinity;
            float jusqua = Mathf.Min(parX, parY);
            if (interfaceDeLEcran != null)
            {
                foreach (var rectangle in interfaceDeLEcran)
                {
                    var elargi = Rect.MinMaxRect(rectangle.xMin - retrait, rectangle.yMin - retrait, rectangle.xMax + retrait, rectangle.yMax + retrait);
                    if (Entree(centre, sens, elargi, out float entree) && entree < jusqua) jusqua = entree;
                }
            }
            var position = centre + sens * jusqua;
            return new PlaceAuBord(false, position, Mathf.Atan2(sens.y, sens.x) * Mathf.Rad2Deg);
        }

        // Vrai si le point d'écran `ecran` tombe dans un des rectangles de l'interface.
        public static bool SousLInterface(Vector2 ecran, IReadOnlyList<Rect> interfaceDeLEcran)
        {
            if (interfaceDeLEcran == null) return false;
            foreach (var rectangle in interfaceDeLEcran)
                if (rectangle.Contains(ecran)) return true;
            return false;
        }

        // Le pas où la demi-droite partie de `depart`, dans le sens `sens`, entre dans `rectangle` : vrai s'il y entre
        // devant le départ ; faux si elle le manque ou si elle part de dedans.
        static bool Entree(Vector2 depart, Vector2 sens, Rect rectangle, out float pas)
        {
            pas = 0;
            float entree = float.NegativeInfinity;
            float sortie = float.PositiveInfinity;
            // Les deux axes de l'écran : x (0) puis y (1).
            for (int axe = 0; axe <= 1; axe++)
            {
                float d = depart[axe], s = sens[axe];
                float min = axe == 0 ? rectangle.xMin : rectangle.yMin;
                float max = axe == 0 ? rectangle.xMax : rectangle.yMax;
                if (Mathf.Abs(s) <= 0)
                {
                    if (d < min || d > max) return false;
                    continue;
                }
                float a = (min - d) / s, b = (max - d) / s;
                entree = Mathf.Max(entree, Mathf.Min(a, b));
                sortie = Mathf.Min(sortie, Mathf.Max(a, b));
            }
            if (entree > sortie || !(entree > 0)) return false;
            pas = entree;
            return true;
        }

        // Le point d'écran de `point`, devant la caméra, sur un écran de `largeur` × `hauteur` pixels : la projection de
        // `PanneauDesCommandes.PointALEcran`, sans la ramener dans l'écran, pour qu'un point au-delà d'un bord y reste.
        internal static Vector2 PointALEcran(Camera camera, int largeur, int hauteur, Vector3 point)
        {
            var projection = Matrix4x4.Perspective(camera.fieldOfView, (float)largeur / hauteur, camera.nearClipPlane, camera.farClipPlane);
            var clip = projection * camera.worldToCameraMatrix * new Vector4(point.x, point.y, point.z, 1);
            var ndc = new Vector2(clip.x / clip.w, clip.y / clip.w);
            return new Vector2((ndc.x + 1) * MOITIE * largeur, (ndc.y + 1) * MOITIE * hauteur);
        }
    }
}
