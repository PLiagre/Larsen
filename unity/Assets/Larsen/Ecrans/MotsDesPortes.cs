using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les mots des portes : au-dessus de chaque porte ouverte que la run propose, un mot sur un fond plein, qui dit ce que
    // la porte promet ou où elle mène. Sur une toile posée par-dessus le jeu, fabriquée par script à la première porte
    // ouverte et jamais posée dans la scène.
    //   - Le mot d'une porte vers une salle est « cuivre » pour une salle qui paie du cuivre, ou le nom de l'emplacement de
    //     l'objet promis (« arme », « armure », « talisman ») ; vers la halte, « halte » ; vers la fin, « fin ». La porte `i`
    //     de la salle est la porte `i` que la run propose.
    //   - Le point du mot est le centre de la porte, relevé de `hauteurDesMots`, projeté par la caméra en pixels d'écran
    //     depuis le coin bas gauche. Le fond a `largeurDUnMot` × `hauteurDUnMot`, centré sur ce point, et le texte s'y
    //     centre : un mot ne se mesure jamais au texte.
    //   - `Placer` donne la place d'un mot, sans rien toucher : le rectangle est ramené dans l'écran, à `margeDesMots` des
    //     bords ; s'il touche un rectangle de l'interface, élargi de la même marge, il descend juste sous lui, et on
    //     recommence, un nombre borné de fois. Faux quand aucune place ne tient : le mot se cache, et la porte garde son
    //     repère au bord de l'écran si elle n'est pas à l'écran. Un point derrière la caméra cache aussi le mot.
    //   - Les rectangles de l'interface sont ceux des repères au bord (`ReperesAuBord.RectanglesDeLInterface`), avec les
    //     mêmes entrées que la salle leur donne.
    //   - Tout est caché quand aucune run n'est partie ou qu'elle est finie (l'écran de fin a la parole), tant que la salle
    //     n'est pas nettoyée, quand aucune porte n'est ouverte, quand un écran a pris la main (la pause ouverte) et quand
    //     le héros est tombé.
    //   - La toile ne reçoit aucune entrée : aucun EventSystem, aucune image ne reçoit de rayon. Elle passe sous la pause et
    //     l'écran de mort. `Mots` et `Places` disent ce qui est montré, dans l'ordre des portes.
    // Les tailles, la hauteur, la marge et les couleurs viennent des réglages de la run ; les rectangles de l'interface, de
    // ceux du héros, des couches de son morceau, du butin et de la run. Après la caméra du héros, qui suit dans son LateUpdate.
    [DefaultExecutionOrder(1)]
    public sealed class MotsDesPortes : MonoBehaviour
    {
        public const string MOT_DU_CUIVRE = "cuivre";
        public const string MOT_DE_LA_HALTE = "halte";
        public const string MOT_DE_LA_FIN = "fin";
        // Une promesse sans emplacement (le premier objet) : une porte n'en propose jamais, le mot reste honnête.
        public const string MOT_D_UN_OBJET = "objet";

        // Sous la pause et l'écran de mort, comme le bandeau.
        const int ORDRE_DE_LA_TOILE = -1;
        // Le milieu d'une taille.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public ReglagesDeLaRun reglages;
        public ControleDeLaRun run;
        [Tooltip("la salle dont les portes portent les mots")]
        public ControleDeLaSalle salle;
        public ControleDuHeros heros;
        [Tooltip("la caméra qui projette les portes ; sans elle, la caméra principale")]
        public Camera vue;

        GameObject toile;
        readonly List<Image> fonds = new List<Image>();
        readonly List<Text> textes = new List<Text>();
        readonly List<string> mots = new List<string>();
        readonly List<Rect> places = new List<Rect>();

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // Le mot de chaque porte montrée, dans l'ordre des portes ; vide quand rien n'est montré.
        public IReadOnlyList<string> Mots => mots;
        // La place de chaque mot montré, en pixels d'écran depuis le coin bas gauche, dans le même ordre que `Mots`.
        public IReadOnlyList<Rect> Places => places;

        Camera Vue => vue != null ? vue : Camera.main;

        void LateUpdate() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            fonds.Clear();
            textes.Clear();
        }

        // Ce que dit une porte de la run : « cuivre » pour une salle qui paie du cuivre, le nom de l'emplacement pour une
        // salle qui donne un objet, « halte » vers la halte, « fin » vers la fin.
        public static string Mot(PorteDeRun porte)
        {
            switch (porte.Destination)
            {
                case DestinationDePorte.Halte:
                    return MOT_DE_LA_HALTE;
                case DestinationDePorte.Fin:
                    return MOT_DE_LA_FIN;
                default:
                    var promesse = porte.Recompense;
                    if (promesse.HasValue && promesse.Value.Nature == NatureDeRecompense.Cuivre) return MOT_DU_CUIVRE;
                    return promesse.HasValue && promesse.Value.Emplacement != null ? promesse.Value.Emplacement : MOT_D_UN_OBJET;
            }
        }

        // La place du mot dont le point d'écran est `point`, sur un écran de `largeur` × `hauteur` pixels : le rectangle
        // centré sur le point, ramené dans l'écran à `margeDesMots` des bords, puis descendu sous chaque rectangle de
        // l'interface, élargi de la même marge, qu'il touche. Faux, sans place, quand aucune ne tient.
        public static bool Placer(Vector2 point, ReglagesDeLaRun reglages, IReadOnlyList<Rect> interfaceDeLEcran, int largeur, int hauteur, out Rect place)
        {
            place = Rect.zero;
            if (reglages == null) return false;
            float marge = reglages.margeDesMots, l = reglages.largeurDUnMot, h = reglages.hauteurDUnMot;
            float gaucheMax = largeur - marge - l, basMax = hauteur - marge - h;
            if (!(l > 0) || !(h > 0) || gaucheMax < marge || basMax < marge) return false;

            float x = Mathf.Clamp(point.x - l * MOITIE, marge, gaucheMax);
            float bas = Mathf.Clamp(point.y - h * MOITIE, marge, basMax);
            float haut = bas + h;
            int tours = interfaceDeLEcran != null ? interfaceDeLEcran.Count + 1 : 1;
            for (int tour = 0; tour < tours; tour++)
            {
                Rect? touche = null;
                if (interfaceDeLEcran != null)
                {
                    foreach (var zone in interfaceDeLEcran)
                    {
                        if (x + l > zone.xMin - marge && x < zone.xMax + marge && haut > zone.yMin - marge && bas < zone.yMax + marge)
                        {
                            touche = zone;
                            break;
                        }
                    }
                }
                if (!touche.HasValue)
                {
                    place = new Rect(x, bas, l, h);
                    return true;
                }
                haut = touche.Value.yMin - marge;
                bas = haut - h;
                if (bas < marge) return false;
            }
            return false;
        }

        // Fabrique la toile une seule fois, avec le fond du premier mot : les autres viennent à la demande.
        public void Fabriquer()
        {
            if (toile != null || reglages == null) return;
            toile = new GameObject("Toile des mots des portes", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ORDRE_DE_LA_TOILE;
            Garnir(1);
            canvas.enabled = mots.Count > 0;
        }

        // Une image : les mots des portes ouvertes, sur l'image que la caméra rend (l'écran en jeu, la photo pendant une
        // capture), comme le mannequin.
        public void Actualiser()
        {
            var camera = Vue;
            if (camera != null) Actualiser(camera.pixelWidth, camera.pixelHeight);
            else Actualiser(0, 0);
        }

        // Les mots des portes ouvertes sur un écran de `largeur` × `hauteur` pixels.
        public void Actualiser(int largeur, int hauteur)
        {
            mots.Clear();
            places.Clear();
            var camera = Vue;
            bool pret = reglages != null && run != null && salle != null && heros != null && heros.reglages != null && camera != null && largeur > 0 && hauteur > 0;
            if (pret && run.Partie && !run.Finie && salle.Etat == EtatDeLaSalle.Nettoyee && !heros.EntreesCoupees && !heros.Tombe)
                Poser(camera, largeur, hauteur);
            Montrer();
        }

        // Cherche la place du mot de chaque porte ouverte que la run propose.
        void Poser(Camera camera, int largeur, int hauteur)
        {
            var portes = run.Run.Portes;
            var horloge = heros.horloge;
            List<Rect> interfaceDeLEcran = null;
            for (int i = 0; i <= 1; i++)
            {
                var battant = i == 0 ? salle.porte : salle.secondePorte;
                if (battant == null || !battant.Ouverte || i >= portes.Count) continue;
                var point = battant.transform.position + Vector3.up * reglages.hauteurDesMots;
                // La caméra regarde vers ses z négatifs.
                if (!(camera.worldToCameraMatrix.MultiplyPoint(point).z < -camera.nearClipPlane)) continue;
                if (interfaceDeLEcran == null)
                    interfaceDeLEcran = ReperesAuBord.RectanglesDeLInterface(heros.reglages, horloge != null ? horloge.couches : null, salle.ReglagesDuButin,
                        salle.Emplacements, largeur, hauteur, reglages);
                var ecran = ReperesAuBord.PointALEcran(camera, largeur, hauteur, point);
                if (!Placer(ecran, reglages, interfaceDeLEcran, largeur, hauteur, out var place)) continue;
                mots.Add(Mot(portes[i]));
                places.Add(place);
            }
        }

        // Pose un fond et son texte par mot montré, cache les autres, et éteint la toile quand rien ne se montre.
        void Montrer()
        {
            if (mots.Count > 0) Fabriquer();
            if (toile == null) return;
            Garnir(mots.Count);
            for (int i = 0; i < fonds.Count; i++)
            {
                bool montre = i < mots.Count;
                fonds[i].gameObject.SetActive(montre);
                if (!montre) continue;
                var rect = fonds[i].rectTransform;
                rect.sizeDelta = places[i].size;
                rect.anchoredPosition = places[i].center;
                textes[i].text = mots[i];
            }
            Toile.enabled = mots.Count > 0;
        }

        // Fabrique les fonds qui manquent pour qu'il y en ait `nombre` : un rectangle plein de la taille d'un mot, ancré au
        // coin bas gauche de l'écran, pivoté sur son milieu, et son texte centré dedans.
        void Garnir(int nombre)
        {
            while (fonds.Count < nombre)
            {
                var fond = new GameObject("Fond d'un mot", typeof(Image)).GetComponent<Image>();
                fond.transform.SetParent(toile.transform, false);
                var rect = fond.rectTransform;
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.pivot = Vector2.one * MOITIE;
                rect.sizeDelta = new Vector2(reglages.largeurDUnMot, reglages.hauteurDUnMot);
                fond.color = reglages.couleurDuFondDesMots;
                fond.raycastTarget = false;

                var texte = new GameObject("Mot", typeof(Text)).GetComponent<Text>();
                texte.transform.SetParent(fond.transform, false);
                var cadre = texte.rectTransform;
                cadre.anchorMin = Vector2.zero;
                cadre.anchorMax = Vector2.one;
                cadre.offsetMin = new Vector2(reglages.rembourrageDesMots, reglages.rembourrageDesMots);
                cadre.offsetMax = new Vector2(-reglages.rembourrageDesMots, -reglages.rembourrageDesMots);
                texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                texte.fontSize = reglages.tailleDuTexteDesMots;
                texte.alignment = TextAnchor.MiddleCenter;
                texte.horizontalOverflow = HorizontalWrapMode.Overflow;
                texte.verticalOverflow = VerticalWrapMode.Overflow;
                texte.color = reglages.couleurDesMots;
                texte.raycastTarget = false;

                fond.gameObject.SetActive(false);
                fonds.Add(fond);
                textes.Add(texte);
            }
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
