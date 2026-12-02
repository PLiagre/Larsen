using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Prouve l'import automatique Studio : le catalogue relie chaque slot valide et refuse l'inconnu,
    // `HabilleurStudio` remplace les rendus primitifs sans ajouter de collider tout en conservant
    // l'éclair blanc au coup reçu et la visibilité d'un ennemi qui revient après chute ; le corps du boss s'habille de même,
    // par son nom au catalogue des ennemis. Chaque clé du catalogue livré a un emploi ; une clé que rien ne lit est rendue
    // sans emploi et se dit au journal.
    public class IntegrationStudioTests
    {
        [Test]
        public void LeCatalogueRelieHerosEnnemiSonEtObjet()
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            var modeleHeros = new GameObject("ModeleHerosTest");
            var modeleEnnemi = new GameObject("ModeleContactTest");
            var modeleEnnemiV2 = new GameObject("ModeleContactV2");
            var modeleObjet = new GameObject("ModeleTorcheTest");
            var clip1 = AudioClip.Create("impact_1", 1024, 1, 48000, false);
            var clip2 = AudioClip.Create("impact_2", 1024, 1, 48000, false);

            try
            {
                Assert.That(catalogue.EstVide, Is.True);

                Assert.That(catalogue.Assigner("heros", new Object[] { modeleHeros }, out string err), Is.True, err);
                Assert.That(catalogue.modeleHeros, Is.SameAs(modeleHeros));
                Assert.That(catalogue.EstVide, Is.False);

                Assert.That(catalogue.Assigner("ennemi:contact", new Object[] { modeleEnnemi }, out err), Is.True, err);
                Assert.That(catalogue.ModeleEnnemi("contact"), Is.SameAs(modeleEnnemi));
                Assert.That(catalogue.Assigner("ennemi:contact", new Object[] { modeleEnnemiV2 }, out err), Is.True, err);
                Assert.That(catalogue.ModeleEnnemi("contact"), Is.SameAs(modeleEnnemiV2), "une réimportation remplace l'entrée existante");
                Assert.That(catalogue.modelesEnnemis, Has.Count.EqualTo(1));

                Assert.That(catalogue.Assigner("sfx:impact", new Object[] { clip1, clip2 }, out err), Is.True, err);
                Assert.That(catalogue.ClipsSon("impact"), Is.EqualTo(new[] { clip1, clip2 }));

                Assert.That(catalogue.Assigner("decor:torche", new Object[] { modeleObjet }, out err), Is.True, err);
                Assert.That(catalogue.ModeleObjet("decor:torche"), Is.SameAs(modeleObjet));
            }
            finally
            {
                Object.DestroyImmediate(catalogue);
                Object.DestroyImmediate(modeleHeros);
                Object.DestroyImmediate(modeleEnnemi);
                Object.DestroyImmediate(modeleEnnemiV2);
                Object.DestroyImmediate(modeleObjet);
                Object.DestroyImmediate(clip1);
                Object.DestroyImmediate(clip2);
            }
        }

        [Test]
        public void LeCatalogueRefuseUnSlotInconnuOuSansAssetCompatible()
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            var modele = new GameObject("ModeleTest");
            var clip = AudioClip.Create("clip_test", 1024, 1, 48000, false);

            try
            {
                Assert.That(catalogue.Assigner("", new Object[] { modele }, out string err), Is.False);
                Assert.That(err, Does.Contain("vide"));

                Assert.That(catalogue.Assigner("inconnu:x", new Object[] { modele }, out err), Is.False);
                Assert.That(err, Does.Contain("inconnu"));

                Assert.That(catalogue.Assigner("heros", new Object[] { clip }, out err), Is.False);
                Assert.That(err, Does.Contain("GameObject"));

                Assert.That(catalogue.Assigner("sfx:impact", new Object[] { modele }, out err), Is.False);
                Assert.That(err, Does.Contain("AudioClip"));
            }
            finally
            {
                Object.DestroyImmediate(catalogue);
                Object.DestroyImmediate(modele);
                Object.DestroyImmediate(clip);
            }
        }

        [Test]
        public void HabillerHerosRemplaceLaCapsuleSansColliderEtConserveLEclair()
        {
            var reglages = HerosTests.ReglageLivre();
            var objetHeros = new GameObject("HerosTest", typeof(MeshFilter), typeof(MeshRenderer));
            var controle = objetHeros.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Corps.height = 2f;

            var eclatObj = new GameObject("EclatTest", typeof(MeshRenderer));
            eclatObj.transform.SetParent(objetHeros.transform, false);
            controle.eclat = eclatObj.GetComponent<MeshRenderer>();

            var modele = GameObject.CreatePrimitive(PrimitiveType.Cube);
            modele.name = "ModeleImporte";

            try
            {
                var pose = HabilleurStudio.HabillerHeros(controle, modele);
                Assert.That(pose, Is.Not.Null);
                Assert.That(pose.name, Is.EqualTo(HabilleurStudio.NOM_MODELE));
                Assert.That(pose.transform.parent, Is.SameAs(objetHeros.transform));
                Assert.That(pose.transform.localPosition.y, Is.EqualTo(-1f).Within(1e-4f));
                Assert.That(objetHeros.GetComponent<MeshRenderer>().enabled, Is.False, "la capsule d'attente est masquée");
                Assert.That(pose.GetComponentsInChildren<Collider>(true), Is.Empty, "aucun collider sur le modèle visuel");

                // Un coup reçu peint en blanc tous les rendus enfants (y compris le modèle Studio), sans toucher à l'éclat.
                controle.Recevoir(1);
                Assert.That(controle.Eclaire, Is.True);
                var bloc = new MaterialPropertyBlock();
                pose.GetComponentInChildren<Renderer>().GetPropertyBlock(bloc);
                Assert.That(bloc.GetColor("_BaseColor"), Is.EqualTo(Color.white));
            }
            finally
            {
                Object.DestroyImmediate(modele);
                Object.DestroyImmediate(objetHeros);
                Object.DestroyImmediate(reglages);
            }
        }

        [Test]
        public void HabillerEnnemiDesactiveLaSilhouetteEtSurvieAuRetourEnScene()
        {
            var objetEnnemi = new GameObject("EnnemiTest");
            var corps = objetEnnemi.AddComponent<CharacterController>();
            corps.height = 2f;
            var silhouette = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            silhouette.name = "Silhouette Capsule";
            silhouette.transform.SetParent(objetEnnemi.transform, false);
            var controle = objetEnnemi.AddComponent<ControleDeLEnnemi>();
            // L'habillage lit `Touchable`, donc l'automate : l'ennemi a besoin de son réglage.
            var reglages = EnnemiTests.ReglageLivre();
            controle.reglages = reglages;
            var modele = GameObject.CreatePrimitive(PrimitiveType.Cube);
            modele.name = "ModeleEnnemiImporte";

            try
            {
                var pose = HabilleurStudio.HabillerEnnemi(controle, modele);
                Assert.That(pose, Is.Not.Null);
                Assert.That(silhouette.activeSelf, Is.False, "la silhouette primitive est désactivée");
                Assert.That(pose.GetComponentsInChildren<Collider>(true), Is.Empty, "aucun collider sur le modèle ennemi");
                Assert.That(pose.transform.localPosition.y, Is.EqualTo(-1f).Within(1e-4f));

                // `Poser` rappelle `Montrer(true)` : la silhouette primitive reste inactive, le modèle Studio reste visible.
                controle.Poser(Vector3.zero);
                Assert.That(silhouette.activeSelf, Is.False);
                Assert.That(pose.GetComponentInChildren<Renderer>().enabled, Is.True);
            }
            finally
            {
                Object.DestroyImmediate(modele);
                Object.DestroyImmediate(objetEnnemi);
                Object.DestroyImmediate(reglages);
            }
        }

        // Le boss s'habille par son nom au catalogue des ennemis, « boss » : l'habilleur trouve son corps parmi les cibles,
        // éteint ses formes simples et pose le modèle, pieds au bas du corps, sans collider ; caché (tombé), le boss cache son
        // modèle, et remontré, ses formes simples restent éteintes.
        [Test]
        public void UnModeleBossHabilleLeCorpsDuBoss()
        {
            var catalogueDesEnnemis = TroisEnnemisTests.CatalogueLivre();
            var boss = catalogueDesEnnemis.FabriquerLeBoss(new Vector3(-600, 0, 600));
            var modele = GameObject.CreatePrimitive(PrimitiveType.Cube);
            modele.name = "ModeleBossImporte";
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            catalogue.modelesEnnemis.Add(new EntreeModeleEnnemi { type = catalogueDesEnnemis.boss.type, modele = modele });
            var hote = new GameObject("Habilleur d'essai");
            try
            {
                Assert.That(catalogue.ModeleEnnemi("boss"), Is.SameAs(modele), "le catalogue du Studio ne rend pas le modèle « boss »");
                var habilleur = hote.AddComponent<HabilleurStudio>();
                habilleur.catalogue = catalogue;
                habilleur.AppliquerDansLaScene();

                var pose = boss.transform.Find(HabilleurStudio.NOM_MODELE);
                Assert.That(pose, Is.Not.Null, "le corps du boss n'est pas habillé");
                Assert.That(pose.GetComponentsInChildren<Collider>(true), Is.Empty, "un collider sur le modèle du boss");
                Assert.That(pose.localPosition.y, Is.EqualTo(-catalogueDesEnnemis.boss.hauteurDuCorps / 2).Within(1e-4f), "le modèle n'a pas les pieds au bas du corps");
                var silhouettes = Enumerable.Range(0, boss.transform.childCount).Select(i => boss.transform.GetChild(i)).Where(t => t.name.StartsWith("Silhouette")).ToList();
                Assert.That(silhouettes, Is.Not.Empty, "le boss n'a pas de formes simples : le test ne prouve rien");
                Assert.That(silhouettes.All(t => !t.gameObject.activeSelf), Is.True, "une forme simple du boss reste allumée sous le modèle");

                boss.Montrer(false);
                Assert.That(pose.GetComponentInChildren<Renderer>().enabled, Is.False, "le boss caché montre son modèle");
                boss.Montrer(true);
                Assert.That(pose.GetComponentInChildren<Renderer>().enabled, Is.True);
                Assert.That(silhouettes.All(t => !t.gameObject.activeSelf), Is.True, "remontré, le boss rallume ses formes simples");

                // Habillé une fois : une seconde application ne pose pas un second modèle.
                habilleur.AppliquerDansLaScene();
                Assert.That(Enumerable.Range(0, boss.transform.childCount).Count(i => boss.transform.GetChild(i).name == HabilleurStudio.NOM_MODELE), Is.EqualTo(1));
            }
            finally
            {
                Object.DestroyImmediate(hote);
                Object.DestroyImmediate(boss.gameObject);
                Object.DestroyImmediate(modele);
                Object.DestroyImmediate(catalogue);
            }
        }

        // Les noms des objets du fichier d'objets du jeu.
        static List<string> NomsDesObjetsDuJeu()
        {
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            return Butin.Lire(texte.text).Objets.Select(o => o.Nom).ToList();
        }

        // Rouge d'abord : chaque clé du catalogue livré du Studio a un emploi : un type du catalogue des ennemis, un son que
        // l'habilleur joue, un objet ou une arme du fichier d'objets, un décor. Un asset livré n'attend pas en silence. Un
        // catalogue sans clé ne prouverait rien.
        [Test]
        public void ChaqueCleDuCatalogueLivreAUnEmploi()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            Assert.That(catalogue, Is.Not.Null, "le catalogue du Studio n'est pas à " + CatalogueDesAssetsStudio.CHEMIN_ASSET);
            int cles = catalogue.modelesEnnemis.Count + catalogue.sons.Count + catalogue.objets.Count;
            Assert.That(cles, Is.GreaterThan(0), "le catalogue livré n'a aucune clé : le contrôle ne prouve rien");
            var types = HabilleurStudio.TypesDEnnemis(TroisEnnemisTests.CatalogueLivre());
            Assert.That(types, Does.Contain("boss"), "les types d'ennemis lus n'ont pas le boss");

            var sansEmploi = HabilleurStudio.ClesSansEmploi(catalogue, NomsDesObjetsDuJeu(), types);
            Assert.That(sansEmploi, Is.Empty, "des clés du catalogue livré n'ont aucun emploi : " + string.Join(", ", sansEmploi));
        }

        // Le contrôle sait échouer : des clés inventées (un décor, un objet, un son, un ennemi que rien ne lit) sont toutes
        // rendues sans emploi, à côté des clés lues, qui ne le sont pas.
        [Test]
        public void DesClesInventeesSontSansEmploi()
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            var modele = new GameObject("Modèle d'essai");
            var clip = AudioClip.Create("clip d'essai", 512, 1, 48000, false);
            try
            {
                var noms = NomsDesObjetsDuJeu();
                var types = HabilleurStudio.TypesDEnnemis(TroisEnnemisTests.CatalogueLivre());
                foreach (string cle in new[] { "decor:torche", "objet:inconnu", "decor:mannequin", "arme:" + noms[0], "objet:" + noms[1] })
                    catalogue.objets.Add(new EntreeObjetStudio { cle = cle, modele = modele });
                catalogue.sons.Add(new EntreeSonStudio { cle = "inconnu", clips = new[] { clip } });
                catalogue.sons.Add(new EntreeSonStudio { cle = HabilleurStudio.SON_DE_L_INTERFACE, clips = new[] { clip } });
                catalogue.modelesEnnemis.Add(new EntreeModeleEnnemi { type = "fantome", modele = modele });
                catalogue.modelesEnnemis.Add(new EntreeModeleEnnemi { type = "boss", modele = modele });

                var sansEmploi = HabilleurStudio.ClesSansEmploi(catalogue, noms, types);
                Assert.That(sansEmploi, Is.EquivalentTo(new[] { "decor:torche", "objet:inconnu", "sfx:inconnu", "ennemi:fantome" }));
            }
            finally
            {
                Object.DestroyImmediate(catalogue);
                Object.DestroyImmediate(modele);
                Object.DestroyImmediate(clip);
            }
        }

        // Une clé sans emploi se dit au journal, une ligne par clé.
        [Test]
        public void UneCleSansEmploiSeDitAuJournal()
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            var modele = new GameObject("Modèle d'essai");
            try
            {
                catalogue.objets.Add(new EntreeObjetStudio { cle = "decor:torche", modele = modele });
                LogAssert.Expect(LogType.Warning, HabilleurStudio.PHRASE_SANS_EMPLOI + "decor:torche");
                var dites = HabilleurStudio.SignalerLesClesSansEmploi(catalogue, NomsDesObjetsDuJeu(), new[] { "contact" });
                Assert.That(dites, Is.EqualTo(new[] { "decor:torche" }));
                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                Object.DestroyImmediate(catalogue);
                Object.DestroyImmediate(modele);
            }
        }

        [Test]
        public void ChoisirClipAlterneLesVariationsEtTolereLeVide()
        {
            var clipA = AudioClip.Create("a", 512, 1, 48000, false);
            var clipB = AudioClip.Create("b", 512, 1, 48000, false);
            try
            {
                int curseur = 0;
                Assert.That(HabilleurStudio.ChoisirClip(null, ref curseur), Is.Null);
                Assert.That(HabilleurStudio.ChoisirClip(new AudioClip[0], ref curseur), Is.Null);

                var banque = new AudioClip[] { clipA, null, clipB };
                Assert.That(HabilleurStudio.ChoisirClip(banque, ref curseur), Is.SameAs(clipA));
                Assert.That(HabilleurStudio.ChoisirClip(banque, ref curseur), Is.SameAs(clipB));
                Assert.That(HabilleurStudio.ChoisirClip(banque, ref curseur), Is.SameAs(clipA));
            }
            finally
            {
                Object.DestroyImmediate(clipA);
                Object.DestroyImmediate(clipB);
            }
        }

        [Test]
        public void VersCheminAssetNormaliseLesCheminsDepotEtUnity()
        {
            Assert.That(
                IntegrationStudio.VersCheminAsset("unity/Assets/Larsen/Assets/3d/heros/heros.fbx"),
                Is.EqualTo("Assets/Larsen/Assets/3d/heros/heros.fbx"));
            Assert.That(
                IntegrationStudio.VersCheminAsset(@"D:\Larsen\unity\Assets\Larsen\Assets\son\impact.wav"),
                Is.EqualTo("Assets/Larsen/Assets/son/impact.wav"));
            Assert.That(IntegrationStudio.VersCheminAsset("musique/morceaux/test/morceau.wav"), Is.Empty);
        }
    }
}
