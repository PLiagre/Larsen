using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le banc de réglage, l'outil du propriétaire : un panneau étroit au bord droit de l'écran, sous le bandeau de l'arène,
    // où il parcourt les chiffres de la main et des coups (`ReglagesDuBanc.lignes`), les change d'un cran et les sent tout de
    // suite, puis les écrit dans un fichier que le build relit au lancement suivant.
    //   - Éteint dans sa donnée (ou sans donnée), il n'active aucune entrée, ne lit aucun fichier et ne fabrique aucune
    //     toile : la touche ne fait rien.
    //   - Allumé, il note les chiffres livrés au branchement, puis relit son fichier : à côté de l'exécutable dans un build,
    //     dans `unity/Temp` dans l'éditeur, ou au chemin donné (`UtiliserLeFichier`). Ce que le fichier porte d'illisible
    //     est dit au journal et ignoré (`ChiffresDuBanc.Relire`).
    //   - La touche d'ouverture ouvre ou ferme le panneau ; sa toile est fabriquée à la première ouverture. Ouvert, la croix
    //     choisit une ligne (en faisant le tour de la liste) et change son chiffre d'un cran, dans ses bornes ; le chiffre
    //     est écrit dans la donnée même, et le geste suivant du héros ou de l'ennemi le lit. Rejouer relance sur place et
    //     rouvre la première salle sur le temps suivant, sans le cercle (`Relance.Rejouer`). Écrire et rejouer ne se font
    //     que panneau ouvert : un clic de stick en plein combat ne fait rien.
    //   - Chaque rangée dit « nom : livré → mien » ; le chiffre qui diffère du livré prend sa couleur, la ligne choisie est
    //     en gras. Les rangées montrées suivent la ligne choisie.
    //   - Il ne suspend rien et ne coupe aucune entrée du héros. Il ne lit rien tant que le combat est suspendu (la pause,
    //     la chute, l'écran de fin) : la croix est alors à ces écrans.
    //   - Détruit, il rend les chiffres livrés à leurs données : un éditeur qui sort du jeu ne garde aucun chiffre changé.
    // Sa toile passe sous celle de la pause et de l'écran de mort, au-dessus du bandeau. Son rectangle se calcule de ses
    // réglages, de ceux du bandeau et de la taille de l'écran, jamais du texte mesuré (`Rectangle`). Tailles, marges et
    // couleurs viennent de `ReglagesDuBanc`.
    public sealed class BancDeReglage : MonoBehaviour
    {
        public const string TITRE = "Banc de réglage · {0} sur {1}";
        public const string MOT_ECRIT = " · écrit";
        public const string FORMAT_D_UNE_LIGNE = "{0} : {1} → {2}";
        public const string MARQUE_DU_CHOIX = "» ";
        public const string SANS_MARQUE = "   ";
        public const string FORMAT_DE_L_AIDE = "{0} : fermer · {1} : choisir · {2} : changer · {3} : rejouer · {4} : écrire";

        // L'ordre de la toile : un cran sous l'écran de mort et l'écran de fin, eux-mêmes un cran sous la pause ; au-dessus du
        // bandeau et du panneau des commandes.
        public const int ORDRE_DE_LA_TOILE = EcranDuTemps.ORDRE_DE_LA_TOILE - 1 - 1;

        // Le coin haut droit de l'écran : là où le panneau s'ancre et pivote.
        static readonly Vector2 HAUT_A_DROITE = Vector2.one;

        public ControleDuHeros heros;
        [Tooltip("la relance de l'arène : « rejouer » s'en sert pour rouvrir la première salle")]
        public Relance relance;
        [Tooltip("les réglages du banc : s'il est allumé, la liste de ses chiffres et sa mise en page ; éteint, rien n'existe")]
        public ReglagesDuBanc reglages;

        EntreesDuBanc entrees;
        ChiffresDuBanc chiffres;
        GameObject toile;
        Image fond;
        Text titre;
        Text aide;
        readonly List<Text> rangees = new List<Text>();
        bool branche;
        string chemin;

        public bool Allume => reglages != null && reglages.allume;
        public EntreesDuBanc Entrees => entrees ?? (entrees = new EntreesDuBanc());
        // Les chiffres du banc ; nuls tant qu'il n'est pas branché, et toujours s'il est éteint.
        public ChiffresDuBanc Chiffres => chiffres;
        public bool Ouvert { get; private set; }
        // La ligne choisie, de 0 à la dernière.
        public int Choisie { get; private set; }
        // Vrai depuis la dernière écriture, tant qu'aucun chiffre n'a changé.
        public bool Ecrit { get; private set; }
        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Fond => fond;
        public Text Titre => titre;
        public Text Aide => aide;
        public IReadOnlyList<Text> Rangees => rangees;
        // Le fichier où le banc écrit et qu'il relit au branchement.
        public string CheminDuFichier => chemin ?? (reglages != null ? CheminParDefaut(reglages.nomDuFichier) : null);

        // Le fichier `nom` à côté de l'exécutable du build (le dossier parent de ses données) ; dans l'éditeur, dans le
        // dossier `Temp` du projet, que git ignore.
        public static string CheminParDefaut(string nom)
        {
            if (string.IsNullOrEmpty(nom)) return null;
            if (Application.isEditor) return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Temp", nom));
            return Path.Combine(Path.GetDirectoryName(Application.dataPath), nom);
        }

        void Awake()
        {
            if (!Allume || heros != null) return;
            Debug.LogError("BANC : aucun héros pour " + name);
            enabled = false;
        }

        void Start() => Brancher();

        void Update() => Actualiser();

        void OnDestroy() => Liberer();

        // Le banc lira et écrira `cheminDuFichier` au lieu du fichier par défaut ; à donner avant le branchement.
        public void UtiliserLeFichier(string cheminDuFichier) => chemin = cheminDuFichier;

        // Allumé, une seule fois : note les chiffres livrés, relit le fichier, active les entrées. Éteint, rien.
        public void Brancher()
        {
            if (branche || !Allume) return;
            branche = true;
            chiffres = new ChiffresDuBanc(reglages);
            foreach (var faute in chiffres.Fautes()) Debug.LogError("BANC : " + faute);
            if (chiffres.RelireLeFichier(CheminDuFichier)) Debug.Log("BANC : chiffres relus de " + CheminDuFichier);
            Entrees.Activer();
        }

        // Une image du banc : allumé, il lit ses entrées si le combat n'est pas suspendu, agit, puis se dessine.
        public void Actualiser()
        {
            if (!Allume) return;
            Brancher();
            if (heros == null || !heros.CombatSuspendu)
            {
                var image = Entrees.Lire();
                if (image.ouvrir) Basculer();
                if (Ouvert)
                {
                    if (image.monter) Choisir(-1);
                    if (image.descendre) Choisir(1);
                    if (image.moins) Changer(-1);
                    if (image.plus) Changer(1);
                    if (image.ecrire) Ecrire();
                    if (image.rejouer) Rejouer();
                }
            }
            Dessiner();
        }

        // Ouvre le panneau fermé, ferme le panneau ouvert.
        public void Basculer()
        {
            if (!Allume) return;
            Brancher();
            Ouvert = !Ouvert;
            if (Ouvert) Fabriquer();
            Dessiner();
        }

        // Choisit la ligne `sens` rangées plus bas (plus haut si négatif), en faisant le tour de la liste.
        public void Choisir(int sens)
        {
            if (chiffres == null || chiffres.Nombre == 0) return;
            Choisie = ((Choisie + sens) % chiffres.Nombre + chiffres.Nombre) % chiffres.Nombre;
        }

        // Change le chiffre de la ligne choisie de `crans` pas, dans ses bornes.
        public void Changer(int crans)
        {
            if (chiffres != null && chiffres.Changer(Choisie, crans)) Ecrit = false;
        }

        // Rejoue la première salle par la relance (`Relance.Rejouer`) : le héros à sa place, la vie pleine, la salle ouverte
        // sur le temps suivant sans le cercle ; les chiffres changés restent. Sans relance reliée, rien.
        public void Rejouer()
        {
            if (relance != null) relance.Rejouer();
        }

        // Écrit les chiffres qui diffèrent du livré dans le fichier, et dit où au journal.
        public void Ecrire()
        {
            if (chiffres == null || string.IsNullOrEmpty(CheminDuFichier)) return;
            try
            {
                chiffres.EcrireLeFichier(CheminDuFichier);
                Ecrit = true;
                Debug.Log("BANC : chiffres écrits dans " + CheminDuFichier);
            }
            catch (Exception erreur) when (erreur is IOException || erreur is UnauthorizedAccessException)
            {
                Debug.LogWarning("BANC : les chiffres ne s'écrivent pas dans " + CheminDuFichier + " : " + erreur.Message);
            }
        }

        // Rend les chiffres livrés à leurs données, coupe les entrées et défait la toile. Le banc détruit l'appelle.
        public void Liberer()
        {
            chiffres?.RendreLesLivres();
            entrees?.Dispose();
            entrees = null;
            Detruire(toile);
            toile = null;
            fond = null;
            titre = null;
            aide = null;
            rangees.Clear();
        }

        // Ce qu'une rangée dit de la ligne `i` : son nom, le chiffre livré, puis le sien, la virgule pour décimale.
        public string Phrase(int i) =>
            string.Format(FORMAT_D_UNE_LIGNE, chiffres.Ligne(i).nom, Lisible(chiffres.Livre(i)), Lisible(chiffres.Valeur(i)));

        // La ligne des touches, tirée des liaisons.
        public string LigneDesTouches() => string.Format(FORMAT_DE_L_AIDE,
            EntreesDuBanc.Decrire(Entrees.Ouvrir), EntreesDuBanc.Decrire(Entrees.Monter, Entrees.Descendre),
            EntreesDuBanc.Decrire(Entrees.Moins, Entrees.Plus), EntreesDuBanc.Decrire(Entrees.Rejouer), EntreesDuBanc.Decrire(Entrees.Ecrire));

        static string Lisible(float valeur) => ChiffresDuBanc.Ecrire(valeur).Replace('.', ',');

        // La première ligne montrée : la fenêtre des rangées garde `rangeesAuDessusDuChoix` rangées au-dessus de la ligne
        // choisie (ramenées dans la fenêtre), sans sortir de la liste.
        public int PremiereMontree()
        {
            if (chiffres == null || reglages.rangeesMontrees <= 0) return 0;
            int debut = Choisie - Mathf.Clamp(reglages.rangeesAuDessusDuChoix, 0, reglages.rangeesMontrees - 1);
            return Mathf.Clamp(debut, 0, Mathf.Max(0, chiffres.Nombre - reglages.rangeesMontrees));
        }

        // La largeur et la hauteur du panneau, en pixels de la toile : sa largeur, puis le rembourrage en haut et en bas autour
        // du titre, des rangées montrées et de la ligne des touches.
        public static Vector2 Taille(ReglagesDuBanc r) => new Vector2(
            r.largeurDuBanc,
            r.rembourrageDuBanc + r.rembourrageDuBanc + (1 + r.rangeesMontrees + r.rangeesDeLAide) * r.hauteurDUneRangee);

        // Le rectangle du panneau en pixels d'écran depuis le coin bas gauche, sur un écran de `largeur` × `hauteur` pixels :
        // à sa marge du bord droit, son haut à son écart sous le bandeau de l'arène.
        public static Rect Rectangle(ReglagesDuBanc r, ReglagesDuHeros heros, float largeur, float hauteur)
        {
            var bandeau = BandeauDeLArene.Rectangle(heros, largeur, hauteur);
            var taille = Taille(r);
            return new Rect(largeur - r.margeDuBanc - taille.x, bandeau.yMin - r.ecartSousLeBandeau - taille.y, taille.x, taille.y);
        }

        // Fabrique la toile une seule fois : le fond au bord droit sous le bandeau, le titre, les rangées, la ligne des
        // touches.
        void Fabriquer()
        {
            if (toile != null || !Allume || heros == null || heros.reglages == null) return;
            var r = reglages;
            toile = new GameObject("Toile du banc", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ORDRE_DE_LA_TOILE;

            var bandeau = BandeauDeLArene.Taille(heros.reglages);
            var taille = Taille(r);
            fond = new GameObject("Fond", typeof(Image)).GetComponent<Image>();
            fond.transform.SetParent(toile.transform, false);
            var rect = fond.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = HAUT_A_DROITE;
            rect.anchoredPosition = new Vector2(-r.margeDuBanc, -(heros.reglages.margeDuBandeau + bandeau.y + r.ecartSousLeBandeau));
            rect.sizeDelta = taille;
            fond.color = r.couleurDuFond;
            fond.raycastTarget = false;

            titre = PoserUnTexte("Titre", 0, 1);
            for (int k = 0; k < r.rangeesMontrees; k++) rangees.Add(PoserUnTexte("Rangée " + (k + 1), 1 + k, 1));
            aide = PoserUnTexte("Touches", 1 + r.rangeesMontrees, r.rangeesDeLAide);
            aide.horizontalOverflow = HorizontalWrapMode.Wrap;
            aide.text = LigneDesTouches();
        }

        // Un texte du panneau, de `hauteur` rangées, posé à la rangée `rang` depuis le haut, dans le rembourrage.
        Text PoserUnTexte(string nom, int rang, int hauteur)
        {
            var r = reglages;
            var texte = new GameObject(nom, typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(fond.transform, false);
            var rect = texte.rectTransform;
            // Ancré au haut du fond sur toute sa largeur : ses bords se posent par leurs écarts aux ancres, le rembourrage
            // sur les côtés, sa rangée de départ et sa hauteur depuis le haut.
            rect.anchorMin = new Vector2(0, 1);
            rect.anchorMax = Vector2.one;
            float haut = r.rembourrageDuBanc + rang * r.hauteurDUneRangee;
            rect.offsetMax = new Vector2(-r.rembourrageDuBanc, -haut);
            rect.offsetMin = new Vector2(r.rembourrageDuBanc, -(haut + hauteur * r.hauteurDUneRangee));
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = r.tailleDuTexte;
            texte.alignment = TextAnchor.UpperLeft;
            texte.horizontalOverflow = HorizontalWrapMode.Overflow;
            texte.verticalOverflow = VerticalWrapMode.Truncate;
            texte.color = r.couleurDuTexte;
            texte.raycastTarget = false;
            return texte;
        }

        // Pose le titre et les rangées montrées, et montre la toile si le panneau est ouvert.
        void Dessiner()
        {
            if (toile == null) return;
            toile.SetActive(Ouvert);
            if (!Ouvert || chiffres == null) return;
            var r = reglages;
            titre.text = string.Format(TITRE, Choisie + 1, chiffres.Nombre) + (Ecrit ? MOT_ECRIT : "");
            int debut = PremiereMontree();
            for (int k = 0; k < rangees.Count; k++)
            {
                int i = debut + k;
                var rangee = rangees[k];
                if (i >= chiffres.Nombre)
                {
                    rangee.text = "";
                    continue;
                }
                bool choisie = i == Choisie;
                rangee.text = (choisie ? MARQUE_DU_CHOIX : SANS_MARQUE) + Phrase(i);
                rangee.fontStyle = choisie ? FontStyle.Bold : FontStyle.Normal;
                rangee.color = chiffres.Change(i) ? r.couleurDuChiffreChange : choisie ? r.couleurDeLaLigneChoisie : r.couleurDuTexte;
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
