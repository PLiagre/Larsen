using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Tout tient en 1280 × 800, l'écran du Steam Deck : les rectangles de l'interface, les écrans modaux, et la taille des
    // textes. Chaque rectangle sort de la fonction de son écran, sur les réglages livrés, jamais d'un chiffre recopié.
    //   - Les rectangles, par état de la run, ne se coupent pas et ne sortent pas de l'écran. `Coupes` liste les paires qui se
    //     coupent et les rectangles qui sortent ; une liste vide est une faute, car elle ne prouve rien. Ce qui est affiché à
    //     chaque état :
    //       - le départ : la Vie, l'Ultime, le bandeau, la rangée du combo, les cases, la bourse et le panneau des commandes
    //         entier, qui n'est entier qu'avant le départ de la run ;
    //       - le combat : les mêmes, avec le rappel replié du panneau à la place du panneau entier ;
    //       - le seuil, salle nettoyée : l'interface du combat, les mots des deux portes (placés par `MotsDesPortes.Placer`, le
    //         héros au seuil puis à sa place de départ) et, le héros sur le seuil seulement, la carte de l'objet au sol ;
    //       - la halte : l'interface du combat et l'étal (la forme de chaque objet projetée par la caméra du héros), le héros à
    //         sa place de départ puis devant chaque objet, la carte ne se montrant que devant un objet ;
    //       - le boss : l'interface du combat, la barre du boss et le mot de la porte du boss, placé sur une interface qui
    //         porte la barre.
    //   - Les écrans modaux couvrent l'interface du dessous par conception : leur panneau tient dans la toile, et leurs lignes
    //     ne se coupent pas et tiennent dans le panneau. La mort et la fin, au pire de leurs textes ; la pause, par les
    //     contrôles de `EcranDuTempsTests` : le panneau des lignes, emplacements du butin compris, et la page des commandes.
    //   - La taille d'un texte, en pixels à 800 de haut : son `fontSize` et chaque balise `<size=N>` de son texte, fois
    //     l'échelle de sa toile. Le calcul est pur, prouvé seul ; il est joué sur les textes montrés à chaque état dans
    //     `TrancheEn1280x800TextesTests`.
    // Les contrôles savent échouer : une carte posée sur la Vie, une liste vide, un texte de 11 pixels, un texte de 14 pixels
    // sous une toile qui suit la hauteur à 1080, un panneau trop étroit.
    public class TrancheEn1280x800Tests
    {
        internal const int LARGEUR = 1280, HAUTEUR = 800;
        const string CHEMIN_DE_L_AFFICHAGE = "Assets/Larsen/Affichage/Resources/ReglagesDeLAffichage.asset";

        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuButin butin;
        ReglagesDeLaRun reglagesDeLaRun;
        ReglagesDuBoss reglagesDuBoss;
        int emplacements;
        readonly List<PlaceDesEcransDeLaRunTests> aides = new List<PlaceDesEcransDeLaRunTests>();
        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            reglagesDuBoss = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(PlaceDeLaBarreDuBossTests.CHEMIN_DES_REGLAGES_DU_BOSS);
            Assert.That(reglagesDuBoss, Is.Not.Null, "les réglages du boss ne sont pas à " + PlaceDeLaBarreDuBossTests.CHEMIN_DES_REGLAGES_DU_BOSS);
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            emplacements = Butin.Lire(texte.text).Emplacements.Count;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var aide in aides) aide.Ranger();
            aides.Clear();
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            Object.DestroyImmediate(reglagesDuHeros);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(couches);
        }

        // ------------------------------- les rectangles qui se coupent

        // Ce que les rectangles font de faux sur un écran de `largeur` × `hauteur` : un rectangle sans taille, un rectangle qui
        // sort de l'écran, deux rectangles qui se coupent (se toucher par un bord n'est pas se couper). Une liste vide est une
        // faute : elle ne prouve rien.
        internal static List<string> Coupes(IEnumerable<(string nom, Rect rect)> rectangles, int largeur, int hauteur)
        {
            var fautes = new List<string>();
            var liste = rectangles != null ? rectangles.ToList() : new List<(string nom, Rect rect)>();
            if (liste.Count == 0)
            {
                fautes.Add("aucun rectangle : la preuve ne prouve rien");
                return fautes;
            }
            var jugeables = new List<(string nom, Rect rect)>();
            foreach (var (nom, rect) in liste)
            {
                if (!(rect.width > 0) || !(rect.height > 0))
                {
                    fautes.Add(nom + " n'a pas de taille " + rect + " : la preuve ne prouve rien");
                    continue;
                }
                if (rect.xMin < 0 || rect.yMin < 0 || rect.xMax > largeur || rect.yMax > hauteur)
                    fautes.Add(nom + " " + rect + " sort de l'écran de " + largeur + " × " + hauteur);
                jugeables.Add((nom, rect));
            }
            for (int i = 0; i < jugeables.Count; i++)
                for (int j = i + 1; j < jugeables.Count; j++)
                    if (jugeables[i].rect.Overlaps(jugeables[j].rect))
                        fautes.Add(jugeables[i].nom + " " + jugeables[i].rect + " coupe " + jugeables[j].nom + " " + jugeables[j].rect);
            return fautes;
        }

        // Le rectangle du panneau des commandes entier, tiré des rangées des liaisons livrées et des réglages du héros.
        Rect PanneauEntier()
        {
            using (var heros = new EntreesDuHeros())
            using (var pause = new EntreesDuTemps())
                return PanneauDesCommandes.Rectangle(reglagesDuHeros, LegendesDesCommandes.Rangees(heros, pause, AttaqueDuHeros.CoupsDeLaSuite(reglagesDuHeros), FamilleDAppareil.Lettres, touche => touche));
        }

        // Les rectangles qui se montrent à tous les états : la Vie, l'Ultime, le bandeau, la rangée du combo, les cases et
        // la bourse.
        List<(string nom, Rect rect)> InterfaceDuHaut()
        {
            var liste = CompteurDuComboTests.ZonesDuHaut(reglagesDuHeros, LARGEUR, HAUTEUR).Select(z => (z.nom, z.zone)).ToList();
            liste.Add(("la rangée du combo", CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, HAUTEUR)));
            liste.Add(("les cases", EmplacementsDuHeros.Rectangle(butin, reglagesDuHeros, couches, emplacements, HAUTEUR)));
            liste.Add(("le compteur de la bourse", BourseDuHeros.Rectangle(reglagesDeLaRun, butin, reglagesDuHeros, couches, emplacements, HAUTEUR)));
            return liste;
        }

        // Avant le départ de la run, le panneau des commandes se montre entier.
        List<(string nom, Rect rect)> InterfaceDuDepart()
        {
            var liste = InterfaceDuHaut();
            liste.Add(("le panneau des commandes", PanneauEntier()));
            return liste;
        }

        // La run partie (le combat, le seuil, la halte, le boss), le panneau se replie sur son rappel.
        List<(string nom, Rect rect)> InterfaceDuCombat()
        {
            var liste = InterfaceDuHaut();
            liste.Add(("le rappel du panneau", PanneauDesCommandes.RectangleDuRappel(reglagesDuHeros)));
            return liste;
        }

        PlaceDesEcransDeLaRunTests Aide()
        {
            var aide = new PlaceDesEcransDeLaRunTests();
            aide.Preparer();
            aides.Add(aide);
            return aide;
        }

        static void SansFaute(List<string> fautes, string etat)
        {
            Assert.That(fautes, Is.Empty, etat + ", à " + LARGEUR + " × " + HAUTEUR + " :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void AuDepartLInterfaceEtLePanneauEntierNeSeCoupentNiNeSortentDeLEcran()
        {
            var liste = InterfaceDuDepart();
            var noms = liste.Select(r => r.nom).ToList();
            Assert.That(noms, Does.Contain("le panneau des commandes"), "le panneau entier n'est pas dans l'interface du départ : la preuve ne prouve rien");
            Assert.That(noms, Does.Not.Contain("le rappel du panneau"), "le rappel se montre avec le panneau entier");
            Assert.That(liste, Has.Count.EqualTo(7), "l'interface du départ n'a pas ses sept rectangles : " + string.Join(", ", noms));
            SansFaute(Coupes(liste, LARGEUR, HAUTEUR), "au départ");
        }

        [Test]
        public void EnCombatLInterfaceAvecLeRappelReplieNeSeCoupeNiNeSortDeLEcran()
        {
            var liste = InterfaceDuCombat();
            var noms = liste.Select(r => r.nom).ToList();
            Assert.That(noms, Does.Contain("le rappel du panneau"), "le rappel n'est pas dans l'interface du combat : la preuve ne prouve rien");
            Assert.That(noms, Does.Not.Contain("le panneau des commandes"), "le panneau entier se montre avec la run partie");
            Assert.That(liste, Has.Count.EqualTo(7), "l'interface du combat n'a pas ses sept rectangles : " + string.Join(", ", noms));
            SansFaute(Coupes(liste, LARGEUR, HAUTEUR), "en combat");
        }

        // Salle nettoyée, les deux portes ouvertes ont chacune leur mot ; le héros sur le seuil, la carte de l'objet au sol se
        // montre. Le héros à sa place de départ, la carte est cachée : seuls les mots comptent.
        [Test]
        public void AuSeuilLesMotsDesDeuxPortesEtLaCarteNeCoupentRienNiNeSortentDeLEcran()
        {
            var aide = Aide();
            var fautes = new List<string>();
            int mots = 0;
            foreach (bool auSeuil in new[] { true, false })
            {
                string ou = auSeuil ? "le héros au seuil" : "le héros à sa place de départ";
                aide.SurLaScene(LARGEUR, HAUTEUR, auSeuil, (vue, salle, pivot, autour) =>
                {
                    var places = aide.PlacesDesMots(vue, salle, LARGEUR, HAUTEUR);
                    if (auSeuil) Assert.That(places, Has.Count.EqualTo(2), "au seuil, un mot n'a pas trouvé sa place à " + LARGEUR + " × " + HAUTEUR);
                    var liste = InterfaceDuCombat();
                    for (int i = 0; i < places.Count; i++) liste.Add(("le mot de la porte " + i, places[i]));
                    if (auSeuil) liste.Add(("la carte de l'objet au sol", CarteDuButin.Rectangle(butin, LARGEUR, HAUTEUR)));
                    mots += places.Count;
                    fautes.AddRange(Coupes(liste, LARGEUR, HAUTEUR).Select(f => ou + " : " + f));
                });
            }
            Assert.That(mots, Is.GreaterThanOrEqualTo(2), "aucun mot de porte placé : la preuve ne prouve rien");
            SansFaute(fautes, "au seuil");
        }

        // À la halte, la carte se montre devant un objet de l'étal : le héros est à sa place de départ (sans carte) puis devant
        // chaque objet (avec la carte), et la caméra le suit.
        [Test]
        public void ALaHalteLEtalEtSaCarteNeCoupentRienNiNeSortentDeLEcran()
        {
            Assert.That(emplacements, Is.GreaterThan(0), "le butin n'a aucun emplacement : la preuve ne prouve rien");
            var aide = Aide();
            var fautes = new List<string>();
            int formes = 0;
            for (int devant = -1; devant < emplacements; devant++)
            {
                int ici = devant;
                string ou = ici < 0 ? "le héros à sa place de départ" : "le héros devant l'objet " + ici;
                aide.SurLaScene(LARGEUR, HAUTEUR, (salle, seuil, depart) => aide.PlaceDuHeros(salle, depart, ici), (vue, salle, depart, pivot, autour) =>
                {
                    var places = aide.PlacesDeLEtal(salle, depart);
                    Assert.That(places, Has.Count.EqualTo(emplacements), "l'étal n'a pas un objet par emplacement");
                    var liste = InterfaceDuCombat();
                    for (int i = 0; i < places.Count; i++) liste.Add(("l'objet " + i + " de l'étal", aide.RectangleDUneForme(vue, places[i], LARGEUR, HAUTEUR)));
                    if (ici >= 0) liste.Add(("la carte de l'objet de l'étal", CarteDuButin.Rectangle(butin, LARGEUR, HAUTEUR)));
                    formes += places.Count;
                    fautes.AddRange(Coupes(liste, LARGEUR, HAUTEUR).Select(f => ou + " : " + f));
                });
            }
            Assert.That(formes, Is.EqualTo(emplacements * (emplacements + 1)), "toutes les formes de l'étal n'ont pas été vues : la preuve ne prouve rien");
            SansFaute(fautes, "à la halte");
        }

        // La halte qui précède le boss n'a qu'une porte, vers lui. Le mot de cette porte est placé sur l'interface qui porte la
        // barre du boss, comme le jeu la compose pendant le combat du boss.
        [Test]
        public void AuBossLaBarreEtLeMotDeLaPorteDuBossNeCoupentRienNiNeSortentDeLEcran()
        {
            Assert.That(reglagesDuBoss.largeurDeLaBarre, Is.GreaterThan(0), "la barre n'a pas de largeur : la preuve ne prouve rien");
            Assert.That(MotsDesPortes.Mot(PorteDeRun.VersLeBoss), Is.EqualTo(MotsDesPortes.MOT_DU_BOSS), "la porte du boss ne dit pas « boss »");
            var aide = Aide();
            var fautes = new List<string>();
            int mots = 0;
            foreach (bool auSeuil in new[] { true, false })
            {
                string ou = auSeuil ? "le héros au seuil" : "le héros à sa place de départ";
                aide.SurLaScene(LARGEUR, HAUTEUR, auSeuil, (vue, salle, pivot, autour) =>
                {
                    var avecLaBarre = ReperesAuBord.RectanglesDeLInterface(reglagesDuHeros, couches, butin, emplacements, LARGEUR, HAUTEUR, reglagesDeLaRun, reglagesDuBoss);
                    bool place = MotsDesPortes.Placer(aide.PointDuMot(vue, salle.porte, LARGEUR, HAUTEUR), reglagesDeLaRun, avecLaBarre, LARGEUR, HAUTEUR, out var mot);
                    if (auSeuil) Assert.That(place, Is.True, "le mot de la porte du boss n'a pas de place à " + LARGEUR + " × " + HAUTEUR);
                    var liste = InterfaceDuCombat();
                    liste.Add(("la barre du boss", BarreDuBoss.Rectangle(reglagesDuBoss, LARGEUR, HAUTEUR)));
                    if (place)
                    {
                        liste.Add(("le mot de la porte du boss", mot));
                        mots++;
                    }
                    fautes.AddRange(Coupes(liste, LARGEUR, HAUTEUR).Select(f => ou + " : " + f));
                });
            }
            Assert.That(mots, Is.GreaterThanOrEqualTo(1), "aucun mot de la porte du boss placé : la preuve ne prouve rien");
            SansFaute(fautes, "au boss");
        }

        // Rouge d'abord : la carte posée sur la Vie est vue, et ce que `Coupes` voit se nomme ; une liste vide, un rectangle
        // sans taille et un rectangle hors de l'écran échouent aussi ; la carte à sa place livrée ne l'est pas.
        [Test]
        public void UneCartePoseeSurLaVieEstVueUneListeVideEchoueEtLaCarteLivreeNeLEstPas()
        {
            var carte = CarteDuButin.Rectangle(butin, LARGEUR, HAUTEUR);
            var livree = InterfaceDuCombat();
            livree.Add(("la carte", carte));
            SansFaute(Coupes(livree, LARGEUR, HAUTEUR), "la carte livrée");

            var vie = livree.First(r => r.nom == "la Vie").rect;
            var surLaVie = livree.Where(r => r.nom != "la carte").Concat(new[] { ("la carte", new Rect(vie.x, vie.y, carte.width, carte.height)) }).ToList();
            var fautes = Coupes(surLaVie, LARGEUR, HAUTEUR);
            Assert.That(fautes.Any(f => f.Contains("la carte") && f.Contains("la Vie") && f.Contains("coupe")), Is.True, "une carte posée sur la Vie n'est pas vue :\n" + string.Join("\n", fautes));

            var surLesCases = livree.Where(r => r.nom != "la carte").Concat(new[] { ("la carte", new Rect(livree.First(r => r.nom == "les cases").rect.position, carte.size)) }).ToList();
            Assert.That(Coupes(surLesCases, LARGEUR, HAUTEUR).Any(f => f.Contains("la carte") && f.Contains("les cases")), Is.True, "une carte posée sur les cases n'est pas vue");

            Assert.That(Coupes(new List<(string nom, Rect rect)>(), LARGEUR, HAUTEUR), Is.Not.Empty, "une liste vide passe : le contrôle ne prouve rien");
            Assert.That(Coupes(null, LARGEUR, HAUTEUR), Is.Not.Empty, "une liste absente passe : le contrôle ne prouve rien");
            Assert.That(Coupes(livree.Concat(new[] { ("un rectangle sans taille", Rect.zero) }), LARGEUR, HAUTEUR).Any(f => f.Contains("sans taille")), Is.True, "un rectangle sans taille passe");
            var dehors = livree.Where(r => r.nom != "la carte").Concat(new[] { ("la carte", new Rect(LARGEUR - carte.width / 2, carte.y, carte.width, carte.height)) });
            Assert.That(Coupes(dehors, LARGEUR, HAUTEUR).Any(f => f.Contains("sort de l'écran")), Is.True, "une carte qui sort de l'écran n'est pas vue");
            var voisins = new[] { ("à gauche", new Rect(0, 0, 10, 10)), ("à droite", new Rect(10, 0, 10, 10)) };
            Assert.That(Coupes(voisins, LARGEUR, HAUTEUR), Is.Empty, "deux rectangles qui se touchent par un bord se coupent");
        }

        // ------------------------------- les écrans modaux

        // Ce que le panneau modal `cadre` fait de faux dans une toile de `toile` unités : un panneau sans taille ou plus
        // grand que la toile, le nombre de textes montrés, un texte vide, qui sort du panneau, plus haut que sa boîte, qui
        // revient à la ligne, ou qui chevauche son voisin. Un bloc de `blocs` (la rangée des objets gardés) compte comme une
        // bande de la pile : il tient dans le panneau et ne chevauche aucun texte ; il n'entre ni dans le compte des textes
        // ni dans les contrôles de texte.
        internal static List<string> FautesDuPanneau(string quoi, RectTransform cadre, IReadOnlyList<Text> textes, int attendus, Vector2 toile, IEnumerable<RectTransform> blocs = null)
        {
            var fautes = new List<string>();
            LayoutRebuilder.ForceRebuildLayoutImmediate(cadre);
            var mesure = cadre.rect;
            if (!(mesure.width > 0) || !(mesure.height > 0))
            {
                fautes.Add(quoi + " : le panneau n'a pas de taille " + mesure + " : ses textes ne sont pas mis en page");
                return fautes;
            }
            if (mesure.width > toile.x) fautes.Add(quoi + " : le panneau, large de " + mesure.width + ", déborde la toile, large de " + toile.x);
            if (mesure.height > toile.y) fautes.Add(quoi + " : le panneau, haut de " + mesure.height + ", déborde la toile, haute de " + toile.y);
            if (textes.Count != attendus) fautes.Add(quoi + " : le panneau montre " + textes.Count + " textes, il en faut " + attendus);
            var coins = new Vector3[4];
            var bandes = new List<(string nom, float haut, float bas)>();
            foreach (var texte in textes)
            {
                if (string.IsNullOrEmpty(texte.text)) fautes.Add(quoi + " : " + texte.name + " est vide");
                texte.rectTransform.GetWorldCorners(coins);
                foreach (var coin in coins)
                {
                    var dansLePanneau = (Vector2)cadre.InverseTransformPoint(coin);
                    if (dansLePanneau.x < mesure.xMin - 0.5f || dansLePanneau.x > mesure.xMax + 0.5f || dansLePanneau.y < mesure.yMin - 0.5f || dansLePanneau.y > mesure.yMax + 0.5f)
                    {
                        fautes.Add(quoi + " : " + texte.name + " sort du panneau " + mesure);
                        break;
                    }
                }
                if (texte.preferredHeight > texte.rectTransform.rect.height + 0.5f)
                    fautes.Add(quoi + " : " + texte.name + " déborde en hauteur : " + texte.text);
                if (texte.preferredWidth > texte.rectTransform.rect.width)
                    fautes.Add(quoi + " : " + texte.name + " revient à la ligne : " + texte.text);
                bandes.Add((texte.name, cadre.InverseTransformPoint(coins[1]).y, cadre.InverseTransformPoint(coins[0]).y));
            }
            foreach (var bloc in blocs ?? Enumerable.Empty<RectTransform>())
            {
                bloc.GetWorldCorners(coins);
                foreach (var coin in coins)
                {
                    var dansLePanneau = (Vector2)cadre.InverseTransformPoint(coin);
                    if (dansLePanneau.x < mesure.xMin - 0.5f || dansLePanneau.x > mesure.xMax + 0.5f || dansLePanneau.y < mesure.yMin - 0.5f || dansLePanneau.y > mesure.yMax + 0.5f)
                    {
                        fautes.Add(quoi + " : " + bloc.name + " sort du panneau " + mesure);
                        break;
                    }
                }
                bandes.Add((bloc.name, cadre.InverseTransformPoint(coins[1]).y, cadre.InverseTransformPoint(coins[0]).y));
            }
            bandes.Sort((a, b) => b.haut.CompareTo(a.haut));
            for (int i = 1; i < bandes.Count; i++)
                if (bandes[i].haut > bandes[i - 1].bas + 0.5f)
                    fautes.Add(quoi + " : " + bandes[i].nom + " chevauche " + bandes[i - 1].nom);
            return fautes;
        }

        // Les quatre coins de `enfant` tiennent dans le rectangle de `repere`, à une demi-unité près.
        static bool Tient(RectTransform repere, RectTransform enfant, Vector3[] coins)
        {
            var mesure = repere.rect;
            enfant.GetWorldCorners(coins);
            foreach (var coin in coins)
            {
                var dansLeRepere = (Vector2)repere.InverseTransformPoint(coin);
                if (dansLeRepere.x < mesure.xMin - 0.5f || dansLeRepere.x > mesure.xMax + 0.5f || dansLeRepere.y < mesure.yMin - 0.5f || dansLeRepere.y > mesure.yMax + 0.5f)
                    return false;
            }
            return true;
        }

        // Ce que la rangée des objets gardés `rangee`, posée dans le panneau `cadre`, fait de faux : une rangée cachée ou sans
        // objet ou sans choix, un bloc qui sort du panneau, un nom vide, qui revient à la ligne, qui déborde en hauteur ou qui
        // sort du panneau, deux places qui se chevauchent, une place qui sort du bloc, un cadre allumé ailleurs que sur le
        // choix ou éteint sur lui.
        internal static List<string> FautesDeLaRangee(RangeeDesObjetsGardes rangee, RectTransform cadre)
        {
            var fautes = new List<string>();
            if (rangee == null)
            {
                fautes.Add("aucune rangée : la preuve ne prouve rien");
                return fautes;
            }
            if (!rangee.Visible || rangee.Objets.Count == 0)
            {
                fautes.Add("la rangée n'est pas montrée ou n'a aucun objet : la preuve ne prouve rien");
                return fautes;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(cadre);
            var coins = new Vector3[4];
            var bloc = rangee.Bloc;
            if (!Tient(cadre, bloc, coins)) fautes.Add("le bloc de la rangée sort du panneau " + cadre.rect);
            int choix = rangee.IndiceDuChoix;
            if (choix < 0) fautes.Add("aucun objet de la rangée n'est choisi : aucun cadre ne l'entoure");
            var places = rangee.Places;
            var cadres = rangee.Cadres;
            var noms = rangee.Noms;
            var bandes = new List<(string nom, float gauche, float droite)>();
            for (int i = 0; i < places.Count; i++)
            {
                string place = "la place " + i;
                var nom = noms[i];
                if (string.IsNullOrEmpty(nom.text)) fautes.Add(place + " : son nom est vide");
                if (nom.preferredWidth > nom.rectTransform.rect.width) fautes.Add(place + " : son nom revient à la ligne : " + nom.text);
                if (nom.preferredHeight > nom.rectTransform.rect.height + 0.5f) fautes.Add(place + " : son nom déborde en hauteur : " + nom.text);
                if (!Tient(cadre, nom.rectTransform, coins)) fautes.Add(place + " : son nom sort du panneau " + cadre.rect + " : " + nom.text);
                if (!Tient(bloc, places[i], coins)) fautes.Add(place + " sort du bloc de la rangée " + bloc.rect);
                places[i].GetWorldCorners(coins);
                bandes.Add((place, bloc.InverseTransformPoint(coins[0]).x, bloc.InverseTransformPoint(coins[2]).x));
                bool allume = cadres[i].enabled;
                if (allume && i != choix) fautes.Add(place + " : son cadre est allumé, alors que le choix est ailleurs");
                if (!allume && i == choix) fautes.Add(place + " : son cadre est éteint, alors que l'objet est choisi");
            }
            bandes.Sort((a, b) => a.gauche.CompareTo(b.gauche));
            for (int i = 1; i < bandes.Count; i++)
                if (bandes[i].gauche < bandes[i - 1].droite - 0.5f)
                    fautes.Add(bandes[i].nom + " chevauche " + bandes[i - 1].nom);
            return fautes;
        }

        // Les textes montrés du panneau `cadre`, sauf les noms de la rangée `rangee`, qui sont sous son bloc.
        internal static Text[] TextesSansLesNoms(RectTransform cadre, RangeeDesObjetsGardes rangee) =>
            cadre.GetComponentsInChildren<Text>(false).Where(t => !t.transform.IsChildOf(rangee.Bloc)).ToArray();

        // Un objet par emplacement du butin, dans l'ordre des emplacements, chacun au nom le plus long, tel que l'écran le dit,
        // de son emplacement.
        internal static List<Objet> ObjetsAuxNomsLesPlusLongs(Butin lu)
        {
            var objets = new List<Objet>();
            foreach (var emplacement in lu.Emplacements)
            {
                var plusLong = lu.Objets.Where(o => o.Emplacement == emplacement).OrderByDescending(o => TextesDuButin.NomALEcran(o).Length).FirstOrDefault();
                Assert.That(plusLong, Is.Not.Null, "l'emplacement « " + emplacement + " » n'a aucun objet : la preuve ne prouve rien");
                objets.Add(plusLong);
            }
            return objets;
        }

        // Montre dans `rangee` les trois objets aux noms les plus longs du fichier d'objets du jeu, le choix sur le deuxième,
        // le répertoire au plus grand (tous les objets connus), et les touches du choix tirées de `entrees`. Rend les objets.
        internal static List<Objet> MontrerTroisObjetsAuxNomsLesPlusLongs(RangeeDesObjetsGardes rangee, EntreesDuTemps entrees)
        {
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            var lu = Butin.Lire(texte.text);
            var objets = ObjetsAuxNomsLesPlusLongs(lu);
            Assert.That(objets, Has.Count.EqualTo(3), "le fichier d'objets du jeu n'a pas trois emplacements : la rangée n'est pas éprouvée sur trois objets");
            Assert.That(rangee, Is.Not.Null, "l'écran n'a pas de rangée des objets gardés : les réglages du butin ne sont pas reliés");
            rangee.Montrer(objets, objets[1], lu.Objets.Count, lu.Objets.Count, EcranDeMort.LigneDuChoix(entrees));
            Assert.That(rangee.Visible, Is.True, "la rangée n'est pas montrée");
            Assert.That(rangee.Objets, Has.Count.EqualTo(3), "la rangée ne montre pas ses trois objets");
            Assert.That(rangee.IndiceDuChoix, Is.EqualTo(1), "la rangée n'entoure pas l'objet choisi");
            return objets;
        }

        // Rouge d'abord : ce que `FautesDeLaRangee` voit sur une rangée montrée juste dans `cadre`. La rangée posée sur un panneau
        // six fois plus étroit, un cadre allumé sur un objet qui n'est pas le choix, le cadre du choix éteint, un nom vide, un
        // nom trois fois plus long, une rangée cachée sont tous vus. La rangée est cachée à la fin.
        static void LaRangeeFautiveEstVue(RangeeDesObjetsGardes rangee, RectTransform cadre)
        {
            Assert.That(FautesDeLaRangee(rangee, cadre), Is.Empty, "la rangée juste est vue fautive : le contrôle ne prouve rien");
            float large = cadre.rect.width;
            cadre.sizeDelta = new Vector2(large / 6, 0);
            var etroite = FautesDeLaRangee(rangee, cadre);
            Assert.That(etroite.Any(f => f.Contains("sort du bloc") || f.Contains("sort du panneau")), Is.True,
                "la rangée posée sur un panneau six fois plus étroit n'est pas vue hors du panneau :\n" + string.Join("\n", etroite));
            cadre.sizeDelta = new Vector2(large, 0);
            Assert.That(FautesDeLaRangee(rangee, cadre), Is.Empty, "la rangée n'est pas revenue à sa place avec le panneau");

            int choix = rangee.IndiceDuChoix;
            int autre = (choix + 1) % rangee.Objets.Count;
            rangee.Cadres[autre].enabled = true;
            Assert.That(FautesDeLaRangee(rangee, cadre).Any(f => f.Contains("allumé")), Is.True, "un cadre allumé sur un objet qui n'est pas le choix passe");
            rangee.Cadres[autre].enabled = false;
            rangee.Cadres[choix].enabled = false;
            Assert.That(FautesDeLaRangee(rangee, cadre).Any(f => f.Contains("éteint")), Is.True, "le cadre du choix éteint passe");
            rangee.Cadres[choix].enabled = true;

            var nom = rangee.Noms[0];
            string dit = nom.text;
            nom.text = "";
            Assert.That(FautesDeLaRangee(rangee, cadre).Any(f => f.Contains("vide")), Is.True, "un nom vide passe");
            nom.text = dit + " " + dit + " " + dit;
            Assert.That(FautesDeLaRangee(rangee, cadre).Any(f => f.Contains("revient à la ligne")), Is.True, "un nom trois fois plus long ne revient pas à la ligne");
            nom.text = dit;
            Assert.That(FautesDeLaRangee(rangee, cadre), Is.Empty, "la rangée n'est pas revenue à sa place avec ses noms");

            rangee.Cacher();
            Assert.That(FautesDeLaRangee(rangee, cadre), Is.Not.Empty, "une rangée cachée passe");
        }

        // Les contrôles du panneau avec la rangée : le bloc compte comme une bande, un compte de textes faux, un bloc hors du
        // panneau et deux blocs l'un sur l'autre sont vus.
        void LePanneauAvecLaRangeeEstJuge(string quoi, RectTransform cadre, RangeeDesObjetsGardes rangee, int attendus)
        {
            var textes = TextesSansLesNoms(cadre, rangee);
            var blocs = new[] { rangee.Bloc };
            SansFaute(FautesDuPanneau(quoi, cadre, textes, attendus, ToileDeLEcran(), blocs), quoi);
            SansFaute(FautesDeLaRangee(rangee, cadre), quoi + ", la rangée");

            Assert.That(FautesDuPanneau(quoi, cadre, textes, attendus + 1, ToileDeLEcran(), blocs), Is.Not.Empty, "un compte de textes faux passe");
            Assert.That(FautesDuPanneau(quoi, cadre, textes, attendus, ToileDeLEcran(), new[] { rangee.Bloc, rangee.Bloc }).Any(f => f.Contains("chevauche")), Is.True,
                "deux blocs l'un sur l'autre passent : un bloc ne compte pas comme une bande");
            var dehors = Poser(new GameObject("Bloc hors du panneau", typeof(RectTransform))).GetComponent<RectTransform>();
            dehors.SetParent(cadre.parent, false);
            dehors.sizeDelta = new Vector2(cadre.rect.width * 2, 10);
            Assert.That(FautesDuPanneau(quoi, cadre, textes, attendus, ToileDeLEcran(), new[] { dehors }).Any(f => f.Contains("Bloc hors du panneau sort du panneau")), Is.True,
                "un bloc plus large que le panneau passe");
        }

        Vector2 ToileDeLEcran() => new Vector2(LARGEUR * temps.hauteurDeReference / HAUTEUR, temps.hauteurDeReference);

        // Le pire de ce que l'écran de mort dit : la salle sur douze, le coup du nom d'ennemi ou de boss le plus long, le
        // meilleur combo à trois chiffres.
        [Test]
        public void LePanneauDeLEcranDeMortTientDansLaToileEtSesLignesDansLePanneau()
        {
            var noms = TroisEnnemisTests.CatalogueLivre().types.Select(t => t.nomALEcran).Append(reglagesDuBoss.nomALEcran).ToList();
            var plusLong = noms.OrderByDescending(n => n.Length).First();
            Assert.That(plusLong, Is.Not.Empty, "aucun nom d'ennemi : la preuve ne prouve rien");

            var objet = Poser(new GameObject("Écran de mort d'essai"));
            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            var corps = Poser(new GameObject("Héros d'essai"));
            var horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            var heros = corps.AddComponent<ControleDuHeros>();
            heros.reglages = reglagesDuHeros;
            heros.Recevoir(reglagesDuHeros.pointsDeVie, plusLong);
            Assert.That(heros.Tombe, Is.True, "le héros n'est pas tombé : l'écran ne s'ouvre pas");
            var mort = objet.AddComponent<EcranDeMort>();
            mort.horloge = horloge;
            mort.heros = heros;
            mort.Avancer(0, false, false);
            Assert.That(mort.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas");
            Assert.That(mort.Toile, Is.Not.Null, "l'écran de mort n'a pas de toile");
            Assert.That(mort.Toile.gameObject.activeSelf, Is.True, "la toile de l'écran de mort est éteinte");

            mort.Salle.text = string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, 12, 12);
            mort.Salle.gameObject.SetActive(true);
            mort.Meilleur.text = string.Format(EcranDeMort.PHRASE_DU_COMBO, 999);
            Assert.That(mort.Coup.text, Does.Contain(plusLong), "le coup ne nomme pas ce qui a frappé : le pire des textes n'est pas éprouvé");
            var cadre = mort.Panneau.rectTransform;
            var textes = mort.Panneau.GetComponentsInChildren<Text>(false);
            SansFaute(FautesDuPanneau("l'écran de mort", cadre, textes, 6, ToileDeLEcran()), "l'écran de mort");

            // Rouge d'abord : un panneau six fois plus étroit fait revenir une ligne à la ligne, un compte faux de textes échoue.
            float large = cadre.rect.width;
            cadre.sizeDelta = new Vector2(large / 6, 0);
            Assert.That(FautesDuPanneau("l'écran de mort étroit", cadre, textes, 6, ToileDeLEcran()).Any(f => f.Contains("revient à la ligne")), Is.True,
                "un panneau étroit ne fait pas revenir une ligne à la ligne : le contrôle ne prouve rien");
            cadre.sizeDelta = new Vector2(large, 0);
            Assert.That(FautesDuPanneau("l'écran de mort", cadre, textes, 7, ToileDeLEcran()), Is.Not.Empty, "un compte de textes faux passe");
            Assert.That(FautesDuPanneau("l'écran de mort", cadre, textes, 6, new Vector2(large - 1, 100)), Is.Not.Empty, "un panneau plus grand que la toile passe");
        }

        // Le pire de ce que l'écran de fin dit : douze salles, une durée longue, un meilleur combo à trois chiffres, avec puis
        // sans la ligne « Boss vaincu ».
        [Test]
        public void LePanneauDeLEcranDeFinTientDansLaToileEtSesLignesDansLePanneau()
        {
            var objet = Poser(new GameObject("Écran de fin d'essai"));
            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            var horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            var fin = objet.AddComponent<EcranDeFin>();
            fin.horloge = horloge;
            fin.Construire();
            Assert.That(fin.Toile, Is.Not.Null, "l'écran de fin n'a pas de toile");
            fin.Toile.gameObject.SetActive(true);
            fin.Actualiser();
            fin.Salles.text = string.Format(EcranDeFin.PHRASE_DES_SALLES, 12);
            fin.Duree.text = string.Format(EcranDeFin.PHRASE_DE_LA_DUREE, 123, 45);
            fin.Meilleur.text = string.Format(EcranDeFin.PHRASE_DU_COMBO, 999);
            var cadre = fin.Panneau.rectTransform;

            SansFaute(FautesDuPanneau("la run finie", cadre, fin.Panneau.GetComponentsInChildren<Text>(false), 6, ToileDeLEcran()), "l'écran de fin, la run finie");
            fin.LigneDuBoss.gameObject.SetActive(true);
            var textes = fin.Panneau.GetComponentsInChildren<Text>(false);
            SansFaute(FautesDuPanneau("la run finie sur un boss", cadre, textes, 7, ToileDeLEcran()), "l'écran de fin, sur un boss");

            // Rouge d'abord : un panneau six fois plus étroit fait revenir une ligne à la ligne.
            float large = cadre.rect.width;
            cadre.sizeDelta = new Vector2(large / 6, 0);
            Assert.That(FautesDuPanneau("l'écran de fin étroit", cadre, textes, 7, ToileDeLEcran()).Any(f => f.Contains("revient à la ligne")), Is.True,
                "un panneau étroit ne fait pas revenir une ligne à la ligne : le contrôle ne prouve rien");
        }

        // L'écran de mort avec la rangée des objets gardés, montrée au pire : trois objets aux noms les plus longs, le répertoire
        // au plus grand, la ligne des touches du choix entière. Le panneau, la rangée et ses lignes tiennent ; la rangée est un
        // bloc de la pile, entre le meilleur combo et le bouton.
        [Test]
        public void LePanneauDeLEcranDeMortAvecLaRangeeTientDansLaToileEtSesLignesDansLePanneau()
        {
            var noms = TroisEnnemisTests.CatalogueLivre().types.Select(t => t.nomALEcran).Append(reglagesDuBoss.nomALEcran).ToList();
            var plusLong = noms.OrderByDescending(n => n.Length).First();
            Assert.That(plusLong, Is.Not.Empty, "aucun nom d'ennemi : la preuve ne prouve rien");

            var objet = Poser(new GameObject("Écran de mort d'essai"));
            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            var corps = Poser(new GameObject("Héros d'essai"));
            var horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            var heros = corps.AddComponent<ControleDuHeros>();
            heros.reglages = reglagesDuHeros;
            heros.Recevoir(reglagesDuHeros.pointsDeVie, plusLong);
            Assert.That(heros.Tombe, Is.True, "le héros n'est pas tombé : l'écran ne s'ouvre pas");
            var mort = objet.AddComponent<EcranDeMort>();
            mort.horloge = horloge;
            mort.heros = heros;
            mort.reglagesDuButin = butin;
            mort.Avancer(0, false, false);
            Assert.That(mort.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas");
            Assert.That(mort.Toile.gameObject.activeSelf, Is.True, "la toile de l'écran de mort est éteinte");
            Assert.That(mort.Rangee, Is.Not.Null, "l'écran de mort n'a pas de rangée des objets gardés avec les réglages du butin");

            mort.Salle.text = string.Format(BandeauDeLArene.PHRASE_DE_LA_SALLE, 12, 12);
            mort.Salle.gameObject.SetActive(true);
            mort.Meilleur.text = string.Format(EcranDeMort.PHRASE_DU_COMBO, 999);
            MontrerTroisObjetsAuxNomsLesPlusLongs(mort.Rangee, mort.Entrees);
            var cadre = mort.Panneau.rectTransform;
            Assert.That(mort.Rangee.Bloc.GetSiblingIndex(), Is.GreaterThan(mort.Meilleur.rectTransform.GetSiblingIndex()), "la rangée est avant le meilleur combo");
            Assert.That(mort.Rangee.Bloc.GetSiblingIndex(), Is.LessThan(mort.Bouton.rectTransform.GetSiblingIndex()), "la rangée est après le bouton");

            // Les six textes d'avant, plus la ligne du répertoire et celle des touches ; les noms sont dans la rangée.
            LePanneauAvecLaRangeeEstJuge("l'écran de mort avec la rangée", cadre, mort.Rangee, 8);
            LaRangeeFautiveEstVue(mort.Rangee, cadre);
        }

        // L'écran de fin avec la rangée des objets gardés, montrée au pire, avec puis sans la ligne « Boss vaincu » : six ou sept
        // textes d'avant, plus la ligne du répertoire et celle des touches.
        [Test]
        public void LePanneauDeLEcranDeFinAvecLaRangeeTientDansLaToileEtSesLignesDansLePanneau()
        {
            var objet = Poser(new GameObject("Écran de fin d'essai"));
            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            var horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            var fin = objet.AddComponent<EcranDeFin>();
            fin.horloge = horloge;
            fin.reglagesDuButin = butin;
            fin.Construire();
            Assert.That(fin.Toile, Is.Not.Null, "l'écran de fin n'a pas de toile");
            fin.Toile.gameObject.SetActive(true);
            fin.Actualiser();
            Assert.That(fin.Rangee, Is.Not.Null, "l'écran de fin n'a pas de rangée des objets gardés avec les réglages du butin");
            fin.Salles.text = string.Format(EcranDeFin.PHRASE_DES_SALLES, 12);
            fin.Duree.text = string.Format(EcranDeFin.PHRASE_DE_LA_DUREE, 123, 45);
            fin.Meilleur.text = string.Format(EcranDeFin.PHRASE_DU_COMBO, 999);
            MontrerTroisObjetsAuxNomsLesPlusLongs(fin.Rangee, fin.Entrees);
            var cadre = fin.Panneau.rectTransform;
            Assert.That(fin.Rangee.Bloc.GetSiblingIndex(), Is.GreaterThan(fin.Meilleur.rectTransform.GetSiblingIndex()), "la rangée est avant le meilleur combo");
            Assert.That(fin.Rangee.Bloc.GetSiblingIndex(), Is.LessThan(fin.Bouton.rectTransform.GetSiblingIndex()), "la rangée est après le bouton");

            LePanneauAvecLaRangeeEstJuge("la run finie avec la rangée", cadre, fin.Rangee, 8);
            fin.LigneDuBoss.gameObject.SetActive(true);
            LePanneauAvecLaRangeeEstJuge("la run finie sur un boss avec la rangée", cadre, fin.Rangee, 9);
            LaRangeeFautiveEstVue(fin.Rangee, cadre);
        }

        // La pause, par les contrôles de `EcranDuTempsTests` : le panneau des lignes, avec ou sans l'équipement relié, puis la
        // page des commandes et des règles, avec ou sans l'équipement.
        void SurLaPause(Action<EcranDuTempsTests> verifier)
        {
            var essai = new EcranDuTempsTests();
            essai.Preparer();
            try
            {
                verifier(essai);
            }
            finally
            {
                essai.Ranger();
            }
        }

        [Test]
        public void LePanneauDesLignesDeLaPauseTientALEcran() => SurLaPause(e => e.LePanneauCouvreToutLeTexteEtTientALEcran(LARGEUR, HAUTEUR));

        [Test]
        public void LePanneauDeLaPauseAvecLesEmplacementsDuButinTientALEcran() => SurLaPause(e => e.AvecLEquipementLePanneauTientEncoreALEcran(LARGEUR, HAUTEUR));

        [Test]
        public void LaPageDesCommandesDeLaPauseTientALEcran() => SurLaPause(e => e.LesTextesDeLaPageTiennentALEcran(LARGEUR, HAUTEUR));

        [Test]
        public void LaPageDesCommandesDeLaPauseAvecLEquipementTientALEcran() => SurLaPause(e => e.AvecLEquipementLesTextesDeLaPageTiennentALEcran(LARGEUR, HAUTEUR));

        GameObject Poser(GameObject objet)
        {
            aDetruire.Add(objet);
            return objet;
        }

        // ------------------------------- la taille d'un texte

        static readonly Regex BALISE_DE_TAILLE = new Regex(@"<size\s*=\s*(\d+(?:[.,]\d+)?)\s*>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        // La plus petite taille, en pixels de la toile, d'un texte : son `fontSize` et chaque balise `<size=N>` de son contenu,
        // quand il lit le texte riche.
        internal static float PlusPetiteTailleDuTexte(int tailleDeLaPolice, string contenu, bool riche)
        {
            float plusPetite = tailleDeLaPolice;
            if (riche && contenu != null)
                foreach (Match balise in BALISE_DE_TAILLE.Matches(contenu))
                    plusPetite = Mathf.Min(plusPetite, float.Parse(balise.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture));
            return plusPetite;
        }

        // L'échelle d'une toile sur un écran de `hauteur` pixels de haut : le facteur d'une toile à pixels constants, la hauteur
        // sur la hauteur de référence d'une toile qui suit la hauteur. Tout autre réglage lève une exception qui le nomme : son
        // échelle n'est pas connue.
        internal static float EchelleDeLaToile(CanvasScaler.ScaleMode mode, float facteur, CanvasScaler.ScreenMatchMode miseEnCorrespondance, float correspondance, Vector2 reference, int hauteur)
        {
            switch (mode)
            {
                case CanvasScaler.ScaleMode.ConstantPixelSize:
                    return facteur;
                case CanvasScaler.ScaleMode.ScaleWithScreenSize:
                    if (miseEnCorrespondance != CanvasScaler.ScreenMatchMode.MatchWidthOrHeight || correspondance != 1 || !(reference.y > 0))
                        throw new InvalidOperationException("TAILLE DU TEXTE : une toile en " + mode + " (" + miseEnCorrespondance + ", correspondance " + correspondance.ToString(CultureInfo.InvariantCulture) + ", référence " + reference + ") n'a pas d'échelle connue à " + hauteur + " pixels de haut");
                    return hauteur / reference.y;
                default:
                    throw new InvalidOperationException("TAILLE DU TEXTE : une toile en " + mode + " n'a pas d'échelle connue à " + hauteur + " pixels de haut");
            }
        }

        // L'échelle de la toile `racine` : 1 sans `CanvasScaler`.
        internal static float EchelleDeLaToile(CanvasScaler echelle, int hauteur) =>
            echelle == null ? 1 : EchelleDeLaToile(echelle.uiScaleMode, echelle.scaleFactor, echelle.screenMatchMode, echelle.matchWidthOrHeight, echelle.referenceResolution, hauteur);

        // La plus petite taille d'un texte montré, en pixels d'écran de `hauteur` de haut : son nom, sa toile, sa taille.
        internal static (string nom, string toile, float taille) TailleVue(Text texte, int hauteur)
        {
            var racine = texte.GetComponentInParent<Canvas>().rootCanvas;
            float echelle = EchelleDeLaToile(racine.GetComponent<CanvasScaler>(), hauteur);
            int police = texte.resizeTextForBestFit ? Mathf.Min(texte.fontSize, texte.resizeTextMinSize) : texte.fontSize;
            string contenu = texte.text.Length > 30 ? texte.text.Substring(0, 30) + "…" : texte.text;
            return (texte.name + " « " + contenu.Replace('\n', ' ') + " »", racine.name, PlusPetiteTailleDuTexte(police, texte.text, texte.supportRichText) * echelle);
        }

        // Le texte le plus petit des textes vus ; faux quand il n'y en a aucun.
        internal static bool PlusPetit(IReadOnlyList<(string nom, string toile, float taille)> vus, out (string nom, string toile, float taille) petit)
        {
            petit = default;
            if (vus == null || vus.Count == 0) return false;
            petit = vus.OrderBy(v => v.taille).First();
            return true;
        }

        // Ce que les textes vus font de faux : aucun texte ramassé (la preuve ne prouve rien), une taille minimale non réglée,
        // un texte plus petit que la taille minimale. Le message nomme le texte le plus petit, sa toile et sa taille.
        internal static List<string> FautesDeTaille(IReadOnlyList<(string nom, string toile, float taille)> vus, float minimale)
        {
            var fautes = new List<string>();
            if (!(minimale > 0))
            {
                fautes.Add("la taille minimale du texte n'est pas réglée (" + minimale + ") : la preuve ne prouve rien");
                return fautes;
            }
            if (!PlusPetit(vus, out var petit))
            {
                fautes.Add("aucun texte ramassé : la preuve ne prouve rien");
                return fautes;
            }
            var sous = vus.Where(v => v.taille < minimale).OrderBy(v => v.taille).ToList();
            if (sous.Count == 0) return fautes;
            fautes.Add("le texte le plus petit est " + petit.nom + ", sur la toile « " + petit.toile + " » : " + petit.taille.ToString("0.0", CultureInfo.InvariantCulture)
                + " pixels, la taille minimale est " + minimale.ToString("0.0", CultureInfo.InvariantCulture) + " pixels");
            foreach (var v in sous.Skip(1))
                fautes.Add("  « " + v.nom + " », sur la toile « " + v.toile + " » : " + v.taille.ToString("0.0", CultureInfo.InvariantCulture) + " pixels");
            return fautes;
        }

        internal static float TailleMinimaleDuTexte()
        {
            var r = AssetDatabase.LoadAssetAtPath<ReglagesDeLAffichage>(CHEMIN_DE_L_AFFICHAGE);
            Assert.That(r, Is.Not.Null, "les réglages de l'affichage ne sont pas à " + CHEMIN_DE_L_AFFICHAGE);
            return r.tailleMinimaleDuTexte;
        }

        [Test]
        public void LaTailleMinimaleDuTexteEstReglee()
        {
            Assert.That(TailleMinimaleDuTexte(), Is.GreaterThan(0), "la taille minimale du texte n'est pas réglée : la preuve ne prouve rien");
        }

        [Test]
        public void AucunTexteRamasseEstUneFaute()
        {
            Assert.That(FautesDeTaille(new List<(string nom, string toile, float taille)>(), 12), Has.Some.Contains("aucun texte"));
            Assert.That(FautesDeTaille(null, 12), Is.Not.Empty);
            Assert.That(FautesDeTaille(new[] { ("un texte", "une toile", 20f) }, 0), Is.Not.Empty, "une taille minimale à 0 passe");
        }

        [Test]
        public void UnTexteDe11PixelsALEchelle1EstVuEtNomme()
        {
            var vus = new[] { ("grand", "toile A", 40f), ("petit", "toile B", PlusPetiteTailleDuTexte(11, "petit", true) * EchelleDeLaToile(null, HAUTEUR)) };
            var fautes = FautesDeTaille(vus, 12);
            Assert.That(fautes, Is.Not.Empty, "un texte de 11 pixels passe");
            Assert.That(fautes[0], Does.Contain("petit").And.Contain("toile B").And.Contain("11.0"), "la faute ne nomme pas le texte, sa toile et sa taille : " + fautes[0]);
            Assert.That(FautesDeTaille(new[] { ("juste", "toile", 12f) }, 12), Is.Empty, "un texte à la taille minimale est vu fautif");
        }

        [Test]
        public void UneBaliseDeTaillePlusPetiteDansUnTexteDe40EstVue()
        {
            Assert.That(PlusPetiteTailleDuTexte(40, "gros <size=10>petit</size> gros", true), Is.EqualTo(10f));
            Assert.That(PlusPetiteTailleDuTexte(40, "<size=30>a</size> <size=18>b</size>", true), Is.EqualTo(18f), "la plus petite des balises n'est pas retenue");
            Assert.That(PlusPetiteTailleDuTexte(40, "gros <size=10>petit</size>", false), Is.EqualTo(40f), "une balise compte quand le texte riche est coupé");
            Assert.That(PlusPetiteTailleDuTexte(40, "<size=60>énorme</size>", true), Is.EqualTo(40f), "une balise plus grande que la police compte");
            var fautes = FautesDeTaille(new[] { ("gros texte", "toile", PlusPetiteTailleDuTexte(40, "gros <size=10>petit</size>", true)) }, 12);
            Assert.That(fautes, Is.Not.Empty, "un <size=10> dans un texte de 40 passe");
            Assert.That(fautes[0], Does.Contain("10.0"));
        }

        [Test]
        public void UneToileQuiSuitLaHauteurA1080RetrecitUnTexteDe14Pixels()
        {
            var echelle = EchelleDeLaToile(CanvasScaler.ScaleMode.ScaleWithScreenSize, 1, CanvasScaler.ScreenMatchMode.MatchWidthOrHeight, 1, new Vector2(1920, 1080), HAUTEUR);
            Assert.That(echelle, Is.EqualTo(800f / 1080f).Within(1e-5f));
            float taille = PlusPetiteTailleDuTexte(14, "texte", true) * echelle;
            Assert.That(taille, Is.EqualTo(10.4f).Within(0.05f));
            var fautes = FautesDeTaille(new[] { ("texte", "toile de la pause", taille) }, 12);
            Assert.That(fautes, Is.Not.Empty, "un texte de 14 pixels sous une toile à 1080 passe");
            Assert.That(fautes[0], Does.Contain("toile de la pause").And.Contain("10.4"));
            Assert.That(EchelleDeLaToile(CanvasScaler.ScaleMode.ConstantPixelSize, 2, CanvasScaler.ScreenMatchMode.MatchWidthOrHeight, 0, Vector2.zero, HAUTEUR), Is.EqualTo(2f), "le facteur d'une toile à pixels constants n'est pas pris");
            Assert.That(EchelleDeLaToile(null, HAUTEUR), Is.EqualTo(1f), "une toile sans échelle n'est pas à 1");
        }

        [Test]
        public void UnReglageDeToileInconnuLeveUneExceptionQuiLeNomme()
        {
            var reference = new Vector2(1920, 1080);
            var physique = Assert.Throws<InvalidOperationException>(() => EchelleDeLaToile(CanvasScaler.ScaleMode.ConstantPhysicalSize, 1, CanvasScaler.ScreenMatchMode.MatchWidthOrHeight, 1, reference, HAUTEUR));
            Assert.That(physique.Message, Does.Contain("ConstantPhysicalSize"));
            var etendue = Assert.Throws<InvalidOperationException>(() => EchelleDeLaToile(CanvasScaler.ScaleMode.ScaleWithScreenSize, 1, CanvasScaler.ScreenMatchMode.Expand, 1, reference, HAUTEUR));
            Assert.That(etendue.Message, Does.Contain("Expand"));
            var largeur = Assert.Throws<InvalidOperationException>(() => EchelleDeLaToile(CanvasScaler.ScaleMode.ScaleWithScreenSize, 1, CanvasScaler.ScreenMatchMode.MatchWidthOrHeight, 0.5f, reference, HAUTEUR));
            Assert.That(largeur.Message, Does.Contain("0.5"));
        }
    }

    // La taille des textes montrés en 1280 × 800, à chaque état de la run, sur la scène de la run en essai : le départ, le
    // combat, le seuil, la halte, la halte du boss puis son combat, la mort, la fin, la pause et sa page des commandes.
    // Chaque état ramasse les textes `UnityEngine.UI.Text` actifs sous une toile allumée, vérifie que les textes de l'écran
    // qu'il doit montrer en font partie (un échantillon sans eux ne prouve rien), et exige que le plus petit, à la taille
    // qu'il a à l'écran, soit au moins `tailleMinimaleDuTexte`.
    public class TrancheEn1280x800TextesTests : RunEnSceneEnEssai
    {
        const int L = TrancheEn1280x800Tests.LARGEUR, H = TrancheEn1280x800Tests.HAUTEUR;

        JaugeDeVie vie;
        JaugeDeLUltime ultime;
        CompteurDuCombo compteur;
        BandeauDeLArene bandeau;
        PanneauDesCommandes panneau;
        CarteDuButin carte;
        EcranDeMort mort;
        EcranDuTemps pause;
        Camera vueDuCompteur;
        float minimale;

        // Pose les écrans que la scène de base n'a pas : les jauges, le compteur du combo, le bandeau, le panneau des commandes,
        // la carte du butin, l'écran de mort et la pause, tous reliés au héros, à la salle, à la run et au boss de l'essai ;
        // l'écran de mort et l'écran de fin de la base reçoivent les réglages du butin, qui leur donnent la rangée des objets
        // gardés.
        void Monter()
        {
            minimale = TrancheEn1280x800Tests.TailleMinimaleDuTexte();
            vie = Poser(new GameObject("Jauge de vie d'essai")).AddComponent<JaugeDeVie>();
            vie.heros = controle;
            vie.Fabriquer();
            ultime = Poser(new GameObject("Jauge de l'ultime d'essai")).AddComponent<JaugeDeLUltime>();
            ultime.heros = controle;
            ultime.Fabriquer();

            vueDuCompteur = Poser(new GameObject("Caméra du compteur")).AddComponent<Camera>();
            compteur = Poser(new GameObject("Compteur d'essai")).AddComponent<CompteurDuCombo>();
            compteur.combo = combo;
            compteur.heros = controle;
            compteur.vue = vueDuCompteur;
            VoirLeHeros();
            compteur.Fabriquer();

            bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
            bandeau.heros = controle;
            bandeau.salle = salle;
            bandeau.run = run;
            bandeau.boss = boss;
            bandeau.Fabriquer();

            panneau = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
            panneau.heros = controle;
            panneau.salle = salle;
            panneau.run = run;
            panneau.boss = boss;
            panneau.NomDeLaTouche = touche => touche.ToUpperInvariant();
            panneau.FamilleImposee = FamilleDAppareil.Lettres;
            panneau.Fabriquer();

            carte = Poser(new GameObject("Carte d'essai")).AddComponent<CarteDuButin>();
            carte.seuil = seuil;
            carte.reglages = reglagesDuButin;
            carte.marchand = marchand;
            carte.NomDeLaTouche = touche => touche.ToUpperInvariant();
            carte.Fabriquer();

            mort = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
            mort.horloge = horloge;
            mort.heros = controle;
            mort.combo = combo;
            mort.relance = relance;
            mort.run = run;
            mort.boss = boss;
            mort.reglagesDuButin = reglagesDuButin;
            fin.reglagesDuButin = reglagesDuButin;

            pause =Poser(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            pause.horloge = horloge;
            pause.heros = controle;
            pause.combo = combo;
            pause.equipement = equipement;
            pause.reglagesDuButin = reglagesDuButin;
            pause.run = run;
            pause.Quitter = () => { };

            mots.boss = boss;
            mots.PanneauDeLaScene = panneau;
        }

        // La caméra du compteur regarde le héros de dessus et de derrière : le nombre du combo est devant elle.
        void VoirLeHeros()
        {
            vueDuCompteur.transform.position = controle.transform.position + new Vector3(0, 12, -12);
            vueDuCompteur.transform.LookAt(controle.transform);
        }

        // Le héros porte trois objets, un par emplacement, dont un légendaire : à la fin de la run, la rangée des objets gardés
        // en montre trois. À faire une fois la run partie, qui adopte l'équipement du héros.
        void PorterTroisObjets()
        {
            var objets = new[] { Butin.Trouver("hache-du-grand-ampli"), Butin.Trouver("broigne-a-fusibles"), Butin.Trouver("perle-de-verre") };
            foreach (var objet in objets)
            {
                Assert.That(objet, Is.Not.Null, "un objet du jeu n'est pas dans le fichier d'objets");
                equipement.Echanger(objet.Emplacement, objet);
            }
            Assert.That(objets.Select(o => o.Emplacement).Distinct().Count(), Is.EqualTo(3), "les trois objets ne sont pas de trois emplacements");
            Assert.That(objets.Any(o => o.Rarete == Rarete.Legendaire), Is.True, "aucun des trois objets n'est légendaire");
            Assert.That(equipement.Equipement.Portes, Is.EquivalentTo(objets), "le héros ne porte pas les trois objets");
        }

        // Les textes de la rangée des objets gardés de l'écran `ecran`, qui doit la montrer avec trois objets : la ligne du
        // répertoire, celle des touches du choix, puis le nom de chaque objet.
        static Text[] TextesDeLaRangee(RangeeDesObjetsGardes rangee, string ecran)
        {
            Assert.That(rangee, Is.Not.Null, ecran + " n'a pas de rangée des objets gardés : ses réglages du butin ne sont pas reliés");
            Assert.That(rangee.Visible, Is.True, "la rangée des objets gardés de " + ecran + " n'est pas montrée");
            Assert.That(rangee.Objets, Has.Count.EqualTo(3), "la rangée des objets gardés de " + ecran + " ne montre pas les trois objets portés");
            return new[] { rangee.Repertoire, rangee.Touches }.Concat(rangee.Noms).ToArray();
        }

        // Une image de chaque écran, sur un écran de 1280 × 800.
        void Rafraichir()
        {
            VoirLeHeros();
            vie.Actualiser();
            ultime.Actualiser();
            compteur.Actualiser();
            bandeau.Actualiser();
            panneau.Actualiser();
            carte.Actualiser();
            cases.Actualiser();
            bourse.Actualiser();
            mots.Actualiser(L, H);
            mort.Avancer(0, false, false);
            fin.Avancer(0, false, false);
        }

        // Les textes actifs sous une toile allumée, dans tout ce que l'essai a posé : ni texte vide, ni texte éteint, ni
        // texte sous une toile éteinte.
        List<Text> TextesActifs()
        {
            var textes = new List<Text>();
            foreach (var objet in aDetruire.OfType<GameObject>())
            {
                if (objet == null) continue;
                foreach (var texte in objet.GetComponentsInChildren<Text>(false))
                {
                    if (textes.Contains(texte) || !texte.isActiveAndEnabled || string.IsNullOrEmpty(texte.text)) continue;
                    var toiles = texte.GetComponentsInParent<Canvas>(false);
                    if (toiles.Length == 0 || toiles.Any(t => !t.enabled)) continue;
                    textes.Add(texte);
                }
            }
            return textes;
        }

        // Les textes de `toile` montrés, qui doivent faire partie des textes ramassés.
        static IEnumerable<Text> DeLaToile(Canvas toile) =>
            toile != null ? toile.GetComponentsInChildren<Text>(false).Where(t => t.isActiveAndEnabled && !string.IsNullOrEmpty(t.text)) : Enumerable.Empty<Text>();

        // Les signes posés sur les boutons du panneau entier : les lettres et les noms des touches.
        IEnumerable<Text> SignesDuPanneau()
        {
            var signes = panneau.Icones.Where(i => i.signe != null).Select(i => i.signe).ToList();
            Assert.That(signes, Is.Not.Empty, "le panneau entier ne porte aucun signe : sa taille ne serait pas éprouvée");
            return signes;
        }

        // Le signe du bouton de la pause, sur la rangée repliée.
        Text SigneDuRappel() => panneau.IconesDuRappel.Select(i => i.signe).Single(s => s != null);

        // Ramasse les textes de l'état, vérifie que ceux de `attendus` y sont, et que le plus petit tient la taille minimale.
        void Verifier(string etat, params Text[] attendus)
        {
            Assert.That(attendus, Is.Not.Empty, etat + " : aucun texte attendu, la preuve ne prouve rien");
            var textes = TextesActifs();
            foreach (var attendu in attendus)
            {
                Assert.That(attendu, Is.Not.Null, etat + " : un écran attendu n'est pas fabriqué");
                Assert.That(textes, Does.Contain(attendu), etat + " : le texte « " + attendu.name + " » (" + attendu.text + ") n'est pas montré : la preuve ne le voit pas");
            }
            var vus = textes.Select(t => TrancheEn1280x800Tests.TailleVue(t, H)).ToList();
            TrancheEn1280x800Tests.PlusPetit(vus, out var petit);
            TestContext.WriteLine(etat + " : " + vus.Count + " textes, le plus petit est " + petit.nom + " sur « " + petit.toile + " » : "
                + petit.taille.ToString("0.0", CultureInfo.InvariantCulture) + " pixels");
            var fautes = TrancheEn1280x800Tests.FautesDeTaille(vus, minimale);
            Assert.That(fautes, Is.Empty, etat + ", à " + L + " × " + H + " :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void AuDepartLesTextesSontALaTailleMinimale()
        {
            Monter();
            Rafraichir();
            Assert.That(panneau.Visible, Is.True, "le panneau n'est pas entier avant le départ : l'état n'est pas le départ");
            Assert.That(bandeau.Visible, Is.True, "le bandeau ne dit rien au départ");
            Verifier("le départ", new[] { vie.MotVie, ultime.Mot, compteur.TexteFixe, bourse.Texte, bandeau.Texte }.Concat(SignesDuPanneau()).ToArray());
            // Rouge d'abord : le panneau entier porte un texte de la taille des réglages du héros, que l'échantillon contient.
            Assert.That(TextesActifs().Select(t => TrancheEn1280x800Tests.TailleVue(t, H).taille).Min(), Is.LessThanOrEqualTo(reglages.tailleDuTexteDuPanneau),
                "le texte du panneau n'est pas dans l'échantillon : la plus petite taille n'est pas éprouvée");
        }

        [Test]
        public void EnCombatLesTextesSontALaTailleMinimale()
        {
            Monter();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            long premier = (long)Math.Ceiling(atteint) + 1;
            GestesJustes(GESTES, premier);
            Image(premier + GESTES - 0.5);
            Rafraichir();
            Assert.That(panneau.RappelVisible, Is.True, "le rappel ne se voit pas en combat : l'état n'est pas le combat");
            Assert.That(panneau.Visible, Is.False, "le panneau entier se voit en combat");
            Assert.That(combo.Valeur, Is.GreaterThan(0), "le combo n'a pas monté : les mots du délai ne se montrent pas");
            Verifier("le combat", vie.MotVie, ultime.Mot, compteur.Affichage, compteur.Mot, compteur.MotRetombe, compteur.MotTemps, compteur.TexteFixe,
                bourse.Texte, bandeau.Texte, SigneDuRappel());
        }

        [Test]
        public void AuSeuilLesTextesSontALaTailleMinimale()
        {
            Monter();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();
            Assert.That(seuil.AuSol, Is.Not.Null, "la première salle ne pose pas d'objet : l'état n'est pas le seuil");
            controle.Placer(seuil.Seuil + Vector3.up);
            Physics.SyncTransforms();
            Image(atteint + PAS);
            Rafraichir();
            Assert.That(carte.Visible, Is.True, "la carte ne se montre pas devant l'objet du seuil");
            Assert.That(mots.Mots, Is.Not.Empty, "aucun mot de porte ne se montre : l'état n'est pas le seuil");
            Verifier("le seuil", new[] { carte.Affichage, SigneDuRappel(), bandeau.Texte, vie.MotVie }.Concat(DeLaToile(mots.Toile)).ToArray());
        }

        [Test]
        public void ALaHalteLesTextesSontALaTailleMinimale()
        {
            Monter();
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Jouer(atteint + PAS, atteint + TEMPS_A_LA_HALTE);
            AllerA(Butin.Emplacements[0]);
            Image(atteint + PAS);
            Rafraichir();
            Assert.That(carte.DevantLEtal, Is.True, "la carte ne se montre pas devant un objet de l'étal : l'état n'est pas la halte");
            Verifier("la halte", carte.Affichage, SigneDuRappel(), bandeau.Texte, vie.MotVie, bourse.Texte);
            Assert.That(bandeau.Phrase, Does.Contain(BandeauDeLArene.PHRASE_DE_LA_HALTE).IgnoreCase, "le bandeau ne dit pas la halte");
        }

        [Test]
        public void AuBossLesTextesSontALaTailleMinimale()
        {
            Monter();
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            JouerJusquALaHalteDuBoss();
            Image(atteint + PAS);
            Rafraichir();
            Assert.That(mots.Mots, Is.EqualTo(new[] { MotsDesPortes.MOT_DU_BOSS }), "la porte du boss ne dit pas « boss » : l'état n'est pas la halte du boss");
            Verifier("la halte du boss", new[] { SigneDuRappel(), bandeau.Texte, vie.MotVie }.Concat(DeLaToile(mots.Toile)).ToArray());

            Franchir(0);
            Assert.That(boss.Engage, Is.True, "la porte du boss n'engage pas le boss");
            Image(atteint + PAS);
            Rafraichir();
            Assert.That(bandeau.Phrase, Does.Contain(BandeauDeLArene.PHRASE_DU_BOSS).IgnoreCase, "le bandeau ne dit pas le boss");
            Verifier("le combat du boss", SigneDuRappel(), bandeau.Texte, vie.MotVie, ultime.Mot, bourse.Texte);
        }

        [Test]
        public void ALaMortLesTextesSontALaTailleMinimale()
        {
            Monter();
            UtiliserUnFichierDuJoueur(null);
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            PorterTroisObjets();
            var nom = TroisEnnemisTests.CatalogueLivre().types[0].nomALEcran;
            controle.Recevoir(reglages.pointsDeVie, nom);
            Assert.That(controle.Tombe, Is.True, "le héros n'est pas tombé");
            Rafraichir();
            Assert.That(mort.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas");
            Verifier("la mort", new[] { mort.Titre, mort.Salle, mort.Coup, mort.Meilleur, mort.Bouton, mort.Aide }.Concat(TextesDeLaRangee(mort.Rangee, "l'écran de mort")).ToArray());
        }

        [Test]
        public void ALaFinLesTextesSontALaTailleMinimale()
        {
            Monter();
            UtiliserUnFichierDuJoueur(null);
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            PorterTroisObjets();
            FinirLaRunParLeCoeur();
            Rafraichir();
            Assert.That(fin.Ouvert, Is.True, "l'écran de fin ne s'ouvre pas");
            Verifier("la fin", new[] { fin.Titre, fin.Salles, fin.Duree, fin.Meilleur, fin.Bouton, fin.Aide }.Concat(TextesDeLaRangee(fin.Rangee, "l'écran de fin")).ToArray());
        }

        [Test]
        public void SousLaPauseEtSurSesPagesLesTextesSontALaTailleMinimale()
        {
            Monter();
            UtiliserUnFichierDuJoueur(null);
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            pause.Ouvrir();
            Rafraichir();
            Assert.That(pause.Ouvert, Is.True, "la pause ne s'ouvre pas");
            Assert.That(pause.PageOuverte, Is.False);
            Verifier("la pause", pause.Titre, pause.PhraseDuCombat, pause.Emplacements, pause.NomDeLaLigne(LigneDeLEcran.Tolerance), pause.PhraseDeLaLigne(LigneDeLEcran.Tolerance),
                pause.NomDeLaLigne(LigneDeLEcran.RetardDuSon), pause.NomDeLaLigne(LigneDeLEcran.BattementAuSol), pause.NomDeLaLigne(LigneDeLEcran.ChiffresDesDegats), pause.NomDeLaLigne(LigneDeLEcran.Repertoire),
                pause.NomDeLaLigne(LigneDeLEcran.Quitter), pause.Aide);

            pause.OuvrirLaPage();
            Rafraichir();
            Assert.That(pause.PageOuverte, Is.True, "la page des commandes ne s'ouvre pas");
            Assert.That(pause.TextesDeLaPage, Is.Not.Empty, "la page n'a aucun texte : la preuve ne prouve rien");
            var signesDeLaPage = pause.IconesDeLaPage.Where(i => i.signe != null).Select(i => i.signe).ToArray();
            Assert.That(signesDeLaPage, Is.Not.Empty, "la page n'a aucun signe de bouton : sa taille ne serait pas éprouvée");
            Verifier("la page des commandes", new[] { pause.TitreDeLaPage, pause.RetourDeLaPage }.Concat(pause.TextesDeLaPage).Concat(signesDeLaPage).ToArray());

            // La page du répertoire, aux noms des objets connus : ceux des objets inconnus sont vides, donc non comptés.
            pause.FermerLaPage();
            pause.OuvrirLaPageDuRepertoire();
            Rafraichir();
            Assert.That(pause.PageDuRepertoireOuverte, Is.True, "la page du répertoire ne s'ouvre pas");
            var noms = pause.NomsDuRepertoire.Where(n => n.text.Length > 0).ToArray();
            Assert.That(noms, Is.Not.Empty, "la page n'a aucun nom d'objet connu : la preuve ne prouve rien");
            Assert.That(noms.Length, Is.LessThan(pause.NomsDuRepertoire.Count), "la page n'a aucun objet inconnu : la preuve ne prouve pas les cases sans nom");
            Verifier("la page du répertoire", new[] { pause.TitreDuRepertoire, pause.CompteDuRepertoire, pause.RetourDuRepertoire }.Concat(noms).ToArray());
        }
    }
}
