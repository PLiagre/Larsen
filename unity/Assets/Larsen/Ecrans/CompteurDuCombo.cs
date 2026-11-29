using System.Globalization;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le compteur du combo : un petit nombre au-dessus de l'épaule du héros, sur une toile posée par-dessus le jeu,
    // fabriquée par script au démarrage et jamais posée dans la scène.
    //   - Il dit la valeur du combo, et se cache tant qu'elle est nulle : discret, il ne se montre que quand il y a un
    //     combo.
    //   - Il se pose au point d'écran du héros, `hauteurDuCompteur` au-dessus de son pivot, vu par `vue` (la caméra
    //     principale si vide), décalé de `decalageDuCompteur` pixels. Il se cache quand ce point est derrière la caméra.
    //     La position se donne ancrée au coin bas gauche de la toile, en pixels divisés par l'échelle de la toile : elle
    //     tient que la toile soit posée par-dessus l'écran ou confiée à une caméra.
    //   - Sa couleur est froide, jamais celle du danger, réservée aux attaques ennemies.
    // Taille, hauteur, décalage et couleur viennent des réglages des couches du combo ; le compteur ne lit ni le temps ni
    // l'horloge.
    public sealed class CompteurDuCombo : MonoBehaviour
    {
        public ComboDuHeros combo;
        public ControleDuHeros heros;
        [Tooltip("la caméra qui voit le héros ; la principale si vide")]
        public Camera vue;

        GameObject toile;
        Text affichage;
        // La valeur que porte le texte ; -1 tant qu'aucune n'est écrite.
        int valeurEcrite = -1;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Text Affichage => affichage;
        public bool Visible => affichage != null && affichage.enabled;
        // Le nombre affiché ; vide quand le compteur est caché.
        public string Texte => Visible ? affichage.text : "";
        // Le point d'écran, en pixels depuis le coin bas gauche, où le nombre est posé.
        public Vector2 PositionALEcran { get; private set; }
        // La couleur du nombre.
        public Color Couleur => affichage != null ? affichage.color : Color.clear;

        bool Pret => combo != null && combo.reglages != null && heros != null;
        Camera Vue => vue != null ? vue : Camera.main;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("COMPTEUR DU COMBO : aucun combo, aucun réglage des couches sur le combo, ou aucun héros, pour " + name);
            enabled = false;
        }

        void Start() => Fabriquer();

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            affichage = null;
        }

        // Fabrique la toile une seule fois, avec son nombre. Aucun EventSystem : le compteur ne reçoit aucune entrée.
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
            valeurEcrite = -1;
            Actualiser();
        }

        // Écrit la valeur du combo et pose le nombre au-dessus de l'épaule du héros.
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
            // Le texte ne se réécrit que quand la valeur change : aucune chaîne fabriquée aux images où rien ne bouge.
            int valeur = combo.Valeur;
            if (valeur != valeurEcrite)
            {
                affichage.text = valeur.ToString(CultureInfo.InvariantCulture);
                valeurEcrite = valeur;
            }
            affichage.enabled = valeur > 0 && devant;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
