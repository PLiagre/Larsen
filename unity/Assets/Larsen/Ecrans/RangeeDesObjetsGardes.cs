using System.Collections.Generic;
using Larsen.Coeur;
using UnityEngine;
using UnityEngine.UI;

namespace Larsen
{
    // La rangée des objets que le héros porte à la fin d'une run, sur l'écran de mort et l'écran de fin : il en garde un.
    // Elle se pose dans la pile du panneau de l'écran, sous ses lignes, en trois blocs fabriqués par script :
    //   - la rangée : une place par objet, de gauche à droite dans l'ordre des emplacements, centrées ; chaque place est une
    //     case carrée à la couleur de la rareté de l'objet, son nom dessous sur les rangées que les réglages lui réservent.
    //     Un cadre entoure la case de l'objet choisi, et son nom prend la couleur du choix. La rangée a une hauteur fixe,
    //     tirée des réglages : le panneau ne saute pas quand le choix change ;
    //   - la ligne du répertoire : « Répertoire : 10 sur 15 » ;
    //   - la ligne des touches qui changent le choix, tirées des liaisons, quand il y a au moins deux objets.
    // Sans objet, les trois blocs se cachent : l'écran est celui d'une run sans objet gardé. Les tailles, en unités de la
    // toile, et les couleurs de la rangée viennent des réglages du butin ; celles des textes, des réglages du temps, comme
    // le reste de l'écran. Rien ne reçoit d'entrée.
    public sealed class RangeeDesObjetsGardes
    {
        public const string PHRASE_DU_REPERTOIRE = "Répertoire : {0} sur {1}";
        public const string PHRASE_DU_CHOIX = "{0} : changer l'objet gardé";

        // Le haut, au milieu : là où une place et ses parties s'ancrent et pivotent.
        static readonly Vector2 HAUT_MILIEU = new Vector2(new Rect(0, 0, 1, 1).center.x, 1);

        readonly ReglagesDuTemps temps;
        readonly ReglagesDuButin butin;
        readonly RectTransform bloc;
        readonly Text repertoire;
        readonly Text touches;
        readonly List<RectTransform> places = new List<RectTransform>();
        readonly List<Image> cadres = new List<Image>();
        readonly List<Image> cases = new List<Image>();
        readonly List<Text> noms = new List<Text>();
        // Ce que la rangée montre : tant que rien n'en change, elle n'est pas refaite.
        readonly List<Objet> montres = new List<Objet>();
        Objet choixMontre;
        string repertoireMontre, touchesMontrees;

        // Le bloc de la rangée, dans la pile du panneau ; ses places sont dedans.
        public RectTransform Bloc => bloc;
        public Text Repertoire => repertoire;
        public Text Touches => touches;
        // Les objets montrés, dans l'ordre de la rangée.
        public IReadOnlyList<Objet> Objets => montres;
        // Le rang de l'objet choisi dans la rangée ; -1 sans choix.
        public int IndiceDuChoix => choixMontre == null ? -1 : montres.IndexOf(choixMontre);
        public bool Visible => bloc.gameObject.activeSelf;
        // Les places, cadres, cases et noms montrés : un par objet de la rangée.
        public IReadOnlyList<RectTransform> Places => places.GetRange(0, montres.Count);
        public IReadOnlyList<Image> Cadres => cadres.GetRange(0, montres.Count);
        public IReadOnlyList<Image> Cases => cases.GetRange(0, montres.Count);
        public IReadOnlyList<Text> Noms => noms.GetRange(0, montres.Count);

        // La hauteur de la rangée, en unités de la toile : le cadre, l'écart sous lui, puis les rangées du nom.
        public static float Hauteur(ReglagesDuButin butin) =>
            butin.coteDUneCaseGardee + (butin.epaisseurDuCadreDuChoix + butin.epaisseurDuCadreDuChoix) + butin.ecartSousLaCaseGardee + butin.rangeesDuNomGarde * butin.hauteurDUneRangeeDuNomGarde;

        // La largeur de `n` places côte à côte, en unités de la toile.
        public static float Largeur(ReglagesDuButin butin, int n) =>
            n <= 0 ? 0 : n * butin.largeurDUnePlaceGardee + (n - 1) * butin.ecartEntreLesPlacesGardees;

        // Pose les trois blocs au bout de la pile `pile`, cachés.
        public RangeeDesObjetsGardes(Transform pile, ReglagesDuTemps temps, ReglagesDuButin butin)
        {
            this.temps = temps;
            this.butin = butin;
            bloc = new GameObject("Rangée des objets gardés", typeof(RectTransform), typeof(LayoutElement)).GetComponent<RectTransform>();
            bloc.SetParent(pile, false);
            var hauteur = bloc.GetComponent<LayoutElement>();
            hauteur.minHeight = hauteur.preferredHeight = Hauteur(butin);
            hauteur.flexibleHeight = 0;
            repertoire = Ecrire("Répertoire", pile, temps.tailleDuTexteDeLEcran, temps.couleurDuTexte, TextAnchor.MiddleCenter);
            touches = Ecrire("Touches du choix", pile, temps.tailleDeLAide, temps.couleurDesPhrases, TextAnchor.MiddleCenter);
            Cacher();
        }

        // Montre `objets` (le choix entouré), le compte du répertoire et les touches du choix ; sans objet, cache tout.
        public void Montrer(IReadOnlyList<Objet> objets, Objet choix, int connus, int total, string touchesDuChoix)
        {
            if (objets == null || objets.Count == 0)
            {
                Cacher();
                return;
            }
            string ligne = string.Format(PHRASE_DU_REPERTOIRE, connus, total);
            string phrase = objets.Count > 1 ? string.Format(PHRASE_DU_CHOIX, touchesDuChoix) : "";
            if (Visible && ReferenceEquals(choix, choixMontre) && ligne == repertoireMontre && phrase == touchesMontrees && Memes(objets)) return;

            montres.Clear();
            montres.AddRange(objets);
            choixMontre = choix;
            repertoireMontre = ligne;
            touchesMontrees = phrase;
            while (places.Count < montres.Count) AjouterUnePlace();
            float pas = butin.largeurDUnePlaceGardee + butin.ecartEntreLesPlacesGardees;
            for (int i = 0; i < places.Count; i++)
            {
                bool montree = i < montres.Count;
                places[i].gameObject.SetActive(montree);
                if (!montree) continue;
                var objet = montres[i];
                bool choisi = ReferenceEquals(objet, choix);
                places[i].anchoredPosition = new Vector2((i - (montres.Count - 1) * HAUT_MILIEU.x) * pas, 0);
                cases[i].color = CouleurDe(objet.Rarete);
                cadres[i].enabled = choisi;
                noms[i].text = TextesDuButin.NomALEcran(objet);
                noms[i].color = choisi ? temps.couleurDuChoix : temps.couleurDesPhrases;
            }
            repertoire.text = ligne;
            touches.text = phrase;
            bloc.gameObject.SetActive(true);
            repertoire.gameObject.SetActive(true);
            touches.gameObject.SetActive(phrase.Length > 0);
        }

        // Cache la rangée, la ligne du répertoire et celle des touches.
        public void Cacher()
        {
            montres.Clear();
            choixMontre = null;
            repertoireMontre = touchesMontrees = null;
            bloc.gameObject.SetActive(false);
            repertoire.gameObject.SetActive(false);
            touches.gameObject.SetActive(false);
        }

        bool Memes(IReadOnlyList<Objet> objets)
        {
            if (objets.Count != montres.Count) return false;
            for (int i = 0; i < objets.Count; i++)
                if (!ReferenceEquals(objets[i], montres[i])) return false;
            return true;
        }

        Color CouleurDe(Rarete rarete)
        {
            var couleurs = butin.couleursDesRaretes;
            int i = (int)rarete;
            return couleurs != null && i < couleurs.Length ? couleurs[i] : butin.couleurDUneCaseVide;
        }

        // Une place de plus, au bout de la rangée : son cadre, sa case par-dessus, son nom dessous.
        void AjouterUnePlace()
        {
            float cadre = butin.coteDUneCaseGardee + (butin.epaisseurDuCadreDuChoix + butin.epaisseurDuCadreDuChoix);
            var place = new GameObject("Place " + places.Count, typeof(RectTransform)).GetComponent<RectTransform>();
            place.SetParent(bloc, false);
            Ancrer(place, new Vector2(butin.largeurDUnePlaceGardee, Hauteur(butin)), Vector2.zero);

            var contour = new GameObject("Cadre du choix", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            contour.transform.SetParent(place, false);
            Ancrer(contour.rectTransform, new Vector2(cadre, cadre), Vector2.zero);
            contour.color = butin.couleurDuCadreDuChoix;
            contour.raycastTarget = false;

            var carre = new GameObject("Case", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            carre.transform.SetParent(place, false);
            Ancrer(carre.rectTransform, new Vector2(butin.coteDUneCaseGardee, butin.coteDUneCaseGardee), new Vector2(0, -butin.epaisseurDuCadreDuChoix));
            carre.raycastTarget = false;

            var nom = Ecrire("Nom", place, temps.tailleDeLAide, temps.couleurDesPhrases, TextAnchor.UpperCenter);
            Ancrer(nom.rectTransform, new Vector2(butin.largeurDUnePlaceGardee, butin.rangeesDuNomGarde * butin.hauteurDUneRangeeDuNomGarde),
                new Vector2(0, -(cadre + butin.ecartSousLaCaseGardee)));

            places.Add(place);
            cadres.Add(contour);
            cases.Add(carre);
            noms.Add(nom);
        }

        // Ancre `rect` en haut au milieu de son parent, de taille `taille`, son haut à `position` du haut du parent.
        static void Ancrer(RectTransform rect, Vector2 taille, Vector2 position)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = HAUT_MILIEU;
            rect.sizeDelta = taille;
            rect.anchoredPosition = position;
        }

        // Un texte, qui revient à la ligne dans sa largeur.
        static Text Ecrire(string nom, Transform parent, int taille, Color couleur, TextAnchor alignement)
        {
            var texte = new GameObject(nom, typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            texte.transform.SetParent(parent, false);
            texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            texte.fontSize = taille;
            texte.color = couleur;
            texte.alignment = alignement;
            texte.horizontalOverflow = HorizontalWrapMode.Wrap;
            texte.verticalOverflow = VerticalWrapMode.Overflow;
            texte.raycastTarget = false;
            return texte;
        }
    }
}
