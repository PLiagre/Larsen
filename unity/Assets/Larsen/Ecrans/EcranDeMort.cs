using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // L'écran de mort : sobre, il dit la salle où le héros est tombé, ce qui l'a fait tomber, son meilleur combo, et porte
    // un seul bouton, déjà choisi : il relance la run, ou dit « Repartir » quand le héros tombe au boss affronté sans run
    // partie (le boss engagé par son cercle), comme l'écran « Boss vaincu ». La ligne des touches dit alors « repartir »
    // elle aussi. Sur une toile fabriquée par script à la première chute, sous celle de la pause et au-dessus du reste.
    //   - Il s'ouvre à l'image où le héros est tombé, et se ferme quand le héros est relevé.
    //   - Sous le titre, la salle de la chute : son rang et le nombre de salles de la run reliée, lus à l'ouverture, dans
    //     la phrase du bandeau. Sans run reliée, la ligne est cachée. Quand le héros tombe pendant le combat du boss relié
    //     (lu à l'ouverture), la ligne dit « Au boss » à la place de la salle, avec ou sans run.
    //   - Un seul geste relance : valider (le bouton sud ; Espace, Entrée) ou un clic. Il n'est lu qu'une fois passé
    //     `delaiAvantLaRelance` : la pression d'un combat qui finit ne relance pas la run avant que le joueur ait vu ce
    //     qui l'a fait tomber. Le bouton est éteint pendant ce délai, et s'allume quand le geste est lu.
    //   - La pause ouverte par-dessus lui prend la main : il ne lit rien, et attend ensuite que ses boutons soient
    //     relâchés, pour que la pression qui ferme la pause ne relance pas la run.
    //   - Il passe après le héros à chaque image : la pression qui relance est lue par le héros alors qu'il est encore
    //     tombé, et ne le fait ni dasher ni frapper une fois relevé.
    //   - Sous ses lignes, la rangée des objets que le héros porte (`RangeeDesObjetsGardes`) : il en garde un. La run
    //     note la fin à l'ouverture et choisit le plus rare ; gauche et droite (la croix, le stick gauche, les flèches,
    //     Q et D) changent le choix dès l'ouverture, sans attendre le délai, et la run l'enregistre. Sans objet porté,
    //     avec une run qui ne laisse rien garder, ou au boss affronté sans run, il n'y a pas de rangée. La pause ouverte
    //     par-dessus, rien n'est lu.
    // Le délai vient des réglages du héros ; les tailles et les couleurs sont celles de la pause, dans les réglages du
    // temps de `horloge`. Ce que le joueur lit des touches se tire des liaisons des entrées.
    [DefaultExecutionOrder(1)]
    public sealed class EcranDeMort : MonoBehaviour
    {
        // Le milieu d'un rectangle, en part de sa taille : là où le panneau s'ancre et pivote.
        static readonly Vector2 MILIEU = new Rect(0, 0, 1, 1).center;

        public const string TITRE = "Tombé";
        public const string PHRASE_DU_COUP = "Dernier coup reçu : {0}.";
        public const string PHRASE_DU_COMBO = "Meilleur combo : {0}";
        public const string BOUTON = "» Relancer la run";
        public const string PHRASE_DES_TOUCHES = "{0} : relancer";
        public const string PHRASE_DU_BOSS = "Au boss";

        public HorlogeDuMorceau horloge;
        public ControleDuHeros heros;
        public ComboDuHeros combo;
        public Relance relance;
        [Tooltip("la run du héros : l'écran dit la salle où il tombe ; sans run, il ne dit pas de salle")]
        public ControleDeLaRun run;
        [Tooltip("le boss : le héros tombé pendant son combat, l'écran le dit à la place de la salle")]
        public ControleDuBoss boss;
        [Tooltip("les réglages du butin : la rangée des objets gardés ; sans eux, l'écran n'a pas de rangée")]
        public ReglagesDuButin reglagesDuButin;

        EntreesDuTemps entrees;
        GameObject toile;
        Image voile, panneau;
        Text titre, salle, coup, meilleur, bouton, aide;
        RangeeDesObjetsGardes rangee;
        bool attendreLeRelachement;

        public bool Ouvert { get; private set; }
        // Les relances validées depuis le début ; le Studio la suit pour faire sonner l'interface.
        public int Validations { get; private set; }
        // Les secondes passées depuis l'ouverture.
        public float Ecoule { get; private set; }
        // Ce qui a porté le dernier coup, tel que l'écran le nomme ; nul si personne ne l'a dit.
        public string Auteur { get; private set; }
        // Le meilleur combo de la tentative, lu à l'ouverture.
        public int MeilleurCombo { get; private set; }
        // Le rang de la salle où le héros est tombé, lu à l'ouverture ; -1 sans run reliée, ou si son fichier est refusé.
        public int SalleDeLaChute { get; private set; } = -1;
        // Le héros est tombé pendant le combat du boss relié, lu à l'ouverture.
        public bool TombeAuBoss { get; private set; }
        // Une run était partie à la chute, lue à l'ouverture : elle le reste jusqu'à la relance, qui seule la clôt. Sans
        // elle, au boss, il n'y a pas de run à relancer.
        public bool RunPartieALaChute { get; private set; }
        // Tombé au boss sans run partie : l'écran dit « Repartir », comme l'écran « Boss vaincu ».
        public bool RepartSansRun => TombeAuBoss && !RunPartieALaChute;
        // Vrai quand un geste relancerait la run à cette image.
        public bool RelancePossible => Ouvert && !attendreLeRelachement && heros != null && !heros.EntreesCoupees && Ecoule >= Delai;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Voile => voile;
        public Image Panneau => panneau;
        public Text Titre => titre;
        public Text Salle => salle;
        public Text Coup => coup;
        public Text Meilleur => meilleur;
        public Text Bouton => bouton;
        public Text Aide => aide;
        // La rangée des objets gardés ; nulle avant la construction, ou sans réglages du butin.
        public RangeeDesObjetsGardes Rangee => rangee;
        public EntreesDuTemps Entrees => entrees ?? (entrees = new EntreesDuTemps());
        // Les gestes de l'écran, pour le contrôle de la manette : relancer, et changer l'objet gardé, par les actions que
        // `JouerUneImage` lit.
        public GesteDuJoueur[] Gestes => new[]
        {
            new GesteDuJoueur("relancer", Entrees.Valider, Entrees.Clic),
            new GesteDuJoueur("changer l'objet gardé", Entrees.Gauche, Entrees.Droite, Entrees.Stick),
        };

        float Delai => heros != null && heros.reglages != null ? Mathf.Max(0, heros.reglages.delaiAvantLaRelance) : 0;
        float SeuilDuStick => horloge != null && horloge.reglages != null ? horloge.reglages.seuilDuStick : 0;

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
            var image = e.Lire(SeuilDuStick);
            Avancer(dt, image.valider || image.clic, e.Valider.IsPressed() || e.Clic.IsPressed(), (image.droite ? 1 : 0) - (image.gauche ? 1 : 0));
        }

        // Fait passer `dt` secondes. `valide` : le joueur vient de presser un des boutons qui relancent ; `tenu` : l'un
        // d'eux est enfoncé.
        public void Avancer(float dt, bool valide, bool tenu) => Avancer(dt, valide, tenu, 0);

        // De même, et `sens` change l'objet gardé : vers la droite s'il est positif, vers la gauche s'il est négatif.
        public void Avancer(float dt, bool valide, bool tenu, int sens)
        {
            if (heros == null) return;
            if (!heros.Tombe)
            {
                Fermer();
                return;
            }
            if (!Ouvert) Ouvrir();
            else Ecoule += Mathf.Max(0, dt);

            if (heros.EntreesCoupees)
            {
                attendreLeRelachement = true;
                Actualiser();
                return;
            }
            if (attendreLeRelachement && !tenu) attendreLeRelachement = false;
            if (sens != 0) ChangerLeChoix(sens);
            bool relancer = valide && RelancePossible;
            Actualiser();
            if (relancer) Relancer();
        }

        // Fait passer le choix de l'objet gardé à l'objet suivant (`sens` positif) ou au précédent, par la run, qui
        // l'enregistre. Faux sans run ni rangée : rien ne change.
        public bool ChangerLeChoix(int sens) => run != null && run.ChangerLeChoix(sens);

        void Ouvrir()
        {
            Construire();
            Ouvert = true;
            Ecoule = 0;
            attendreLeRelachement = false;
            Auteur = heros.DernierCoupRecu;
            SalleDeLaChute = run != null && run.Plan != null ? run.NumeroDeLaSalle : -1;
            TombeAuBoss = boss != null && boss.Engage;
            RunPartieALaChute = run != null && run.Partie;
            if (run != null) run.NoterLaFin();
            MeilleurCombo = combo != null ? combo.Meilleur : 0;
            if (toile != null) toile.SetActive(true);
        }

        void Fermer()
        {
            if (!Ouvert) return;
            Ouvert = false;
            Ecoule = 0;
            attendreLeRelachement = false;
            if (toile != null) toile.SetActive(false);
        }

        // Relance la run, tout de suite : le héros relevé, l'écran se ferme.
        public void Relancer()
        {
            if (relance == null)
            {
                Debug.LogError("ÉCRAN DE MORT : aucune relance reliée à " + name);
                return;
            }
            Validations++;
            relance.Relancer();
            if (heros == null || !heros.Tombe) Fermer();
        }

        public void Construire()
        {
            if (toile != null) return;
            if (horloge == null || horloge.reglages == null)
            {
                Debug.LogError("ÉCRAN DE MORT : aucun réglage du temps sur " + name);
                return;
            }
            var r = horloge.reglages;

            toile = new GameObject("Toile de l'écran de mort", typeof(Canvas), typeof(CanvasScaler));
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
            salle = Ecrire("Salle", r.tailleDuTexteDeLEcran, r.couleurDuTexte);
            coup = Ecrire("Dernier coup", r.tailleDuTexteDeLEcran, r.couleurDuTexte);
            meilleur = Ecrire("Meilleur combo", r.tailleDuTexteDeLEcran, r.couleurDuTexte);
            if (reglagesDuButin != null) rangee = new RangeeDesObjetsGardes(panneau.transform, r, reglagesDuButin);
            bouton = Ecrire("Relancer", r.tailleDuTexteDeLEcran, r.couleurDuChoix);
            bouton.fontStyle = FontStyle.Bold;
            aide = Ecrire("Touches", r.tailleDeLAide, r.couleurDesPhrases);

            toile.SetActive(Ouvert);
        }

        // Écrit ce que l'écran dit, et allume le bouton quand un geste relancerait la run.
        public void Actualiser()
        {
            if (toile == null || horloge == null || horloge.reglages == null) return;
            var r = horloge.reglages;
            titre.text = TITRE;
            if (TombeAuBoss) salle.text = PHRASE_DU_BOSS;
            else salle.text = SalleDeLaChute >= 1 ? string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, SalleDeLaChute, run.NombreDeSalles) : "";
            salle.gameObject.SetActive(salle.text.Length > 0);
            coup.text = string.IsNullOrEmpty(Auteur) ? "" : string.Format(PHRASE_DU_COUP, Auteur);
            coup.gameObject.SetActive(coup.text.Length > 0);
            meilleur.text = string.Format(PHRASE_DU_COMBO, MeilleurCombo);
            bouton.text = RepartSansRun ? EcranDeFin.BOUTON : BOUTON;
            bouton.color = RelancePossible ? r.couleurDuChoix : r.couleurDeLaFlecheEteinte;
            aide.text = LigneDesTouches();
            if (rangee != null)
            {
                var objets = run != null && !RepartSansRun ? run.ObjetsDeLaFin : null;
                if (objets != null && objets.Count > 0) rangee.Montrer(objets, run.Choix, run.Repertoire.Count, run.ObjetsDuButin.Count, LigneDuChoix(Entrees));
                else rangee.Cacher();
            }
            if (panneau.gameObject.activeInHierarchy) LayoutRebuilder.ForceRebuildLayoutImmediate(panneau.rectTransform);
        }

        // Ce qui change l'objet gardé, tiré des liaisons réelles : « croix, ←, Q, →, D ou stick gauche ».
        public static string LigneDuChoix(EntreesDuTemps entrees)
        {
            var touches = EntreesDuTemps.Noms(entrees.Gauche, entrees.Droite, entrees.Stick);
            return touches.Count <= 1
                ? string.Join("", touches)
                : string.Join(", ", touches.GetRange(0, touches.Count - 1)) + " ou " + touches[touches.Count - 1];
        }

        // Ce qui relance, tiré des liaisons réelles : « bouton du bas, Espace, Entrée ou clic : relancer » ; « … : repartir »
        // au boss sans run, comme l'écran « Boss vaincu ».
        public string LigneDesTouches()
        {
            var touches = EntreesDuTemps.Noms(Entrees.Valider, Entrees.Clic);
            string liste = touches.Count <= 1
                ? string.Join("", touches)
                : string.Join(", ", touches.GetRange(0, touches.Count - 1)) + " ou " + touches[touches.Count - 1];
            return string.Format(RepartSansRun ? EcranDeFin.PHRASE_DES_TOUCHES : PHRASE_DES_TOUCHES, liste);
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
