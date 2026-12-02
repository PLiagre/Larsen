using System;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // L'écran de fin de run : sobre, il dit les salles jouées, la durée de la run, le meilleur combo, et porte un seul
    // bouton, déjà choisi : repartir. Sur une toile fabriquée par script à la première fin de run, sous celle de la pause et
    // au-dessus du reste, avec le voile, le panneau au milieu et les couleurs de l'écran de mort.
    //   - Il s'ouvre à l'image où la run est finie (la dernière porte est franchie), et se ferme quand la run est close.
    //   - Les trois valeurs sont lues à l'ouverture : le nombre de salles du récit de la run, sa durée sur l'horloge audio
    //     (pauses retirées, en secondes entières arrondies vers le bas), et le meilleur combo, que la porte ne remet pas à
    //     zéro.
    //   - Une run qui s'est finie sur un boss (le récit nomme son boss, lu à l'ouverture : `BossVaincuDansLaRun`) ajoute
    //     une ligne « Boss vaincu » entre celle des salles et celle de la durée ; elle est cachée dans une run sans boss
    //     et en mode boss, où le titre le dit déjà. Le panneau se dimensionne d'après les lignes montrées.
    //   - Il s'ouvre aussi à l'image où le boss relié est tombé, en mode boss (`AuBoss`, lu à l'ouverture) : le titre est
    //     « Boss vaincu », la ligne des salles est cachée, la durée est celle du combat du boss, lue sur l'horloge audio par
    //     le boss (en secondes entières arrondies vers le bas), le meilleur combo comme pour la run, et le même bouton, au
    //     même délai, avec le même geste. Il se ferme quand le boss n'est plus tombé.
    //   - Un seul geste repart : valider (le bouton sud ; Espace, Entrée) ou un clic. Il n'est lu qu'une fois passé
    //     `delaiAvantLaRelance` : la pression qui a franchi la dernière porte ne relance pas la run avant que le joueur ait
    //     lu l'écran. Le bouton est éteint pendant ce délai, et s'allume quand le geste est lu. La relance clôt la run et
    //     ramène la première salle en attente, les cases et la bourse vides, le héros relevé à sa place, le combo à zéro.
    //   - Tant qu'il est ouvert, il suspend le combat du héros et le rend en se fermant, s'il l'avait pris. Il coupe aussi
    //     les actions du héros : le héros n'est pas tombé, et c'est lui qui lit la pression en premier, à l'image du geste.
    //     Sans cela, le geste qui repart ferait dasher ou frapper le héros. Les actions reviennent quand l'écran se ferme,
    //     et un bouton resté tenu ne refait pas de geste.
    //   - La pause ouverte par-dessus lui prend la main : il ne lit rien, et attend ensuite que ses boutons soient
    //     relâchés, pour que la pression qui ferme la pause ne relance pas la run.
    //   - Le bandeau et le panneau des commandes se taisent sous lui, et les mots des portes aussi.
    // Le délai vient des réglages du héros ; les tailles et les couleurs sont celles de la pause, dans les réglages du
    // temps de `horloge`. Ce que le joueur lit des touches se tire des liaisons des entrées.
    [DefaultExecutionOrder(1)]
    public sealed class EcranDeFin : MonoBehaviour
    {
        // Le milieu d'un rectangle, en part de sa taille : là où le panneau s'ancre et pivote.
        static readonly Vector2 MILIEU = new Rect(0, 0, 1, 1).center;

        public const string TITRE = "Run finie";
        public const string TITRE_DU_BOSS = "Boss vaincu";
        public const string PHRASE_DES_SALLES = "Salles jouées : {0}";
        public const string PHRASE_DE_LA_DUREE = "Durée : {0} min {1:00} s";
        public const string PHRASE_DU_COMBO = "Meilleur combo : {0}";
        public const string BOUTON = "» Repartir";
        public const string PHRASE_DES_TOUCHES = "{0} : repartir";

        public HorlogeDuMorceau horloge;
        public ControleDuHeros heros;
        public ComboDuHeros combo;
        public Relance relance;
        [Tooltip("la run du héros : l'écran s'ouvre quand elle est finie")]
        public ControleDeLaRun run;
        [Tooltip("le boss : l'écran s'ouvre aussi à sa chute, en « Boss vaincu »")]
        public ControleDuBoss boss;

        EntreesDuTemps entrees;
        GameObject toile;
        Image voile, panneau;
        Text titre, salles, ligneDuBoss, duree, meilleur, bouton, aide;
        bool attendreLeRelachement;
        // L'écran a suspendu le combat du héros, et le rendra ; il a coupé ses actions, et les rendra.
        bool combatPris, actionsCoupees;

        public bool Ouvert { get; private set; }
        // Les relances validées depuis le début ; le Studio la suit pour faire sonner l'interface.
        public int Validations { get; private set; }
        // L'écran s'est ouvert à la chute du boss, non à la fin de la run ; lu à l'ouverture.
        public bool AuBoss { get; private set; }
        // Les secondes passées depuis l'ouverture.
        public float Ecoule { get; private set; }
        // Les salles du récit de la run, lues à l'ouverture ; 0 en mode boss.
        public int SallesJouees { get; private set; }
        // La run qui finit a un boss dans son récit (mode run seulement), lu à l'ouverture : la ligne « Boss vaincu » se montre.
        public bool BossVaincuDansLaRun { get; private set; }
        // La durée de la run, ou du combat du boss en mode boss, en secondes entières arrondies vers le bas, lue à l'ouverture.
        public int SecondesJouees { get; private set; }
        // Le meilleur combo de la run, lu à l'ouverture.
        public int MeilleurCombo { get; private set; }
        // Vrai quand un geste relancerait la run à cette image.
        public bool RelancePossible => Ouvert && !attendreLeRelachement && heros != null && !heros.EntreesCoupees && Ecoule >= Delai;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Voile => voile;
        public Image Panneau => panneau;
        public Text Titre => titre;
        public Text Salles => salles;
        public Text LigneDuBoss => ligneDuBoss;
        public Text Duree => duree;
        public Text Meilleur => meilleur;
        public Text Bouton => bouton;
        public Text Aide => aide;
        public EntreesDuTemps Entrees => entrees ?? (entrees = new EntreesDuTemps());
        // Le seul geste de l'écran, pour le contrôle de la manette : relancer, par les actions que `JouerUneImage` lit.
        public GesteDuJoueur[] Gestes => new[] { new GesteDuJoueur("relancer", Entrees.Valider, Entrees.Clic) };

        float Delai => heros != null && heros.reglages != null ? Mathf.Max(0, heros.reglages.delaiAvantLaRelance) : 0;

        void OnEnable() => Entrees.Activer();

        void OnDisable() => entrees?.Couper();

        void OnDestroy()
        {
            entrees?.Dispose();
            entrees = null;
            Detruire(toile);
            toile = null;
        }

        void Update() => JouerUneImage(Time.unscaledDeltaTime);

        // Une image de l'écran : ce que ses entrées lisent à cette image, puis `dt` secondes passent.
        public void JouerUneImage(float dt)
        {
            var e = Entrees;
            var image = e.Lire(0);
            Avancer(dt, image.valider || image.clic, e.Valider.IsPressed() || e.Clic.IsPressed());
        }

        // Fait passer `dt` secondes. `valide` : le joueur vient de presser un des boutons qui repartent ; `tenu` : l'un
        // d'eux est enfoncé.
        public void Avancer(float dt, bool valide, bool tenu)
        {
            if (heros == null) return;
            if (!Tient())
            {
                Fermer();
                return;
            }
            if (!Ouvert) Ouvrir();
            else Ecoule += Mathf.Max(0, dt);
            GarderLaMain();

            if (heros.EntreesCoupees)
            {
                attendreLeRelachement = true;
                Actualiser();
                return;
            }
            if (attendreLeRelachement && !tenu) attendreLeRelachement = false;
            bool repartir = valide && RelancePossible;
            Actualiser();
            if (repartir) Relancer();
        }

        bool RunFinie => run != null && run.Finie;

        bool BossVaincu => boss != null && boss.Vaincu;

        // L'écran doit être ouvert : la run est finie, ou le boss est tombé. Ouvert, il reste dans son mode : il se ferme
        // quand la run n'est plus finie (mode run) ou que le boss n'est plus tombé (mode boss).
        bool Tient() => Ouvert ? (AuBoss ? BossVaincu : RunFinie) : RunFinie || BossVaincu;

        void Ouvrir()
        {
            Construire();
            Ouvert = true;
            Ecoule = 0;
            attendreLeRelachement = false;
            AuBoss = !RunFinie;
            SallesJouees = AuBoss ? 0 : run.Run.Recit.Salles.Count;
            BossVaincuDansLaRun = !AuBoss && run.Run.Recit.Boss != null;
            SecondesJouees = AuBoss ? (int)Math.Floor(boss.DureeDuCombat) : (int)TimeSpan.FromSeconds(Math.Floor(run.Duree)).TotalSeconds;
            MeilleurCombo = combo != null ? combo.Meilleur : 0;
            combatPris = !heros.CombatSuspendu;
            if (toile != null) toile.SetActive(true);
        }

        // Le combat reste suspendu et les actions du héros restent coupées, même si la pause qui se referme les a rendus.
        void GarderLaMain()
        {
            if (combatPris) heros.SuspendreLeCombat(true);
            if (heros.EntreesCoupees) return;
            heros.Entrees.Couper();
            actionsCoupees = true;
        }

        void Fermer()
        {
            if (!Ouvert) return;
            Ouvert = false;
            Ecoule = 0;
            attendreLeRelachement = false;
            if (combatPris) heros.SuspendreLeCombat(false);
            combatPris = false;
            if (actionsCoupees && !heros.EntreesCoupees && heros.isActiveAndEnabled) heros.Entrees.Activer();
            actionsCoupees = false;
            if (toile != null) toile.SetActive(false);
        }

        // Relance la run, tout de suite : le héros relevé, la première salle en attente, l'écran se ferme.
        public void Relancer()
        {
            if (relance == null)
            {
                Debug.LogError("ÉCRAN DE FIN : aucune relance reliée à " + name);
                return;
            }
            Validations++;
            relance.Relancer();
            if (!Tient()) Fermer();
        }

        public void Construire()
        {
            if (toile != null) return;
            if (horloge == null || horloge.reglages == null)
            {
                Debug.LogError("ÉCRAN DE FIN : aucun réglage du temps sur " + name);
                return;
            }
            var r = horloge.reglages;

            toile = new GameObject("Toile de l'écran de fin", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = EcranDuTemps.ORDRE_DE_LA_TOILE - 1;
            var echelle = toile.GetComponent<CanvasScaler>();
            echelle.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            echelle.referenceResolution = new Vector2(r.largeurDeReference, r.hauteurDeReference);
            echelle.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            echelle.matchWidthOrHeight = 1;

            voile = Poser<Image>("Voile", toile.transform);
            voile.color = r.couleurDuFondDeLEcran;
            voile.raycastTarget = false;
            var plein = voile.rectTransform;
            plein.anchorMin = Vector2.zero;
            plein.anchorMax = Vector2.one;
            plein.offsetMin = plein.offsetMax = Vector2.zero;

            panneau = Poser<Image>("Panneau", toile.transform);
            panneau.color = r.couleurDuPanneau;
            panneau.raycastTarget = false;
            var cadre = panneau.rectTransform;
            cadre.anchorMin = cadre.anchorMax = cadre.pivot = MILIEU;
            cadre.sizeDelta = new Vector2(r.largeurDuPanneau, 0);
            int marge = Mathf.RoundToInt(r.margeDuPanneau);
            var pile = panneau.gameObject.AddComponent<VerticalLayoutGroup>();
            pile.padding = new RectOffset(marge, marge, marge, marge);
            pile.spacing = r.ecartEntreLesLignes;
            pile.childAlignment = TextAnchor.UpperCenter;
            pile.childControlWidth = true;
            pile.childControlHeight = true;
            pile.childForceExpandWidth = true;
            pile.childForceExpandHeight = false;
            var ajuste = panneau.gameObject.AddComponent<ContentSizeFitter>();
            ajuste.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            titre = Ecrire("Titre", r.tailleDuTitre, r.couleurDuTexte);
            titre.fontStyle = FontStyle.Bold;
            salles = Ecrire("Salles jouées", r.tailleDuTexteDeLEcran, r.couleurDuTexte);
            ligneDuBoss = Ecrire("Boss vaincu", r.tailleDuTexteDeLEcran, r.couleurDuTexte);
            duree = Ecrire("Durée", r.tailleDuTexteDeLEcran, r.couleurDuTexte);
            meilleur = Ecrire("Meilleur combo", r.tailleDuTexteDeLEcran, r.couleurDuTexte);
            bouton = Ecrire("Repartir", r.tailleDuTexteDeLEcran, r.couleurDuChoix);
            bouton.fontStyle = FontStyle.Bold;
            aide = Ecrire("Touches", r.tailleDeLAide, r.couleurDesPhrases);

            toile.SetActive(Ouvert);
        }

        // Écrit ce que l'écran dit, et allume le bouton quand un geste repartirait.
        public void Actualiser()
        {
            if (toile == null || horloge == null || horloge.reglages == null) return;
            var r = horloge.reglages;
            var ecoule = TimeSpan.FromSeconds(SecondesJouees);
            titre.text = AuBoss ? TITRE_DU_BOSS : TITRE;
            salles.text = string.Format(PHRASE_DES_SALLES, SallesJouees);
            salles.gameObject.SetActive(!AuBoss);
            ligneDuBoss.text = TITRE_DU_BOSS;
            ligneDuBoss.gameObject.SetActive(BossVaincuDansLaRun);
            duree.text = string.Format(PHRASE_DE_LA_DUREE, (int)ecoule.TotalMinutes, ecoule.Seconds);
            meilleur.text = string.Format(PHRASE_DU_COMBO, MeilleurCombo);
            bouton.text = BOUTON;
            bouton.color = RelancePossible ? r.couleurDuChoix : r.couleurDeLaFlecheEteinte;
            aide.text = LigneDesTouches();
            if (panneau.gameObject.activeInHierarchy) LayoutRebuilder.ForceRebuildLayoutImmediate(panneau.rectTransform);
        }

        // Ce qui repart, tiré des liaisons réelles : « bouton du bas, Espace, Entrée ou clic : repartir ».
        public string LigneDesTouches()
        {
            var touches = EntreesDuTemps.Noms(Entrees.Valider, Entrees.Clic);
            string liste = touches.Count <= 1
                ? string.Join("", touches)
                : string.Join(", ", touches.GetRange(0, touches.Count - 1)) + " ou " + touches[touches.Count - 1];
            return string.Format(PHRASE_DES_TOUCHES, liste);
        }

        // Un texte centré de la pile du panneau, qui revient à la ligne dans sa largeur.
        Text Ecrire(string nom, int taille, Color couleur)
        {
            var texte = Poser<Text>(nom, panneau.transform);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = taille;
            texte.color = couleur;
            texte.alignment = TextAnchor.MiddleCenter;
            texte.horizontalOverflow = HorizontalWrapMode.Wrap;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.raycastTarget = false;
            return texte;
        }

        static T Poser<T>(string nom, Transform parent) where T : Component
        {
            var objet = new GameObject(nom, typeof(RectTransform), typeof(T));
            objet.transform.SetParent(parent, false);
            return objet.GetComponent<T>();
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
