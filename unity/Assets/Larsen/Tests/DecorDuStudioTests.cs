using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le décor du Studio, sur la première scène du build ouverte à côté du test : un catalogue d'essai range des modèles non
    // cubiques sous les clés du décor, et l'habilleur du Studio les pose.
    //   - `decor:porte-arene` habille les deux portes, `decor:mannequin` le mannequin : chaque modèle tient dans la boîte
    //     de la forme simple de sa cible, en touche un côté, garde ses proportions, est posé au bas de la boîte ; la forme
    //     simple s'éteint, et le nombre de collisions de la cible et de ses enfants ne change pas.
    //   - La porte ouverte n'a aucun rendu allumé ; refermée, elle montre son modèle et non son pan.
    //   - Le mannequin touché peint son modèle en blanc, puis le rend à sa couleur à la fin de l'éclair.
    //   - `decor:pilier-ampli` pose un pilier à chaque place des réglages du décor, sur le sol de la salle, dans sa boîte ;
    //     chaque pilier est entièrement hors du rectangle que couvrent le sol et ses bords lus dans la scène, et plus loin
    //     de la caméra de la scène que le centre du sol, le long de sa visée à plat.
    //   - Sans modèle au catalogue, rien ne change.
    // Les contrôles sont des fonctions qui rendent leurs fautes, prouvées sur un pilier posé au milieu du sol, puis du côté
    // de la caméra : elles savent échouer.
    public class DecorDuStudioTests
    {
        public const float TOLERANCE_M = 1e-3f;
        const string MARQUE = "Marque ";

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        // Un modèle d'essai non cubique, posé loin : une racine tournée et agrandie, un fût décalé de son pivot et une
        // traverse, chacun avec sa collision de primitive, que l'habillage doit retirer.
        public static GameObject ModeleDEssai(string nom, List<Object> aDetruire)
        {
            var racine = new GameObject("Modèle d'essai " + nom);
            aDetruire.Add(racine);
            racine.transform.position = new Vector3(5000, 0, 5000);
            racine.transform.rotation = Quaternion.Euler(0, 35, 0);
            racine.transform.localScale = Vector3.one * 1.7f;
            var fut = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            fut.name = MARQUE + nom;
            fut.transform.SetParent(racine.transform, false);
            fut.transform.localPosition = new Vector3(0.4f, 1.2f, -0.2f);
            fut.transform.localScale = new Vector3(0.3f, 0.9f, 0.5f);
            var traverse = GameObject.CreatePrimitive(PrimitiveType.Cube);
            traverse.name = "Traverse";
            traverse.transform.SetParent(racine.transform, false);
            traverse.transform.localPosition = new Vector3(-0.3f, 1.5f, 0);
            traverse.transform.localScale = new Vector3(0.9f, 0.1f, 0.1f);
            return racine;
        }

        public static CatalogueDesAssetsStudio Catalogue(IEnumerable<string> cles, List<Object> aDetruire)
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            aDetruire.Add(catalogue);
            foreach (string cle in cles)
                catalogue.objets.Add(new EntreeObjetStudio { cle = cle, modele = ModeleDEssai(cle, aDetruire) });
            return catalogue;
        }

        public static HabilleurStudio Habilleur(CatalogueDesAssetsStudio catalogue, List<Object> aDetruire)
        {
            var hote = new GameObject("Habilleur d'essai");
            aDetruire.Add(hote);
            var habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            habilleur.decor = ReglagesDuDecorTests.ReglagesLivres();
            return habilleur;
        }

        // Les bornes des rendus de `racine` (allumés ou non) dans le repère de `repere`, d'après leurs maillages.
        public static Bounds BornesDans(Transform repere, GameObject racine)
        {
            var bornes = new Bounds();
            bool premier = true;
            foreach (var filtre in racine.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filtre.sharedMesh == null || filtre.GetComponent<Renderer>() == null) continue;
                var maillage = filtre.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var coin = maillage.center + Vector3.Scale(maillage.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var ici = repere.InverseTransformPoint(filtre.transform.TransformPoint(coin));
                    if (premier) bornes = new Bounds(ici, Vector3.zero);
                    else bornes.Encapsulate(ici);
                    premier = false;
                }
            }
            return bornes;
        }

        // Les fautes du modèle posé sous `cible` : son support (`ModeleStudio`) sans échelle, le modèle dans la boîte de
        // `taille` mètres dont le milieu du bas est `basMonde`, touchant un côté, posé au bas, sans collision.
        public static List<string> FautesDeLaBoite(Transform cible, Vector3 taille, Vector3 basMonde, string qui)
        {
            var fautes = new List<string>();
            var support = cible.Find(HabilleurStudio.NOM_MODELE);
            if (support == null) return new List<string> { qui + " : aucun modèle posé" };
            if (Vector3.Distance(support.lossyScale, Vector3.one) > TOLERANCE_M) fautes.Add(qui + " : le support du modèle a l'échelle " + support.lossyScale + " : le modèle ne garde pas ses proportions");
            if (support.GetComponentsInChildren<Collider>(true).Length > 0) fautes.Add(qui + " : le modèle a une collision");
            var bornes = BornesDans(support, support.gameObject);
            var bas = support.InverseTransformPoint(basMonde);
            float plusPres = 0;
            for (int i = 0; i < 3; i++)
            {
                if (bornes.size[i] > taille[i] + TOLERANCE_M) fautes.Add(qui + " : le modèle dépasse sa boîte sur l'axe " + i + " (" + bornes.size[i] + " m pour " + taille[i] + " m)");
                if (taille[i] > 0) plusPres = Mathf.Max(plusPres, bornes.size[i] / taille[i]);
            }
            if (Mathf.Abs(plusPres - 1) > TOLERANCE_M) fautes.Add(qui + " : le modèle ne touche aucun côté de sa boîte (" + bornes.size + " pour " + taille + ")");
            if (Mathf.Abs(bornes.min.y - bas.y) > TOLERANCE_M) fautes.Add(qui + " : le bas du modèle est à " + bornes.min.y + ", celui de la boîte à " + bas.y);
            if (Mathf.Abs(bornes.center.x - bas.x) > TOLERANCE_M || Mathf.Abs(bornes.center.z - bas.z) > TOLERANCE_M) fautes.Add(qui + " : le modèle n'est pas au milieu de sa boîte");
            return fautes;
        }

        // Les fautes d'un pilier de bornes `pilier` (dans le monde) : il coupe le rectangle `arene` (x, z) ou un de ses coins
        // n'est pas plus loin que `centreDuSol` le long de `visee`, à plat.
        public static List<string> FautesDuPilier(Bounds pilier, Rect arene, Vector3 centreDuSol, Vector3 visee, string qui)
        {
            var fautes = new List<string>();
            var aPlat = new Rect(pilier.min.x, pilier.min.z, pilier.size.x, pilier.size.z);
            if (aPlat.Overlaps(arene)) fautes.Add(qui + " : il est sur le sol jouable ou ses bords (" + aPlat + " coupe " + arene + ")");
            visee.y = 0;
            visee.Normalize();
            for (int i = 0; i < 4; i++)
            {
                var coin = new Vector3((i & 1) == 0 ? pilier.min.x : pilier.max.x, 0, (i & 2) == 0 ? pilier.min.z : pilier.max.z);
                var ecart = coin - centreDuSol;
                ecart.y = 0;
                if (!(Vector3.Dot(ecart, visee) > 0))
                {
                    fautes.Add(qui + " : un de ses coins est du côté de la caméra");
                    break;
                }
            }
            return fautes;
        }

        static string PremiereScene()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            return scenes[0];
        }

        // Joue `verifier` sur la première scène du build, ouverte à côté et refermée sans rien garder. Une scène que
        // l'éditeur tient déjà ouverte n'est pas habillée : le test ne touche pas au travail en cours.
        static void DansLaScene(System.Action<Scene> verifier)
        {
            string chemin = PremiereScene();
            if (SceneManager.GetSceneByPath(chemin).isLoaded) Assert.Inconclusive("la scène " + chemin + " est ouverte dans l'éditeur : le test l'habillerait");
            var scene = EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                verifier(scene);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        static T Unique<T>(Scene scene) where T : Component
        {
            var trouves = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(trouves, Has.Length.EqualTo(1), "la scène n'a pas un seul " + typeof(T).Name);
            return trouves[0];
        }

        static GameObject Racine(Scene scene, string nom) => scene.GetRootGameObjects().FirstOrDefault(o => o.name == nom);

        static int Collisions(Component cible) => cible.GetComponentsInChildren<Collider>(true).Length;

        // La boîte d'une cible non tournée, lue sur son rendu avant l'habillage : sa taille et le milieu de son bas.
        static (Vector3 taille, Vector3 bas) Boite(Component cible)
        {
            var bornes = cible.GetComponent<Renderer>().bounds;
            return (bornes.size, new Vector3(bornes.center.x, bornes.min.y, bornes.center.z));
        }

        // Rouge d'abord : les deux portes et le mannequin prennent leur modèle, dans la boîte de leur forme simple, qui
        // s'éteint, sans une collision de plus ni de moins.
        [Test]
        public void LesPortesEtLeMannequinPrennentLeurModeleSansChangerLeurCorps()
        {
            DansLaScene(scene =>
            {
                var salle = Unique<ControleDeLaSalle>(scene);
                var mannequin = Unique<Mannequin>(scene);
                var cibles = new Component[] { salle.porte, salle.secondePorte, mannequin };
                Assert.That(cibles, Has.All.Not.Null, "la salle n'a pas ses deux portes : le test ne prouve rien");
                var boites = cibles.Select(Boite).ToList();
                var collisions = cibles.Select(Collisions).ToList();

                var habilleur = Habilleur(Catalogue(new[] { HabilleurStudio.CLE_PORTE, HabilleurStudio.CLE_MANNEQUIN }, aDetruire), aDetruire);
                habilleur.AppliquerAuDecor();

                var fautes = new List<string>();
                for (int i = 0; i < cibles.Length; i++)
                {
                    string qui = cibles[i].name;
                    fautes.AddRange(FautesDeLaBoite(cibles[i].transform, boites[i].taille, boites[i].bas, qui));
                    if (cibles[i].GetComponent<Renderer>().enabled) fautes.Add(qui + " : la forme simple se voit encore sous le modèle");
                    if (Collisions(cibles[i]) != collisions[i]) fautes.Add(qui + " : " + Collisions(cibles[i]) + " collisions au lieu de " + collisions[i]);
                }
                var marque = mannequin.transform.Find(HabilleurStudio.NOM_MODELE).GetComponentsInChildren<Transform>().Any(t => t.name == MARQUE + HabilleurStudio.CLE_MANNEQUIN);
                if (!marque) fautes.Add("le mannequin ne porte pas le modèle du mannequin");
                Assert.That(fautes, Is.Empty, "le décor n'habille pas ses cibles comme la règle le dit :\n" + string.Join("\n", fautes));

                // Une seconde application ne pose rien de plus.
                habilleur.AppliquerAuDecor();
                Assert.That(salle.porte.transform.Cast<Transform>().Count(t => t.name == HabilleurStudio.NOM_MODELE), Is.EqualTo(1), "la porte porte deux modèles");
            });
        }

        // Rouge d'abord : la porte habillée, ouverte, n'a aucun rendu allumé et n'arrête personne ; refermée, elle montre
        // son modèle et non son pan, et son corps revient.
        [Test]
        public void LaPorteOuverteNeMontreRienEtFermeeMontreSonModele()
        {
            DansLaScene(scene =>
            {
                var porte = Unique<ControleDeLaSalle>(scene).porte;
                porte.Fermer();
                Habilleur(Catalogue(new[] { HabilleurStudio.CLE_PORTE }, aDetruire), aDetruire).AppliquerAuDecor();
                var modele = porte.transform.Find(HabilleurStudio.NOM_MODELE);
                Assert.That(modele, Is.Not.Null, "la porte n'est pas habillée : le test ne prouve rien");
                var rendusDuModele = modele.GetComponentsInChildren<Renderer>(true);
                Assert.That(rendusDuModele, Is.Not.Empty);
                Assert.That(rendusDuModele.Select(r => r.enabled), Is.All.True, "la porte fermée ne montre pas son modèle");

                porte.Ouvrir();
                Assert.That(porte.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).Select(r => r.name), Is.Empty, "la porte ouverte montre encore quelque chose");
                Assert.That(porte.GetComponent<Collider>().enabled, Is.False, "la porte ouverte arrête encore le héros");

                porte.Fermer();
                Assert.That(porte.GetComponent<Renderer>().enabled, Is.False, "la porte refermée montre son pan sous le modèle");
                Assert.That(rendusDuModele.Select(r => r.enabled), Is.All.True, "la porte refermée ne montre plus son modèle");
                Assert.That(porte.GetComponent<Collider>().enabled, Is.True, "la porte refermée ne retient plus le héros");
            });
        }

        // Rouge d'abord : le mannequin habillé, touché, peint son modèle en blanc ; l'éclair passé, le modèle reprend sa
        // couleur.
        [Test]
        public void LeMannequinTouchePeintSonModeleEnBlanc()
        {
            var reglages = HerosTests.ReglageLivre();
            aDetruire.Add(reglages);
            DansLaScene(scene =>
            {
                var mannequin = Unique<Mannequin>(scene);
                Habilleur(Catalogue(new[] { HabilleurStudio.CLE_MANNEQUIN }, aDetruire), aDetruire).AppliquerAuDecor();
                var modele = mannequin.transform.Find(HabilleurStudio.NOM_MODELE);
                Assert.That(modele, Is.Not.Null, "le mannequin n'est pas habillé : le test ne prouve rien");
                var rendus = modele.GetComponentsInChildren<Renderer>();
                Assert.That(rendus, Is.Not.Empty);

                mannequin.Encaisser(reglages, reglages.degatsDuCoup);
                Assert.That(mannequin.Eclaire, Is.True);
                var bloc = new MaterialPropertyBlock();
                foreach (var rendu in rendus)
                {
                    rendu.GetPropertyBlock(bloc);
                    Assert.That(bloc.GetColor("_BaseColor"), Is.EqualTo(Color.white), "le modèle du mannequin touché n'est pas blanc : " + rendu.name);
                }
                Assert.That(mannequin.Ecrit, Does.StartWith("1 coup"), "le mannequin habillé ne dit plus ses coups");

                mannequin.Avancer(reglages.dureeDeLEclairDuMannequin + 0.01f);
                Assert.That(mannequin.Eclaire, Is.False);
                foreach (var rendu in rendus)
                {
                    rendu.GetPropertyBlock(bloc);
                    Assert.That(bloc.isEmpty, Is.True, "l'éclair passé, le modèle du mannequin reste blanc : " + rendu.name);
                }
            });
        }

        // Rouge d'abord : un pilier à chaque place des réglages du décor, posé sur le sol de la salle, dans sa boîte, hors du
        // sol jouable et de ses bords, du côté opposé à la caméra de la scène.
        [Test]
        public void ChaquePilierEstHorsDuSolJouableLoinDeLaCamera()
        {
            var decor = ReglagesDuDecorTests.ReglagesLivres();
            DansLaScene(scene =>
            {
                var salle = Unique<ControleDeLaSalle>(scene);
                var (arene, centreDuSol, visee) = LireLArene(scene);
                Habilleur(Catalogue(new[] { HabilleurStudio.CLE_PILIER }, aDetruire), aDetruire).AppliquerAuDecor();
                var racine = Racine(scene, HabilleurStudio.NOM_DECOR);
                Assert.That(racine, Is.Not.Null, "aucun pilier posé dans la scène de la salle");
                Assert.That(racine.transform.childCount, Is.EqualTo(decor.placesDesPiliers.Length), "il n'y a pas un pilier par place");
                Assert.That(racine.GetComponentsInChildren<Collider>(true), Is.Empty, "un pilier a une collision");

                float sol = MarchandDeLaHalte.SolDe(salle);
                var boite = new Vector3(decor.coteDUnPilier, decor.hauteurDUnPilier, decor.coteDUnPilier);
                var fautes = new List<string>();
                for (int i = 0; i < racine.transform.childCount; i++)
                {
                    var pilier = racine.transform.GetChild(i);
                    var place = decor.placesDesPiliers[i];
                    string qui = pilier.name;
                    fautes.AddRange(FautesDeLaBoite(pilier, boite, new Vector3(place.x, sol, place.y), qui));
                    Assert.That(HabilleurStudio.Bornes(pilier.gameObject, out var bornes), Is.True, qui + " n'a aucun rendu");
                    fautes.AddRange(FautesDuPilier(bornes, arene, centreDuSol, visee, qui));
                }
                Assert.That(fautes, Is.Empty, "un pilier n'est pas à sa place :\n" + string.Join("\n", fautes));

                // Le contrôle sait échouer : un pilier au milieu du sol, puis un pilier du côté de la caméra, hors des bords.
                Assert.That(FautesDuPilier(new Bounds(centreDuSol + Vector3.up, Vector3.one), arene, centreDuSol, visee, "au milieu"), Is.Not.Empty, "un pilier sur le sol passe le contrôle");
                var aPlat = visee;
                aPlat.y = 0;
                var derriere = centreDuSol - aPlat.normalized * (arene.size.magnitude + 5);
                Assert.That(FautesDuPilier(new Bounds(derriere + Vector3.up, Vector3.one), arene, centreDuSol, visee, "côté caméra"), Is.Not.Empty, "un pilier du côté de la caméra passe le contrôle");
            });
        }

        // Le rectangle (x, z) que couvrent le sol et ses bords lus dans la scène, le centre du sol et la visée de la caméra.
        static (Rect arene, Vector3 centreDuSol, Vector3 visee) LireLArene(Scene scene)
        {
            var sol = Racine(scene, "Sol");
            var bords = Racine(scene, "Bords");
            Assert.That(sol, Is.Not.Null, "la scène n'a pas de « Sol »");
            Assert.That(bords, Is.Not.Null, "la scène n'a pas de « Bords »");
            var rendusDesBords = bords.GetComponentsInChildren<Renderer>(true);
            Assert.That(rendusDesBords, Is.Not.Empty, "les bords n'ont aucun rendu : le contrôle ne prouve rien");
            var tout = sol.GetComponent<Renderer>().bounds;
            foreach (var rendu in rendusDesBords) tout.Encapsulate(rendu.bounds);
            var racineDeLaCamera = Racine(scene, "Caméra");
            Assert.That(racineDeLaCamera, Is.Not.Null, "la scène n'a pas de « Caméra »");
            var camera = racineDeLaCamera.GetComponent<Camera>();
            Assert.That(camera, Is.Not.Null, "« Caméra » n'a pas de caméra");
            return (new Rect(tout.min.x, tout.min.z, tout.size.x, tout.size.z), sol.GetComponent<Renderer>().bounds.center, camera.transform.forward);
        }

        // Sans modèle au catalogue pour le décor, rien ne change : les portes et le mannequin gardent leur forme simple, et
        // aucun pilier n'est posé.
        [Test]
        public void SansModeleLeDecorGardeSaFormeSimple()
        {
            DansLaScene(scene =>
            {
                var salle = Unique<ControleDeLaSalle>(scene);
                var mannequin = Unique<Mannequin>(scene);
                Habilleur(Catalogue(new[] { "objet:inconnu" }, aDetruire), aDetruire).AppliquerAuDecor();
                foreach (var cible in new Component[] { salle.porte, salle.secondePorte, mannequin })
                {
                    Assert.That(cible.transform.Find(HabilleurStudio.NOM_MODELE), Is.Null, cible.name + " est habillé sans modèle au catalogue");
                    Assert.That(cible.GetComponent<Renderer>().enabled, Is.True, cible.name + " ne montre plus sa forme simple");
                }
                Assert.That(Racine(scene, HabilleurStudio.NOM_DECOR), Is.Null, "des piliers sont posés sans modèle au catalogue");
            });
        }
    }

    // Le plateau de l'étal habillé par le Studio, sur la scène d'essai de la run : à la halte, le modèle de
    // `decor:etal-marchand` tient dans l'emprise du plateau, sa hauteur bornée au bas des objets de l'étal, posé au bas du
    // plateau, qui s'éteint ; un plateau d'une autre taille le fait reposer ; la porte passée ne laisse rien de visible.
    public class EtalDuStudioTests : RunEnSceneEnEssai
    {
        (Vector3 taille, Vector3 bas) BoiteDuPlateau(GameObject plateau)
        {
            var echelle = plateau.transform.lossyScale;
            var taille = new Vector3(echelle.x, reglagesDuButin.hauteurDeLObjet - reglagesDuButin.tailleDeLObjet / 2, echelle.z);
            return (taille, plateau.transform.position - plateau.transform.up * (echelle.y / 2));
        }

        // Rouge d'abord : le plateau de la halte prend le modèle de l'étal, dans son emprise et sous les objets, sans
        // collision ; rhabillé à sa nouvelle taille ; retiré avec l'étal.
        [Test]
        public void LePlateauPrendLeModeleDeLEtalSousLesObjets()
        {
            AllerJusquALaPorteDeLaHalte();
            EntrerDansLaHalte();
            Image(atteint + PAS);
            Assert.That(marchand.PlateauVisible, Is.True, "le plateau ne se montre pas à la halte : le test ne prouve rien");
            var plateau = marchand.Plateau;
            int collisions = plateau.GetComponentsInChildren<Collider>(true).Length;

            var habilleur = DecorDuStudioTests.Habilleur(DecorDuStudioTests.Catalogue(new[] { HabilleurStudio.CLE_ETAL }, aDetruire), aDetruire);
            habilleur.AppliquerAuDecor();
            var (taille, bas) = BoiteDuPlateau(plateau);
            var fautes = DecorDuStudioTests.FautesDeLaBoite(plateau.transform, taille, bas, "le plateau");
            Assert.That(fautes, Is.Empty, "le modèle de l'étal n'est pas posé comme la règle le dit :\n" + string.Join("\n", fautes));
            Assert.That(plateau.GetComponent<Renderer>().enabled, Is.False, "le plateau se voit encore sous le modèle");
            Assert.That(plateau.GetComponentsInChildren<Collider>(true).Length, Is.EqualTo(collisions), "le modèle de l'étal change les collisions du plateau");
            Assert.That(HabilleurStudio.Bornes(plateau.transform.Find(HabilleurStudio.NOM_MODELE).gameObject, out var bornes), Is.True);
            float basDesObjets = MarchandDeLaHalte.SolDe(salle) + reglagesDuButin.hauteurDeLObjet - reglagesDuButin.tailleDeLObjet / 2;
            Assert.That(bornes.max.y, Is.LessThanOrEqualTo(basDesObjets + DecorDuStudioTests.TOLERANCE_M), "le modèle de l'étal monte dans les objets posés dessus");

            // Un plateau d'une autre taille : le modèle repose dans sa nouvelle emprise.
            var echelle = plateau.transform.localScale;
            plateau.transform.localScale = new Vector3(echelle.x / 2, echelle.y, echelle.z);
            habilleur.AppliquerAuDecor();
            (taille, bas) = BoiteDuPlateau(plateau);
            fautes = DecorDuStudioTests.FautesDeLaBoite(plateau.transform, taille, bas, "le plateau rétréci");
            Assert.That(fautes, Is.Empty, "le modèle de l'étal ne suit pas la taille du plateau :\n" + string.Join("\n", fautes));
            Assert.That(plateau.transform.Cast<Transform>().Count(t => t.name == HabilleurStudio.NOM_MODELE), Is.EqualTo(1), "le plateau porte deux modèles");

            Franchir(0);
            habilleur.AppliquerAuDecor();
            Assert.That(marchand.GetComponentsInChildren<Renderer>().Where(r => r.enabled).Select(r => r.name), Is.Empty, "la porte passée laisse le modèle de l'étal visible");
        }
    }
}
