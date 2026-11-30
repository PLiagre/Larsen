using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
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
    //   - La rangée fixe est toujours là, même à combo nul : « Combo n », puis une marque par temps du délai de l'érosion,
    //     allumées autant qu'il reste de temps avant que le combo s'érode (lus sur le combo du héros, donc sur l'horloge
    //     audio, sans les temps du combat suspendu), puis le prochain seuil des couches disponibles, ou que toutes sont
    //     ouvertes. Elle commence à la marge de la jauge, `ecartSousLUltime` sous le bas de la jauge de l'ultime ; son
    //     rectangle se calcule des réglages (`RectangleDeLaRangee`), jamais du texte mesuré.
    //   - Les couleurs sont froides, jamais celle du danger, réservée aux attaques ennemies.
    // Les chiffres du combo, tailles, écarts et couleurs viennent des réglages des couches ; la place de la jauge de
    // l'ultime, des réglages du héros. Le compteur ne lit ni le temps ni l'horloge : le combo du héros les lit pour lui.
    public sealed class CompteurDuCombo : MonoBehaviour
    {
        // La moitié : d'un écart à son milieu.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        public const string TEXTE_FIXE = "Combo {0}";
        public const string PROCHAINE_COUCHE = "prochaine couche à {0}";
        public const string TOUTES_LES_COUCHES = "toutes les couches ouvertes";

        public ComboDuHeros combo;
        public ControleDuHeros heros;
        [Tooltip("la caméra qui voit le héros ; la principale si vide")]
        public Camera vue;

        GameObject toile;
        Text affichage;
        Text mot;
        Text texteFixe;
        Text seuil;
        readonly List<Image> marques = new List<Image>();
        // La valeur que portent les textes ; -1 tant qu'aucune n'est écrite.
        int valeurEcrite = -1;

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
        // La phrase du prochain seuil, à la fin de la rangée fixe ; nulle avant la fabrication.
        public Text Seuil => seuil;
        // Les marques du délai de l'érosion, de gauche à droite.
        public IReadOnlyList<Image> Marques => marques;
        public bool RangeeVisible => texteFixe != null && texteFixe.enabled && texteFixe.gameObject.activeInHierarchy;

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
            seuil = null;
            marques.Clear();
        }

        // Le haut de la rangée fixe, en pixels sous le haut de l'écran : sous la jauge de l'ultime, à son écart.
        public static float HautDeLaRangee(ReglagesDuHeros heros, ReglagesDesCouches couches) =>
            JaugeDeLUltime.Haut(heros) + heros.tailleDUnCran + couches.ecartSousLUltime;

        // La gauche de la première marque, en pixels depuis le bord gauche : après la largeur réservée à « Combo n ».
        static float DebutDesMarques(ReglagesDuHeros heros, ReglagesDesCouches couches) => heros.margeDeLaJauge + couches.largeurDuTexteDuCombo;

        // La gauche de la phrase du seuil : après la dernière marque, à son écart.
        static float DebutDuSeuil(ReglagesDuHeros heros, ReglagesDesCouches couches) =>
            DebutDesMarques(heros, couches) + couches.tempsAvantLErosion * (couches.tailleDUneMarqueDuCombo + couches.ecartEntreLesMarquesDuCombo)
            - couches.ecartEntreLesMarquesDuCombo + couches.ecartDuSeuil;

        // Le rectangle de la rangée fixe, en pixels d'écran depuis le coin bas gauche, sur un écran de `hauteur` pixels de
        // haut : de la marge de la jauge à la fin de la place réservée au seuil, sur la hauteur de la rangée.
        public static Rect RectangleDeLaRangee(ReglagesDuHeros heros, ReglagesDesCouches couches, float hauteur)
        {
            float gauche = heros.margeDeLaJauge;
            float droite = DebutDuSeuil(heros, couches) + couches.largeurDuSeuil;
            float haut = HautDeLaRangee(heros, couches);
            return new Rect(gauche, hauteur - haut - couches.hauteurDeLaRangeeDuCombo, droite - gauche, couches.hauteurDeLaRangeeDuCombo);
        }

        // Le premier seuil des couches disponibles qui dépasse `valeur` : la couche que le combo ouvrira ensuite ; -1
        // quand toutes les couches disponibles sont ouvertes.
        public static int ProchainSeuil(ReglagesDesCouches couches, int valeur)
        {
            if (couches.seuils == null) return -1;
            int disponibles = Mathf.Min(couches.couchesDisponibles, couches.seuils.Length);
            for (int i = 0; i < disponibles; i++)
                if (couches.seuils[i] > valeur) return couches.seuils[i];
            return -1;
        }

        // La phrase du seuil pour un combo de `valeur`.
        public static string PhraseDuSeuil(ReglagesDesCouches couches, int valeur)
        {
            int prochain = ProchainSeuil(couches, valeur);
            return prochain < 0 ? TOUTES_LES_COUCHES : string.Format(CultureInfo.InvariantCulture, PROCHAINE_COUCHE, prochain);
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
            Actualiser();
        }

        // La rangée fixe, ancrée au coin haut gauche : « Combo n », les marques, la phrase du seuil, chacun à sa place
        // réservée, centrés sur la hauteur de la rangée.
        void FabriquerLaRangee()
        {
            var couches = combo.reglages;
            var r = heros.reglages;
            float haut = HautDeLaRangee(r, couches);

            texteFixe = EcrireDansLaRangee("Combo fixe", r.margeDeLaJauge, haut, couches.largeurDuTexteDuCombo, couches.tailleDuTexteDuCombo, couches.couleurDuTexteDuCombo);

            float debut = DebutDesMarques(r, couches);
            float pas = couches.tailleDUneMarqueDuCombo + couches.ecartEntreLesMarquesDuCombo;
            float milieu = haut + (couches.hauteurDeLaRangeeDuCombo - couches.tailleDUneMarqueDuCombo) * MOITIE;
            var cote = new Vector2(couches.tailleDUneMarqueDuCombo, couches.tailleDUneMarqueDuCombo);
            for (int i = 0; i < couches.tempsAvantLErosion; i++)
            {
                var marque = new GameObject("Marque du délai " + i, typeof(Image)).GetComponent<Image>();
                marque.transform.SetParent(toile.transform, false);
                var rect = marque.rectTransform;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
                rect.sizeDelta = cote;
                rect.anchoredPosition = new Vector2(debut + i * pas, -milieu);
                marque.color = couches.couleurDUneMarqueEteinte;
                marque.raycastTarget = false;
                marques.Add(marque);
            }

            seuil = EcrireDansLaRangee("Prochain seuil", DebutDuSeuil(r, couches), haut, couches.largeurDuSeuil, couches.tailleDuSeuil, couches.couleurDuSeuil);
        }

        // Un texte de la rangée fixe, son coin haut gauche à `gauche` du bord et `haut` sous le haut de l'écran, de la
        // largeur réservée et de la hauteur de la rangée, centré en hauteur.
        Text EcrireDansLaRangee(string nom, float gauche, float haut, float largeur, int taille, Color couleur)
        {
            var texte = new GameObject(nom, typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(toile.transform, false);
            var rect = texte.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = new Vector2(largeur, combo.reglages.hauteurDeLaRangeeDuCombo);
            rect.anchoredPosition = new Vector2(gauche, -haut);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = taille;
            texte.alignment = TextAnchor.MiddleLeft;
            texte.horizontalOverflow = HorizontalWrapMode.Overflow;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.color = couleur;
            texte.raycastTarget = false;
            return texte;
        }

        // Écrit la valeur du combo, pose le nombre au-dessus de l'épaule du héros, et allume les marques des temps qui
        // restent avant l'érosion.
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
            // Les textes ne se réécrivent que quand la valeur change : aucune chaîne fabriquée aux images où rien ne bouge.
            int valeur = combo.Valeur;
            if (valeur != valeurEcrite)
            {
                affichage.text = valeur.ToString(CultureInfo.InvariantCulture);
                texteFixe.text = string.Format(CultureInfo.InvariantCulture, TEXTE_FIXE, valeur);
                seuil.text = PhraseDuSeuil(reglages, valeur);
                valeurEcrite = valeur;
            }
            affichage.enabled = valeur > 0 && devant;
            // Le mot suit la fin du nombre : sa largeur est celle du nombre écrit, donc du texte courant.
            var ancre = affichage.rectTransform.anchoredPosition;
            mot.rectTransform.anchoredPosition = new Vector2(ancre.x + affichage.preferredWidth + reglages.ecartDuMotCombo, ancre.y);
            mot.enabled = affichage.enabled;

            int restants = combo.TempsAvantLErosion;
            for (int i = 0; i < marques.Count; i++)
                marques[i].color = i < restants ? reglages.couleurDUneMarqueAllumee : reglages.couleurDUneMarqueEteinte;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
