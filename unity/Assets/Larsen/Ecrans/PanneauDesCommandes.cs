using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen
{
    // Une phrase de règle, et les rangées de texte qu'elle se réserve sur la page de la pause.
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

    // Le panneau des commandes, en icônes et sans aucune phrase : dans le coin bas gauche de l'écran, sur une toile posée
    // par-dessus le jeu, fabriquée par script au démarrage et jamais posée dans la scène.
    //   - Entier, il montre une ligne par enchaînement (`LegendesDesCommandes.Rangees`) : les boutons, une pointe, puis les
    //     coups qu'ils donnent ; marcher, dasher, équiper et la pause, qui ne donnent pas de coup, deux par ligne.
    //     Un signe trop long pour sa boîte à la taille du texte du panneau élargit son bouton, jamais ne rapetisse. Replié, une seule rangée (`LegendesDesCommandes.RangeeRepliee`) : les coups de la suite, le
    //     coup de dash, la parade, la spéciale, l'ultime et le bouton de la pause, sur son fond à lui (`FondDuRappel`).
    //   - Les boutons sont ceux du dernier appareil qui a donné une entrée (`AppareilDuJoueur`). Les rangées se dérivent de
    //     nouveau à chaque fois que le panneau se montre, entier ou replié, et quand l'appareil ou le nombre de coups de
    //     l'arme portée change pendant qu'il se montre : une liaison changée, un autre appareil, une autre arme s'y lisent.
    //   - Les icônes sont tracées par `DessinDesIcones` : un bouton de la couleur des boutons, la partie pressée allumée,
    //     son signe dessus (de la couleur des signes, ou du fond sur la partie allumée) ; un pictogramme de la couleur des
    //     pictogrammes. Le pictogramme du coup que le héros lance (`UnGesteEstJuge` : le coup de l'attaque partie, figé à sa
    //     pression, la parade, la spéciale, l'ultime) s'allume de `couleurDeLAllumage` pendant `DureeDeLAllumage`, en
    //     secondes de jeu, lui seul, entier comme replié ; un coup suivant prend sa place.
    //   - Ce qui se voit se décide en une fonction pure (`CeQuiSeVoit`) : un écran qui a pris la main (la pause, l'écran de
    //     fin d'une run reliée et finie, l'écran du boss vaincu) cache tout ; la run partie (ou, sans run, le combat de la
    //     salle), et le combat du boss relié, ne laissent que la rangée repliée ; sinon le panneau se montre entier.
    //   - Son rectangle se calcule de ses réglages et du nombre de ses rangées, jamais de l'écran ni de ce qu'il montre ;
    //     entier, il ne passe pas `hauteurMaximaleDuPanneau`, replié `hauteurMaximaleDuPanneauReplie`, et ses icônes
    //     tiennent dans sa largeur. Il reste hors du disque de danger autour du héros : `BorneDuSol` dit son rayon,
    //     `Fautes` liste les points d'écran qui passeraient dessous.
    //   - Le fond est opaque, dans des couleurs froides, hors de la famille du danger. Il ne reçoit aucune entrée. Sa toile
    //     passe sous celle de la pause, sous celles de la jauge et du compteur.
    // Tailles, marges, couleurs et dessins viennent des réglages du héros.
    public sealed class PanneauDesCommandes : MonoBehaviour
    {
        public ControleDuHeros heros;
        [Tooltip("la salle que le héros joue : sans run reliée, le panneau se replie pendant son combat ; sans salle, il reste entier")]
        public ControleDeLaSalle salle;
        [Tooltip("la run du héros : le panneau se replie dès qu'elle est partie, jusqu'à sa fin")]
        public ControleDeLaRun run;
        [Tooltip("le boss : son combat engagé compte comme une run partie, et le boss tombé a son écran")]
        public ControleDuBoss boss;

        // Le milieu d'une taille.
        static readonly float MOITIE = new Rect(0, 0, 1, 1).center.x;

        // Une icône posée sur la toile : ce qu'elle montre, son image, son signe et sa forme (nuls si elle n'en a pas).
        public sealed class IconeALEcran
        {
            public IconeDuPanneau donnee;
            public RawImage image;
            public Text signe;
            public RawImage forme;
        }

        GameObject toile;
        Image fond;
        Image fondDuRappel;
        EntreesDuTemps entreesDuTemps;
        DessinDesIcones dessins;
        readonly List<RangeeDuPanneau> rangees = new List<RangeeDuPanneau>();
        readonly List<IconeDuPanneau> rangeeRepliee = new List<IconeDuPanneau>();
        readonly List<IconeALEcran> icones = new List<IconeALEcran>();
        readonly List<IconeALEcran> iconesDuRappel = new List<IconeALEcran>();
        readonly List<GameObject> poses = new List<GameObject>();
        FamilleDAppareil familleDerivee;
        int coupsDerives;
        bool montre;
        float allumageRestant;

        // Les phrases de règles que dit la page de la pause, de haut en bas, chacune avec les rangées que les réglages du
        // héros lui réservent. Celle du combo n'y est que si le morceau a ses couches : sans elles, le combo n'a pas de
        // règles à dire.
        public static List<PhraseDuPanneau> PhrasesDuPanneau(ReglagesDuHeros reglages, ReglagesDesCouches couches)
        {
            var phrases = new List<PhraseDuPanneau>
            {
                new PhraseDuPanneau(LegendesDesCommandes.PHRASE_DE_LA_ZONE, reglages.rangeesDeLaPhraseDeLaZone),
                new PhraseDuPanneau(LegendesDesCommandes.PHRASE_HORS_DU_TEMPS, reglages.rangeesDeLaPhraseHorsDuTemps),
                new PhraseDuPanneau(LegendesDesCommandes.PHRASE_DE_LA_VIE, reglages.rangeesDeLaPhraseDeLaVie),
            };
            if (couches != null) phrases.Add(new PhraseDuPanneau(LegendesDesCommandes.PhraseDuCombo(couches), reglages.rangeesDeLaPhraseDuCombo));
            phrases.Add(new PhraseDuPanneau(LegendesDesCommandes.PhraseDeLUltime(reglages), reglages.rangeesDeLaPhraseDeLUltime));
            return phrases;
        }

        // Le nom d'une touche de lettre dans la disposition du joueur ; nul : celle du clavier courant.
        public Func<string, string> NomDeLaTouche { get; set; }
        // La famille des boutons à montrer quoi que dise l'appareil du joueur ; nulle : celle d'`AppareilDuJoueur`.
        public FamilleDAppareil? FamilleImposee { get; set; }
        FamilleDAppareil Famille => FamilleImposee ?? AppareilDuJoueur.Famille;

        public Canvas Toile => toile != null ? toile.GetComponent<Canvas>() : null;
        public Image Fond => fond;
        // Le fond de la rangée repliée ; nul avant la fabrication.
        public Image FondDuRappel => fondDuRappel;
        // Les rangées du panneau entier et la rangée repliée, telles que la dernière dérivation les a posées.
        public IReadOnlyList<RangeeDuPanneau> Rangees => rangees;
        public IReadOnlyList<IconeDuPanneau> RangeeRepliee => rangeeRepliee;
        // Les icônes posées : celles du panneau entier, rangée par rangée et pointes comprises, puis celles de la rangée
        // repliée.
        public IReadOnlyList<IconeALEcran> Icones => icones;
        public IReadOnlyList<IconeALEcran> IconesDuRappel => iconesDuRappel;
        // La famille des boutons de la dernière dérivation.
        public FamilleDAppareil FamilleDerivee => familleDerivee;
        // Le coup dont le pictogramme est allumé ; nul quand aucun ne l'est.
        public string CoupAllume { get; private set; }
        // Les dessins des icônes ; nuls avant la fabrication.
        public DessinDesIcones Dessins => dessins;
        // Les entrées de la pause, dont le panneau ne lit que les liaisons : créées à la demande, jamais activées.
        public EntreesDuTemps EntreesDeLaPause => entreesDuTemps ?? (entreesDuTemps = new EntreesDuTemps());
        // Le panneau entier se voit : faux tant qu'un écran a pris la main, une fois la run partie, et avant la fabrication.
        public bool Visible => Toile != null && Toile.enabled && fond != null && fond.enabled;
        // La rangée repliée seule se voit : vrai une fois la run partie, faux ailleurs.
        public bool RappelVisible => Toile != null && Toile.enabled && fondDuRappel != null && fondDuRappel.enabled;

        // Ce qui se voit : la toile, le panneau entier, la rangée repliée. Un écran qui a pris la main cache tout ; la run
        // partie ne laisse que la rangée repliée ; sinon le panneau se voit entier.
        public static (bool toile, bool panneau, bool rappel) CeQuiSeVoit(bool ecranOuvert, bool runPartie)
        {
            if (ecranOuvert) return (false, false, false);
            return runPartie ? (true, false, true) : (true, true, false);
        }

        // Le rectangle du panneau entier en pixels d'écran depuis le coin bas gauche ; nul tant qu'il n'est pas fabriqué.
        public Rect RectangleALEcran => toile == null ? Rect.zero : AEchelle(Rectangle(heros.reglages, rangees));

        // Le rectangle de la rangée repliée en pixels d'écran depuis le coin bas gauche, comme `RectangleALEcran`.
        public Rect RectangleDuRappelALEcran => toile == null ? Rect.zero : AEchelle(RectangleDuRappel(heros.reglages));

        Rect AEchelle(Rect rect)
        {
            float echelle = Toile.scaleFactor > 0 ? Toile.scaleFactor : 1;
            return new Rect(rect.x * echelle, rect.y * echelle, rect.width * echelle, rect.height * echelle);
        }

        // Le nombre de coups de la suite de l'arme portée par `heros` : un seul coup pour un genre d'arme, sinon ceux de la
        // suite des réglages.
        public static int CoupsDeLaSuiteDe(ControleDuHeros heros) => heros.Genre != null ? 1 : AttaqueDuHeros.CoupsDeLaSuite(heros.reglages);

        int CoupsDeLaSuite => CoupsDeLaSuiteDe(heros);

        bool Pret => heros != null && heros.reglages != null && heros.reglages.dessinsDesIcones != null;

        void Awake()
        {
            if (Pret) return;
            Debug.LogError("PANNEAU DES COMMANDES : aucun héros, aucun réglage sur le héros, ou aucun dessin d'icônes dans ses réglages, pour " + name);
            enabled = false;
        }

        void Start() => Fabriquer();

        void Update()
        {
            Avancer(Time.deltaTime);
            Actualiser();
        }

        // Applique `CeQuiSeVoit` ; quand le panneau se montre de nouveau, ou que l'appareil du joueur ou l'arme portée ont
        // changé pendant qu'il se montre, ses rangées se dérivent de nouveau. La run partie vient de la run reliée ; sans
        // elle, du combat de la salle.
        public void Actualiser()
        {
            var canvas = Toile;
            if (canvas == null || heros == null) return;
            bool partie = run != null ? run.Partie : salle != null && salle.EnCombat;
            // Le combat du boss compte comme une run partie.
            if (boss != null && boss.Engage) partie = true;
            // La run finie et le boss tombé ont leur écran : il couvre le panneau comme une pause ouverte.
            var (toileAllumee, panneauMontre, rappelMontre) = CeQuiSeVoit(heros.EntreesCoupees || (run != null && run.Finie) || (boss != null && boss.Vaincu), partie);
            bool seMontre = panneauMontre || rappelMontre;
            var famille = Famille;
            if (seMontre && (!montre || famille != familleDerivee || CoupsDeLaSuite != coupsDerives)) Deriver(famille);
            montre = seMontre;
            canvas.enabled = toileAllumee;
            if (fond != null) fond.enabled = panneauMontre;
            foreach (var icone in icones) Montrer(icone, panneauMontre);
            if (fondDuRappel != null) fondDuRappel.enabled = rappelMontre;
            foreach (var icone in iconesDuRappel) Montrer(icone, rappelMontre);
        }

        static void Montrer(IconeALEcran icone, bool montree)
        {
            icone.image.enabled = montree;
            if (icone.signe != null) icone.signe.enabled = montree;
            if (icone.forme != null) icone.forme.enabled = montree;
        }

        // Fait passer `secondes` de jeu sur l'allumage : à sa fin, le pictogramme reprend sa couleur.
        public void Avancer(float secondes)
        {
            if (allumageRestant <= 0) return;
            allumageRestant -= secondes;
            if (allumageRestant > 0) return;
            CoupAllume = null;
            Colorer();
        }

        // Le coup que le geste `geste` lance, tel que les pictogrammes le disent ; nul pour un geste qui n'est pas un coup.
        string CoupDe(GesteDuHeros geste)
        {
            switch (geste.Action)
            {
                case ActionDuHeros.Attaque:
                    var attaque = heros.Automate.AttaqueEnCours;
                    return attaque.duDash ? LegendesDesCommandes.COUP_DE_DASH : LegendesDesCommandes.CoupDeLaSuite(attaque.rang);
                case ActionDuHeros.Parade: return LegendesDesCommandes.PARADE;
                case ActionDuHeros.Speciale: return LegendesDesCommandes.SPECIALE;
                case ActionDuHeros.Ultime: return LegendesDesCommandes.ULTIME;
                default: return null;
            }
        }

        void Allumer(GesteDuHeros geste)
        {
            string coup = CoupDe(geste);
            if (coup == null) return;
            CoupAllume = coup;
            allumageRestant = heros.reglages.DureeDeLAllumage;
            Colorer();
        }

        // Chaque pictogramme de la couleur des pictogrammes, celui du coup allumé de la couleur de l'allumage.
        void Colorer()
        {
            if (heros == null || heros.reglages == null) return;
            var r = heros.reglages;
            foreach (var liste in new[] { icones, iconesDuRappel })
                foreach (var icone in liste)
                    if (!icone.donnee.EstUnBouton)
                        icone.image.color = icone.donnee.coup != null && icone.donnee.coup == CoupAllume ? r.couleurDeLAllumage : r.couleurDesPictogrammes;
        }

        void OnDestroy()
        {
            if (heros != null) heros.UnGesteEstJuge -= Allumer;
            Detruire(toile);
            toile = null;
            fond = null;
            fondDuRappel = null;
            icones.Clear();
            iconesDuRappel.Clear();
            poses.Clear();
            rangees.Clear();
            rangeeRepliee.Clear();
            dessins?.Detruire();
            dessins = null;
            entreesDuTemps?.Dispose();
            entreesDuTemps = null;
        }

        // Fabrique la toile une seule fois : le fond du panneau entier et celui de la rangée repliée, puis ses icônes, pour
        // l'appareil du joueur. Les entrées de l'écran du temps ne sont créées que pour lire leurs liaisons : jamais activées.
        public void Fabriquer()
        {
            if (toile != null || !Pret) return;
            var reglages = heros.reglages;
            dessins = DessinDesIcones.Lire(reglages.dessinsDesIcones.text);
            AppareilDuJoueur.Ecouter();

            toile = new GameObject("Toile des commandes", typeof(Canvas), typeof(CanvasScaler));
            toile.transform.SetParent(transform, false);
            var canvas = toile.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -1;
            fond = NouveauFond("Fond", reglages.couleurDuFondDuPanneau);
            fondDuRappel = NouveauFond("Fond du rappel", reglages.couleurDuFondDuPanneau);
            heros.UnGesteEstJuge -= Allumer;
            heros.UnGesteEstJuge += Allumer;
            Deriver(Famille);
            Actualiser();
        }

        Image NouveauFond(string nom, Color couleur)
        {
            var image = new GameObject(nom, typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(toile.transform, false);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            image.color = couleur;
            image.raycastTarget = false;
            return image;
        }

        // Dérive les rangées pour la famille `famille`, l'arme portée et les liaisons du moment, et repose leurs icônes : le
        // panneau entier dans son rectangle, la rangée repliée dans le sien.
        public void Deriver(FamilleDAppareil famille)
        {
            if (toile == null) return;
            var r = heros.reglages;
            int coups = CoupsDeLaSuite;
            rangees.Clear();
            rangees.AddRange(LegendesDesCommandes.Rangees(heros.Entrees, EntreesDeLaPause, coups, famille, NomDeLaTouche, dessins.Connait));
            rangeeRepliee.Clear();
            rangeeRepliee.AddRange(LegendesDesCommandes.RangeeRepliee(heros.Entrees, EntreesDeLaPause, coups, famille, NomDeLaTouche, dessins.Connait));
            familleDerivee = famille;
            coupsDerives = coups;
            montre = true;

            foreach (var objet in poses) Detruire(objet);
            poses.Clear();
            icones.Clear();
            iconesDuRappel.Clear();

            var rect = Rectangle(r, rangees);
            Poser(fond.rectTransform, rect);
            icones.AddRange(Poser(toile.transform, new Vector2(rect.x + r.rembourrageDuPanneau, rect.yMax - r.rembourrageDuPanneau), rangees, r, dessins));

            var repli = RectangleDuRappel(r);
            Poser(fondDuRappel.rectTransform, repli);
            float tailleRepliee = r.tailleDUneIconeRepliee;
            float xRepli = repli.x + r.rembourrageDuPanneauReplie;
            foreach (var icone in rangeeRepliee)
            {
                var posee = PoserUneIcone(toile.transform, icone, xRepli, repli.yMax - r.rembourrageDuPanneauReplie, tailleRepliee, r, dessins, r.tailleDuTexteDuPanneau);
                iconesDuRappel.Add(posee);
                xRepli += posee.image.rectTransform.sizeDelta.x + r.ecartEntreLesIcones;
            }
            foreach (var icone in icones.Concat(iconesDuRappel)) poses.Add(icone.image.gameObject);
            Colorer();
        }

        // Pose les rangées `rangees` en icônes sous `parent`, ligne par ligne (`LignesDuPanneau`), comme le panneau entier :
        // les boutons, une pointe, puis les coups ; deux enchaînements sur une ligne s'écartent d'une demi-icône de plus. Le
        // coin haut gauche de la première icône est en `coin`, dans le repère du coin bas gauche de `parent`. Rend les icônes
        // posées, pointes comprises, dans l'ordre ; la page « Commandes et règles » de la pause s'en sert aussi, avec la taille
        // de signe qui lui est propre (`tailleDuSigne`) ; sans elle, celle du texte du panneau.
        public static List<IconeALEcran> Poser(Transform parent, Vector2 coin, IReadOnlyList<RangeeDuPanneau> rangees, ReglagesDuHeros r, DessinDesIcones dessins,
            int? tailleDuSigne = null)
        {
            var posees = new List<IconeALEcran>();
            int signe = tailleDuSigne ?? r.tailleDuTexteDuPanneau;
            float taille = r.tailleDUneIcone;
            float haut = coin.y;
            foreach (var ligne in LignesDuPanneau(rangees))
            {
                float x = coin.x;
                for (int i = 0; i < ligne.Count; i++)
                {
                    if (i > 0) x += taille * MOITIE;
                    var suite = ligne[i].boutons.Concat(new[] { IconeDuPanneau.Pictogramme(LegendesDesCommandes.PUIS) }).Concat(ligne[i].coups);
                    foreach (var donnee in suite)
                    {
                        var posee = PoserUneIcone(parent, donnee, x, haut, taille, r, dessins, signe);
                        posees.Add(posee);
                        x += posee.image.rectTransform.sizeDelta.x + r.ecartEntreLesIcones;
                    }
                }
                haut -= taille + r.espaceEntreLesRangeesDIcones;
            }
            return posees;
        }

        // Les lignes du panneau entier : une par enchaînement, sauf les enchaînements simples (un bouton, et un pictogramme
        // qui n'est pas un coup : marcher, dasher, équiper, la pause), qui se suivent deux par deux sur une ligne.
        public static List<List<RangeeDuPanneau>> LignesDuPanneau(IReadOnlyList<RangeeDuPanneau> rangees)
        {
            var lignes = new List<List<RangeeDuPanneau>>();
            List<RangeeDuPanneau> enAttente = null;
            foreach (var rangee in rangees)
            {
                bool simple = rangee.boutons.Count == 1 && rangee.coups.Count == 1 && rangee.coups[0].coup == null;
                if (!simple)
                {
                    lignes.Add(new List<RangeeDuPanneau> { rangee });
                    enAttente = null;
                    continue;
                }
                if (enAttente != null)
                {
                    enAttente.Add(rangee);
                    enAttente = null;
                    continue;
                }
                enAttente = new List<RangeeDuPanneau> { rangee };
                lignes.Add(enAttente);
            }
            return lignes;
        }

        static void Poser(RectTransform rect, Rect ou)
        {
            rect.anchoredPosition = ou.position;
            rect.sizeDelta = ou.size;
        }

        // Pose sous `parent` l'icône `donnee` dont le coin haut gauche est en (`gauche`, `haut`), dans le repère du coin bas
        // gauche de `parent`, de `taille` de haut, et de large aussi, sauf un bouton dont le signe ne tient pas dans sa boîte
        // à la taille de signe `tailleDuSigne` : l'icône s'élargit jusqu'à ce qu'il y tienne (« Espace », « Options »).
        static IconeALEcran PoserUneIcone(Transform parent, IconeDuPanneau donnee, float gauche, float haut, float taille, ReglagesDuHeros r, DessinDesIcones dessins,
            int tailleDuSigne)
        {
            var image = new GameObject("Icône " + donnee.dessin, typeof(RawImage)).GetComponent<RawImage>();
            image.transform.SetParent(parent, false);
            var rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(gauche, haut);
            rect.sizeDelta = Vector2.one * taille;
            image.raycastTarget = false;
            if (donnee.EstUnBouton)
            {
                image.texture = dessins.Texture(donnee.dessin, r.resolutionDesIcones, r.couleurDesBoutons, donnee.allume, r.couleurDuBoutonAllume);
                image.color = Color.white;
            }
            else
            {
                image.texture = dessins.Texture(donnee.dessin, r.resolutionDesIcones, Color.white);
                image.color = r.couleurDesPictogrammes;
            }
            var icone = new IconeALEcran { donnee = donnee, image = image };
            var surLAllume = dessins.Boite(donnee.dessin, donnee.allume);
            var boite = surLAllume ?? dessins.Boite(donnee.dessin, "signe");
            if (donnee.signe != null)
            {
                if (!boite.HasValue) throw new InvalidOperationException("PANNEAU DES COMMANDES : le dessin « " + donnee.dessin + " » n'a pas où poser le signe « " + donnee.signe + " »");
                icone.signe = NouveauSigne(image.transform, boite.Value, donnee.signe, surLAllume.HasValue ? r.couleurDuFondDuPanneau : r.couleurDesSignes, tailleDuSigne);
                float largeur = Mathf.Max(taille, icone.signe.preferredWidth / boite.Value.width);
                rect.sizeDelta = new Vector2(largeur, taille);
            }
            if (donnee.forme != null)
            {
                if (!surLAllume.HasValue) throw new InvalidOperationException("PANNEAU DES COMMANDES : le dessin « " + donnee.dessin + " » n'a pas où poser la forme « " + donnee.forme + " »");
                var forme = new GameObject("Forme " + donnee.forme, typeof(RawImage)).GetComponent<RawImage>();
                forme.transform.SetParent(image.transform, false);
                Ancrer(forme.rectTransform, surLAllume.Value);
                forme.texture = dessins.Texture(donnee.forme, r.resolutionDesIcones, Color.white);
                forme.color = r.couleurDuFondDuPanneau;
                forme.raycastTarget = false;
                icone.forme = forme;
            }
            return icone;
        }

        static Text NouveauSigne(Transform icone, Rect boite, string contenu, Color couleur, int taille)
        {
            var texte = new GameObject("Signe " + contenu, typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(icone, false);
            Ancrer(texte.rectTransform, boite);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontStyle = FontStyle.Bold;
            texte.fontSize = taille;
            texte.alignment = TextAnchor.MiddleCenter;
            texte.horizontalOverflow = HorizontalWrapMode.Overflow;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.text = contenu;
            texte.color = couleur;
            texte.raycastTarget = false;
            return texte;
        }

        // Pose un élément sur la boîte `boite` de son icône, de 0 à 1 dans le carré de l'icône.
        static void Ancrer(RectTransform rect, Rect boite)
        {
            rect.anchorMin = boite.min;
            rect.anchorMax = boite.max;
            rect.pivot = Vector2.one * MOITIE;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        // Le rectangle de la rangée repliée en pixels de référence de la toile, du coin bas gauche : la marge au coin, la
        // largeur du panneau, le rembourrage replié en haut et en bas d'une icône repliée.
        public static Rect RectangleDuRappel(ReglagesDuHeros reglages)
        {
            float hauteur = reglages.rembourrageDuPanneauReplie + reglages.rembourrageDuPanneauReplie + reglages.tailleDUneIconeRepliee;
            return new Rect(reglages.margeDuPanneau, reglages.margeDuPanneau, reglages.largeurDuPanneau, hauteur);
        }

        // Le rectangle du panneau entier de `rangees` en pixels de référence de la toile, du coin bas gauche : la marge au
        // coin, la largeur du réglage, et une hauteur faite du rembourrage en haut et en bas, d'une icône par ligne
        // (`LignesDuPanneau`) et de l'espace entre deux lignes.
        public static Rect Rectangle(ReglagesDuHeros reglages, IReadOnlyList<RangeeDuPanneau> rangees)
        {
            float hauteur = reglages.rembourrageDuPanneau + reglages.rembourrageDuPanneau + HauteurDesIcones(reglages, rangees);
            return new Rect(reglages.margeDuPanneau, reglages.margeDuPanneau, reglages.largeurDuPanneau, hauteur);
        }

        // La hauteur des icônes de `rangees` posées par `Poser`, sans rembourrage : une icône par ligne (`LignesDuPanneau`) et
        // l'espace entre deux lignes.
        public static float HauteurDesIcones(ReglagesDuHeros reglages, IReadOnlyList<RangeeDuPanneau> rangees)
        {
            int lignes = LignesDuPanneau(rangees ?? new List<RangeeDuPanneau>()).Count;
            return lignes * reglages.tailleDUneIcone + Mathf.Max(0, lignes - 1) * reglages.espaceEntreLesRangeesDIcones;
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
