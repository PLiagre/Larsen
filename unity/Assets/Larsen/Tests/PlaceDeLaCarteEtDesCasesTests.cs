using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La place de la carte du butin et des cases de l'équipement à l'écran, aux quatre résolutions du jeu, avec le héros et
    // la caméra de la première scène : ni l'une ni les autres ne couvrent le héros ni le disque de sol autour de lui, la
    // Vie, l'Ultime, la rangée du combo ou le bandeau, ni ne sortent de l'écran, et la carte ne touche pas les cases. La
    // fonction qui liste les fautes est pure : un rectangle posé sur l'Ultime, sur le héros ou hors de l'écran est vu
    // fautif. Les rectangles viennent des fonctions de leurs écrans, sur les réglages livrés. La carte tient aussi dans sa
    // place avec le mot du genre d'arme au bout de sa ligne d'emplacement, pour le plus long des noms d'arme à genre.
    public class PlaceDeLaCarteEtDesCasesTests
    {
        ReglagesDuHeros reglagesDuHeros;
        ReglagesDesCouches couches;
        ReglagesDuButin butin;
        int emplacements;

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            couches = CouchesEnSceneTests.CouchesLivrees();
            butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            emplacements = Butin.Lire(texte.text).Emplacements.Count;
        }

        [TearDown]
        public void Ranger()
        {
            Object.DestroyImmediate(reglagesDuHeros);
            Object.DestroyImmediate(couches);
        }

        // Ce que `rectangle` couvre : une zone de l'interface qu'il chevauche, le héros ou un point du disque de sol, ou
        // l'écran de `largeur` × `hauteur` qu'il dépasse. Vide quand il tient à sa place ; un disque sans point est une faute.
        internal static List<string> Fautes(string quoi, Rect rectangle, IEnumerable<(string nom, Rect zone)> zones, Vector2 pivot, IReadOnlyList<Vector2> autour, int largeur, int hauteur)
        {
            var fautes = new List<string>();
            foreach (var (nom, zone) in zones)
                if (rectangle.Overlaps(zone)) fautes.Add(quoi + " " + rectangle + " passe sur " + nom + " " + zone);
            if (rectangle.xMin < 0 || rectangle.yMin < 0 || rectangle.xMax > largeur || rectangle.yMax > hauteur) fautes.Add(quoi + " " + rectangle + " sort de l'écran");
            fautes.AddRange(PanneauDesCommandes.Fautes(rectangle, pivot, autour).Select(f => quoi + " : " + f));
            return fautes;
        }

        // Les zones que la carte et les cases ne couvrent jamais : la Vie, l'Ultime, le bandeau, et la rangée du combo.
        List<(string nom, Rect zone)> ZonesAEviter(int largeur, int hauteur)
        {
            var zones = CompteurDuComboTests.ZonesDuHaut(reglagesDuHeros, largeur, hauteur);
            zones.Add(("la rangée du combo", CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, hauteur)));
            return zones;
        }

        Rect LaCarte(int largeur, int hauteur) => CarteDuButin.Rectangle(butin, largeur, hauteur);

        Rect LesCases(int hauteur) => EmplacementsDuHeros.Rectangle(butin, reglagesDuHeros, couches, emplacements, hauteur);

        [TestCase(1280, 720, TestName = "LaCarteEtLesCasesNeCouvrentRien_1280x720")]
        [TestCase(1600, 900, TestName = "LaCarteEtLesCasesNeCouvrentRien_1600x900")]
        [TestCase(1920, 1080, TestName = "LaCarteEtLesCasesNeCouvrentRien_1920x1080")]
        [TestCase(1280, 800, TestName = "LaCarteEtLesCasesNeCouvrentRien_1280x800_SteamDeck")]
        public void LaCarteEtLesCasesNeCouvrentNiLeHerosNiLeDisqueNiLesJaugesNiLaRangeeNiLeBandeau(int largeur, int hauteur)
        {
            var ennemi = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(ennemi, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var camera = CompteurDuComboTests.Premier<Camera>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var (pivot, autour) = CompteurDuComboTests.PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemi, heros.Corps.radius), largeur, hauteur);
                Assert.That(pivot.x, Is.InRange(largeur / 3f, largeur * 2 / 3f), "le héros n'est pas au tiers central de la largeur : la projection est fausse");
                Assert.That(pivot.y, Is.InRange(hauteur / 3f, hauteur * 2 / 3f), "le héros n'est pas au tiers central de la hauteur : la projection est fausse");

                var carte = LaCarte(largeur, hauteur);
                var cases = LesCases(hauteur);
                Assert.That(carte.width, Is.GreaterThan(0), "la carte n'a pas de largeur : la preuve ne prouve rien");
                Assert.That(carte.height, Is.GreaterThan(0), "la carte n'a pas de hauteur : la preuve ne prouve rien");
                Assert.That(cases.width, Is.GreaterThan(0), "les cases n'ont pas de largeur : la preuve ne prouve rien");
                Assert.That(cases.height, Is.GreaterThan(0), "les cases n'ont pas de hauteur : la preuve ne prouve rien");

                var zones = ZonesAEviter(largeur, hauteur);
                var fautesDeLaCarte = Fautes("la carte", carte, zones.Concat(new[] { ("les cases", cases) }), pivot, autour, largeur, hauteur);
                Assert.That(fautesDeLaCarte, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautesDeLaCarte));
                var fautesDesCases = Fautes("les cases", cases, zones.Concat(new[] { ("la carte", carte) }), pivot, autour, largeur, hauteur);
                Assert.That(fautesDesCases, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautesDesCases));
            });
        }

        // Les touches de l'équipement que la carte dit, comme dans ses autres preuves : « B | F ».
        const string TOUCHES_DE_LA_CARTE = "B | F";

        // Les genres sont gelés hors du build : la carte se juge sur le fichier d'objets à genres gardé (`ObjetsAGenres.txt`).
        // La carte tient dans sa place avec le mot du genre : son rectangle est dans l'écran, et le texte de l'arme à genre au
        // nom le plus long, devant l'objet de même emplacement au nom le plus long, avec le plus grand prix rendu de l'étal
        // (sept lignes), tient dans la place intérieure (la taille
        // des réglages moins la marge), mesuré par un texte fabriqué comme celui de la carte.
        [TestCase(1280, 720, TestName = "LeGenreDeLArmeTientDansLaCarte_1280x720")]
        [TestCase(1600, 900, TestName = "LeGenreDeLArmeTientDansLaCarte_1600x900")]
        [TestCase(1920, 1080, TestName = "LeGenreDeLArmeTientDansLaCarte_1920x1080")]
        [TestCase(1280, 800, TestName = "LeGenreDeLArmeTientDansLaCarte_1280x800_SteamDeck")]
        public void LeGenreDeLArmeTientDansLaCarteAuPireDesNoms(int largeur, int hauteur)
        {
            var rectangle = LaCarte(largeur, hauteur);
            Assert.That(rectangle.xMin, Is.GreaterThanOrEqualTo(0), "la carte sort de l'écran à gauche");
            Assert.That(rectangle.yMin, Is.GreaterThanOrEqualTo(0), "la carte sort de l'écran en bas");
            Assert.That(rectangle.xMax, Is.LessThanOrEqualTo(largeur), "la carte sort de l'écran à droite");
            Assert.That(rectangle.yMax, Is.LessThanOrEqualTo(hauteur), "la carte sort de l'écran en haut");

            var texteAGenres = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES);
            Assert.That(texteAGenres, Is.Not.Null, "le fichier d'objets à genres n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS_A_GENRES);
            var objets = Butin.Lire(texteAGenres.text).Objets;
            var arme = objets.Where(o => o.Genre != null).OrderByDescending(o => o.Nom.Length).FirstOrDefault();
            Assert.That(arme, Is.Not.Null, "le fichier d'objets à genres n'a aucun objet à genre : le test ne prouve rien");
            var porte = objets.Where(o => o.Emplacement == arme.Emplacement && !ReferenceEquals(o, arme)).OrderByDescending(o => o.Nom.Length).FirstOrDefault();
            Assert.That(porte, Is.Not.Null, "l'arme à genre n'a aucun objet de même emplacement : le test ne prouve rien");

            // Le plus grand prix du fichier de run, rendu : la carte a ses sept lignes, la plus haute qu'elle puisse être.
            var plan = PlanDeRun.Lire(AssetDatabase.LoadAssetAtPath<TextAsset>(RunEnSceneEnEssai.CHEMIN_DE_LA_RUN).text);
            int pire = System.Enum.GetValues(typeof(Rarete)).Cast<Rarete>().Max(r => plan.Prix(r));
            var lignes = CarteDuButin.Lignes(arme, arme.Emplacement, porte, TOUCHES_DE_LA_CARTE, pire, true);
            Assert.That(lignes, Has.Count.EqualTo(7), "la carte de l'arme n'a pas ses sept lignes : le test ne prend pas la plus haute");
            Assert.That(lignes.Any(l => l.EndsWith(" · " + arme.Genre.Nom)), Is.True,
                "aucune ligne ne finit par le genre « " + arme.Genre.Nom + " » : le test ne prouve rien :\n" + string.Join("\n", lignes));

            float largeurInterieure = butin.largeurDeLaCarte - 2 * butin.margeDeLaCarte;
            float hauteurInterieure = butin.hauteurDeLaCarte - 2 * butin.margeDeLaCarte;
            GameObject toile = null;
            try
            {
                toile = new GameObject("Toile du test de la carte", typeof(Canvas));
                var texte = new GameObject("Texte du test de la carte", typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
                texte.transform.SetParent(toile.transform, false);
                var cadre = texte.rectTransform;
                cadre.anchorMin = cadre.anchorMax = cadre.pivot = new Vector2(0.5f, 0.5f);
                cadre.sizeDelta = new Vector2(largeurInterieure, hauteurInterieure);
                texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                texte.fontSize = butin.tailleDuTexteDeLaCarte;
                texte.horizontalOverflow = HorizontalWrapMode.Wrap;
                texte.verticalOverflow = VerticalWrapMode.Overflow;
                texte.text = string.Join("\n", lignes);

                string quoi = arme.Nom + " devant " + porte.Nom + " à " + largeur + " × " + hauteur + " :\n" + texte.text;
                Assert.That(texte.preferredWidth, Is.LessThanOrEqualTo(largeurInterieure), "le texte est plus large que la carte, " + quoi);
                Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(hauteurInterieure), "le texte est plus haut que la carte, " + quoi);
            }
            finally
            {
                if (toile != null) Object.DestroyImmediate(toile);
            }
        }

        // Ce que les lignes d'une carte de pierre font de faux dans la place intérieure de la carte (la taille des réglages moins
        // la marge), mesurées par un texte fabriqué comme celui de la carte : aucune ligne, une ligne plus large que la place (elle
        // reviendrait à la ligne, coupée en deux), le texte entier plus haut que la place. Vide quand la carte tient.
        internal static List<string> FautesDeLaCarteDUnePierre(ReglagesDuButin reglages, IReadOnlyList<string> lignes)
        {
            var fautes = new List<string>();
            if (lignes == null || lignes.Count == 0)
            {
                fautes.Add("aucune ligne : la preuve ne prouve rien");
                return fautes;
            }
            float largeurInterieure = reglages.largeurDeLaCarte - 2 * reglages.margeDeLaCarte;
            float hauteurInterieure = reglages.hauteurDeLaCarte - 2 * reglages.margeDeLaCarte;
            GameObject toile = null;
            try
            {
                toile = new GameObject("Toile du test de la carte d'une pierre", typeof(Canvas));
                var texte = new GameObject("Texte du test de la carte d'une pierre", typeof(UnityEngine.UI.Text)).GetComponent<UnityEngine.UI.Text>();
                texte.transform.SetParent(toile.transform, false);
                var cadre = texte.rectTransform;
                cadre.anchorMin = cadre.anchorMax = cadre.pivot = new Vector2(0.5f, 0.5f);
                cadre.sizeDelta = new Vector2(largeurInterieure, hauteurInterieure);
                texte.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                texte.fontSize = reglages.tailleDuTexteDeLaCarte;
                texte.horizontalOverflow = HorizontalWrapMode.Wrap;
                texte.verticalOverflow = VerticalWrapMode.Overflow;
                foreach (string ligne in lignes)
                {
                    texte.text = ligne;
                    if (texte.preferredWidth > largeurInterieure)
                        fautes.Add("la ligne « " + ligne + " » est plus large que la place intérieure : " + texte.preferredWidth + " pour " + largeurInterieure);
                }
                texte.text = string.Join("\n", lignes);
                if (texte.preferredHeight > hauteurInterieure)
                    fautes.Add("le texte est plus haut que la place intérieure : " + texte.preferredHeight + " pour " + hauteurInterieure);
            }
            finally
            {
                if (toile != null) Object.DestroyImmediate(toile);
            }
            return fautes;
        }

        // La carte d'une pierre tient dans sa place, aux quatre tailles d'écran : son rectangle est dans l'écran, et ses quatre
        // lignes (le plus long nom du fichier de run, son plus long effet, « butin : 3 sur 3 » et la ligne « laisser », la plus
        // longue des deux touches) tiennent chacune sur une ligne et ensemble dans la hauteur. Chaque carte réelle, prise ou
        // laissée, tient aussi.
        [TestCase(1280, 720, TestName = "LaCarteDUnePierreTientDansLaCarte_1280x720")]
        [TestCase(1600, 900, TestName = "LaCarteDUnePierreTientDansLaCarte_1600x900")]
        [TestCase(1920, 1080, TestName = "LaCarteDUnePierreTientDansLaCarte_1920x1080")]
        [TestCase(1280, 800, TestName = "LaCarteDUnePierreTientDansLaCarte_1280x800_SteamDeck")]
        public void LaCarteDUnePierreTientDansLaCarteAuPireDesNomsEtDesEffets(int largeur, int hauteur)
        {
            var rectangle = LaCarte(largeur, hauteur);
            Assert.That(rectangle.xMin, Is.GreaterThanOrEqualTo(0), "la carte sort de l'écran à gauche");
            Assert.That(rectangle.yMin, Is.GreaterThanOrEqualTo(0), "la carte sort de l'écran en bas");
            Assert.That(rectangle.xMax, Is.LessThanOrEqualTo(largeur), "la carte sort de l'écran à droite");
            Assert.That(rectangle.yMax, Is.LessThanOrEqualTo(hauteur), "la carte sort de l'écran en haut");

            var plan = PlanDeRun.Lire(AssetDatabase.LoadAssetAtPath<TextAsset>(RunEnSceneEnEssai.CHEMIN_DE_LA_RUN).text);
            Assert.That(plan.Contraintes, Is.Not.Empty, "le fichier de run du jeu n'a aucune contrainte : le test ne prouve rien");
            int lignesDuButin = plan.LignesDuButin.Count;
            Assert.That(lignesDuButin, Is.GreaterThan(0), "le fichier de run du jeu n'a aucune ligne de butin : le test ne prouve rien");

            var plusLongNom = plan.Contraintes.OrderByDescending(c => TextesDesContraintes.NomALEcran(c).Length).First();
            var plusLongEffet = plan.Contraintes.OrderByDescending(c => TextesDesContraintes.Effet(c).Length).First();
            var pire = new List<string>
            {
                TextesDesContraintes.NomALEcran(plusLongNom),
                TextesDesContraintes.Effet(plusLongEffet),
                TextesDesContraintes.Butin(lignesDuButin, lignesDuButin),
                TextesDesContraintes.Touches(TOUCHES_DE_LA_CARTE, true),
            };
            var fautes = FautesDeLaCarteDUnePierre(butin, pire);
            Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + ", au pire des noms et des effets :\n" + string.Join("\n", fautes));

            foreach (var contrainte in plan.Contraintes)
                foreach (bool prise in new[] { false, true })
                {
                    var lignes = TextesDesContraintes.Lignes(contrainte, prise, lignesDuButin + 1, lignesDuButin, TOUCHES_DE_LA_CARTE);
                    Assert.That(lignes, Has.Count.EqualTo(4), "la carte de « " + contrainte.Nom + " » n'a pas quatre lignes");
                    var fautesDeLaCarte = FautesDeLaCarteDUnePierre(butin, lignes);
                    Assert.That(fautesDeLaCarte, Is.Empty, contrainte.Nom + (prise ? " prise" : " laissée") + " :\n" + string.Join("\n", fautesDeLaCarte));
                }
        }

        // Rouge d'abord : une carte de pierre sans ligne, une ligne trop longue pour la place, et un texte trop haut sont vus ; la
        // carte qui tient ne l'est pas.
        [Test]
        public void UneCarteDePierreVideTropLargeOuTropHauteEstVue()
        {
            var tient = new List<string> { "coups lourds", "+1 point par coup reçu", "butin : 0 sur 3", TOUCHES_DE_LA_CARTE + " : prendre" };
            Assert.That(FautesDeLaCarteDUnePierre(butin, tient), Is.Empty, "une carte qui tient est vue fautive");
            Assert.That(FautesDeLaCarteDUnePierre(butin, new List<string>()), Is.Not.Empty, "une carte sans ligne passe : le contrôle ne prouve rien");
            Assert.That(FautesDeLaCarteDUnePierre(butin, null), Is.Not.Empty, "une carte absente passe");

            var large = new List<string>(tient) { string.Join(" ", Enumerable.Repeat("une ligne beaucoup trop longue pour la carte", 6)) };
            Assert.That(FautesDeLaCarteDUnePierre(butin, large).Any(f => f.Contains("plus large")), Is.True, "une ligne plus large que la carte n'est pas vue");

            var haute = Enumerable.Repeat("une ligne", 40).ToList();
            Assert.That(FautesDeLaCarteDUnePierre(butin, haute).Any(f => f.Contains("plus haut")), Is.True, "un texte plus haut que la carte n'est pas vu");
        }

        // Rouge d'abord : une carte posée sur l'Ultime, un rectangle posé sur le héros, un rectangle hors de l'écran, une carte
        // sur les cases et un disque sans point sont vus fautifs ; une carte à sa place livrée ne l'est pas.
        [Test]
        public void UneCartePoseeSurLUltimeOuSurLeHerosOuHorsDeLEcranEstVueFautive()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            var ennemi = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var camera = CompteurDuComboTests.Premier<Camera>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var (pivot, autour) = CompteurDuComboTests.PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemi, heros.Corps.radius), LARGEUR, HAUTEUR);
                var zones = ZonesAEviter(LARGEUR, HAUTEUR);
                var cases = LesCases(HAUTEUR);

                var livree = Fautes("la carte", LaCarte(LARGEUR, HAUTEUR), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(livree, Is.Empty, "la carte livrée est vue fautive : " + string.Join("\n", livree));

                var ultime = zones.First(z => z.nom == "l'Ultime").zone;
                var surLUltime = Fautes("la carte", new Rect(ultime.x, ultime.y, butin.largeurDeLaCarte, butin.hauteurDeLaCarte), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLUltime.Any(f => f.Contains("l'Ultime")), Is.True, "une carte posée sur l'Ultime n'est pas vue : " + string.Join("\n", surLUltime));

                var surLeHeros = Fautes("la carte", new Rect(pivot.x - butin.largeurDeLaCarte / 2, pivot.y - butin.hauteurDeLaCarte / 2, butin.largeurDeLaCarte, butin.hauteurDeLaCarte), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLeHeros.Any(f => f.Contains("héros") || f.Contains("cercle")), Is.True, "une carte posée sur le héros n'est pas vue : " + string.Join("\n", surLeHeros));

                var dehors = Fautes("la carte", new Rect(LARGEUR - butin.largeurDeLaCarte / 2, 0, butin.largeurDeLaCarte, butin.hauteurDeLaCarte), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(dehors.Any(f => f.Contains("sort de l'écran")), Is.True, "une carte qui sort de l'écran n'est pas vue : " + string.Join("\n", dehors));

                var surLesCases = Fautes("la carte", new Rect(cases.x, cases.y, butin.largeurDeLaCarte, butin.hauteurDeLaCarte), zones.Concat(new[] { ("les cases", cases) }), pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLesCases.Any(f => f.Contains("les cases")), Is.True, "une carte posée sur les cases n'est pas vue : " + string.Join("\n", surLesCases));

                var sansDisque = Fautes("la carte", LaCarte(LARGEUR, HAUTEUR), zones, pivot, new List<Vector2>(), LARGEUR, HAUTEUR);
                Assert.That(sansDisque, Is.Not.Empty, "un disque sans point passe : le contrôle ne prouve rien");
            });
        }
    }
}
