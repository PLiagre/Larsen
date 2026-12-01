using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La carte de l'objet du seuil : ce qui est au sol, ce qu'il ferait gagner, ce qu'il remplacerait, et le bouton qui
    // l'équipe, sur une toile posée par-dessus le jeu, fabriquée par script au premier `Actualiser` et jamais posée dans la
    // scène. Une carte fixe dans le coin bas droit, sur un fond plein.
    //   - Elle se montre quand une place est posée sur le seuil et que le héros est à portée ; elle se cache sinon, quand
    //     les entrées du héros sont coupées (la pause, un écran) et quand le héros est tombé (l'écran de mort).
    //   - Une ligne par rangée. Objet au sol : son nom, sa rareté, « emplacement : … », ses couches, son effet (« aucun
    //     effet » sans effet), « à la place de : … » (ce que porte l'emplacement, ou rien), les couches et l'effet de ce
    //     que porte l'emplacement (absents devant un emplacement vide), puis les touches de l'équipement et leur verbe.
    //     Rien au sol (le héros y a laissé rien) : « rien », puis les mêmes lignes sans celle de la rareté, avec « +0
    //     couche » et « aucun effet ». Les touches sont tirées des liaisons réelles du bouton d'équipement.
    //   - Le texte se refait quand ce qui est au sol, ce qui est porté ou l'emplacement change, et à chaque fois que la
    //     carte se remontre : une liaison changée s'y lit.
    //   - La carte se pose des réglages du butin : sa taille, sa marge au bord de l'écran, le rembourrage du texte, la taille
    //     du texte et les couleurs ; `Rectangle` la calcule sans mesurer de texte. Elle passe sous la pause et l'écran de
    //     mort, dont la toile a un ordre plus haut, et ne reçoit aucune entrée : aucun EventSystem, aucune image ne reçoit de
    //     rayon.
    public sealed class CarteDuButin : MonoBehaviour
    {
        const string LIGNE_EMPLACEMENT = "emplacement : {0}";
        const string LIGNE_A_LA_PLACE = "à la place de : {0}";
        const string LIGNE_DES_TOUCHES = "{0} : équiper";

        public ButinDuSeuil seuil;
        public ReglagesDuButin reglages;

        // Le nom d'une touche de lettre dans la disposition du joueur ; nul : celle du clavier courant.
        public Func<string, string> NomDeLaTouche { get; set; }

        GameObject toile;
        Image fond;
        Text affichage;
        // Ce que le texte écrit dit : tant que rien n'en change, il n'est pas refait.
        bool ecrit;
        Objet auSolEcrit;
        Objet porteEcrit;
        string emplacementEcrit;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // Le fond de la carte ; nul avant la fabrication.
        public Image Fond => fond;
        // Le texte de la carte ; nul avant la fabrication.
        public Text Affichage => affichage;
        // La carte se voit.
        public bool Visible => fond != null && fond.enabled;
        // Le texte que la carte dit, une ligne par rangée ; vide quand elle est cachée.
        public string Texte => Visible ? affichage.text : "";

        bool Pret => seuil != null && seuil.heros != null && reglages != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("CARTE DU BUTIN : il manque le seuil, son héros ou les réglages du butin, pour " + name);
            enabled = false;
        }

        void Update() => Actualiser();

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            fond = null;
            affichage = null;
        }

        // Le rectangle de la carte, en pixels d'écran depuis le coin bas gauche, sur un écran de `largeur` × `hauteur`
        // pixels : au coin bas droit, à la marge du bord.
        public static Rect Rectangle(ReglagesDuButin reglages, float largeur, float hauteur) =>
            new Rect(largeur - reglages.margeDeLaCarte - reglages.largeurDeLaCarte, reglages.margeDeLaCarte, reglages.largeurDeLaCarte, reglages.hauteurDeLaCarte);

        // Les lignes de la carte. `auSol` est l'objet posé, nul quand le héros y a laissé rien ; `porte` ce que porte
        // l'emplacement, nul s'il est vide ; `touches` le nom des touches de l'équipement. Sans objet au sol, la ligne de
        // la rareté n'y est pas, ses couches sont nulles et son effet est « aucun effet ». La ligne de ce que porte
        // l'emplacement (ses couches et son effet) suit « à la place de : » et n'y est pas quand l'emplacement est vide.
        public static List<string> Lignes(Objet auSol, string emplacement, Objet porte, string touches)
        {
            var lignes = new List<string>();
            if (auSol != null)
            {
                lignes.Add(TextesDuButin.NomALEcran(auSol));
                lignes.Add(TextesDuButin.NomDeLaRarete(auSol.Rarete));
            }
            else
            {
                lignes.Add(TextesDuButin.RIEN);
            }
            lignes.Add(string.Format(LIGNE_EMPLACEMENT, emplacement));
            lignes.Add(TextesDuButin.Couches(auSol != null ? auSol.Couches : 0));
            lignes.Add(auSol != null ? TextesDuButin.Effet(auSol) : TextesDuButin.Effet(null, 0));
            lignes.Add(string.Format(LIGNE_A_LA_PLACE, porte != null ? TextesDuButin.NomALEcran(porte) : TextesDuButin.RIEN));
            if (porte != null) lignes.Add(TextesDuButin.CeQuIlPorte(porte));
            lignes.Add(string.Format(LIGNE_DES_TOUCHES, touches));
            return lignes;
        }

        // Fabrique la toile une seule fois : le fond au coin bas droit, et le texte posé dedans, à `margeDeLaCarte` du bord.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;

            toile = new GameObject("Toile de la carte du butin", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            fond = new GameObject("Fond de la carte", typeof(Image)).GetComponent<Image>();
            fond.transform.SetParent(toile.transform, false);
            var cadre = fond.rectTransform;
            cadre.anchorMin = cadre.anchorMax = cadre.pivot = Vector2.right;
            cadre.sizeDelta = new Vector2(reglages.largeurDeLaCarte, reglages.hauteurDeLaCarte);
            cadre.anchoredPosition = new Vector2(-reglages.margeDeLaCarte, reglages.margeDeLaCarte);
            fond.color = reglages.couleurDuFondDeLaCarte;
            fond.raycastTarget = false;

            affichage = new GameObject("Texte de la carte", typeof(Text)).GetComponent<Text>();
            affichage.transform.SetParent(fond.transform, false);
            var rect = affichage.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(reglages.margeDeLaCarte, reglages.margeDeLaCarte);
            rect.offsetMax = new Vector2(-reglages.margeDeLaCarte, -reglages.margeDeLaCarte);
            affichage.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            affichage.fontSize = reglages.tailleDuTexteDeLaCarte;
            affichage.alignment = TextAnchor.UpperLeft;
            affichage.horizontalOverflow = HorizontalWrapMode.Wrap;
            affichage.verticalOverflow = VerticalWrapMode.Overflow;
            affichage.color = reglages.couleurDuTexteDeLaCarte;
            affichage.raycastTarget = false;
            Montrer(false);
        }

        // Une image : la carte se montre ou se cache, et son texte se refait quand ce qu'il dit a changé.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            var heros = seuil.heros;
            bool montrer = seuil.Pose && seuil.HerosAPortee() && !heros.EntreesCoupees && !heros.Tombe;
            if (montrer) Ecrire();
            else ecrit = false;
            Montrer(montrer);
        }

        void Montrer(bool visible)
        {
            fond.enabled = visible;
            affichage.enabled = visible;
        }

        // Écrit le texte s'il n'est pas déjà celui de ce qui est au sol, de ce qui est porté et de l'emplacement.
        void Ecrire()
        {
            var auSol = seuil.AuSol;
            string emplacement = seuil.Emplacement;
            var porte = seuil.equipement != null ? seuil.equipement.Porte(emplacement) : null;
            if (ecrit && ReferenceEquals(auSol, auSolEcrit) && ReferenceEquals(porte, porteEcrit) && emplacement == emplacementEcrit) return;
            affichage.text = string.Join("\n", Lignes(auSol, emplacement, porte, Touches()));
            ecrit = true;
            auSolEcrit = auSol;
            porteEcrit = porte;
            emplacementEcrit = emplacement;
        }

        // Les touches du bouton d'équipement du héros du seuil, en mots courts, tirées de ses liaisons : « B | F ».
        public string Touches() => LegendesDesCommandes.TouchesCourtes(seuil.heros.Entrees.Equiper, NomDeLaTouche);

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
