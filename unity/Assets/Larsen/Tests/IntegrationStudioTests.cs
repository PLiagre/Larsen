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
    // sans emploi et se dit au journal. Un FBX intégré se peint à contours, comme les personnages de `Modeles/`, sa texture
    // embarquée pour ton ; intégré de nouveau, il repeint ses matières dans leurs fichiers. Chaque modèle du catalogue
    // livré se peint à contours.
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

                // Un coup reçu pose l'éclair sur tous les rendus enfants (y compris le modèle Studio), sans toucher à l'éclat.
                controle.Recevoir(1);
                Assert.That(controle.Eclaire, Is.True);
                Assert.That(EclairDuCoup.Porte(pose.GetComponentInChildren<Renderer>()), Is.True, "le modèle du Studio ne porte pas l'éclair du coup reçu");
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
        // rendues sans emploi, à côté des clés lues (dont le tertre, le feu et le muret du décor des salles), qui ne le sont pas.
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
                foreach (string cle in new[] { "decor:torche", "objet:inconnu", "decor:mannequin", "decor:tertre", "decor:feu-funeraire", "decor:muret", "arme:" + noms[0], "objet:" + noms[1] })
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

        // Rouge d'abord : les cinq sons du combat (le sifflement de la lame, l'impact lourd, le coup de dash, l'ennemi touché et
        // l'ennemi qui tombe) que l'habilleur joue ne sont pas sans emploi, et le contrôle sait échouer : une sixième clé que
        // rien ne lit est la seule rendue.
        [Test]
        public void LesCinqSonsDuCombatNeSontPasSansEmploi()
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            var clip = AudioClip.Create("clip d'essai", 512, 1, 48000, false);
            try
            {
                var noms = NomsDesObjetsDuJeu();
                var types = HabilleurStudio.TypesDEnnemis(TroisEnnemisTests.CatalogueLivre());
                var cinq = new[] { HabilleurStudio.SON_LAME, HabilleurStudio.SON_IMPACT_LOURD, HabilleurStudio.SON_COUP_DE_DASH, HabilleurStudio.SON_ENNEMI_TOUCHE, HabilleurStudio.SON_ENNEMI_TOMBE };
                foreach (string cle in cinq) catalogue.sons.Add(new EntreeSonStudio { cle = cle, clips = new[] { clip } });
                Assert.That(catalogue.sons, Has.Count.EqualTo(5), "le catalogue d'essai n'a pas les cinq sons : le contrôle ne prouve rien");

                var sansEmploi = HabilleurStudio.ClesSansEmploi(catalogue, noms, types);
                Assert.That(sansEmploi, Is.Empty, "des sons du combat n'ont aucun emploi : " + string.Join(", ", sansEmploi));

                catalogue.sons.Add(new EntreeSonStudio { cle = "inventee", clips = new[] { clip } });
                sansEmploi = HabilleurStudio.ClesSansEmploi(catalogue, noms, types);
                Assert.That(sansEmploi, Is.EqualTo(new[] { "sfx:inventee" }), "le contrôle ne rend pas la seule clé inventée");
            }
            finally
            {
                Object.DestroyImmediate(catalogue);
                Object.DestroyImmediate(clip);
            }
        }

        // La lame du héros est une clé que le jeu lit : une faute de frappe dans sa clé reste sans emploi, la clé exacte (celle que
        // le contrôle des modèles cherche aussi) ne l'est pas.
        [Test]
        public void LaLameDuHerosEstUneCleLue()
        {
            var fautive = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            var exact = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            var modele = new GameObject("Modèle d'essai");
            try
            {
                var noms = NomsDesObjetsDuJeu();
                var types = HabilleurStudio.TypesDEnnemis(TroisEnnemisTests.CatalogueLivre());
                fautive.objets.Add(new EntreeObjetStudio { cle = "arme:lame-de-brand", modele = modele });
                exact.objets.Add(new EntreeObjetStudio { cle = HabilleurStudio.CLE_LAME_DU_HEROS, modele = modele });

                Assert.That(HabilleurStudio.ClesSansEmploi(fautive, noms, types), Is.EquivalentTo(new[] { "arme:lame-de-brand" }));
                Assert.That(HabilleurStudio.ClesSansEmploi(exact, noms, types), Is.Empty);
                Assert.That(HabilleurStudio.CLE_LAME_DU_HEROS, Is.EqualTo("arme:lame-de-brandr"));
                Assert.That(ControleDesModeles.SLOT_DE_LA_LAME, Is.EqualTo(HabilleurStudio.CLE_LAME_DU_HEROS));
            }
            finally
            {
                Object.DestroyImmediate(fautive);
                Object.DestroyImmediate(exact);
                Object.DestroyImmediate(modele);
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

        // ---- Les matières d'un FBX du Studio ----

        // Le témoin du Studio (`TemoinDuStudio/recette.py`) : une boule « Peinte », à la texture de 8 × 8 pixels embarquée
        // dans le FBX comme celle d'un modèle de Meshy, et une boule « Unie », sans texture.
        const string TEMOIN_DU_STUDIO = "Assets/Larsen/Tests/TemoinDuStudio/temoin-studio.fbx";
        // Le même, sa texture embarquée sous le seul nom « Peinte », sans extension, comme l'image d'un GLB.
        const string TEMOIN_SANS_EXTENSION = "Assets/Larsen/Tests/TemoinDuStudio/temoin-studio-sans-extension.fbx";
        const int COTE_DE_LA_TEXTURE_DU_TEMOIN = 8;
        // Le ton de la boule unie, tel que la recette l'écrit dans le FBX.
        static readonly Color TON_UNI_DU_TEMOIN = new Color(0.3f, 0.42f, 0.5f, 1f);
        const float TOLERANCE_DU_TON = 0.01f;
        // Le dossier où le témoin est copié le temps d'un test : l'intégration écrit à côté du FBX.
        internal const string DOSSIER_D_ESSAI = "Assets/EssaiDeLIntegrationStudio";
        internal const string COPIE_DU_TEMOIN = DOSSIER_D_ESSAI + "/temoin-studio.fbx";
        const string CATALOGUE_D_ESSAI = DOSSIER_D_ESSAI + "/CatalogueDEssai.asset";
        const string SLOT_D_ESSAI = "decor:essai";

        // Une couleur lue d'une matière passe par l'espace de couleur du projet : elle se compare composante par composante,
        // à la tolérance près.
        static float[] Composantes(Color c) => new[] { c.r, c.g, c.b, c.a };

        internal static void PoserLaCopieDuTemoin(string temoin = TEMOIN_DU_STUDIO)
        {
            AssetDatabase.DeleteAsset(DOSSIER_D_ESSAI);
            AssetDatabase.CreateFolder("Assets", DOSSIER_D_ESSAI.Substring("Assets/".Length));
            Assert.That(AssetDatabase.CopyAsset(temoin, COPIE_DU_TEMOIN), Is.True, temoin + " ne se copie pas");
        }

        internal static void IntegrerLaCopie()
        {
            bool ok = IntegrationStudio.IntegrerDansCatalogue(SLOT_D_ESSAI, new[] { COPIE_DU_TEMOIN }, out string message, CATALOGUE_D_ESSAI);
            Assert.That(ok, Is.True, message);
        }

        // Les matières que portent les rendus du modèle intégré, par nom.
        static Dictionary<string, Material> MatieresDeLaCopie()
        {
            var modele = AssetDatabase.LoadAssetAtPath<GameObject>(COPIE_DU_TEMOIN);
            Assert.That(modele, Is.Not.Null, COPIE_DU_TEMOIN + " ne se charge pas");
            var matieres = modele.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).ToList();
            Assert.That(matieres, Has.None.Null, "un rendu du témoin a une case de matière vide");
            return matieres.ToDictionary(m => m.name);
        }

        // Rouge d'abord : un FBX intégré par le Studio porte, sur chaque rendu, une matière à contours rangée dans
        // `Materiaux/` à côté de lui. La texture embarquée y est le ton, que la matière ne teinte pas ; sans texture, le
        // ton est celui du FBX.
        [Test]
        public void UnFbxDuStudioSePeintAContoursAvecSaTextureEtSonTon()
        {
            PoserLaCopieDuTemoin();
            try
            {
                IntegrerLaCopie();
                var matieres = MatieresDeLaCopie();
                Assert.That(matieres.Keys, Is.EquivalentTo(new[] { "Peinte", "Unie" }));
                foreach (var matiere in matieres.Values)
                {
                    Assert.That(matiere.shader.name, Is.EqualTo(RenduAContours.NOM_DU_SHADER), "la matière « " + matiere.name + " »");
                    Assert.That(AssetDatabase.GetAssetPath(matiere), Is.EqualTo(DOSSIER_D_ESSAI + "/Materiaux/" + matiere.name + ".mat"),
                        "la matière « " + matiere.name + " » n'est pas rangée à côté du FBX : le contrôle de la couleur du danger ne la lirait pas");
                }

                var peinte = matieres["Peinte"];
                var texture = peinte.GetTexture("_BaseMap");
                Assert.That(texture, Is.Not.Null, "la texture embarquée n'est pas le ton de la matière peinte");
                Assert.That(AssetDatabase.GetAssetPath(texture), Does.StartWith(DOSSIER_D_ESSAI + "/Textures/"),
                    "la texture de la matière peinte n'est pas écrite à côté du FBX");
                Assert.That(new[] { texture.width, texture.height }, Is.EqualTo(new[] { COTE_DE_LA_TEXTURE_DU_TEMOIN, COTE_DE_LA_TEXTURE_DU_TEMOIN }),
                    "la texture de la matière peinte n'est pas celle du FBX (" + AssetDatabase.GetAssetPath(texture) + ")");
                Assert.That(Composantes(peinte.GetColor("_BaseColor")), Is.EqualTo(Composantes(Color.white)).Within(TOLERANCE_DU_TON), "la texture est teinte");

                var unie = matieres["Unie"];
                Assert.That(unie.GetTexture("_BaseMap"), Is.Null, "la matière unie a reçu une texture");
                Assert.That(Composantes(unie.GetColor("_BaseColor")), Is.EqualTo(Composantes(TON_UNI_DU_TEMOIN)).Within(TOLERANCE_DU_TON),
                    "le ton de la matière unie n'est pas celui du FBX");
            }
            finally
            {
                AssetDatabase.DeleteAsset(DOSSIER_D_ESSAI);
            }
        }

        // Un FBX intégré de nouveau repeint ses matières à contours, même celles qu'une intégration plus ancienne a
        // laissées sur un autre rendu, et chacune garde son fichier : ce qui la désigne déjà la retrouve.
        [Test]
        public void UnFbxIntegreDeNouveauRepeintSesMatieresSansChangerDeFichier()
        {
            PoserLaCopieDuTemoin();
            try
            {
                IntegrerLaCopie();
                var avant = MatieresDeLaCopie();
                var guids = avant.ToDictionary(p => p.Key, p => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(p.Value)));
                var unie = avant["Unie"];
                unie.shader = Shader.Find("Universal Render Pipeline/Lit");
                unie.SetColor("_BaseColor", Color.magenta);
                EditorUtility.SetDirty(unie);
                AssetDatabase.SaveAssets();

                IntegrerLaCopie();
                var apres = MatieresDeLaCopie();
                foreach (var paire in apres)
                {
                    Assert.That(paire.Value.shader.name, Is.EqualTo(RenduAContours.NOM_DU_SHADER), "la matière « " + paire.Key + " »");
                    Assert.That(AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(paire.Value)), Is.EqualTo(guids[paire.Key]),
                        "la matière « " + paire.Key + " » a changé de fichier");
                }
                Assert.That(Composantes(apres["Unie"].GetColor("_BaseColor")), Is.EqualTo(Composantes(TON_UNI_DU_TEMOIN)).Within(TOLERANCE_DU_TON),
                    "le ton repeint n'est pas celui du FBX");
            }
            finally
            {
                AssetDatabase.DeleteAsset(DOSSIER_D_ESSAI);
            }
        }

        // Rouge d'abord : une texture embarquée sans extension d'image ne se lit pas comme une texture. L'intégration
        // échoue en la nommant plutôt que de laisser le modèle sans son ton, ne relie rien, et ne laisse pas derrière elle
        // le fichier illisible.
        [Test]
        public void UneTextureEmbarqueeSansExtensionArreteLIntegration()
        {
            PoserLaCopieDuTemoin(TEMOIN_SANS_EXTENSION);
            try
            {
                bool ok = IntegrationStudio.IntegrerDansCatalogue(SLOT_D_ESSAI, new[] { COPIE_DU_TEMOIN }, out string message, CATALOGUE_D_ESSAI);
                Assert.That(ok, Is.False, "l'intégration passe avec une texture qu'Unity ne lit pas : " + message);
                Assert.That(message, Does.Contain("Peinte").And.Contain(COPIE_DU_TEMOIN));
                Assert.That(AssetDatabase.LoadAssetAtPath<Object>(CATALOGUE_D_ESSAI), Is.Null, "l'intégration ratée a relié le modèle");
                var restes = AssetDatabase.FindAssets(string.Empty, new[] { DOSSIER_D_ESSAI }).Select(AssetDatabase.GUIDToAssetPath)
                    .Where(c => !AssetDatabase.IsValidFolder(c) && c != COPIE_DU_TEMOIN);
                Assert.That(restes, Is.Empty, "l'intégration ratée laisse des fichiers");
            }
            finally
            {
                AssetDatabase.DeleteAsset(DOSSIER_D_ESSAI);
            }
        }

        // La matière bâtie d'une source : une texture est le ton, à son décalage et à son échelle, sans teinte ; sans
        // texture, le ton est celui de la source, lu sous le nom d'URP ou sous celui de l'import ancien.
        [Test]
        public void LaMatiereAContoursPrendLaTextureOuLeTonDeSaSource()
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(ImportDesModeles.CHEMIN_DU_SHADER);
            Assert.That(shader, Is.Not.Null, "le shader à contours n'est pas à " + ImportDesModeles.CHEMIN_DU_SHADER);
            var texture = new Texture2D(4, 4);
            var peinte = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var unie = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var ancienne = new Material(Shader.Find("Unlit/Color"));
            var baties = new List<Material>();
            try
            {
                var decalage = new Vector2(0.25f, 0.5f);
                var echelle = new Vector2(2f, 3f);
                peinte.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.8f, 1f));
                peinte.SetTexture("_BaseMap", texture);
                peinte.SetTextureOffset("_BaseMap", decalage);
                peinte.SetTextureScale("_BaseMap", echelle);
                unie.SetColor("_BaseColor", TON_UNI_DU_TEMOIN);
                ancienne.SetColor("_Color", TON_UNI_DU_TEMOIN);

                var dePeinte = IntegrationStudio.MatiereAContours(peinte, shader);
                var deUnie = IntegrationStudio.MatiereAContours(unie, shader);
                var dAncienne = IntegrationStudio.MatiereAContours(ancienne, shader);
                baties.AddRange(new[] { dePeinte, deUnie, dAncienne });

                Assert.That(baties.Select(m => m.shader), Has.All.SameAs(shader));
                Assert.That(dePeinte.GetTexture("_BaseMap"), Is.SameAs(texture), "la texture de la source n'est pas le ton");
                Assert.That(dePeinte.GetTextureOffset("_BaseMap"), Is.EqualTo(decalage));
                Assert.That(dePeinte.GetTextureScale("_BaseMap"), Is.EqualTo(echelle));
                Assert.That(Composantes(dePeinte.GetColor("_BaseColor")), Is.EqualTo(Composantes(Color.white)).Within(TOLERANCE_DU_TON),
                    "la texture est teinte du ton de la source");
                Assert.That(deUnie.GetTexture("_BaseMap"), Is.Null);
                Assert.That(Composantes(deUnie.GetColor("_BaseColor")), Is.EqualTo(Composantes(TON_UNI_DU_TEMOIN)).Within(TOLERANCE_DU_TON),
                    "le ton d'URP n'est pas repris");
                Assert.That(Composantes(dAncienne.GetColor("_BaseColor")), Is.EqualTo(Composantes(TON_UNI_DU_TEMOIN)).Within(TOLERANCE_DU_TON),
                    "le ton de l'import ancien n'est pas repris");
            }
            finally
            {
                foreach (var m in baties) Object.DestroyImmediate(m);
                Object.DestroyImmediate(peinte);
                Object.DestroyImmediate(unie);
                Object.DestroyImmediate(ancienne);
                Object.DestroyImmediate(texture);
            }
        }

        // Chaque modèle que le catalogue livré range (le héros, les ennemis, les objets, les armes, le décor) se peint à
        // contours, comme les personnages de `Modeles/` : un seul rendu pour tous les modèles.
        [Test]
        public void ChaqueModeleDuCatalogueLivreSePeintAContours()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            Assert.That(catalogue, Is.Not.Null, "le catalogue du Studio n'est pas à " + CatalogueDesAssetsStudio.CHEMIN_ASSET);
            var modeles = new List<(string cle, GameObject modele)>();
            if (catalogue.modeleHeros != null) modeles.Add(("heros", catalogue.modeleHeros));
            modeles.AddRange(catalogue.modelesEnnemis.Where(e => e.modele != null).Select(e => ("ennemi:" + e.type, e.modele)));
            modeles.AddRange(catalogue.objets.Where(e => e.modele != null).Select(e => (e.cle, e.modele)));
            Assert.That(modeles, Is.Not.Empty, "le catalogue livré n'a aucun modèle : le contrôle ne prouve rien");

            var fautes = new List<string>();
            int matieresLues = 0;
            foreach (var (cle, modele) in modeles)
                foreach (var rendu in modele.GetComponentsInChildren<Renderer>(true))
                    foreach (var matiere in rendu.sharedMaterials)
                    {
                        matieresLues++;
                        if (matiere == null) fautes.Add(cle + " : " + rendu.name + " a une case de matière vide");
                        else if (matiere.shader == null || matiere.shader.name != RenduAContours.NOM_DU_SHADER)
                            fautes.Add(cle + " : " + rendu.name + " porte « " + matiere.name + " » (" + (matiere.shader != null ? matiere.shader.name : "sans shader") + ")");
                    }
            Assert.That(matieresLues, Is.GreaterThan(0), "aucune matière lue dans les modèles du catalogue livré");
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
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
