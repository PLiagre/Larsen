using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Larsen
{
    // Où un point du monde se montre : à l'écran, ou par un repère collé au bord, dans le sens où il est.
    public readonly struct PlaceAuBord
    {
        // Le point tient à l'écran : il n'a pas de repère.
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

    // Les repères au bord de l'écran : pour chaque ennemi en vie et chaque entrée allumée de la salle que l'écran ne montre
    // pas, un losange collé au bord, du côté où il est, la pointe tournée vers lui. Rien pour ce qui se voit. Ils se
    // taisent quand un écran a pris la main (la pause ouverte) et quand le héros est tombé.
    //   - La salle les ajoute à son objet en jeu ; ils ne sont jamais posés dans la scène. Ils se placent après que la
    //     caméra a suivi le héros, sur la caméra principale, ou celle qu'on leur donne.
    //   - Leur toile passe par-dessus le jeu et le bandeau, sous la pause et l'écran de mort ; elle ne reçoit aucune
    //     entrée. Leur couleur est froide, jamais celle du danger.
    //   - `Placer` dit, sans rien toucher, où va le repère d'un point ; un point derrière la caméra est hors de l'écran,
    //     du côté où il est. L'écran est jugé à la taille qu'on lui donne, avec l'objectif de la caméra.
    // Taille, largeur, marge et couleur viennent des réglages de la salle.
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
                    var ennemi = cible.GetComponent<ControleDeLEnnemi>();
                    if (ennemi != null && !ennemi.Touchable) continue;
                    points.Add(cible.position);
                }
            }
            Montrer(camera, largeur, hauteur, points);
        }

        // Un repère pour chaque point de `aMontrer` que l'écran ne montre pas ; les autres losanges se cachent.
        public void Montrer(Camera camera, int largeur, int hauteur, IReadOnlyList<Vector3> aMontrer)
        {
            montres.Clear();
            var reglages = Reglages;
            if (camera != null && reglages != null && largeur > 0 && hauteur > 0)
            {
                foreach (var point in aMontrer)
                {
                    var place = Placer(camera, largeur, hauteur, point, reglages.tailleDUnRepereAuBord, reglages.margeDesReperesAuBord);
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

        // Où va le repère de `point` sur un écran de `largeur` × `hauteur` pixels vu par `camera` : rien s'il tient à
        // l'écran, devant la caméra ; sinon collé au bord, à `marge` pixels plus la moitié de `taille` du bord, sur la
        // droite qui va du milieu de l'écran vers le point. Un point derrière la caméra se repère du côté où il est dans
        // le plan de la caméra.
        public static PlaceAuBord Placer(Camera camera, int largeur, int hauteur, Vector3 point, float taille, float marge)
        {
            var centre = new Vector2(largeur, hauteur) * MOITIE;
            var dansLaCamera = camera.worldToCameraMatrix.MultiplyPoint(point);
            // La caméra regarde vers ses z négatifs.
            bool devant = dansLaCamera.z < -camera.nearClipPlane;
            Vector2 sens;
            if (devant)
            {
                var ecran = PointALEcran(camera, largeur, hauteur, point);
                if (new Rect(0, 0, largeur, hauteur).Contains(ecran)) return new PlaceAuBord(true, ecran, 0);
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
            var position = centre + sens * Mathf.Min(parX, parY);
            return new PlaceAuBord(false, position, Mathf.Atan2(sens.y, sens.x) * Mathf.Rad2Deg);
        }

        // Le point d'écran de `point`, devant la caméra, sur un écran de `largeur` × `hauteur` pixels : la projection de
        // `PanneauDesCommandes.PointALEcran`, sans la ramener dans l'écran, pour qu'un point au-delà d'un bord y reste.
        static Vector2 PointALEcran(Camera camera, int largeur, int hauteur, Vector3 point)
        {
            var projection = Matrix4x4.Perspective(camera.fieldOfView, (float)largeur / hauteur, camera.nearClipPlane, camera.farClipPlane);
            var clip = projection * camera.worldToCameraMatrix * new Vector4(point.x, point.y, point.z, 1);
            var ndc = new Vector2(clip.x / clip.w, clip.y / clip.w);
            return new Vector2((ndc.x + 1) * MOITIE * largeur, (ndc.y + 1) * MOITIE * hauteur);
        }
    }
}
