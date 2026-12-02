using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // La bourse du héros : le cuivre qu'il porte, écrit « 40 cuivre » à droite des cases de l'équipement et à leur hauteur,
    // sur une toile posée par-dessus le jeu, fabriquée par script au premier `Actualiser` et jamais posée dans la scène.
    //   - Le compteur est toujours là, comme les cases : « 0 cuivre » avant la run et après la mort. Il lit le cuivre de la
    //     run à chaque image : il monte d'un coup à l'image où la salle est nettoyée, et se vide quand le héros tombe.
    //   - À chaque gain de la bourse, une note de synthèse sonne tout de suite, comme celle du butin : fabriquée une fois à
    //     la fréquence de la sortie audio, jouée sans attendre le temps. Hors du jeu lancé, ou sans morceau, elle se
    //     compte sans s'entendre (`NotesJouees`).
    //   - Le compteur commence à `ecartALaDroiteDesCases` de la droite de la dernière case, du même haut qu'elles, sur
    //     `largeurDuCompteur` de large. Son rectangle se calcule des réglages (`Rectangle`), jamais du texte mesuré :
    //     l'écran du bord et les contrôles de place le lisent.
    //   - La toile ne reçoit aucune entrée : aucun EventSystem, aucune image ne reçoit de rayon. Elle passe sous la pause
    //     et l'écran de mort, comme celle des cases.
    // Les chiffres et la couleur viennent des réglages de la run ; la place, des cases et de leurs réglages (le butin, le
    // combo, donc le héros et les couches) ; la note, de la fréquence de la sortie du morceau.
    public sealed class BourseDuHeros : MonoBehaviour
    {
        const string PHRASE_DE_LA_BOURSE = "{0} cuivre";

        public ReglagesDeLaRun reglages;
        public ControleDeLaRun run;
        [Tooltip("les cases de l'équipement : le compteur se place à leur droite, avec leurs réglages")]
        public EmplacementsDuHeros cases;
        [Tooltip("le morceau : sa fréquence est celle de la note")]
        public HorlogeDuMorceau horloge;

        GameObject toile;
        Text texte;
        // Le cuivre que le texte dit ; nul tant que rien n'est écrit.
        int? ecrit;
        ControleDeLaRun runBranchee;
        AudioClip note;
        AudioSource voix;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        // Le texte du compteur ; nul avant la fabrication.
        public Text Texte => texte;
        // Ce que le compteur montre ; vide avant la fabrication.
        public string Ecrit => texte != null ? texte.text : "";
        // Les notes jouées depuis le début : une par gain de la bourse.
        public int NotesJouees { get; private set; }

        bool Pret => reglages != null && run != null && cases != null && cases.reglages != null && cases.combo != null
            && cases.combo.reglages != null && cases.combo.heros != null && cases.combo.heros.reglages != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("BOURSE : il manque les réglages de la run, la run, les cases ou leurs réglages, pour " + name);
            enabled = false;
        }

        void OnEnable() => Brancher();

        void OnDisable() => Debrancher();

        void Update() => Actualiser();

        void OnDestroy()
        {
            Debrancher();
            Detruire(toile);
            toile = null;
            texte = null;
            if (note != null) Detruire(note);
            note = null;
        }

        // S'abonne aux gains de la bourse, une seule fois même si on l'appelle deux fois.
        public void Brancher()
        {
            Debrancher();
            if (run == null) return;
            runBranchee = run;
            runBranchee.LaBourseAGagne += Sonner;
        }

        void Debrancher()
        {
            if (runBranchee == null) return;
            runBranchee.LaBourseAGagne -= Sonner;
            runBranchee = null;
        }

        // Le rectangle du compteur, en pixels d'écran depuis le coin bas gauche, sur un écran de `hauteur` pixels de haut :
        // à `ecartALaDroiteDesCases` à droite du rectangle des cases, à leur hauteur, de `largeurDuCompteur` de large. Vide
        // sans réglages ou sans emplacement.
        public static Rect Rectangle(ReglagesDeLaRun run, ReglagesDuButin butin, ReglagesDuHeros heros, ReglagesDesCouches couches, int emplacements, float hauteur)
        {
            if (run == null || butin == null || heros == null || couches == null || emplacements <= 0) return Rect.zero;
            var rangee = EmplacementsDuHeros.Rectangle(butin, heros, couches, emplacements, hauteur);
            return new Rect(rangee.xMax + run.ecartALaDroiteDesCases, rangee.yMin, run.largeurDuCompteur, rangee.height);
        }

        // Fabrique la toile une seule fois : le texte du compteur, ancré au coin haut gauche. À une hauteur d'écran nulle,
        // le haut d'un rectangle est déjà son décalage sous le haut de l'écran : la position ne dépend pas de la hauteur
        // de la fenêtre. Sans emplacement lu, rien n'est fabriqué et la prochaine image réessaie.
        public void Fabriquer()
        {
            if (toile != null || !Pret || cases.Nombre <= 0) return;

            toile = new GameObject("Toile de la bourse", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            toile.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;

            var place = Rectangle(reglages, cases.reglages, cases.combo.heros.reglages, cases.combo.reglages, cases.Nombre, 0);
            texte = new GameObject("Compteur de la bourse", typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(toile.transform, false);
            var rect = texte.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.sizeDelta = place.size;
            rect.anchoredPosition = new Vector2(place.x, place.yMax);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = reglages.tailleDuTexteDuCompteur;
            texte.alignment = TextAnchor.MiddleLeft;
            texte.horizontalOverflow = HorizontalWrapMode.Overflow;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.color = reglages.couleurDuCompteur;
            texte.raycastTarget = false;
            Ecrire();
        }

        // Une image : le compteur dit le cuivre de la run.
        public void Actualiser()
        {
            if (!Pret) return;
            Fabriquer();
            Ecrire();
        }

        // Écrit le cuivre de la run, s'il n'est pas déjà celui que le texte dit.
        void Ecrire()
        {
            if (texte == null) return;
            int cuivre = run.Cuivre;
            if (ecrit == cuivre) return;
            texte.text = string.Format(PHRASE_DE_LA_BOURSE, cuivre);
            ecrit = cuivre;
        }

        // La bourse vient de gagner du cuivre : la note sonne tout de suite. Hors du jeu lancé, sans morceau qui joue ou
        // sans réglage de note, elle se compte sans s'entendre.
        void Sonner(int gain)
        {
            NotesJouees++;
            if (!Application.isPlaying || reglages == null || horloge == null || horloge.Horloge == null) return;
            if (!(reglages.dureeDeLaNote > 0) || !(reglages.frequenceDeLaNote > 0)) return;
            if (note == null)
            {
                int sortie = horloge.Horloge.Frequence;
                var donnees = SonDeReussite.Fabriquer(new RecetteDuSonDeReussite
                {
                    Frequence = reglages.frequenceDeLaNote,
                    RapportDuPartiel = reglages.rapportDuPartielDeLaNote,
                    Duree = reglages.dureeDeLaNote,
                    Volume = reglages.volumeDeLaNote,
                }, sortie);
                note = AudioClip.Create("Note de la bourse", donnees.Length, 1, sortie, false);
                note.SetData(donnees, 0);
            }
            if (voix == null)
            {
                voix = GetComponent<AudioSource>();
                if (voix == null) voix = gameObject.AddComponent<AudioSource>();
                voix.playOnAwake = false;
            }
            voix.PlayOneShot(note);
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
