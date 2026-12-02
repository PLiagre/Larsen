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
    // fautif. Les rectangles viennent des fonctions de leurs écrans, sur les réglages livrés.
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
