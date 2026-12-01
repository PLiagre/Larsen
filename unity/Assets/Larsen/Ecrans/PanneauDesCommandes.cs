using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Le panneau des commandes : un petit panneau plein dans le coin bas gauche de l'écran, sur une toile posée par-dessus
    // le jeu, fabriquée par script au démarrage et jamais posée dans la scène.
    //   - Une ligne par action du héros et une pour la pause, dérivées des liaisons réelles (`LegendesDesCommandes`), puis les
    //     phrases sur l'anneau, sur la zone de l'ennemi, sur le hors-temps, sur la vie, sur le combo quand le morceau a ses
    //     couches, et sur l'ultime ; leurs chiffres se lisent dans les réglages.
    //   - Le fond est opaque, dans des couleurs froides, hors de la famille du danger. Il ne reçoit aucune entrée : ni
    //     EventSystem, ni lanceur de rayons, ni élément qui se laisse viser.
    //   - Sa toile passe sous celle de la pause, sous celles de la jauge et du compteur. Tant qu'un écran a pris la main
    //     (la pause ouverte coupe les entrées du héros), le panneau est caché : la pause ne le coupe pas en plein mot.
    //   - Pendant le combat de sa salle, le panneau se cache (son fond et tous ses textes) : le joueur l'a lu avant de la
    //     lancer, et rien ne couvre plus le sol où les zones du danger se dessinent. Il ne reste qu'un rappel : un petit fond
    //     plein dans le coin bas gauche, avec une ligne qui dit comment ouvrir la pause, la manette et le clavier tirés de la
    //     ligne `Ouvrir` des légendes. Le rappel a la marge, la largeur, la taille de texte et les couleurs du panneau, et
    //     une seule rangée de hauteur ; il n'est pas dans `Textes`. La salle nettoyée, le panneau revient entier et le
    //     rappel se cache. Tant qu'un écran a pris la main, tout est caché.
    //   - Chaque texte a une hauteur fixe : les rangées de sa ligne (deux quand le temps lui donne quelque chose, une sinon,
    //     et pour une phrase celles que les réglages lui réservent) fois la hauteur d'une rangée. Le rectangle du panneau se
    //     calcule de ces réglages et du nombre de lignes, jamais de l'écran ni du texte mesuré.
    //   - Il reste hors du disque de danger autour du héros : `BorneDuSol` dit son rayon, `Fautes` liste les points
    //     d'écran qui passeraient dessous.
    // Tailles, marges, couleurs viennent des réglages du héros ; le bonus du temps, des réglages du temps de son morceau.
    // Une phrase du panneau, et les rangées de texte qu'elle se réserve.
    public readonly struct PhraseDuPanneau
    {
        public readonly string texte;
        public readonly int rangees;

        public PhraseDuPanneau(string texte, int rangees)
        {
            this.texte = texte;
            this.rangees = rangees;
        }
    }

    public sealed class PanneauDesCommandes : MonoBehaviour
    {
        public ControleDuHeros heros;
        [Tooltip("la salle que le héros joue : le panneau se cache pendant son combat et ne laisse que le rappel de la pause ; sans salle, il reste")]
        public ControleDeLaSalle salle;
        [Tooltip("le combo du héros : son plafond dit les couches que la phrase du combo cite ; sans lui, le plafond vaut couchesDisponibles")]
        public ComboDuHeros combo;

        // Ce que dit le rappel avant les boutons de la pause.
        public const string RAPPEL = "Pause, commandes et règles : ";

        GameObject toile;
        Image fond;
        Image fondDuRappel;
        Text rappel;
        EntreesDuTemps entreesDuTemps;
        readonly List<Text> textes = new List<Text>();
        readonly List<LigneDeCommande> lignes = new List<LigneDeCommande>();
        readonly List<PhraseDuPanneau> phrases = new List<PhraseDuPanneau>();
        // Le plafond que dit la phrase du combo ; -1 avant la fabrication.
        int plafondEcrit = -1;

        // Les phrases du panneau, de haut en bas, chacune avec les rangées que les réglages lui réservent. Celle du combo
        // n'y est que si le morceau a ses couches : sans elles, le combo n'a pas de règles à dire. Elle cite les couches que
        // `plafond` ouvre.
        public static List<PhraseDuPanneau> PhrasesDuPanneau(ReglagesDuHeros reglages, ReglagesDesCouches couches, int plafond)
        {
            var phrases = new List<PhraseDuPanneau>
            {
                new PhraseDuPanneau(LegendesDesCommandes.PHRASE_DE_L_ANNEAU, reglages.rangeesDeLaPhraseDeLAnneau),
                new PhraseDuPanneau(LegendesDesCommandes.PHRASE_DE_LA_ZONE, reglages.rangeesDeLaPhraseDeLaZone),
                new PhraseDuPanneau(LegendesDesCommandes.PHRASE_HORS_DU_TEMPS, reglages.rangeesDeLaPhraseHorsDuTemps),
                new PhraseDuPanneau(LegendesDesCommandes.PHRASE_DE_LA_VIE, reglages.rangeesDeLaPhraseDeLaVie),
            };
            if (couches != null) phrases.Add(new PhraseDuPanneau(LegendesDesCommandes.PhraseDuCombo(couches, plafond), reglages.rangeesDeLaPhraseDuCombo));
            phrases.Add(new PhraseDuPanneau(LegendesDesCommandes.PhraseDeLUltime(reglages), reglages.rangeesDeLaPhraseDeLUltime));
            return phrases;
        }

        // Le nom d'une touche de lettre dans la disposition du joueur ; nul : celle du clavier courant.
        public Func<string, string> NomDeLaTouche { get; set; }

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Fond => fond;
        // Le fond et le texte du rappel de la pause ; nuls avant la fabrication. Le texte n'est pas dans `Textes`.
        public Image FondDuRappel => fondDuRappel;
        public Text Rappel => rappel;
        public IReadOnlyList<LigneDeCommande> Lignes => lignes;
        public IReadOnlyList<PhraseDuPanneau> Phrases => phrases;
        // Les entrées de la pause, dont le panneau ne lit que les liaisons : créées à la demande, jamais activées.
        public EntreesDuTemps EntreesDeLaPause => entreesDuTemps ?? (entreesDuTemps = new EntreesDuTemps());
        // Le panneau entier se voit : faux tant qu'un écran a pris la main, pendant le combat de la salle, et avant la
        // fabrication.
        public bool Visible => Toile != null && Toile.enabled && fond != null && fond.enabled;
        // Le rappel seul se voit : vrai pendant le combat de la salle, faux ailleurs.
        public bool RappelVisible => Toile != null && Toile.enabled && fondDuRappel != null && fondDuRappel.enabled && rappel != null && rappel.enabled;
        // Un texte par ligne, dans l'ordre des lignes, puis un par phrase.
        public IReadOnlyList<Text> Textes => textes;

        // Ce qui se voit : la toile, le panneau entier, le rappel. Un écran qui a pris la main cache tout ; le combat de la
        // salle ne laisse que le rappel ; sinon le panneau se voit seul.
        public static (bool toile, bool panneau, bool rappel) CeQuiSeVoit(bool ecranOuvert, bool enCombat)
        {
            if (ecranOuvert) return (false, false, false);
            return enCombat ? (true, false, true) : (true, true, false);
        }

        // Le rectangle du panneau en pixels d'écran depuis le coin bas gauche ; nul tant que le panneau n'est pas fabriqué.
        public Rect RectangleALEcran
        {
            get
            {
                if (toile == null) return Rect.zero;
                var rect = Rectangle(heros.reglages, lignes, phrases);
                float echelle = Toile.scaleFactor > 0 ? Toile.scaleFactor : 1;
                return new Rect(rect.x * echelle, rect.y * echelle, rect.width * echelle, rect.height * echelle);
            }
        }

        // Le rectangle du rappel en pixels d'écran depuis le coin bas gauche, comme `RectangleALEcran`.
        public Rect RectangleDuRappelALEcran
        {
            get
            {
                if (toile == null) return Rect.zero;
                var rect = RectangleDuRappel(heros.reglages);
                float echelle = Toile.scaleFactor > 0 ? Toile.scaleFactor : 1;
                return new Rect(rect.x * echelle, rect.y * echelle, rect.width * echelle, rect.height * echelle);
            }
        }

        bool Pret => heros != null && heros.reglages != null && heros.horloge != null && heros.horloge.reglages != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("PANNEAU DES COMMANDES : aucun héros, aucun réglage sur le héros, ou aucun réglage du temps sur son morceau, pour " + name);
            enabled = false;
        }

        void Start() => Fabriquer();

        void Update() => Actualiser();

        // Le plafond des couches que la phrase du combo cite : celui du combo relié, sinon les couches disponibles.
        int PlafondPorte(ReglagesDesCouches couches) => combo != null ? combo.Plafond : couches.couchesDisponibles;

        // Refait le texte de la phrase du combo quand le plafond porté a changé depuis la fabrication : les rangées
        // réservées restent celles des réglages, rien ne bouge en hauteur. Aucune chaîne fabriquée tant que le plafond tient.
        void RefaireLaPhraseDuCombo()
        {
            var couches = heros.horloge.couches;
            if (couches == null) return;
            int plafond = PlafondPorte(couches);
            if (plafond == plafondEcrit) return;
            plafondEcrit = plafond;
            var refaites = PhrasesDuPanneau(heros.reglages, couches, plafond);
            for (int i = 0; i < phrases.Count && i < refaites.Count; i++)
            {
                if (refaites[i].texte == phrases[i].texte) continue;
                phrases[i] = refaites[i];
                textes[lignes.Count + i].text = refaites[i].texte;
            }
        }

        // Applique `CeQuiSeVoit` : la toile, le fond et les textes du panneau, le fond et le texte du rappel, après avoir
        // refait la phrase du combo si le plafond a changé.
        public void Actualiser()
        {
            var canvas = Toile;
            if (canvas == null || heros == null) return;
            RefaireLaPhraseDuCombo();
            var (toileAllumee, panneauMontre, rappelMontre) = CeQuiSeVoit(heros.EntreesCoupees, salle != null && salle.EnCombat);
            canvas.enabled = toileAllumee;
            if (fond != null) fond.enabled = panneauMontre;
            foreach (var texte in textes) texte.enabled = panneauMontre;
            if (fondDuRappel != null) fondDuRappel.enabled = rappelMontre;
            if (rappel != null) rappel.enabled = rappelMontre;
        }

        void OnDestroy()
        {
            Detruire(toile);
            toile = null;
            fond = null;
            fondDuRappel = null;
            rappel = null;
            textes.Clear();
            lignes.Clear();
            phrases.Clear();
            plafondEcrit = -1;
            entreesDuTemps?.Dispose();
            entreesDuTemps = null;
        }

        // Fabrique la toile une seule fois : le fond, un texte par ligne et par phrase de haut en bas, puis le rappel de la
        // pause. Les entrées de l'écran du temps ne sont créées que pour lire leurs liaisons : jamais activées.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var reglages = heros.reglages;
            lignes.AddRange(LegendesDesCommandes.Lignes(heros.Entrees, EntreesDeLaPause, heros.horloge.reglages, NomDeLaTouche));
            string rappelDeLaPause = TexteDuRappel();
            var couches = heros.horloge.couches;
            plafondEcrit = couches != null ? PlafondPorte(couches) : 0;
            phrases.AddRange(PhrasesDuPanneau(reglages, couches, plafondEcrit));

            toile = new GameObject("Toile des commandes", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1;

            var rect = Rectangle(reglages, lignes, phrases);
            fond = new GameObject("Fond", typeof(Image)).GetComponent<Image>();
            fond.transform.SetParent(toile.transform, false);
            var rectDuFond = fond.rectTransform;
            rectDuFond.anchorMin = rectDuFond.anchorMax = rectDuFond.pivot = Vector2.zero;
            rectDuFond.anchoredPosition = rect.position;
            rectDuFond.sizeDelta = rect.size;
            fond.color = reglages.couleurDuFondDuPanneau;
            fond.raycastTarget = false;

            float haut = rect.yMax - reglages.rembourrageDuPanneau;
            float gauche = rect.x + reglages.rembourrageDuPanneau;
            float largeur = rect.width - reglages.rembourrageDuPanneau - reglages.rembourrageDuPanneau;
            foreach (var ligne in lignes)
                haut = Ecrire("Ligne " + ligne.action, ligne.Rangees, ligne.NombreDeRangees, gauche, haut, largeur);
            for (int i = 0; i < phrases.Count; i++)
                haut = Ecrire("Phrase " + i, phrases[i].texte, phrases[i].rangees, gauche, haut, largeur);

            var rectDuRappel = RectangleDuRappel(reglages);
            fondDuRappel = new GameObject("Fond du rappel", typeof(Image)).GetComponent<Image>();
            fondDuRappel.transform.SetParent(toile.transform, false);
            var rectDuFondDuRappel = fondDuRappel.rectTransform;
            rectDuFondDuRappel.anchorMin = rectDuFondDuRappel.anchorMax = rectDuFondDuRappel.pivot = Vector2.zero;
            rectDuFondDuRappel.anchoredPosition = rectDuRappel.position;
            rectDuFondDuRappel.sizeDelta = rectDuRappel.size;
            fondDuRappel.color = reglages.couleurDuFondDuPanneau;
            fondDuRappel.raycastTarget = false;
            rappel = NouveauTexte("Rappel de la pause", rappelDeLaPause, 1, rectDuRappel.x + reglages.rembourrageDuPanneau,
                rectDuRappel.yMax - reglages.rembourrageDuPanneau, rectDuRappel.width - reglages.rembourrageDuPanneau - reglages.rembourrageDuPanneau);
            Actualiser();
        }

        // Le rappel : la phrase fixe, puis la manette et le clavier de la ligne `Ouvrir` des légendes.
        string TexteDuRappel()
        {
            foreach (var ligne in lignes)
                if (ligne.action == "Ouvrir") return RAPPEL + ligne.manette + " | " + ligne.clavier;
            throw new InvalidOperationException("PANNEAU DES COMMANDES : aucune ligne Ouvrir dans les légendes, le rappel de la pause n'aurait rien à dire");
        }

        // Pose un texte dont le coin haut gauche est en (`gauche`, `haut`), sur `rangees` rangées ; rend le haut du texte
        // suivant.
        float Ecrire(string nom, string contenu, int rangees, float gauche, float haut, float largeur)
        {
            var texte = NouveauTexte(nom, contenu, rangees, gauche, haut, largeur);
            textes.Add(texte);
            return haut - texte.rectTransform.sizeDelta.y - heros.reglages.espaceEntreLesLignesDuPanneau;
        }

        // Fabrique un texte sous la toile avec la taille et la couleur des réglages, sans l'ajouter à `Textes`.
        Text NouveauTexte(string nom, string contenu, int rangees, float gauche, float haut, float largeur)
        {
            var reglages = heros.reglages;
            var texte = new GameObject(nom, typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(toile.transform, false);
            var rect = texte.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(gauche, haut);
            rect.sizeDelta = new Vector2(largeur, rangees * reglages.hauteurDUneRangeeDuPanneau);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = reglages.tailleDuTexteDuPanneau;
            texte.alignment = TextAnchor.UpperLeft;
            texte.horizontalOverflow = HorizontalWrapMode.Wrap;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.text = contenu;
            texte.color = reglages.couleurDuTexteDuPanneau;
            texte.raycastTarget = false;
            return texte;
        }

        // Le rectangle du rappel en pixels de référence de la toile, du coin bas gauche : la marge au coin, la largeur du
        // réglage, et le rembourrage en haut et en bas d'une seule rangée.
        public static Rect RectangleDuRappel(ReglagesDuHeros reglages)
        {
            float hauteur = reglages.rembourrageDuPanneau + reglages.rembourrageDuPanneau + reglages.hauteurDUneRangeeDuPanneau;
            return new Rect(reglages.margeDuPanneau, reglages.margeDuPanneau, reglages.largeurDuPanneau, hauteur);
        }

        // Le rectangle du panneau en pixels de référence de la toile, du coin bas gauche : la marge au coin, la largeur du
        // réglage, et une hauteur faite du rembourrage en haut et en bas, des rangées de chaque ligne et de chaque phrase,
        // et de l'espace entre deux lignes.
        public static Rect Rectangle(ReglagesDuHeros reglages, IReadOnlyList<LigneDeCommande> lignes, IReadOnlyList<PhraseDuPanneau> phrases)
        {
            int rangees = 0;
            foreach (var phrase in phrases) rangees += phrase.rangees;
            foreach (var ligne in lignes) rangees += ligne.NombreDeRangees;
            int elements = lignes.Count + phrases.Count;
            float hauteur = reglages.rembourrageDuPanneau + reglages.rembourrageDuPanneau
                + rangees * reglages.hauteurDUneRangeeDuPanneau
                + (elements - 1) * reglages.espaceEntreLesLignesDuPanneau;
            return new Rect(reglages.margeDuPanneau, reglages.margeDuPanneau, reglages.largeurDuPanneau, hauteur);
        }

        // Le rayon, autour du héros, du disque de sol que le panneau ne couvre jamais : une zone dont le coup peut encore
        // toucher le héros a son centre à moins d'un rayon de zone plus celui du héros de lui, et se dessine jusqu'à un rayon
        // de zone plus loin. Il se tire des réglages de l'ennemi : un rayon à 0 est « non réglé » et ne donne rien.
        public static float BorneDuSol(ReglagesDeLEnnemi ennemi, float rayonDuHeros)
        {
            if (ennemi == null || !(ennemi.rayonDeLaZone > 0))
                throw new InvalidOperationException("PANNEAU DES COMMANDES : le rayon de la zone de l'ennemi n'est pas réglé, la borne du sol est inconnue");
            return ennemi.rayonDeLaZone + ennemi.rayonDeLaZone + rayonDuHeros;
        }

        // Le point d'écran, en pixels depuis le coin bas gauche, où `camera` voit `point` sur un écran de `largeur` ×
        // `hauteur` pixels : sa position, sa rotation et son champ de vue, à l'aspect de cet écran.
        public static Vector2 PointALEcran(Camera camera, int largeur, int hauteur, Vector3 point)
        {
            var projection = Matrix4x4.Perspective(camera.fieldOfView, (float)largeur / hauteur, camera.nearClipPlane, camera.farClipPlane);
            var clip = projection * camera.worldToCameraMatrix * new Vector4(point.x, point.y, point.z, 1);
            if (!(clip.w > 0)) throw new InvalidOperationException("PANNEAU DES COMMANDES : le point " + point + " est derrière la caméra");
            return new Vector2(Mathf.InverseLerp(-1f, 1f, clip.x / clip.w) * largeur, Mathf.InverseLerp(-1f, 1f, clip.y / clip.w) * hauteur);
        }

        // Les points d'écran qui tombent sous le panneau : le héros, puis chaque point du cercle. Un cercle vide ne prouve
        // rien : c'est une faute.
        public static List<string> Fautes(Rect panneau, Vector2 heros, IReadOnlyList<Vector2> cercle)
        {
            var fautes = new List<string>();
            if (cercle == null || cercle.Count == 0)
            {
                fautes.Add("aucun point du cercle : le contrôle ne prouve rien");
                return fautes;
            }
            if (panneau.Contains(heros)) fautes.Add("le héros, en " + heros + ", est sous le panneau " + panneau);
            for (int i = 0; i < cercle.Count; i++)
                if (panneau.Contains(cercle[i])) fautes.Add("le point " + i + " du cercle, en " + cercle[i] + ", est sous le panneau " + panneau);
            return fautes;
        }

        static void Detruire(Object objet)
        {
            if (objet == null) return;
            if (Application.isPlaying) Destroy(objet);
            else DestroyImmediate(objet);
        }
    }
}
