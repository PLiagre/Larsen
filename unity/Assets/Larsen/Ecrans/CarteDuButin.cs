using System;
using System.Collections.Generic;
using System.Globalization;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La carte de l'objet du seuil, des objets de l'étal de la halte, des pierres des contraintes et de la borne des lieux :
    // ce qui est au sol, ce qu'il ferait gagner, ce qu'il remplacerait, et le bouton qui l'équipe, ou la contrainte d'une
    // pierre, son effet et le bouton qui la prend ou la laisse, ou le lieu où la borne mène et le bouton qui y va, sur une
    // toile posée par-dessus le jeu, fabriquée par script au premier `Actualiser` et jamais posée dans la scène. Une carte
    // fixe dans le coin bas droit, sur un fond plein.
    //   - Elle se montre quand une place est posée sur le seuil et que le héros est à portée, ou, à la halte, quand le héros
    //     est à portée d'une place de l'étal du marchand, ou, avant le cercle, quand il est à portée d'une pierre dressée ou
    //     de la borne dressée ; elle se cache sinon, quand les entrées du héros sont coupées (la pause, un écran) et quand
    //     le héros est tombé (l'écran de mort). Le seuil passe avant l'étal, l'un et l'autre avant les pierres, et les
    //     pierres avant la borne.
    //   - Devant la borne, deux lignes : le nom du lieu où elle mène, tel que le fichier de run l'écrit (« orgues »), puis
    //     les touches du bouton d'équipement suivies de « changer de lieu » (« B | F : changer de lieu »). Le texte se
    //     refait quand le lieu où la borne mène change : changer de lieu le met à jour tout de suite.
    //   - Devant une pierre, quatre lignes : le nom de la contrainte sans ses tirets (« coups lourds »), son effet chiffré lu
    //     dans le fichier de run (« +1 point par coup reçu »), « butin : 0 sur 3 » (les contraintes prises sur les lignes de
    //     butin du plan, au plus ce nombre) et les touches du bouton d'équipement tirées de ses liaisons, avec « prendre »
    //     pour une contrainte laissée (« B | F : prendre ») et « laisser » pour une prise. Le texte se refait quand la
    //     pierre, sa prise ou le nombre de contraintes prises change : prendre la contrainte le met à jour tout de suite.
    //   - Une ligne par rangée, sept au plus. Objet au sol : son nom et sa rareté, « emplacement : … » (le genre d'arme au
    //     bout pour un objet qui en a un, « emplacement : arme · estoc », sans ligne de plus), ses couches et son
    //     effet (« +1 couche · +2 dégâts », « aucun effet » sans effet), « à la place de : … » (ce que porte l'emplacement,
    //     ou rien), les couches et l'effet de ce que porte l'emplacement (absents devant un emplacement vide), puis les
    //     touches de l'équipement et leur verbe. Rien au sol (le héros y a laissé rien) : « rien », puis les mêmes lignes,
    //     avec « +0 couche · aucun effet ». Les touches sont tirées des liaisons réelles du bouton d'équipement.
    //   - Devant l'étal, une ligne de prix s'insère sous la première : « 45 cuivre » devant un objet à vendre, « rend 45
    //     cuivre » devant ce qu'un achat a laissé (un objet, ou « rien »). Le prix est celui que dit le marchand, lu dans le
    //     fichier de run. Au seuil, il n'y a pas de ligne de prix.
    //   - Devant un objet de l'étal que le joueur n'a jamais vu (`MarchandDeLaHalte.EstNouveau`), la première ligne finit
    //     par « · nouveau », sans ligne de plus ; le mot prend la couleur `couleurDeLaMarqueNouveau`, froide.
    //   - Le texte se refait quand ce qui est au sol, ce qui est porté, l'emplacement, le prix ou sa forme change, et à
    //     chaque fois que la carte se remontre : une liaison changée s'y lit.
    //   - La carte se pose des réglages du butin : sa taille, sa marge au bord de l'écran, le rembourrage du texte, la taille
    //     du texte et les couleurs ; `Rectangle` la calcule sans mesurer de texte. Elle passe sous la pause et l'écran de
    //     mort, dont la toile a un ordre plus haut, et ne reçoit aucune entrée : aucun EventSystem, aucune image ne reçoit de
    //     rayon.
    public sealed class CarteDuButin : MonoBehaviour
    {
        const string LIGNE_EMPLACEMENT = "emplacement : {0}";
        const string LIGNE_A_LA_PLACE = "à la place de : {0}";
        const string LIGNE_DES_TOUCHES = "{0} : équiper";
        const string LIGNE_DU_PRIX = "{0} cuivre";
        const string LIGNE_DU_PRIX_RENDU = "rend {0} cuivre";
        const string LIGNE_DES_TOUCHES_DE_LA_BORNE = "{0} : changer de lieu";

        public ButinDuSeuil seuil;
        public ReglagesDuButin reglages;
        [Tooltip("l'étal de la halte : devant un de ses objets, la carte se montre avec son prix ; sans lui, seulement au seuil")]
        public MarchandDeLaHalte marchand;
        [Tooltip("les pierres des contraintes : devant l'une d'elles, la carte dit la contrainte ; sans elles, jamais")]
        public PierresDesContraintes pierres;
        [Tooltip("la borne des lieux : devant elle, la carte dit le lieu où elle mène ; sans elle, jamais")]
        public BorneDesLieux borne;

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
        int prixEcrit;
        bool renduEcrit;
        bool nouveauEcrit;
        // Ce que le texte d'une pierre dit : sa contrainte, si elle est prise et combien le sont ; nul hors d'une pierre.
        string pierreEcrite;
        bool priseEcrite;
        int prisesEcrites;
        // Le texte que la carte dit, sans les balises qui teignent la marque « nouveau ».
        string texte = "";
        // La carte montrée décrit une place de l'étal, non le seuil.
        bool devantLEtal;
        // La carte montrée décrit une pierre des contraintes.
        bool devantUnePierre;
        // Ce que le texte de la borne dit : le lieu où elle mène ; nul hors de la borne.
        string lieuEcrit;
        // La carte montrée décrit la borne des lieux.
        bool devantLaBorne;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // Le fond de la carte ; nul avant la fabrication.
        public Image Fond => fond;
        // Le texte de la carte ; nul avant la fabrication.
        public Text Affichage => affichage;
        // La carte se voit.
        public bool Visible => fond != null && fond.enabled;
        // Le texte que la carte dit, une ligne par rangée, sans balise ; vide quand elle est cachée.
        public string Texte => Visible ? texte : "";
        // La carte se voit et marque l'objet décrit comme nouveau.
        public bool MarqueNouveau => Visible && devantLEtal && nouveauEcrit;
        // La carte se voit et décrit une place de l'étal de la halte.
        public bool DevantLEtal => Visible && devantLEtal;
        // La carte se voit et décrit la contrainte d'une pierre.
        public bool DevantUnePierre => Visible && devantUnePierre;
        // La carte se voit et décrit le lieu où mène la borne.
        public bool DevantLaBorne => Visible && devantLaBorne;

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

        // Les lignes de la carte, sept au plus : la carte tient dans sa hauteur sans couvrir le héros. `auSol` est l'objet
        // posé, nul quand le héros y a laissé rien ; `porte` ce que porte l'emplacement, nul s'il est vide ; `touches` le
        // nom des touches de l'équipement. Le nom et la rareté partagent une ligne, les couches et l'effet une autre ; sans
        // objet au sol, la première dit « rien » et la seconde « +0 couche · aucun effet ». La ligne de ce que porte
        // l'emplacement (ses couches et son effet) suit « à la place de : » et n'y est pas quand l'emplacement est vide. La ligne
        // d'emplacement porte le genre d'arme de l'objet au sol au bout (« arme · estoc ») quand il en a un ; sans objet au sol,
        // elle dit l'emplacement nu.
        // Un `prix` de zéro ou plus ajoute sous la première ligne celui du marchand, « 45 cuivre », ou « rend 45 cuivre »
        // quand `rendu` ; un prix négatif ne l'ajoute pas. Un objet `nouveau` (jamais vu, à l'étal) porte « · nouveau » à la
        // fin de la première ligne, sans ligne de plus.
        public static List<string> Lignes(Objet auSol, string emplacement, Objet porte, string touches, int prix = -1, bool rendu = false, bool nouveau = false)
        {
            var lignes = new List<string>();
            lignes.Add(auSol != null ? TextesDuButin.NomEtRarete(auSol, nouveau) : TextesDuButin.RIEN);
            if (prix >= 0) lignes.Add(string.Format(CultureInfo.InvariantCulture, rendu ? LIGNE_DU_PRIX_RENDU : LIGNE_DU_PRIX, prix));
            lignes.Add(string.Format(LIGNE_EMPLACEMENT, auSol != null ? TextesDuButin.Emplacement(auSol) : emplacement));
            lignes.Add(TextesDuButin.CeQuIlPorte(auSol));
            lignes.Add(string.Format(LIGNE_A_LA_PLACE, porte != null ? TextesDuButin.NomALEcran(porte) : TextesDuButin.RIEN));
            if (porte != null) lignes.Add(TextesDuButin.CeQuIlPorte(porte));
            lignes.Add(string.Format(LIGNE_DES_TOUCHES, touches));
            return lignes;
        }

        // Le texte à afficher, la marque « nouveau » de sa première ligne teinte de `couleurDeLaMarqueNouveau` par une balise
        // de couleur, qui ne prend aucune place.
        string Teinter(string brut)
        {
            int fin = brut.IndexOf('\n');
            string premiere = fin < 0 ? brut : brut.Substring(0, fin);
            if (!premiere.EndsWith(TextesDuButin.MARQUE_NOUVEAU, StringComparison.Ordinal)) return brut;
            string teinte = "<color=#" + ColorUtility.ToHtmlStringRGBA(reglages.couleurDeLaMarqueNouveau) + ">" + TextesDuButin.NOUVEAU + "</color>";
            string marquee = premiere.Substring(0, premiere.Length - TextesDuButin.NOUVEAU.Length) + teinte;
            return fin < 0 ? marquee : marquee + brut.Substring(fin);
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
            bool libre = !heros.EntreesCoupees && !heros.Tombe;
            bool auSeuil = libre && seuil.Pose && seuil.HerosAPortee();
            string place = null;
            if (libre && !auSeuil && marchand != null && marchand.Pose) place = marchand.EmplacementAPortee();
            Contrainte pierre = libre && !auSeuil && place == null ? ContrainteAPortee() : null;
            string lieu = libre && !auSeuil && place == null && pierre == null ? LieuDeLaBorne() : null;
            bool montrer = auSeuil || place != null || pierre != null || lieu != null;
            devantLEtal = place != null;
            devantUnePierre = pierre != null;
            devantLaBorne = lieu != null;
            if (pierre != null) EcrireLaPierre(pierre);
            else if (lieu != null) EcrireLaBorne(lieu);
            else if (montrer) Ecrire(place);
            else ecrit = false;
            Montrer(montrer);
        }

        // Le nom du lieu où mène la borne dressée à portée du héros ; nul sans borne à portée, ou sans lieu où elle mène.
        string LieuDeLaBorne() => borne != null && borne.Dressee && borne.APortee() ? borne.run.LieuSuivant : null;

        // Écrit les deux lignes de la borne s'il n'est pas déjà celui du lieu où elle mène.
        void EcrireLaBorne(string lieu)
        {
            if (ecrit && lieuEcrit == lieu) return;
            texte = lieu + "\n" + string.Format(LIGNE_DES_TOUCHES_DE_LA_BORNE, Touches());
            affichage.text = texte;
            ecrit = true;
            nouveauEcrit = false;
            pierreEcrite = null;
            lieuEcrit = lieu;
        }

        // La contrainte de la pierre dressée à portée du héros ; nulle sans pierre à portée.
        Contrainte ContrainteAPortee()
        {
            if (pierres == null || !pierres.Dressees) return null;
            string nom = pierres.NomAPortee();
            return nom != null ? pierres.run.Plan.Trouver(nom) : null;
        }

        // Écrit les quatre lignes de la pierre s'il n'est pas déjà celui de sa contrainte, de sa prise et du nombre de
        // contraintes prises.
        void EcrireLaPierre(Contrainte contrainte)
        {
            bool prise = pierres.run.EstPrise(contrainte.Nom);
            int prises = pierres.run.Contraintes.Count;
            if (ecrit && pierreEcrite == contrainte.Nom && prise == priseEcrite && prises == prisesEcrites) return;
            texte = string.Join("\n", TextesDesContraintes.Lignes(contrainte, prise, prises, pierres.run.Plan.LignesDuButin.Count, Touches()));
            affichage.text = texte;
            ecrit = true;
            nouveauEcrit = false;
            pierreEcrite = contrainte.Nom;
            lieuEcrit = null;
            priseEcrite = prise;
            prisesEcrites = prises;
        }

        void Montrer(bool visible)
        {
            fond.enabled = visible;
            affichage.enabled = visible;
        }

        // Écrit le texte s'il n'est pas déjà celui de ce qui est au sol, de ce qui est porté, de l'emplacement et du prix.
        // `place` est l'emplacement de l'étal à portée ; nul : la carte décrit le seuil, sans ligne de prix.
        void Ecrire(string place)
        {
            bool aLEtal = place != null;
            var auSol = aLEtal ? marchand.ObjetDe(place) : seuil.AuSol;
            string emplacement = aLEtal ? place : seuil.Emplacement;
            var porte = seuil.equipement != null ? seuil.equipement.Porte(emplacement) : null;
            int prix = aLEtal ? marchand.PrixDe(place) : -1;
            bool rendu = aLEtal && marchand.Achete(place);
            bool nouveau = aLEtal && marchand.EstNouveau(place);
            if (ecrit && pierreEcrite == null && lieuEcrit == null && ReferenceEquals(auSol, auSolEcrit) && ReferenceEquals(porte, porteEcrit) && emplacement == emplacementEcrit
                && prix == prixEcrit && rendu == renduEcrit && nouveau == nouveauEcrit) return;
            texte = string.Join("\n", Lignes(auSol, emplacement, porte, Touches(), prix, rendu, nouveau));
            affichage.text = nouveau ? Teinter(texte) : texte;
            ecrit = true;
            pierreEcrite = null;
            lieuEcrit = null;
            nouveauEcrit = nouveau;
            auSolEcrit = auSol;
            porteEcrit = porte;
            emplacementEcrit = emplacement;
            prixEcrit = prix;
            renduEcrit = rendu;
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
