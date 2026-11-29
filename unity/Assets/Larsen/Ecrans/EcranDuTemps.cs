using System;
using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Les quatre lignes de la pause, de haut en bas.
    public enum LigneDeLEcran { Reprendre, Tolerance, RetardDuSon, Quitter }

    // La pause : reprendre, régler la tolérance du geste, mesurer le retard du son, quitter le jeu. Sur une toile posée
    // par-dessus toutes les autres et fabriquée par script, à la première demande.
    //   - Elle s'ouvre et se ferme par ses entrées (`EntreesDuTemps`). Ouverte, elle coupe les entrées du héros, qui
    //     s'arrête, et suspend le combat autour de lui (`SuspendreLeCombat`) : aucun ennemi ne marche ni ne frappe. Elle
    //     ne touche ni à la musique, ni à `Time.timeScale`, ni à l'anneau : le morceau continue et l'anneau bat. Elle
    //     s'ouvre sur « Reprendre ». Elle passe avant le héros à chaque image : la pression qui la ferme est lue alors
    //     que les entrées du héros sont encore coupées, et ne le fait ni dasher ni frapper.
    //   - Monter et descendre font le tour des quatre lignes. Changer de ligne abandonne le calibrage en cours et la
    //     confirmation de quitter.
    //   - La tolérance (la demi-fenêtre du jugement) change d'un cran par gauche ou droite sur sa ligne, par la molette
    //     ou par un clic sur ◄ ►, qui choisissent aussi sa ligne ; toujours dans les bornes des réglages, et chaque
    //     changement s'enregistre.
    //   - Valider sur « Reprendre » ferme la pause. Sur « Retard du son », la première validation lance le calibrage,
    //     sans tape ; chaque suivante est une tape, lue sur l'horloge audio du morceau à l'image de la pression. À la
    //     dernière tape demandée, le décalage mesuré par le cœur remplace celui du joueur et s'enregistre, sauf si les
    //     tapes sont trop dispersées : le calibrage est refusé, et la ligne dit de recommencer. Sans morceau qui joue,
    //     ou avant son premier échantillon, rien ne se lance. Sur « Quitter le jeu », la première validation demande de
    //     valider encore, la seconde appelle `Quitter`.
    //   - Un calibrage ou une confirmation interrompus (pause fermée ou rouverte, ligne changée) ne changent rien.
    //   - Un clic choisit la ligne sous le pointeur et la valide : sur « Retard du son », chaque clic est donc une tape.
    //     La position se teste sur les rectangles de la toile, sans EventSystem.
    //   - Le texte est posé sur un panneau opaque, centré, sur un voile qui couvre le reste de l'écran. La ligne des
    //     touches, en bas, se tire des liaisons des entrées. La toile suit la hauteur de l'écran : ses unités valent un
    //     pixel à la hauteur de référence, et le panneau garde la même taille, en unités, à toute taille d'écran.
    // Tous les chiffres et les couleurs viennent des réglages du temps de `horloge`.
    [DefaultExecutionOrder(-1)]
    public sealed class EcranDuTemps : MonoBehaviour
    {
        // Le milieu d'un rectangle, en part de sa taille : là où le panneau s'ancre et pivote.
        static readonly Vector2 MILIEU = new Rect(0, 0, 1, 1).center;

        // La toile de la pause passe au-dessus de toutes les autres : c'est le plus grand ordre qu'une toile accepte.
        public const int ORDRE_DE_LA_TOILE = short.MaxValue;

        const string TITRE = "Pause";
        const string CONFIRMER = "Valider encore pour quitter";
        const string MARQUE = "» ";
        const string GAUCHE = "◄";
        const string DROITE = "►";
        static readonly string[] NOMS = { "Reprendre", "Tolérance du geste", "Retard du son", "Quitter le jeu" };
        const string PHRASE_DE_LA_TOLERANCE =
            "Plus elle est large, plus le geste juste est facile à trouver ; plus elle est étroite, plus il demande de précision.";
        const string PHRASE_DU_RETARD =
            "À mesurer quand le geste juste semble tomber à côté du temps entendu, ou après avoir changé de casque, " +
            "d'enceintes ou d'écran : valider, puis taper {0} fois sur le temps entendu.";
        const string PHRASE_DES_TAPES = "Taper sur chaque temps entendu : {0} / {1}";
        const string PHRASE_DU_REFUS = "Tapes trop dispersées : valider pour recommencer.";

        public HorlogeDuMorceau horloge;
        public ControleDuHeros heros;

        // Ce que la seconde validation de « Quitter le jeu » déclenche ; par défaut, fermer le jeu. Un test y met la
        // sienne.
        public Action Quitter = QuitterLeJeu;

        readonly List<long> tapes = new List<long>();
        EntreesDuTemps entrees;
        GameObject toile;
        Image voile;
        Image panneau;
        Text titre;
        Text aide;
        readonly RectTransform[] lignes = new RectTransform[NOMS.Length];
        readonly Text[] noms = new Text[NOMS.Length];
        readonly Text[] phrases = new Text[NOMS.Length];
        RectTransform flecheGauche;
        RectTransform flecheDroite;
        string texte;

        public bool Ouvert { get; private set; }
        public LigneDeLEcran Ligne { get; private set; }
        public bool CalibrageEnCours { get; private set; }
        // Le dernier calibrage fini a été refusé, ses tapes trop dispersées ; il se recommence par une validation.
        public bool CalibrageRefuse { get; private set; }
        // « Quitter le jeu » a été validé une fois : la prochaine validation sur cette ligne quitte.
        public bool ConfirmationDeQuitter { get; private set; }
        public int TapesFaites => tapes.Count;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Voile => voile;
        public Image Panneau => panneau;
        public Text Titre => titre;
        public Text Aide => aide;
        public RectTransform FlecheGauche => flecheGauche;
        public RectTransform FlecheDroite => flecheDroite;
        // Le rectangle de la ligne, celui où un clic la choisit et la valide ; nul avant la construction.
        public RectTransform RectDeLaLigne(LigneDeLEcran ligne) => lignes[(int)ligne];
        public Text NomDeLaLigne(LigneDeLEcran ligne) => noms[(int)ligne];
        // La phrase sous la ligne ; nulle pour une ligne qui n'en a pas.
        public Text PhraseDeLaLigne(LigneDeLEcran ligne) => phrases[(int)ligne];

        // Tous les textes de la pause, de haut en bas, recalculés à chaque changement.
        public string Texte
        {
            get
            {
                if (texte == null) Actualiser();
                return texte;
            }
        }

        public EntreesDuTemps Entrees => entrees ?? (entrees = new EntreesDuTemps());

        float SeuilDuStick => horloge != null && horloge.reglages != null ? horloge.reglages.seuilDuStick : 0;

        void OnEnable() => Entrees.Activer();

        void OnDisable()
        {
            entrees?.Couper();
            Fermer();
        }

        void OnDestroy()
        {
            Fermer();
            entrees?.Dispose();
            entrees = null;
            Detruire(toile);
            toile = null;
        }

        void Update() => Traiter(Entrees.Lire(SeuilDuStick));

        // Ce que le joueur a fait à cette image. Ouvrir bascule la pause et ne fait rien d'autre à cette image ; pause
        // fermée, le reste est ignoré.
        public void Traiter(EntreesDuTemps.Image image)
        {
            if (image.ouvrir)
            {
                Basculer();
                return;
            }
            if (!Ouvert) return;
            if (image.reprendre)
            {
                Fermer();
                return;
            }
            if (image.monter) Monter();
            if (image.descendre) Descendre();
            if (image.gauche) Gauche();
            if (image.droite) Droite();
            if (image.molette != 0) ChangerLaTolerance(image.molette);
            if (image.valider) Valider();
            if (image.clic) Cliquer(image.pointeur);
        }

        public void Ouvrir()
        {
            Construire();
            Annuler();
            CalibrageRefuse = false;
            Ligne = LigneDeLEcran.Reprendre;
            Ouvert = true;
            if (heros != null)
            {
                heros.CouperLesEntrees(true);
                heros.SuspendreLeCombat(true);
            }
            if (toile != null) toile.SetActive(true);
            Actualiser();
        }

        public void Fermer()
        {
            if (!Ouvert) return;
            Ouvert = false;
            Annuler();
            if (heros != null)
            {
                heros.CouperLesEntrees(false);
                heros.SuspendreLeCombat(false);
            }
            if (toile != null) toile.SetActive(false);
            Actualiser();
        }

        public void Basculer()
        {
            if (Ouvert) Fermer();
            else Ouvrir();
        }

        // Monter et descendre font le tour : au-dessus de la première ligne vient la dernière.
        public void Monter() => Choisir((LigneDeLEcran)(((int)Ligne + NOMS.Length - 1) % NOMS.Length));

        public void Descendre() => Choisir((LigneDeLEcran)(((int)Ligne + 1) % NOMS.Length));

        // Choisit `ligne`. Une autre ligne que celle choisie abandonne le calibrage en cours et la confirmation.
        public void Choisir(LigneDeLEcran ligne)
        {
            if (ligne == Ligne) return;
            Annuler();
            Ligne = ligne;
            Actualiser();
        }

        public void Gauche()
        {
            if (Ligne == LigneDeLEcran.Tolerance) ElargirLaFenetre(-1);
        }

        public void Droite()
        {
            if (Ligne == LigneDeLEcran.Tolerance) ElargirLaFenetre(1);
        }

        // La molette et les flèches ◄ ► : elles choisissent la tolérance, puis la changent de `crans` crans.
        public void ChangerLaTolerance(int crans)
        {
            Choisir(LigneDeLEcran.Tolerance);
            ElargirLaFenetre(crans);
        }

        void ElargirLaFenetre(int crans)
        {
            var preferences = Preferences();
            if (preferences == null || crans == 0) return;
            preferences.ElargirLaFenetre(crans);
            Enregistrer(preferences);
            Actualiser();
        }

        // Ce que la validation fait sur la ligne choisie.
        public void Valider()
        {
            switch (Ligne)
            {
                case LigneDeLEcran.Reprendre:
                    Fermer();
                    break;
                case LigneDeLEcran.RetardDuSon:
                    Calibrer();
                    break;
                case LigneDeLEcran.Quitter:
                    if (!ConfirmationDeQuitter)
                    {
                        ConfirmationDeQuitter = true;
                        Actualiser();
                        break;
                    }
                    ConfirmationDeQuitter = false;
                    Actualiser();
                    Quitter?.Invoke();
                    break;
            }
        }

        // Un clic à `point`, en pixels d'écran : sur ◄ ou ►, la tolérance change d'un cran ; sur une ligne, elle est
        // choisie et validée. Ailleurs, rien.
        public void Cliquer(Vector2 point)
        {
            if (!Ouvert || toile == null) return;
            var camera = CameraDeLaToile();
            if (Contient(flecheGauche, point, camera))
            {
                ChangerLaTolerance(-1);
                return;
            }
            if (Contient(flecheDroite, point, camera))
            {
                ChangerLaTolerance(1);
                return;
            }
            for (int i = 0; i < lignes.Length; i++)
            {
                if (!Contient(lignes[i], point, camera)) continue;
                Choisir((LigneDeLEcran)i);
                Valider();
                return;
            }
        }

        static bool Contient(RectTransform rect, Vector2 point, Camera camera) =>
            rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, point, camera);

        // La toile posée par-dessus l'écran n'a pas de caméra ; confiée à une caméra (la capture), elle a la sienne.
        Camera CameraDeLaToile()
        {
            var canvas = Toile;
            return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        }

        // Sur le retard du son : la première validation lance, les suivantes tapent, la dernière demandée mesure.
        void Calibrer()
        {
            var preferences = Preferences();
            if (preferences == null || horloge == null || !horloge.Commence) return;
            int demandees = horloge.reglages.tapesDuCalibrage;
            if (demandees <= 0)
            {
                Debug.LogError("PAUSE : le calibrage demande au moins une tape dans les réglages de " + horloge.name);
                return;
            }

            if (!CalibrageEnCours)
            {
                CalibrageEnCours = true;
                CalibrageRefuse = false;
                tapes.Clear();
                Actualiser();
                return;
            }

            tapes.Add(horloge.EchantillonsJoues);
            if (tapes.Count >= demandees)
            {
                // Des tapes trop dispersées (au hasard, ou un retard proche d'un demi-temps) ne mesurent rien : le
                // décalage reste tel quel, et la ligne demande de recommencer.
                CalibrageRefuse = Calibrage.Dispersion(horloge.Horloge, tapes) > horloge.reglages.dispersionMaxDuCalibrage;
                if (!CalibrageRefuse)
                {
                    preferences.ReglerLeDecalage((float)Calibrage.Mesurer(horloge.Horloge, tapes, demandees));
                    Enregistrer(preferences);
                }
                Annuler();
            }
            Actualiser();
        }

        // Abandonne le calibrage en cours et la confirmation de quitter, sans rien changer aux préférences.
        void Annuler()
        {
            CalibrageEnCours = false;
            tapes.Clear();
            ConfirmationDeQuitter = false;
        }

        PreferencesDuTemps Preferences() => horloge != null ? horloge.Preferences : null;

        // Un disque qui refuse l'écriture ne coupe pas le réglage : il vaut pour la session.
        static void Enregistrer(PreferencesDuTemps preferences)
        {
            try
            {
                preferences.Enregistrer();
            }
            catch (Exception e)
            {
                Debug.LogWarning("PAUSE : les préférences ne s'enregistrent pas : " + e.Message);
            }
        }

        static void QuitterLeJeu() => Application.Quit();

        // Fabrique la toile une seule fois, éteinte tant que la pause est fermée. Aucun EventSystem : la pause lit ses
        // propres entrées. Le voile couvre l'écran ; le panneau, centré, prend la largeur des réglages et la hauteur de
        // son texte : le titre, les quatre lignes (un nom, et une phrase pour les lignes de réglage), la ligne des
        // touches.
        public void Construire()
        {
            if (toile != null) return;
            if (horloge == null || horloge.reglages == null)
            {
                Debug.LogError("PAUSE : aucun réglage du temps sur " + name);
                return;
            }
            var r = horloge.reglages;

            toile = new GameObject("Toile de la pause", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = ORDRE_DE_LA_TOILE;
            var echelle = toile.GetComponent<CanvasScaler>();
            echelle.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            echelle.referenceResolution = new Vector2(r.largeurDeReference, r.hauteurDeReference);
            echelle.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            echelle.matchWidthOrHeight = 1;

            voile = Poser<Image>("Voile", toile.transform);
            voile.color = r.couleurDuFondDeLEcran;
            var plein = voile.rectTransform;
            plein.anchorMin = Vector2.zero;
            plein.anchorMax = Vector2.one;
            plein.offsetMin = plein.offsetMax = Vector2.zero;

            panneau = Poser<Image>("Panneau", toile.transform);
            panneau.color = r.couleurDuPanneau;
            var cadre = panneau.rectTransform;
            cadre.anchorMin = cadre.anchorMax = cadre.pivot = MILIEU;
            cadre.sizeDelta = new Vector2(r.largeurDuPanneau, 0);
            int marge = Mathf.RoundToInt(r.margeDuPanneau);
            Empiler(panneau.gameObject, r.ecartEntreLesLignes, new RectOffset(marge, marge, marge, marge));
            var ajuste = panneau.gameObject.AddComponent<ContentSizeFitter>();
            ajuste.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            titre = Ecrire("Titre", panneau.transform, r.tailleDuTitre, r.couleurDuTexte);
            titre.fontStyle = FontStyle.Bold;
            for (int i = 0; i < NOMS.Length; i++)
            {
                var ligne = (LigneDeLEcran)i;
                var bloc = new GameObject("Ligne " + NOMS[i], typeof(RectTransform));
                bloc.transform.SetParent(panneau.transform, false);
                Empiler(bloc, 0, new RectOffset());
                lignes[i] = (RectTransform)bloc.transform;
                noms[i] = Ecrire("Nom", bloc.transform, r.tailleDuTexteDeLEcran, r.couleurDuTexte);
                if (ligne == LigneDeLEcran.Tolerance || ligne == LigneDeLEcran.RetardDuSon)
                    phrases[i] = Ecrire("Phrase", bloc.transform, r.tailleDesPhrases, r.couleurDesPhrases);
            }
            var tolerance = noms[(int)LigneDeLEcran.Tolerance].rectTransform;
            flecheGauche = Fleche("Flèche gauche", tolerance, GAUCHE, 0, r);
            flecheDroite = Fleche("Flèche droite", tolerance, DROITE, 1, r);
            aide = Ecrire("Touches", panneau.transform, r.tailleDeLAide, r.couleurDesPhrases);

            toile.SetActive(Ouvert);
            Actualiser();
        }

        static T Poser<T>(string nom, Transform parent) where T : Component
        {
            var objet = new GameObject(nom, typeof(RectTransform), typeof(T));
            objet.transform.SetParent(parent, false);
            return objet.GetComponent<T>();
        }

        // Ses enfants s'empilent de haut en bas, à la largeur de l'objet et chacun à la hauteur de son texte.
        static void Empiler(GameObject objet, float ecart, RectOffset marges)
        {
            var pile = objet.AddComponent<VerticalLayoutGroup>();
            pile.padding = marges;
            pile.spacing = ecart;
            pile.childAlignment = TextAnchor.UpperCenter;
            pile.childControlWidth = true;
            pile.childControlHeight = true;
            pile.childForceExpandWidth = true;
            pile.childForceExpandHeight = false;
        }

        // Un texte centré, qui revient à la ligne dans sa largeur et déborde en hauteur plutôt que de se couper : un
        // texte trop long se voit.
        static Text Ecrire(string nom, Transform parent, int taille, Color couleur)
        {
            var texte = Poser<Text>(nom, parent);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = taille;
            texte.color = couleur;
            texte.alignment = TextAnchor.MiddleCenter;
            texte.supportRichText = true;
            texte.horizontalOverflow = HorizontalWrapMode.Wrap;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.raycastTarget = false;
            return texte;
        }

        // Une flèche ◄ ou ►, posée au bord gauche (`cote` 0) ou droit (1) du nom de la tolérance, sur toute sa hauteur.
        static RectTransform Fleche(string nom, RectTransform ligne, string signe, float cote, ReglagesDuTemps r)
        {
            var fleche = Ecrire(nom, ligne, r.tailleDuTexteDeLEcran, r.couleurDuChoix);
            fleche.text = signe;
            var rect = fleche.rectTransform;
            rect.anchorMin = new Vector2(cote, 0);
            rect.anchorMax = new Vector2(cote, 1);
            rect.pivot = new Vector2(cote, MILIEU.y);
            rect.sizeDelta = new Vector2(r.largeurDesFleches, 0);
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        // Recalcule les textes de la pause, les pose dans la toile et la remet en page : un clic de la même image
        // trouve déjà les lignes à leur place.
        public void Actualiser()
        {
            var preferences = Preferences();
            if (preferences == null || horloge.reglages == null)
            {
                texte = TITRE + "\nLes réglages du temps manquent";
                return;
            }
            var r = horloge.reglages;
            var morceaux = new List<string> { TITRE };
            if (titre != null) titre.text = TITRE;
            for (int i = 0; i < NOMS.Length; i++)
            {
                var ligne = (LigneDeLEcran)i;
                bool choisie = Ligne == ligne;
                string nom = (choisie ? MARQUE : "") + Nom(ligne, preferences, r);
                string phrase = Phrase(ligne, r);
                morceaux.Add(nom);
                if (phrase != null) morceaux.Add(phrase);
                if (noms[i] != null)
                {
                    noms[i].text = nom;
                    noms[i].color = choisie ? r.couleurDuChoix : r.couleurDuTexte;
                    noms[i].fontStyle = choisie ? FontStyle.Bold : FontStyle.Normal;
                }
                if (phrases[i] != null) phrases[i].text = phrase ?? "";
            }
            string touches = LigneDesTouches();
            morceaux.Add(touches);
            if (aide != null) aide.text = touches;
            texte = string.Join("\n", morceaux);

            if (panneau != null && panneau.gameObject.activeInHierarchy)
                LayoutRebuilder.ForceRebuildLayoutImmediate(panneau.rectTransform);
        }

        // Le nom de la ligne, et ses millisecondes en petit derrière lui.
        string Nom(LigneDeLEcran ligne, PreferencesDuTemps preferences, ReglagesDuTemps r)
        {
            switch (ligne)
            {
                case LigneDeLEcran.Tolerance:
                    return NOMS[(int)ligne] + Petit(string.Format("±{0:0} ms", preferences.DemiFenetreMs), r);
                case LigneDeLEcran.RetardDuSon:
                    return NOMS[(int)ligne] + Petit(string.Format("{0:+0;-0;0} ms", preferences.DecalageMs), r);
                case LigneDeLEcran.Quitter:
                    return ConfirmationDeQuitter ? CONFIRMER : NOMS[(int)ligne];
                default:
                    return NOMS[(int)ligne];
            }
        }

        static string Petit(string texte, ReglagesDuTemps r) => string.Format("  <size={0}>{1}</size>", r.tailleDesMillisecondes, texte);

        // La phrase en mots de joueur sous une ligne de réglage : ce qu'elle change, puis, pendant et après un
        // calibrage, où il en est. Nulle pour les autres lignes.
        string Phrase(LigneDeLEcran ligne, ReglagesDuTemps r)
        {
            switch (ligne)
            {
                case LigneDeLEcran.Tolerance:
                    return PHRASE_DE_LA_TOLERANCE;
                case LigneDeLEcran.RetardDuSon:
                    if (CalibrageEnCours) return string.Format(PHRASE_DES_TAPES, TapesFaites, r.tapesDuCalibrage);
                    if (CalibrageRefuse) return PHRASE_DU_REFUS;
                    return string.Format(PHRASE_DU_RETARD, r.tapesDuCalibrage);
                default:
                    return null;
            }
        }

        // Ce que chaque geste de la pause demande, tiré des liaisons réelles des entrées : choisir, changer, valider,
        // reprendre, une ligne chacun.
        public string LigneDesTouches()
        {
            var e = Entrees;
            return string.Join("\n",
                "Choisir : " + EntreesDuTemps.Decrire(e.Monter, e.Descendre, e.Stick),
                "Changer : " + EntreesDuTemps.Decrire(e.Gauche, e.Droite, e.Molette) + ", " + EntreesDuTemps.Decrire(e.Clic) + " sur " + GAUCHE + " " + DROITE,
                "Valider : " + EntreesDuTemps.Decrire(e.Valider, e.Clic),
                "Reprendre : " + EntreesDuTemps.Decrire(e.Ouvrir, e.Reprendre));
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
