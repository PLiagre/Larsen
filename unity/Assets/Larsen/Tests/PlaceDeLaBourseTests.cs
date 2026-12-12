using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La place du compteur de la bourse à l'écran, aux quatre résolutions du jeu, avec le héros et la caméra de la première
    // scène : il ne couvre ni le héros ni le disque de sol autour de lui, la Vie, l'Ultime, la rangée du combo, le bandeau
    // ou les cases de l'équipement, et ne sort pas de l'écran. La fonction qui liste les fautes est celle de la carte et des
    // cases, pure : un compteur posé sur la Vie, sur le héros, sur les cases ou hors de l'écran est vu fautif. Les
    // rectangles viennent des fonctions de leurs écrans, sur les réglages livrés.
    public class PlaceDeLaBourseTests
    {
        ReglagesDuHeros reglagesDuHeros;
        ReglagesDesCouches couches;
        ReglagesDuButin butin;
        ReglagesDeLaRun reglagesDeLaRun;
        int emplacements;

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            couches = CouchesEnSceneTests.CouchesLivrees();
            butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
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

        // Les zones que le compteur ne couvre jamais : la Vie, l'Ultime, le bandeau, la rangée du combo et les cases.
        List<(string nom, Rect zone)> ZonesAEviter(int largeur, int hauteur)
        {
            var zones = CompteurDuComboTests.ZonesDuHaut(reglagesDuHeros, largeur, hauteur);
            zones.Add(("la rangée du combo", CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, hauteur)));
            zones.Add(("les cases", EmplacementsDuHeros.Rectangle(butin, reglagesDuHeros, couches, emplacements, hauteur)));
            return zones;
        }

        Rect LaBourse(int hauteur) => BourseDuHeros.Rectangle(reglagesDeLaRun, butin, reglagesDuHeros, couches, emplacements, hauteur);

        // Relit les assets livrés que la bourse et le disque de sol prennent, et rend le réglage de l'ennemi. Elle se joue une
        // fois la scène ouverte : l'ouvrir décharge les assets qu'aucun objet ne tient, et un asset lu avant, que le test seul
        // tient, y passe selon ce que les tests d'avant ont laissé en mémoire.
        ReglagesDeLEnnemi RelireLesAssets()
        {
            butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            var ennemi = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(ennemi, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            return ennemi;
        }

        [TestCase(1280, 720, TestName = "LaBourseNeCouvreRien_1280x720")]
        [TestCase(1600, 900, TestName = "LaBourseNeCouvreRien_1600x900")]
        [TestCase(1920, 1080, TestName = "LaBourseNeCouvreRien_1920x1080")]
        [TestCase(1280, 800, TestName = "LaBourseNeCouvreRien_1280x800_SteamDeck")]
        public void LaBourseNeCouvreNiLeHerosNiLeDisqueNiLesJaugesNiLaRangeeNiLeBandeauNiLesCases(int largeur, int hauteur)
        {
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var ennemi = RelireLesAssets();
                var camera = CompteurDuComboTests.Premier<Camera>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var (pivot, autour) = CompteurDuComboTests.PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemi, heros.Corps.radius), largeur, hauteur);
                Assert.That(pivot.x, Is.InRange(largeur / 3f, largeur * 2 / 3f), "le héros n'est pas au tiers central de la largeur : la projection est fausse");
                Assert.That(pivot.y, Is.InRange(hauteur / 3f, hauteur * 2 / 3f), "le héros n'est pas au tiers central de la hauteur : la projection est fausse");

                var bourse = LaBourse(hauteur);
                Assert.That(bourse.width, Is.GreaterThan(0), "le compteur n'a pas de largeur : la preuve ne prouve rien");
                Assert.That(bourse.height, Is.GreaterThan(0), "le compteur n'a pas de hauteur : la preuve ne prouve rien");

                var fautes = PlaceDeLaCarteEtDesCasesTests.Fautes("le compteur de la bourse", bourse, ZonesAEviter(largeur, hauteur), pivot, autour, largeur, hauteur);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
            });
        }

        // Rouge d'abord : un compteur posé sur la Vie, sur les cases, sur le héros ou hors de l'écran, et un disque sans point,
        // sont vus fautifs ; le compteur à sa place livrée ne l'est pas.
        [Test]
        public void UneBoursePoseeSurLaVieSurLesCasesSurLeHerosOuHorsDeLEcranEstVueFautive()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var ennemi = RelireLesAssets();
                var camera = CompteurDuComboTests.Premier<Camera>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var (pivot, autour) = CompteurDuComboTests.PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemi, heros.Corps.radius), LARGEUR, HAUTEUR);
                var zones = ZonesAEviter(LARGEUR, HAUTEUR);
                var livree = LaBourse(HAUTEUR);
                float largeur = livree.width, hauteur = livree.height;

                var fautesLivrees = PlaceDeLaCarteEtDesCasesTests.Fautes("le compteur", livree, zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(fautesLivrees, Is.Empty, "le compteur livré est vu fautif : " + string.Join("\n", fautesLivrees));

                var vie = zones.First(z => z.nom == "la Vie").zone;
                var surLaVie = PlaceDeLaCarteEtDesCasesTests.Fautes("le compteur", new Rect(vie.x, vie.y, largeur, hauteur), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLaVie.Any(f => f.Contains("la Vie")), Is.True, "un compteur posé sur la Vie n'est pas vu : " + string.Join("\n", surLaVie));

                var cases = zones.First(z => z.nom == "les cases").zone;
                var surLesCases = PlaceDeLaCarteEtDesCasesTests.Fautes("le compteur", new Rect(cases.x, cases.y, largeur, hauteur), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLesCases.Any(f => f.Contains("les cases")), Is.True, "un compteur posé sur les cases n'est pas vu : " + string.Join("\n", surLesCases));

                var surLeHeros = PlaceDeLaCarteEtDesCasesTests.Fautes("le compteur", new Rect(pivot.x - largeur / 2, pivot.y - hauteur / 2, largeur, hauteur), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLeHeros.Any(f => f.Contains("héros") || f.Contains("cercle")), Is.True, "un compteur posé sur le héros n'est pas vu : " + string.Join("\n", surLeHeros));

                var dehors = PlaceDeLaCarteEtDesCasesTests.Fautes("le compteur", new Rect(LARGEUR - largeur / 2, livree.y, largeur, hauteur), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(dehors.Any(f => f.Contains("sort de l'écran")), Is.True, "un compteur qui sort de l'écran n'est pas vu : " + string.Join("\n", dehors));

                var sansDisque = PlaceDeLaCarteEtDesCasesTests.Fautes("le compteur", livree, zones, pivot, new List<Vector2>(), LARGEUR, HAUTEUR);
                Assert.That(sansDisque, Is.Not.Empty, "un disque sans point passe : le contrôle ne prouve rien");
            });
        }
    }
}
