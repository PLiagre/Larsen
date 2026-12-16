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
    //   - `decor:tertre`, `decor:feu-funeraire` et `decor:pilier-ampli` habillent chaque place du décor de chaque salle,
    //     posé par le poseur de la scène : le modèle tient dans la boîte de sa clé fois la taille de la place, en touche un
    //     côté, garde ses proportions, est posé au sol de sa place, sans collision.
    //   - `decor:muret` habille chaque tronçon de muret de la salle du départ, posé par le même poseur : le modèle tient
    //     dans la boîte du tronçon, tourné avec lui, en touche un côté, garde ses proportions, est posé au sol, sans forme
    //     simple dessous ni collision.
    //   - Sans modèle au catalogue, les portes et le mannequin gardent leur forme simple, et chaque place du décor des
    //     salles et chaque tronçon de muret montre la sienne, dans sa boîte.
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

                mannequin.Encaisser(reglages, reglages.suiteDeLAttaque[0].degats);
                Assert.That(mannequin.Eclaire, Is.True);
                var bloc = new MaterialPropertyBlock();
                foreach (var rendu in rendus)
                    Assert.That(EclairDuCoup.Porte(rendu), Is.True, "le modèle du mannequin touché ne porte pas l'éclair du coup reçu : " + rendu.name);
                Assert.That(mannequin.CoupsRecus, Is.EqualTo(1), "le mannequin habillé ne compte plus ses coups");

                mannequin.Avancer(reglages.dureeDeLEclairDuMannequin + 0.01f);
                Assert.That(mannequin.Eclaire, Is.False);
                foreach (var rendu in rendus)
                {
                    rendu.GetPropertyBlock(bloc);
                    Assert.That(bloc.isEmpty, Is.True, "l'éclair passé, le modèle du mannequin reste blanc : " + rendu.name);
                }
            });
        }

        // La boîte d'une place posée par le décor des salles : le gabarit de sa clé (côté × hauteur × épaisseur) fois sa taille.
        static Vector3 BoiteDe(DecorDesSalles decor, PlaceDuDecor place)
        {
            var gabarit = decor.GabaritDe(place.cle);
            Assert.That(gabarit, Is.Not.Null, "la clé « " + place.cle + " » n'a pas de gabarit");
            return new Vector3(gabarit.cote, gabarit.hauteur, gabarit.epaisseur) * place.taille;
        }

        // Rouge d'abord : le décor de chaque salle, posé par le poseur de la scène avec un catalogue d'essai aux modèles non
        // cubiques sous `decor:tertre`, `decor:feu-funeraire` et `decor:pilier-ampli`, habille chaque place du modèle de sa
        // clé, dans sa boîte (le gabarit de la clé fois la taille de la place), posé au sol de sa place, sans collision.
        // Les clés vues, celles des places et `decor:muret` quand une salle pose des murets, sont toutes les clés du décor.
        [Test]
        public void ChaquePlaceDuDecorPrendLeModeleDeSaCleDansSaBoite()
        {
            DansLaScene(scene =>
            {
                var poseur = Unique<PoseurDuDecor>(scene);
                Assert.That(poseur.decor, Is.Not.Null, "le poseur de la scène n'a pas de décor : le test ne prouve rien");
                poseur.catalogue = Catalogue(FormesDuDecor.CLES, aDetruire);
                var fautes = new List<string>();
                var clesVues = new HashSet<string>();
                foreach (var decorDeLaSalle in poseur.decor.salles)
                {
                    Assert.That(poseur.Poser(decorDeLaSalle.salle), Is.True, "le décor de « " + decorDeLaSalle.salle + " » ne se pose pas");
                    Assert.That(poseur.Poses, Is.Not.Empty, "aucune place posée pour « " + decorDeLaSalle.salle + " » : le test ne prouve rien");
                    Assert.That(poseur.Racine.GetComponentsInChildren<Collider>(true), Is.Empty, "un décor de « " + decorDeLaSalle.salle + " » a une collision");
                    if (poseur.Murets.Count > 0) clesVues.Add(FormesDuDecor.CLE_MURET);
                    for (int i = 0; i < poseur.Poses.Count; i++)
                    {
                        var pose = poseur.Poses[i];
                        var place = poseur.Places[i];
                        string qui = decorDeLaSalle.salle + ", " + pose.name;
                        clesVues.Add(place.cle);
                        fautes.AddRange(FautesDeLaBoite(pose, BoiteDe(poseur.decor, place), pose.position, qui));
                        var support = pose.Find(HabilleurStudio.NOM_MODELE);
                        if (support != null && !support.GetComponentsInChildren<Transform>().Any(t => t.name == MARQUE + place.cle)) fautes.Add(qui + " : il ne porte pas le modèle de sa clé");
                        if (pose.Find(FormesDuDecor.NOM_FORME) != null) fautes.Add(qui + " : sa forme simple est posée sous le modèle");
                    }
                }
                Assert.That(clesVues, Is.EquivalentTo(FormesDuDecor.CLES), "le décor livré ne pose pas chacune des clés, places et murets compris : le test ne prouve rien");
                Assert.That(fautes, Is.Empty, "le décor des salles n'habille pas ses places comme la règle le dit :\n" + string.Join("\n", fautes));
            });
        }

        // Rouge d'abord : la salle du départ, posée par le poseur de la scène avec un catalogue d'essai aux modèles non
        // cubiques sous chaque clé du décor, habille chaque tronçon de muret du modèle de `decor:muret`, dans la boîte du
        // tronçon (sa longueur, sa hauteur, son épaisseur), dont il remplit la longueur et la hauteur, tournée avec lui, posé
        // au sol, sans forme simple dessous et sans une collision sous la racine des murets.
        [Test]
        public void ChaqueTronconDeMuretPrendLeModeleDeSaCleDansSaBoite()
        {
            DansLaScene(scene =>
            {
                var poseur = Unique<PoseurDuDecor>(scene);
                Assert.That(poseur.decor, Is.Not.Null, "le poseur de la scène n'a pas de décor : le test ne prouve rien");
                poseur.catalogue = Catalogue(FormesDuDecor.CLES, aDetruire);
                string salle = poseur.decor.salleDuDepart;
                Assert.That(poseur.Poser(salle), Is.True, "le décor de « " + salle + " » ne se pose pas");
                Assert.That(poseur.Murets, Is.Not.Empty, "aucun tronçon de muret posé pour « " + salle + " » : le test ne prouve rien");

                var fautes = new List<string>();
                foreach (var m in poseur.Murets)
                {
                    string qui = salle + ", " + m.objet.name;
                    fautes.AddRange(FautesDeLaBoite(m.objet, m.boite, m.objet.position, qui));
                    var support = m.objet.Find(HabilleurStudio.NOM_MODELE);
                    if (support != null && !support.GetComponentsInChildren<Transform>().Any(t => t.name == MARQUE + FormesDuDecor.CLE_MURET)) fautes.Add(qui + " : il ne porte pas le modèle de sa clé");
                    if (m.objet.Find(FormesDuDecor.NOM_FORME) != null) fautes.Add(qui + " : sa forme simple est posée sous le modèle");
                    // Le modèle d'un muret remplit la longueur et la hauteur de sa boîte : il se resserre au tronçon.
                    if (support == null) continue;
                    var bornes = BornesDans(support, support.gameObject);
                    if (Mathf.Abs(bornes.size.x - m.boite.x) > TOLERANCE_M) fautes.Add(qui + " : le modèle a " + bornes.size.x + " m de long au lieu de " + m.boite.x);
                    if (Mathf.Abs(bornes.size.y - m.boite.y) > TOLERANCE_M) fautes.Add(qui + " : le modèle monte à " + bornes.size.y + " m au lieu de " + m.boite.y);
                }
                Assert.That(poseur.RacineDesMurets.GetComponentsInChildren<Collider>(true), Is.Empty, "un tronçon de muret de « " + salle + " » a une collision");
                Assert.That(fautes, Is.Empty, "les murets de la salle n'habillent pas leurs tronçons comme la règle le dit :\n" + string.Join("\n", fautes));
            });
        }

        // Les fautes de la forme simple d'une place : elle tient dans sa boîte à plat, en touche les côtés, monte à sa
        // hauteur au-dessus du sol de la place, porte la matière de sa clé, et se voit.
        static List<string> FautesDeLaForme(Transform pose, Vector3 boite, Material matiere, string qui)
        {
            var fautes = new List<string>();
            var forme = pose.Find(FormesDuDecor.NOM_FORME);
            if (forme == null) return new List<string> { qui + " : aucune forme simple posée" };
            var rendu = forme.GetComponent<Renderer>();
            if (rendu == null || !rendu.enabled) fautes.Add(qui + " : sa forme simple ne se voit pas");
            else if (rendu.sharedMaterial != matiere) fautes.Add(qui + " : sa forme simple n'a pas la matière de sa clé");
            var bornes = BornesDans(pose, forme.gameObject);
            if (Mathf.Abs(bornes.size.x - boite.x) > TOLERANCE_M) fautes.Add(qui + " : sa forme simple a " + bornes.size.x + " m de côté au lieu de " + boite.x);
            if (bornes.size.z > boite.z + TOLERANCE_M) fautes.Add(qui + " : sa forme simple dépasse sa boîte en profondeur");
            if (Mathf.Abs(bornes.max.y - boite.y) > TOLERANCE_M) fautes.Add(qui + " : sa forme simple monte à " + bornes.max.y + " m au lieu de " + boite.y);
            if (Mathf.Abs(bornes.center.x) > TOLERANCE_M || Mathf.Abs(bornes.center.z) > TOLERANCE_M) fautes.Add(qui + " : sa forme simple n'est pas au milieu de sa place");
            return fautes;
        }

        // Sans modèle au catalogue pour le décor, les portes et le mannequin gardent leur forme simple, et chaque place du
        // décor des salles montre la sienne, dans sa boîte, dans la matière de sa clé, sans collision ; chaque tronçon de
        // muret de la salle du départ en fait autant dans sa propre boîte.
        [Test]
        public void SansModeleLeDecorGardeSaFormeSimple()
        {
            DansLaScene(scene =>
            {
                var salle = Unique<ControleDeLaSalle>(scene);
                var mannequin = Unique<Mannequin>(scene);
                var catalogue = Catalogue(new[] { "objet:inconnu" }, aDetruire);
                Habilleur(catalogue, aDetruire).AppliquerAuDecor();
                foreach (var cible in new Component[] { salle.porte, salle.secondePorte, mannequin })
                {
                    Assert.That(cible.transform.Find(HabilleurStudio.NOM_MODELE), Is.Null, cible.name + " est habillé sans modèle au catalogue");
                    Assert.That(cible.GetComponent<Renderer>().enabled, Is.True, cible.name + " ne montre plus sa forme simple");
                }

                var poseur = Unique<PoseurDuDecor>(scene);
                poseur.catalogue = catalogue;
                var fautes = new List<string>();
                foreach (var decorDeLaSalle in poseur.decor.salles)
                {
                    Assert.That(poseur.Poser(decorDeLaSalle.salle), Is.True, "le décor de « " + decorDeLaSalle.salle + " » ne se pose pas");
                    Assert.That(poseur.Racine.GetComponentsInChildren<Collider>(true), Is.Empty, "une forme simple de « " + decorDeLaSalle.salle + " » a une collision");
                    for (int i = 0; i < poseur.Poses.Count; i++)
                    {
                        var place = poseur.Places[i];
                        string qui = decorDeLaSalle.salle + ", " + poseur.Poses[i].name;
                        if (poseur.Poses[i].Find(HabilleurStudio.NOM_MODELE) != null) fautes.Add(qui + " : un modèle est posé sans modèle au catalogue");
                        fautes.AddRange(FautesDeLaForme(poseur.Poses[i], BoiteDe(poseur.decor, place), poseur.decor.GabaritDe(place.cle).matiere, qui));
                    }
                }

                // La salle du départ, qui a un enclos : chaque tronçon de muret garde sa forme simple, dans sa boîte.
                Assert.That(poseur.Poser(poseur.decor.salleDuDepart), Is.True, "le décor de « " + poseur.decor.salleDuDepart + " » ne se pose pas");
                Assert.That(poseur.Murets, Is.Not.Empty, "aucun tronçon de muret posé pour « " + poseur.decor.salleDuDepart + " » : le test ne prouve rien");
                var matiereDuMuret = poseur.decor.GabaritDe(FormesDuDecor.CLE_MURET).matiere;
                foreach (var m in poseur.Murets)
                {
                    string qui = poseur.decor.salleDuDepart + ", " + m.objet.name;
                    if (m.objet.Find(HabilleurStudio.NOM_MODELE) != null) fautes.Add(qui + " : un modèle est posé sans modèle au catalogue");
                    fautes.AddRange(FautesDeLaForme(m.objet, m.boite, matiereDuMuret, qui));
                }
                Assert.That(poseur.RacineDesMurets.GetComponentsInChildren<Collider>(true), Is.Empty, "une forme simple de muret a une collision");
                Assert.That(fautes, Is.Empty, "le décor des salles ne garde pas ses formes simples :\n" + string.Join("\n", fautes));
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

        // Rouge d'abord : la porte habillée, nettoyée, garde son modèle allumé pendant qu'elle s'efface, mais son corps est
        // ouvert à l'image du nettoyage : le héros qui la passe à mi-effacement sort de la salle.
        [Test]
        public void LaPorteHabilleeNettoyeeSEffaceEnMontrantSonModeleEtSeLaisseFranchir()
        {
            foreach (var cible in new[] { porte, secondePorte })
                Assert.That(HabilleurStudio.HabillerPorte(cible, DecorDuStudioTests.ModeleDEssai("porte", aDetruire)), Is.Not.Null, "la porte n'est pas habillée : le test ne prouve rien");
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            Nettoyer();

            var ouvertes = new[] { porte, secondePorte }.Where(p => p.Ouverte).ToList();
            Assert.That(ouvertes, Is.Not.Empty, "aucune porte ne s'ouvre au nettoyage : le test ne prouve rien");
            foreach (var ouverte in ouvertes)
            {
                Assert.That(ouverte.EnEffacement, Is.True, ouverte.name + " ne s'efface pas en un temps");
                Assert.That(ouverte.GetComponent<Collider>().enabled, Is.False, ouverte.name + " arrête encore le héros à l'image du nettoyage");
                var modele = ouverte.transform.Find(HabilleurStudio.NOM_MODELE);
                Assert.That(modele, Is.Not.Null);
                var rendus = modele.GetComponentsInChildren<Renderer>(true);
                Assert.That(rendus, Is.Not.Empty);
                Assert.That(rendus.Select(r => r.enabled), Is.All.True, "le modèle de " + ouverte.name + " s'éteint à l'image du nettoyage");
            }

            int indice = Choisir(run.Run.Portes, 0);
            var choisie = indice == 0 ? porte : secondePorte;
            int numero = run.NumeroDeLaSalle;
            Assert.That(choisie.PartDeLEffacement, Is.LessThan(1), "la porte a fini de s'effacer avant que le héros la passe : le test ne prouve rien");
            Franchir(indice);
            Assert.That(run.NumeroDeLaSalle > numero || run.EnHalte, Is.True, "le héros qui passe la porte pendant son effacement ne sort pas de la salle");
        }
    }
}
