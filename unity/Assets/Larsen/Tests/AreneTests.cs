using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Larsen.Tests
{
    // L'arène que le joueur ouvre : la première scène du build porte le héros, un mannequin, la caméra qui le
    // suit, l'éclat éteint, le morceau sur lequel ses gestes se jugent, l'anneau du temps sous lui, l'écran du
    // temps, fermé, un ennemi loin de lui avec sa zone cachée, le recommencement de la scène, la jauge de vie, le
    // combo qui ouvre les couches du morceau, et le panneau des commandes. Aucune toile n'y est posée.
    public class AreneTests
    {
        static string PremiereScene()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            return scenes[0];
        }

        // Joue `verifier` sur la première scène du build. Une scène que l'éditeur tient déjà ouverte n'est ni
        // rouverte ni refermée : le test ne touche pas au travail en cours de celui qui le lance.
        static void DansLaScene(System.Action<Scene> verifier)
        {
            string chemin = PremiereScene();
            bool dejaOuverte = SceneManager.GetSceneByPath(chemin).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemin) : EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                verifier(scene);
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static T[] Dans<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();

        [Test]
        public void LaSceneAUnSeulHerosQuiPorteLeReglageLivre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene);
                Assert.That(heros, Has.Length.EqualTo(1), "la scène doit porter un seul héros");
                Assert.That(heros[0].reglages, Is.SameAs(livre), "le héros de la scène n'a pas le réglage livré");
            });
        }

        [Test]
        public void LaSceneAUnMannequinAvecUnCorps()
        {
            DansLaScene(scene =>
            {
                var mannequins = Dans<Mannequin>(scene);
                Assert.That(mannequins, Is.Not.Empty, "aucun mannequin dans la scène : le coup n'a rien à toucher");
                foreach (var mannequin in mannequins)
                    Assert.That(mannequin.GetComponent<Collider>(), Is.Not.Null, "le mannequin " + mannequin.name + " n'a pas de collider : le dash ne peut pas le traverser");
            });
        }

        [Test]
        public void LaCameraSuitLeHeros()
        {
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene);
                Assert.That(heros, Has.Length.EqualTo(1));
                var suiveuses = Dans<CameraDuHeros>(scene);
                Assert.That(suiveuses, Is.Not.Empty, "aucune caméra ne porte CameraDuHeros");
                Assert.That(suiveuses.Any(c => c.heros == heros[0] && c.GetComponent<Camera>() != null), Is.True,
                    "aucune caméra de la scène ne suit le héros de la scène");
            });
        }

        [Test]
        public void LEclatDuHerosEstRenseigneEtEteintAuDepart()
        {
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene);
                Assert.That(heros, Has.Length.EqualTo(1));
                Assert.That(heros[0].eclat, Is.Not.Null, "l'éclat d'impact n'est pas renseigné sur le héros");
                Assert.That(heros[0].eclat.enabled, Is.False, "l'éclat doit être éteint tant qu'aucun coup n'est porté");
            });
        }

        [Test]
        public void LaSceneAUnSeulMorceauSurLequelLeHerosEstJuge()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            Assert.That(livre, Is.Not.Null);
            DansLaScene(scene =>
            {
                var horloges = Dans<HorlogeDuMorceau>(scene);
                Assert.That(horloges, Has.Length.EqualTo(1), "la scène doit porter un seul morceau : deux horloges jugeraient deux temps");
                Assert.That(horloges[0].reglages, Is.SameAs(livre), "le morceau de la scène n'a pas les réglages livrés");
                Assert.That(horloges[0].GetComponent<AudioSource>(), Is.Not.Null);
                Assert.That(horloges[0].GetComponent<AudioSource>().playOnAwake, Is.False, "le morceau part programmé sur l'horloge audio, pas à l'éveil");
                var heros = Dans<ControleDuHeros>(scene);
                Assert.That(heros, Has.Length.EqualTo(1));
                Assert.That(heros[0].horloge, Is.SameAs(horloges[0]), "les gestes du héros ne sont jugés sur aucun morceau");
            });
        }

        [Test]
        public void LAnneauDuTempsSuitLeHerosDeLaScene()
        {
            var matiere = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Anneau.mat");
            DansLaScene(scene =>
            {
                var anneaux = Dans<AnneauDuTemps>(scene);
                Assert.That(anneaux, Has.Length.EqualTo(1), "la scène doit porter un seul anneau du temps");
                var heros = Dans<ControleDuHeros>(scene);
                var horloges = Dans<HorlogeDuMorceau>(scene);
                Assert.That(anneaux[0].heros, Is.SameAs(heros[0]), "l'anneau ne suit pas le héros de la scène");
                Assert.That(anneaux[0].horloge, Is.SameAs(horloges[0]), "l'anneau ne bat pas sur le morceau de la scène");
                Assert.That(anneaux[0].GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(matiere), "l'anneau n'a pas sa matière");
                Assert.That(anneaux[0].GetComponent<AudioSource>().playOnAwake, Is.False, "le son de réussite sonnerait à l'éveil");
            });
        }

        [Test]
        public void LEcranDuTempsEstDansLaSceneEtFermeAuDepart()
        {
            DansLaScene(scene =>
            {
                var ecrans = Dans<EcranDuTemps>(scene);
                Assert.That(ecrans, Has.Length.EqualTo(1));
                Assert.That(ecrans[0].horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]));
                Assert.That(ecrans[0].heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]));
                Assert.That(ecrans[0].Ouvert, Is.False, "l'écran du temps est ouvert au départ");
                Assert.That(Dans<Canvas>(scene), Is.Empty, "une toile est déjà posée sur l'arène : l'écran se fabrique à son ouverture");
            });
        }

        [Test]
        public void LaSceneAUnEnnemiReliAuReglageLivreAuMorceauEtAuHeros()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            var corps = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Ennemi.mat");
            Assert.That(livre, Is.Not.Null);
            Assert.That(corps, Is.Not.Null);
            DansLaScene(scene =>
            {
                var ennemis = Dans<ControleDeLEnnemi>(scene);
                Assert.That(ennemis, Has.Length.EqualTo(1), "l'arène doit porter un seul ennemi");
                var ennemi = ennemis[0];
                Assert.That(ennemi.reglages, Is.SameAs(livre), "l'ennemi de la scène n'a pas le réglage livré");
                Assert.That(ennemi.heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "l'ennemi ne vise pas le héros de la scène");
                Assert.That(ennemi.horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]), "les coups de l'ennemi ne tombent pas sur le morceau de la scène");
                Assert.That(ennemi.GetComponent<CharacterController>(), Is.Not.Null, "l'ennemi n'a pas de corps : il traverserait les bords");
                var rendus = ennemi.GetComponentsInChildren<Renderer>(true);
                Assert.That(rendus, Is.Not.Empty, "l'ennemi ne se voit pas");
                foreach (var rendu in rendus)
                    Assert.That(rendu.sharedMaterial, Is.SameAs(corps), "le rendu " + rendu.name + " de l'ennemi n'a pas sa matière froide");
                var ecart = ennemi.transform.position - Dans<ControleDuHeros>(scene)[0].transform.position;
                ecart.y = 0;
                Assert.That(ecart.magnitude, Is.GreaterThan(2 * livre.porteeDeDeclenchement), "l'ennemi commence collé au héros : il doit venir à lui");
                Assert.That(ecart.magnitude, Is.GreaterThan(livre.porteeDEveil), "l'ennemi commence sous sa portée d'éveil : le combat partirait pendant que le joueur lit");
                Assert.That(ennemi.Eveille, Is.False, "l'ennemi de la scène ne part pas en attente");
            });
        }

        // Le plus près de l'ennemi d'où le coup du héros atteint le mannequin : la distance des deux, moins la portée du coup
        // et le rayon du mannequin.
        static float PlusPresDeLEnnemiEnFrappantLeMannequin(Vector3 mannequin, float rayonDuMannequin, Vector3 ennemi, float porteeDuCoup)
        {
            var ecart = mannequin - ennemi;
            ecart.y = 0;
            return ecart.magnitude - porteeDuCoup - rayonDuMannequin;
        }

        // Le joueur essaie ses gestes sur le mannequin sans éveiller l'ennemi : d'où qu'il le frappe, il reste plus loin de
        // l'ennemi que sa portée d'éveil.
        [Test]
        public void LeMannequinSeFrappeSansEveillerLEnnemi()
        {
            var ennemiLivre = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            var herosLivre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var mannequin = Dans<Mannequin>(scene)[0];
                var ennemi = Dans<ControleDeLEnnemi>(scene)[0];
                Physics.SyncTransforms();
                Assert.That(mannequin.Rayon, Is.GreaterThan(0), "le mannequin n'a pas de rayon : la borne ne prouve rien");
                float plusPres = PlusPresDeLEnnemiEnFrappantLeMannequin(mannequin.transform.position, mannequin.Rayon, ennemi.transform.position, herosLivre.porteeDuCoup);
                Assert.That(plusPres, Is.GreaterThan(ennemiLivre.porteeDEveil),
                    "frapper le mannequin peut éveiller l'ennemi : on peut s'en approcher à " + plusPres + " m, sous sa portée d'éveil de " + ennemiLivre.porteeDEveil + " m");

                // Un mannequin rapproché de l'ennemi est vu fautif : la borne se tire de la scène.
                var rapproche = Vector3.Lerp(mannequin.transform.position, ennemi.transform.position, 0.5f);
                Assert.That(PlusPresDeLEnnemiEnFrappantLeMannequin(rapproche, mannequin.Rayon, ennemi.transform.position, herosLivre.porteeDuCoup),
                    Is.LessThan(ennemiLivre.porteeDEveil), "un mannequin à mi-chemin de l'ennemi n'est pas vu fautif");
            });
        }

        [Test]
        public void LeBandeauDitLAttenteDeLEnnemiDeLaSceneEtLaChuteDeSonHeros()
        {
            DansLaScene(scene =>
            {
                var bandeaux = Dans<BandeauDeLArene>(scene);
                Assert.That(bandeaux, Has.Length.EqualTo(1), "l'arène doit porter un seul bandeau");
                Assert.That(bandeaux[0].heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "le bandeau ne suit pas le héros de la scène");
                Assert.That(bandeaux[0].ennemi, Is.SameAs(Dans<ControleDeLEnnemi>(scene)[0]), "le bandeau ne dit pas l'attente de l'ennemi de la scène");
                Assert.That(bandeaux[0].transform.childCount, Is.EqualTo(0), "le bandeau porte des enfants dans la scène : sa toile se fabrique au démarrage");
            });
        }

        [Test]
        public void LaZoneDuDangerSuitLEnnemiEtEstCacheeAuDepart()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Danger.mat");
            Assert.That(danger, Is.Not.Null);
            DansLaScene(scene =>
            {
                var zones = Dans<ZoneDuDanger>(scene);
                Assert.That(zones, Has.Length.EqualTo(1), "l'arène doit porter une seule zone du danger");
                Assert.That(zones[0].ennemi, Is.SameAs(Dans<ControleDeLEnnemi>(scene)[0]), "la zone ne suit pas l'ennemi de la scène");
                Assert.That(zones[0].matiere, Is.SameAs(danger), "la zone n'a pas la matière du danger");
                Assert.That(zones[0].GetComponentsInChildren<Renderer>(true), Is.Empty, "la zone a déjà un dessin : elle se fabrique en jeu, cachée hors d'une annonce");
                Assert.That(zones[0].transform.position.y, Is.EqualTo(0), "la zone n'est pas posée au sol");
            });
        }

        [Test]
        public void LaChuteDuHerosRecommenceLaSceneEtSaVieSAfficheALEcran()
        {
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene)[0];
                var recommencements = Dans<Recommencement>(scene);
                Assert.That(recommencements, Has.Length.EqualTo(1), "l'arène doit porter un seul recommencement");
                Assert.That(recommencements[0].heros, Is.SameAs(heros), "la chute du héros de la scène ne la recommence pas");
                var jauges = Dans<JaugeDeVie>(scene);
                Assert.That(jauges, Has.Length.EqualTo(1), "l'arène doit porter une seule jauge de vie");
                Assert.That(jauges[0].heros, Is.SameAs(heros), "la jauge ne montre pas la vie du héros de la scène");
            });
        }

        [Test]
        public void LeComboSuitLeHerosEtOuvreLesCouchesDuMorceau()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDesCouches>(CouchesEnSceneTests.CHEMIN_DES_COUCHES);
            Assert.That(livre, Is.Not.Null, "les réglages des couches ne sont pas à " + CouchesEnSceneTests.CHEMIN_DES_COUCHES);
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene)[0];
                var horloge = Dans<HorlogeDuMorceau>(scene)[0];
                var combos = Dans<ComboDuHeros>(scene);
                Assert.That(combos, Has.Length.EqualTo(1), "l'arène doit porter un seul combo");
                Assert.That(combos[0].heros, Is.SameAs(heros), "le combo ne compte pas les gestes du héros de la scène");
                Assert.That(combos[0].horloge, Is.SameAs(horloge), "le combo ne lit pas le morceau de la scène");
                Assert.That(combos[0].reglages, Is.SameAs(livre), "le combo n'a pas les réglages des couches livrés");
                Assert.That(horloge.couches, Is.SameAs(livre), "le morceau de la scène ne joue pas ses couches");
                Assert.That(horloge.GetComponentsInChildren<AudioSource>(true), Has.Length.EqualTo(1),
                    "des sources de couches sont posées dans la scène : elles se fabriquent au départ du morceau");
            });
        }

        [Test]
        public void LeCompteurDuComboSuitLeComboEtLeHerosDeLaScene()
        {
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene)[0];
                var combo = Dans<ComboDuHeros>(scene)[0];
                var compteurs = Dans<CompteurDuCombo>(scene);
                Assert.That(compteurs, Has.Length.EqualTo(1), "l'arène doit porter un seul compteur du combo");
                Assert.That(compteurs[0].combo, Is.SameAs(combo), "le compteur ne dit pas le combo de la scène");
                Assert.That(compteurs[0].heros, Is.SameAs(heros), "le compteur ne suit pas le héros de la scène");
                Assert.That(compteurs[0].GetComponentsInChildren<Canvas>(true), Is.Empty, "la toile du compteur est posée dans la scène : elle se fabrique au démarrage");
            });
        }

        [Test]
        public void LePanneauDesCommandesEstReliAuHerosDeLaSceneEtAuxReglagesLivres()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene)[0];
                var panneaux = Dans<PanneauDesCommandes>(scene);
                Assert.That(panneaux, Has.Length.EqualTo(1), "l'arène doit porter un seul panneau des commandes");
                Assert.That(panneaux[0].heros, Is.SameAs(heros), "le panneau ne dit pas les commandes du héros de la scène");
                Assert.That(panneaux[0].heros.reglages, Is.SameAs(livre), "le panneau n'a pas les réglages du héros livrés");
                Assert.That(panneaux[0].heros.horloge, Is.Not.Null, "le héros du panneau n'a pas de morceau : le bonus du temps resterait inconnu");
                Assert.That(panneaux[0].heros.horloge.reglages, Is.Not.Null, "le morceau du héros n'a pas de réglages du temps");
                Assert.That(panneaux[0].GetComponentsInChildren<Canvas>(true), Is.Empty, "la toile du panneau est posée dans la scène : elle se fabrique au démarrage");
                Assert.That(panneaux[0].transform.childCount, Is.EqualTo(0), "le panneau porte des enfants dans la scène");
            });
        }

        [Test]
        public void LesEffetsEtLaJaugeDeLUltimeSuiventLeHerosDeLaScene()
        {
            var matiere = AssetDatabase.LoadAssetAtPath<Material>(EffetsDuHerosTests.CHEMIN_DE_LA_MATIERE);
            Assert.That(matiere, Is.Not.Null);
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene)[0];
                var effets = Dans<EffetsDuHeros>(scene);
                Assert.That(effets, Has.Length.EqualTo(1), "l'arène doit porter une seule fois les effets du héros");
                Assert.That(effets[0].heros, Is.SameAs(heros), "les effets ne suivent pas le héros de la scène");
                Assert.That(effets[0].matiere, Is.SameAs(matiere), "les effets n'ont pas leur matière froide");
                Assert.That(effets[0].transform.childCount, Is.EqualTo(0), "les effets ont déjà un dessin dans la scène : ils se fabriquent en jeu");
                var jauges = Dans<JaugeDeLUltime>(scene);
                Assert.That(jauges, Has.Length.EqualTo(1), "l'arène doit porter une seule jauge de l'ultime");
                Assert.That(jauges[0].heros, Is.SameAs(heros), "la jauge de l'ultime ne suit pas le héros de la scène");
                Assert.That(jauges[0].transform.childCount, Is.EqualTo(0), "la toile de la jauge de l'ultime est posée dans la scène");
            });
        }

        [Test]
        public void AucuneToileNEstPoseeDansLaScene()
        {
            DansLaScene(scene =>
            {
                Assert.That(Dans<Canvas>(scene), Is.Empty, "une toile est posée dans la scène : la jauge, le compteur, l'écran du temps, le panneau et le bandeau fabriquent la leur au démarrage");
            });
        }

    }

    // La traversée du dash, en deux preuves qui échouent séparément : les paires de corps que le dash ignore (le
    // mannequin, jamais un bord), puis le vrai mouvement du CharacterController, qui seul dit si le héros passe ou
    // s'arrête. Les objets sont posés loin de l'arène, dans la scène active, et détruits après chaque test : une
    // classe à part, pour que le héros d'essai ne se compte pas parmi ceux de l'arène. Les durées et les distances
    // viennent du réglage livré.
    public class TraverseeDuDashTests
    {
        // Les objets de la traversée sont posés à cet écart de l'arène, que rien d'autre n'occupe.
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);

        // Le dash et la marche avancent par pas de cette fraction de la durée du dash : assez petits pour qu'un
        // pas ne saute pas un corps, assez grands pour dépasser le déplacement minimal du CharacterController.
        const int PAS_PAR_DASH = 12;

        // Le plus petit déplacement qui compte comme un mouvement.
        const float MOUVEMENT_MINIMAL = 1e-3f;

        ReglagesDuHeros reglages;
        ControleDuHeros controle;
        readonly List<GameObject> poses = new List<GameObject>();

        float Pas => reglages.dureeDuDash / PAS_PAR_DASH;
        Vector3 Depart => AILLEURS + Vector3.up;

        [SetUp]
        public void Preparer()
        {
            reglages = HerosTests.ReglageLivre();
            var objet = Poser(new GameObject("Héros d'essai"));
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(Depart);
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            Object.DestroyImmediate(reglages);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Un mannequin dont le centre est à `devant` mètres du héros, sur l'axe de la marche (x).
        Mannequin PoserUnMannequin(float devant)
        {
            var objet = Poser(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
            objet.name = "Mannequin d'essai";
            objet.transform.position = Depart + Vector3.right * devant;
            var mannequin = objet.AddComponent<Mannequin>();
            Physics.SyncTransforms();
            return mannequin;
        }

        // Un bord (sans cible) dont la face tournée vers le héros est à `devant` mètres de son centre, sur
        // l'axe de la marche. Il est haut et large : le héros ne le contourne pas.
        Collider PoserUnBord(float devant)
        {
            var objet = Poser(GameObject.CreatePrimitive(PrimitiveType.Cube));
            objet.name = "Bord d'essai";
            objet.transform.localScale = new Vector3(1, 2, 6);
            objet.transform.position = Depart + Vector3.right * (devant + objet.transform.localScale.x / 2);
            Physics.SyncTransforms();
            return objet.GetComponent<Collider>();
        }

        // La distance de centre à centre où le héros touche un corps de rayon `rayon`.
        float Contact(float rayon) => controle.Corps.radius + rayon;

        // Fait avancer le héros de `nombre` pas. Rend le plus grand déplacement d'un pas (en x) : zéro veut dire
        // que le CharacterController n'a pas bougé du tout.
        float Avancer(int nombre)
        {
            float plusGrand = 0;
            for (int i = 0; i < nombre; i++)
            {
                float avant = controle.transform.position.x;
                controle.Avancer(Pas);
                plusGrand = Mathf.Max(plusGrand, Mathf.Abs(controle.transform.position.x - avant));
            }
            return plusGrand;
        }

        // De quoi parcourir `distance` à la vitesse de marche, avec de la marge pour qu'un héros libre la dépasse.
        int PasPourMarcher(float distance) => Mathf.CeilToInt(distance / (reglages.vitesseDeMarche * Pas)) + 5;

        void AssertBouge(float plusGrandPas, string quoi)
        {
            Assert.That(plusGrandPas, Is.GreaterThan(MOUVEMENT_MINIMAL),
                "le CharacterController n'a pas bougé du tout (" + quoi + ") : en EditMode, la physique ne tourne peut-être pas, et un héros immobile ressemblerait à un mur");
        }

        // Le héros marche vers le mannequin jusqu'à le toucher. Rend la marge du CharacterController (sa peau),
        // qui le tient un peu en deçà du contact.
        float MarcherContreLeMannequin(Mannequin mannequin)
        {
            controle.Automate.Diriger(Vector2.right);
            float plusGrand = Avancer(PasPourMarcher(mannequin.transform.position.x - controle.transform.position.x + 2 * Contact(mannequin.Rayon)));
            AssertBouge(plusGrand, "la marche vers le mannequin");
            return controle.Corps.skinWidth;
        }

        // Presse le dash et le mène à sa fin ; rend le plus grand déplacement d'un pas.
        float DasherJusquAuBout()
        {
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé alors que le héros est libre");
            float plusGrand = 0;
            for (int i = 0; i < 2 * PAS_PAR_DASH && controle.Automate.Etat == EtatDuHeros.Dash; i++)
                plusGrand = Mathf.Max(plusGrand, Avancer(1));
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le dash ne s'est pas fini dans sa durée");
            return plusGrand;
        }

        // ------------------------------- les paires de corps que le dash ignore

        [Test]
        public void AvantLeDashLeHerosNeTraversePasLeMannequin()
        {
            var mannequin = PoserUnMannequin(reglages.distanceDuDash / 2);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(Physics.GetIgnoreCollision(controle.Corps, mannequin.Corps), Is.False);
        }

        [Test]
        public void LeDashFaitIgnorerLeMannequinDesLePremierPas()
        {
            var mannequin = PoserUnMannequin(reglages.distanceDuDash / 2);
            controle.Automate.Diriger(Vector2.right);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Dash), "le dash est déjà fini après un pas");
            Assert.That(Physics.GetIgnoreCollision(controle.Corps, mannequin.Corps), Is.True,
                "le dash n'ignore pas le corps du mannequin : le héros s'y heurtera");
        }

        [Test]
        public void LeMannequinRedevientSolideQuandLeDashEstFini()
        {
            var mannequin = PoserUnMannequin(reglages.distanceDuDash / 2);
            controle.Automate.Diriger(Vector2.right);
            controle.Commander(ActionDuHeros.Dash);
            controle.Avancer(Pas);
            for (int i = 0; i < 2 * PAS_PAR_DASH && controle.Automate.Etat == EtatDuHeros.Dash; i++) controle.Avancer(Pas);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
            Assert.That(Physics.GetIgnoreCollision(controle.Corps, mannequin.Corps), Is.False,
                "le mannequin reste traversable après le dash");
        }

        [Test]
        public void LeDashNIgnoreJamaisLeBord()
        {
            var mannequin = PoserUnMannequin(reglages.distanceDuDash / 2);
            var bord = PoserUnBord(reglages.distanceDuDash * 2);
            Assert.That(Physics.GetIgnoreCollision(controle.Corps, bord), Is.False, "le bord est ignoré avant le dash");
            controle.Automate.Diriger(Vector2.right);
            controle.Commander(ActionDuHeros.Dash);
            int pasDeDash = 0;
            for (int i = 0; i < 2 * PAS_PAR_DASH && controle.Automate.Etat == EtatDuHeros.Dash; i++)
            {
                controle.Avancer(Pas);
                if (controle.Automate.Etat != EtatDuHeros.Dash) break;
                pasDeDash++;
                // Au même pas, le mannequin est ignoré et le bord ne l'est pas : le contrôle distingue les deux.
                Assert.That(Physics.GetIgnoreCollision(controle.Corps, mannequin.Corps), Is.True, "le mannequin n'est pas ignoré au pas " + pasDeDash + " du dash");
                Assert.That(Physics.GetIgnoreCollision(controle.Corps, bord), Is.False, "le bord est ignoré au pas " + pasDeDash + " du dash");
            }
            Assert.That(pasDeDash, Is.GreaterThan(1), "le dash n'a pas duré : la preuve ne porte sur rien");
        }

        // ------------------------------- le vrai mouvement du CharacterController

        [Test]
        public void EnMarchantLeHerosSArreteAvantLeMannequin()
        {
            var mannequin = PoserUnMannequin(reglages.distanceDuDash / 2);
            float peau = MarcherContreLeMannequin(mannequin);
            float contact = mannequin.transform.position.x - Contact(mannequin.Rayon);
            float x = controle.transform.position.x;
            Assert.That(x, Is.LessThanOrEqualTo(contact + peau), "le héros a marché dans le mannequin au lieu de s'arrêter devant");
            // Il s'est arrêté contre lui, non faute d'avoir marché : il est à un pas et sa peau du contact.
            Assert.That(x, Is.GreaterThanOrEqualTo(contact - peau - reglages.vitesseDeMarche * Pas), "le héros s'est arrêté loin du mannequin");
        }

        [Test]
        public void ColleAuMannequinUnDashLeFaitPasserDeLAutreCote()
        {
            var mannequin = PoserUnMannequin(reglages.distanceDuDash / 2);
            Assert.That(reglages.distanceDuDash, Is.GreaterThan(Contact(mannequin.Rayon)),
                "le dash est plus court que l'écart de contact : collé au mannequin, il ne peut pas atteindre son centre");
            MarcherContreLeMannequin(mannequin);
            Assert.That(controle.transform.position.x, Is.LessThan(mannequin.transform.position.x), "le héros est déjà passé sans dash");
            AssertBouge(DasherJusquAuBout(), "le dash contre le mannequin");
            Assert.That(controle.transform.position.x, Is.GreaterThan(mannequin.transform.position.x),
                "le dash n'a pas fait passer le héros de l'autre côté du mannequin");
        }

        [Test]
        public void UnDashVersUnBordProcheSArreteAvantLui()
        {
            var bord = PoserUnBord(reglages.distanceDuDash / 2 + controle.Corps.radius);
            // La face du bord, lue sur son collider : un dash entier la dépasserait de la moitié de sa distance.
            float face = bord.bounds.min.x;
            controle.Automate.Diriger(Vector2.right);
            float plusGrand = DasherJusquAuBout();
            AssertBouge(plusGrand, "le dash vers le bord");
            float x = controle.transform.position.x;
            float peau = controle.Corps.skinWidth;
            Assert.That(x, Is.LessThanOrEqualTo(face - controle.Corps.radius + peau), "le dash a traversé le bord");
            Assert.That(x, Is.GreaterThanOrEqualTo(face - controle.Corps.radius - peau - reglages.distanceDuDash / PAS_PAR_DASH),
                "le dash s'est arrêté loin du bord");
        }
    }
}
