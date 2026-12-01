using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les éléments de la rangée fixe du combo, chacun à sa place réservée : « Combo n », « · retombe dans », les marques
    // du délai, « temps », l'érosion (« · retombe : −n par temps »), et la phrase du prochain seuil.
    public enum ElementDeLaRangee { Combo, Retombe, Marques, Temps, Erosion, Seuil }

    // Le compteur du combo, sur une toile posée par-dessus le jeu, fabriquée par script au démarrage et jamais posée dans
    // la scène. Il montre le combo deux fois : un petit nombre au-dessus de l'épaule du héros, et une rangée fixe dans le
    // coin haut gauche, sous la jauge de l'ultime.
    //   - Le nombre dit la valeur du combo, et se cache tant qu'elle est nulle : discret, il ne se montre que quand il y a
    //     un combo.
    //   - Il se pose au point d'écran du héros, `hauteurDuCompteur` au-dessus de son pivot, vu par `vue` (la caméra
    //     principale si vide), décalé de `decalageDuCompteur` pixels. Il se cache quand ce point est derrière la caméra.
    //     La position se donne ancrée au coin bas gauche de la toile, en pixels divisés par l'échelle de la toile : elle
    //     tient que la toile soit posée par-dessus l'écran ou confiée à une caméra.
    //   - Le mot « combo » suit le nombre, sur sa ligne, à la largeur du nombre plus un écart : il se décale quand le
    //     nombre prend un chiffre, et se cache avec lui.
    //   - La rangée fixe est toujours là, même à combo nul. Sa première ligne dit « Combo n », puis ce que le combo risque :
    //       - à combo non nul, tant qu'il reste des temps avant l'érosion : « · retombe dans », une marque par temps du
    //         délai de l'érosion, allumées autant qu'il reste de temps (lus sur le combo du héros, donc sur l'horloge
    //         audio, sans les temps du combat suspendu), puis « temps » ;
    //       - à combo non nul, les marques toutes éteintes : « · retombe : −n par temps », n étant l'érosion d'un temps, à
    //         la place des marques et de leurs mots, qui se cachent ;
    //       - à combo nul : rien après « Combo 0 », puisqu'il n'y a rien à perdre.
    //     Sa seconde ligne, dessous, à la marge, dit le prochain seuil des couches que le plafond porté ouvre (celui du
    //     combo du héros, qui suit son équipement), ou, au-delà du dernier, « couches ouvertes : p sur n », p le plafond
    //     porté et n les couches disponibles : elle se refait quand le plafond change, même si le combo ne bouge pas, et
    //     ne se lit pas comme la suite des marques. La rangée commence à la marge de la jauge,
    //     `ecartSousLUltime` sous le bas de la jauge de l'ultime ; le rectangle de chaque élément se calcule des réglages
    //     (`ZoneDe`, `RectangleDeLaRangee`), jamais du texte mesuré, et `FautesDeLaRangee` liste ceux qui se chevauchent.
    //   - Les couleurs sont froides, jamais celle du danger, réservée aux attaques ennemies.
    // Les chiffres du combo, tailles, écarts et couleurs viennent des réglages des couches ; la place de la jauge de
    // l'ultime, des réglages du héros. Le compteur ne lit ni le temps ni l'horloge : le combo du héros les lit pour lui.
    public sealed class CompteurDuCombo : MonoBehaviour
    {
        // La moitié : d'un écart à son milieu.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public const string TEXTE_FIXE = "Combo {0}";
        public const string RETOMBE_DANS = "· retombe dans";
        public const string TEMPS = "temps";
        public const string RETOMBE_PAR_TEMPS = "· retombe : −{0} par temps";
        public const string PROCHAINE_COUCHE = "prochaine couche à {0}";
        public const string COUCHES_OUVERTES = "couches ouvertes : {0} sur {1}";

        // Les noms que `FautesDeLaRangee` donne aux éléments.
        static readonly Dictionary<ElementDeLaRangee, string> NOMS = new Dictionary<ElementDeLaRangee, string>
        {
            { ElementDeLaRangee.Combo, "« Combo n »" },
            { ElementDeLaRangee.Retombe, "« retombe dans »" },
            { ElementDeLaRangee.Marques, "les marques" },
            { ElementDeLaRangee.Temps, "« temps »" },
            { ElementDeLaRangee.Erosion, "l'érosion" },
            { ElementDeLaRangee.Seuil, "la phrase du seuil" },
        };

        public ComboDuHeros combo;
        public ControleDuHeros heros;
        [Tooltip("la caméra qui voit le héros ; la principale si vide")]
        public Camera vue;

        GameObject toile;
        Text affichage;
        Text mot;
        Text texteFixe;
        Text motRetombe;
        Text motTemps;
        Text erosion;
        Text seuil;
        readonly List<Image> marques = new List<Image>();
        // La valeur que portent les textes ; -1 tant qu'aucune n'est écrite.
        int valeurEcrite = -1;
        // Le plafond que dit la phrase du seuil ; -1 tant qu'aucun n'est écrit.
        int plafondEcrit = -1;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Text Affichage => affichage;
        // Le mot « combo », après le nombre ; nul avant la fabrication.
        public Text Mot => mot;
        public bool MotVisible => mot != null && mot.enabled;
        public bool Visible => affichage != null && affichage.enabled;
        // Le nombre affiché ; vide quand le compteur est caché.
        public string Texte => Visible ? affichage.text : "";
        // Le point d'écran, en pixels depuis le coin bas gauche, où le nombre est posé.
        public Vector2 PositionALEcran { get; private set; }
        // La couleur du nombre.
        public Color Couleur => affichage != null ? affichage.color : Color.clear;

        // « Combo n », au début de la rangée fixe ; nul avant la fabrication.
        public Text TexteFixe => texteFixe;
        // « · retombe dans », avant les marques ; nul avant la fabrication.
        public Text MotRetombe => motRetombe;
        // « temps », après les marques ; nul avant la fabrication.
        public Text MotTemps => motTemps;
        // « · retombe : −n par temps », à la place des marques quand elles sont toutes éteintes ; nul avant la fabrication.
        public Text Erosion => erosion;
        // La phrase du prochain seuil, sur la seconde ligne de la rangée ; nulle avant la fabrication.
        public Text Seuil => seuil;
        // Les marques du délai de l'érosion, de gauche à droite.
        public IReadOnlyList<Image> Marques => marques;
        public bool RangeeVisible => texteFixe != null && texteFixe.enabled && texteFixe.gameObject.activeInHierarchy;
        // « retombe dans » et « temps » se voient, autour des marques.
        public bool MotsDuDelaiVisibles => motRetombe != null && motRetombe.enabled && motTemps.enabled;
        public bool ErosionVisible => erosion != null && erosion.enabled;

        // Le nombre de marques qui se voient.
        public int MarquesVisibles
        {
            get
            {
                int visibles = 0;
                foreach (var marque in marques)
                    if (marque.enabled) visibles++;
                return visibles;
            }
        }

        // Le nombre de marques à la couleur d'une marque allumée.
        public int MarquesAllumees
        {
            get
            {
                if (!Pret) return 0;
                int allumees = 0;
                foreach (var marque in marques)
                    if (marque.color == combo.reglages.couleurDUneMarqueAllumee) allumees++;
                return allumees;
            }
        }

        bool Pret => combo != null && combo.reglages != null && heros != null && heros.reglages != null;
        Camera Vue => vue != null ? vue : Camera.main;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("COMPTEUR DU COMBO : aucun combo, aucun réglage des couches sur le combo, aucun héros, ou aucun réglage sur le héros, pour " + name);
            enabled = false;
        }

        void Start() => Fabriquer();

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            affichage = null;
            mot = null;
            texteFixe = null;
            motRetombe = null;
            motTemps = null;
            erosion = null;
            seuil = null;
            marques.Clear();
        }

        // Le haut de la rangée fixe, en pixels sous le haut de l'écran : sous la jauge de l'ultime, à son écart.
        public static float HautDeLaRangee(ReglagesDuHeros heros, ReglagesDesCouches couches) =>
            JaugeDeLUltime.Haut(heros) + heros.tailleDUnCran + couches.ecartSousLUltime;

        // Le haut de la phrase du seuil, en pixels sous le haut de l'écran : sous la ligne du combo, à son écart.
        public static float HautDuSeuil(ReglagesDuHeros heros, ReglagesDesCouches couches) =>
            HautDeLaRangee(heros, couches) + couches.hauteurDeLaRangeeDuCombo + couches.ecartDuSeuil;

        // La gauche de « · retombe dans », et de l'érosion qui prend sa place : après la largeur réservée à « Combo n ».
        static float DebutDuMotRetombe(ReglagesDuHeros heros, ReglagesDesCouches couches) => heros.margeDeLaJauge + couches.largeurDuTexteDuCombo;

        // La gauche de la première marque : après « · retombe dans », à l'écart des mots.
        static float DebutDesMarques(ReglagesDuHeros heros, ReglagesDesCouches couches) =>
            DebutDuMotRetombe(heros, couches) + couches.largeurDuMotRetombe + couches.ecartDesMotsDuDelai;

        // La largeur des marques, de la gauche de la première à la droite de la dernière.
        static float LargeurDesMarques(ReglagesDesCouches couches) =>
            couches.tempsAvantLErosion * (couches.tailleDUneMarqueDuCombo + couches.ecartEntreLesMarquesDuCombo) - couches.ecartEntreLesMarquesDuCombo;

        // La gauche de « temps » : après la dernière marque, à l'écart des mots.
        static float DebutDuMotTemps(ReglagesDuHeros heros, ReglagesDesCouches couches) =>
            DebutDesMarques(heros, couches) + LargeurDesMarques(couches) + couches.ecartDesMotsDuDelai;

        // La place réservée à `element` en pixels depuis le bord gauche et sous le haut de l'écran : sa gauche, son haut,
        // sa largeur, sa hauteur. Les textes prennent la hauteur de leur ligne ; les marques, leur côté, centrées sur la
        // ligne du combo.
        static Rect PlaceDe(ElementDeLaRangee element, ReglagesDuHeros heros, ReglagesDesCouches couches)
        {
            float haut = HautDeLaRangee(heros, couches);
            float ligne = couches.hauteurDeLaRangeeDuCombo;
            switch (element)
            {
                case ElementDeLaRangee.Combo:
                    return new Rect(heros.margeDeLaJauge, haut, couches.largeurDuTexteDuCombo, ligne);
                case ElementDeLaRangee.Retombe:
                    return new Rect(DebutDuMotRetombe(heros, couches), haut, couches.largeurDuMotRetombe, ligne);
                case ElementDeLaRangee.Marques:
                    return new Rect(DebutDesMarques(heros, couches), haut + (ligne - couches.tailleDUneMarqueDuCombo) * MOITIE, LargeurDesMarques(couches), couches.tailleDUneMarqueDuCombo);
                case ElementDeLaRangee.Temps:
                    return new Rect(DebutDuMotTemps(heros, couches), haut, couches.largeurDuMotTemps, ligne);
                case ElementDeLaRangee.Erosion:
                    return new Rect(DebutDuMotRetombe(heros, couches), haut, couches.largeurDeLErosion, ligne);
                default:
                    return new Rect(heros.margeDeLaJauge, HautDuSeuil(heros, couches), couches.largeurDuSeuil, ligne);
            }
        }

        // Le rectangle de `element`, en pixels d'écran depuis le coin bas gauche, sur un écran de `hauteur` pixels de haut.
        public static Rect ZoneDe(ElementDeLaRangee element, ReglagesDuHeros heros, ReglagesDesCouches couches, float hauteur)
        {
            var place = PlaceDe(element, heros, couches);
            return new Rect(place.x, hauteur - place.y - place.height, place.width, place.height);
        }

        // Le rectangle de la rangée fixe, en pixels d'écran depuis le coin bas gauche, sur un écran de `hauteur` pixels de
        // haut : le plus petit qui contient tous ses éléments, ses deux lignes comprises.
        public static Rect RectangleDeLaRangee(ReglagesDuHeros heros, ReglagesDesCouches couches, float hauteur)
        {
            var rangee = ZoneDe(ElementDeLaRangee.Combo, heros, couches, hauteur);
            foreach (var element in NOMS.Keys)
            {
                var zone = ZoneDe(element, heros, couches, hauteur);
                rangee = Rect.MinMaxRect(Mathf.Min(rangee.xMin, zone.xMin), Mathf.Min(rangee.yMin, zone.yMin), Mathf.Max(rangee.xMax, zone.xMax), Mathf.Max(rangee.yMax, zone.yMax));
            }
            return rangee;
        }

        // Vrai si `a` et `b` se montrent ensemble : l'érosion prend la place de « retombe dans », des marques et de
        // « temps », qui ne se montrent jamais avec elle.
        static bool SeMontrentEnsemble(ElementDeLaRangee a, ElementDeLaRangee b)
        {
            bool unEstLErosion = a == ElementDeLaRangee.Erosion || b == ElementDeLaRangee.Erosion;
            var autre = a == ElementDeLaRangee.Erosion ? b : a;
            return !unEstLErosion || autre == ElementDeLaRangee.Combo || autre == ElementDeLaRangee.Seuil;
        }

        // Les éléments de la rangée qui passent l'un sur l'autre alors qu'ils se montrent ensemble ; vide quand chacun
        // tient à sa place.
        public static List<string> FautesDeLaRangee(ReglagesDuHeros heros, ReglagesDesCouches couches)
        {
            var fautes = new List<string>();
            var elements = new List<ElementDeLaRangee>(NOMS.Keys);
            for (int i = 0; i < elements.Count; i++)
                for (int j = i + 1; j < elements.Count; j++)
                {
                    if (!SeMontrentEnsemble(elements[i], elements[j])) continue;
                    var a = PlaceDe(elements[i], heros, couches);
                    var b = PlaceDe(elements[j], heros, couches);
                    if (a.Overlaps(b)) fautes.Add(NOMS[elements[i]] + " " + a + " passe sur " + NOMS[elements[j]] + " " + b);
                }
            return fautes;
        }

        // Le premier seuil des couches que `plafond` ouvre qui dépasse `valeur` : la couche que le combo ouvrira ensuite ;
        // -1 quand le plafond est atteint.
        public static int ProchainSeuil(ReglagesDesCouches couches, int plafond, int valeur)
        {
            if (couches.seuils == null) return -1;
            int ouvertes = Mathf.Min(plafond, couches.seuils.Length);
            for (int i = 0; i < ouvertes; i++)
                if (couches.seuils[i] > valeur) return couches.seuils[i];
            return -1;
        }

        // La phrase du seuil pour un combo de `valeur` sous un plafond de `plafond` couches : la prochaine couche, ou, au-delà
        // du dernier seuil du plafond, les couches ouvertes sur celles que le morceau a de disponibles.
        public static string PhraseDuSeuil(ReglagesDesCouches couches, int plafond, int valeur)
        {
            int prochain = ProchainSeuil(couches, plafond, valeur);
            if (prochain >= 0) return string.Format(CultureInfo.InvariantCulture, PROCHAINE_COUCHE, prochain);
            int seuils = couches.seuils != null ? couches.seuils.Length : 0;
            return string.Format(CultureInfo.InvariantCulture, COUCHES_OUVERTES, Mathf.Min(plafond, seuils), Mathf.Min(couches.couchesDisponibles, seuils));
        }

        // Fabrique la toile une seule fois : le nombre et son mot, puis la rangée fixe. Aucun EventSystem : le compteur ne
        // reçoit aucune entrée.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var reglages = combo.reglages;

            toile = new GameObject("Toile du combo", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            affichage = new GameObject("Nombre du combo", typeof(Text)).GetComponent<Text>();
            affichage.transform.SetParent(toile.transform, false);
            var rect = affichage.rectTransform;
            // Un rectangle de taille nulle, ancré au coin bas gauche : le texte déborde autour de son point, aligné à gauche
            // et centré en hauteur.
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
            affichage.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            affichage.fontSize = reglages.tailleDuCompteur;
            affichage.alignment = TextAnchor.MiddleLeft;
            affichage.horizontalOverflow = HorizontalWrapMode.Overflow;
            affichage.verticalOverflow = VerticalWrapMode.Overflow;
            affichage.color = reglages.couleurDuCompteur;
            affichage.raycastTarget = false;

            // Le mot est posé comme le nombre : même point d'ancrage, même alignement, même ligne.
            mot = new GameObject("Mot combo", typeof(Text)).GetComponent<Text>();
            mot.transform.SetParent(toile.transform, false);
            var rectDuMot = mot.rectTransform;
            rectDuMot.anchorMin = rectDuMot.anchorMax = rectDuMot.pivot = Vector2.zero;
            rectDuMot.sizeDelta = Vector2.zero;
            mot.font = affichage.font;
            mot.fontSize = reglages.tailleDuMotCombo;
            mot.alignment = TextAnchor.MiddleLeft;
            mot.horizontalOverflow = HorizontalWrapMode.Overflow;
            mot.verticalOverflow = VerticalWrapMode.Overflow;
            mot.text = "combo";
            mot.color = reglages.couleurDuMotCombo;
            mot.raycastTarget = false;

            FabriquerLaRangee();
            valeurEcrite = -1;
            plafondEcrit = -1;
            Actualiser();
        }

        // La rangée fixe, ancrée au coin haut gauche : chaque élément à sa place réservée (`PlaceDe`), les textes centrés
        // sur la hauteur de leur ligne.
        void FabriquerLaRangee()
        {
            var couches = combo.reglages;
            var r = heros.reglages;

            texteFixe = EcrireDansLaRangee("Combo fixe", PlaceDe(ElementDeLaRangee.Combo, r, couches), couches.tailleDuTexteDuCombo, couches.couleurDuTexteDuCombo);
            motRetombe = EcrireDansLaRangee("Mot retombe dans", PlaceDe(ElementDeLaRangee.Retombe, r, couches), couches.tailleDesMotsDuDelai, couches.couleurDesMotsDuDelai);
            motRetombe.text = RETOMBE_DANS;

            var zone = PlaceDe(ElementDeLaRangee.Marques, r, couches);
            float pas = couches.tailleDUneMarqueDuCombo + couches.ecartEntreLesMarquesDuCombo;
            var cote = new Vector2(couches.tailleDUneMarqueDuCombo, couches.tailleDUneMarqueDuCombo);
            for (int i = 0; i < couches.tempsAvantLErosion; i++)
            {
                var marque = new GameObject("Marque du délai " + i, typeof(Image)).GetComponent<Image>();
                marque.transform.SetParent(toile.transform, false);
                var rect = marque.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.sizeDelta = cote;
                rect.anchoredPosition = new Vector2(zone.x + i * pas, -zone.y);
                marque.color = couches.couleurDUneMarqueEteinte;
                marque.raycastTarget = false;
                marques.Add(marque);
            }

            motTemps = EcrireDansLaRangee("Mot temps", PlaceDe(ElementDeLaRangee.Temps, r, couches), couches.tailleDesMotsDuDelai, couches.couleurDesMotsDuDelai);
            motTemps.text = TEMPS;
            erosion = EcrireDansLaRangee("Érosion du combo", PlaceDe(ElementDeLaRangee.Erosion, r, couches), couches.tailleDesMotsDuDelai, couches.couleurDesMotsDuDelai);
            seuil = EcrireDansLaRangee("Prochain seuil", PlaceDe(ElementDeLaRangee.Seuil, r, couches), couches.tailleDuSeuil, couches.couleurDuSeuil);
        }

        // Un texte de la rangée fixe, son coin haut gauche à la gauche de `place` et à son haut sous le haut de l'écran,
        // de sa largeur et de sa hauteur, centré en hauteur.
        Text EcrireDansLaRangee(string nom, Rect place, int taille, Color couleur)
        {
            var texte = new GameObject(nom, typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(toile.transform, false);
            var rect = texte.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = place.size;
            rect.anchoredPosition = new Vector2(place.x, -place.y);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = taille;
            texte.alignment = TextAnchor.MiddleLeft;
            texte.horizontalOverflow = HorizontalWrapMode.Overflow;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.color = couleur;
            texte.raycastTarget = false;
            return texte;
        }

        // Écrit la valeur du combo, pose le nombre au-dessus de l'épaule du héros, allume les marques des temps qui restent
        // avant l'érosion, et montre ce que le combo risque : le délai autour des marques, l'érosion, ou rien à combo nul.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            var reglages = combo.reglages;
            var camera = Vue;
            bool devant = false;
            if (camera != null)
            {
                var point = camera.WorldToScreenPoint(heros.transform.position + Vector3.up * reglages.hauteurDuCompteur);
                devant = point.z > 0;
                PositionALEcran = new Vector2(point.x, point.y) + reglages.decalageDuCompteur;
            }
            float echelle = Toile.scaleFactor > 0 ? Toile.scaleFactor : 1;
            affichage.rectTransform.anchoredPosition = PositionALEcran / echelle;
            // Les textes ne se réécrivent que quand la valeur change, et la phrase du seuil aussi quand le plafond change :
            // aucune chaîne fabriquée aux images où rien ne bouge.
            int valeur = combo.Valeur;
            int plafond = combo.Plafond;
            if (valeur != valeurEcrite)
            {
                affichage.text = valeur.ToString(CultureInfo.InvariantCulture);
                texteFixe.text = string.Format(CultureInfo.InvariantCulture, TEXTE_FIXE, valeur);
                erosion.text = string.Format(CultureInfo.InvariantCulture, RETOMBE_PAR_TEMPS, reglages.erosionParTemps);
            }
            if (valeur != valeurEcrite || plafond != plafondEcrit)
            {
                seuil.text = PhraseDuSeuil(reglages, plafond, valeur);
                valeurEcrite = valeur;
                plafondEcrit = plafond;
            }
            affichage.enabled = valeur > 0 && devant;
            // Le mot suit la fin du nombre : sa largeur est celle du nombre écrit, donc du texte courant.
            var ancre = affichage.rectTransform.anchoredPosition;
            mot.rectTransform.anchoredPosition = new Vector2(ancre.x + affichage.preferredWidth + reglages.ecartDuMotCombo, ancre.y);
            mot.enabled = affichage.enabled;

            int restants = combo.TempsAvantLErosion;
            bool delai = valeur > 0 && restants > 0;
            motRetombe.enabled = delai;
            motTemps.enabled = delai;
            erosion.enabled = valeur > 0 && restants <= 0;
            for (int i = 0; i < marques.Count; i++)
            {
                marques[i].color = i < restants ? reglages.couleurDUneMarqueAllumee : reglages.couleurDUneMarqueEteinte;
                marques[i].enabled = delai;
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
