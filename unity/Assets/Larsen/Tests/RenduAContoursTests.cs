using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Garde le rendu à contours : l'asset livré se charge par `Resources` avec des chiffres valides, le tableau « Le rendu à
    // contours » de docs/REGLES.md lui est égal case par case, ni le contour ni l'éclair ne sont dans la famille du danger,
    // et `RenduAContours.Appliquer` pose ses chiffres en variables globales.
    // Le rendu lui-même se juge sur une photo : une sphère à la matière à contours, éclairée de côté, rendue par une caméra
    // dans une texture. Ses pixels sont le ton, l'ombre ou le contour, chacun présent ; le contour disparaît à une épaisseur
    // nulle ; l'éclair du coup reçu (`_Eclair`) fait monter la clarté du corps, sur un modèle uni comme sur un modèle
    // texturé. Chaque jugement est une fonction pure, prouvée aussi sur un rendu qui n'en tient pas la promesse (le shader
    // d'erreur d'URP, qui ignore l'éclair). Le bloc de l'éclair (`EclairDuCoup`) suit la matière : `_Eclair` seul sur la
    // matière à contours, `_Eclair` et le ton mêlé sur une matière Lit, rien une fois retiré. L'éclaircissement d'un corps
    // (`EclaircissementDuCorps`) tire le ton d'une texture sombre vers son ton en gardant les deux tons et le contour, ne
    // change rien à une part de 0, et reste sous l'éclair, qui le laisse en place une fois retiré.
    public class RenduAContoursTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Rendu/Resources/ReglagesDuRendu.asset";
        const string TITRE_DE_LA_SECTION = "## Les modèles";
        const string TITRE_DU_RENDU = "### Le rendu à contours";
        const string SHADER_QUI_IGNORE_L_ECLAIR = "Hidden/Universal Render Pipeline/FallbackError";

        // La photo : une couche que rien d'autre n'occupe, loin de la scène ouverte, sur un fond qu'aucun ton ne touche.
        const int COUCHE = 31;
        const int COTE_PX = 256;
        static readonly Vector3 LIEU = new Vector3(4000f, 4000f, 4000f);
        const float DISTANCE_M = 3f;
        const float CHAMP_DEG = 30f;
        static readonly Color FOND = new Color(0f, 1f, 0f, 1f);
        // Le ton de la sphère : froid, loin du fond et du contour.
        static readonly Color TON = new Color(0.3f, 0.45f, 0.7f, 1f);

        // L'écart toléré entre un pixel et la couleur qu'il doit avoir, par composante, en linéaire sur 8 bits.
        const float TOLERANCE_DU_PIXEL = 0.025f;
        // Les parts des pixels du corps : presque tous sont l'une des trois couleurs, et chacune se voit.
        const float PART_RECONNUE_MIN = 0.95f;
        const float PART_DU_TON_MIN = 0.1f;
        const float PART_DE_L_OMBRE_MIN = 0.1f;
        const float PART_DU_CONTOUR_MIN = 0.02f;
        // À une épaisseur nulle, le contour ne garde au plus que cette part de ce qu'il couvre à l'épaisseur livrée.
        const float PART_DU_CONTOUR_SANS_EPAISSEUR_MAX = 0.2f;
        // Le corps couvre au moins cette part de la photo, sans quoi rien n'a été rendu.
        const float PART_DU_CORPS_MIN = 0.1f;
        // De combien l'éclair doit faire monter la clarté moyenne du corps.
        const float MONTEE_DE_L_ECLAIR_MIN = 0.1f;

        static readonly int COULEUR = Shader.PropertyToID("_BaseColor");

        Light soleilDAvant;

        [SetUp]
        public void RetenirLaScene() => soleilDAvant = RenderSettings.sun;

        [TearDown]
        public void RendreLesReglagesLivres()
        {
            RenderSettings.sun = soleilDAvant;
            Assert.That(RenduAContours.Appliquer(ReglagesLivres()), Is.True);
        }

        static ReglagesDuRendu ReglagesLivres()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDuRendu>(CHEMIN_DES_REGLAGES);
            Assert.That(reglages, Is.Not.Null, "les réglages du rendu ne sont pas à " + CHEMIN_DES_REGLAGES);
            return reglages;
        }

        static void SurUneCopie(Action<ReglagesDuRendu> faire)
        {
            var copie = Object.Instantiate(ReglagesLivres());
            try
            {
                faire(copie);
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        [Test]
        public void LAssetLivreSeChargeParResourcesEtParAssetDatabase()
        {
            var parResources = Resources.Load<ReglagesDuRendu>(RenduAContours.CHEMIN_DANS_RESOURCES);
            Assert.That(parResources, Is.Not.Null, "Resources ne trouve rien à « " + RenduAContours.CHEMIN_DANS_RESOURCES + " » : le jeu ne poserait aucun réglage");
            Assert.That(AssetDatabase.GetAssetPath(parResources), Is.EqualTo(CHEMIN_DES_REGLAGES));
            Assert.That(Shader.Find(RenduAContours.NOM_DU_SHADER), Is.Not.Null, "le shader « " + RenduAContours.NOM_DU_SHADER + " » est introuvable");
        }

        [Test]
        public void LesChiffresLivresSontValides()
        {
            var fautes = ReglagesLivres().Fautes();
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void ChaqueChiffreFauxEstVuEtNomme()
        {
            SurUneCopie(c =>
            {
                c.epaisseurDuContour = 0;
                c.seuilDeLOmbre = 1;
                c.partDeLOmbre = 0;
                c.couleurDuContour = new Color(0.1f, 0.1f, 0.2f, 0.5f);
                c.couleurDeLEclair = new Color(1f, 1f, 1f, 0.5f);
                c.partDeLEclair = 0;
                var fautes = c.Fautes();
                Assert.That(fautes.Select(f => f.Substring(0, f.IndexOf(' '))),
                    Is.EquivalentTo(new[] { "epaisseurDuContour", "seuilDeLOmbre", "partDeLOmbre", "couleurDuContour", "couleurDeLEclair", "partDeLEclair" }), string.Join("\n", fautes));
            });
            SurUneCopie(c =>
            {
                c.seuilDeLOmbre = 0;
                c.partDeLOmbre = 1;
                c.partDeLEclair = 1.01f;
                Assert.That(c.Fautes(), Has.Count.EqualTo(3), string.Join("\n", c.Fautes()));
            });
            SurUneCopie(c =>
            {
                c.partDeLEclair = 1;
                Assert.That(c.Fautes(), Is.Empty, "un éclair qui remplace tout le ton est refusé : " + string.Join("\n", c.Fautes()));
            });
        }

        // Le tableau du rendu, lu dans docs/REGLES.md : le texte de la sous-section, qui échoue si elle manque.
        static string TexteDuRendu()
        {
            string chemin = Path.Combine(Application.dataPath, "..", "..", "docs", "REGLES.md");
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DU_RENDU);
            Assert.That(sousSection, Is.Not.Null, "la section « " + TITRE_DE_LA_SECTION + " » n'a pas de sous-section « " + TITRE_DU_RENDU + " »");
            return sousSection;
        }

        [Test]
        public void LeTableauDuRenduEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDuRendu());
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau (| réglage | `champ` | valeur |) dans « Le rendu à contours » : le contrôle ne prouve rien");
            var champs = ReglesDeLAmbianceTests.ChampsDeLAmbiance(ReglagesLivres());
            Assert.That(champs.Select(c => c.champ), Is.EquivalentTo(new[] { "epaisseurDuContour", "seuilDeLOmbre", "partDeLOmbre", "couleurDuContour", "couleurDeLEclair", "partDeLEclair" }));

            var fautes = ReglesDeLAmbianceTests.Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UneLigneRetireeEtUneValeurChangeeDuTableauSontVues()
        {
            string texte = TexteDuRendu();
            var champs = ReglesDeLAmbianceTests.ChampsDeLAmbiance(ReglagesLivres());

            string sans = string.Join("\n", texte.Split('\n').Where(l => !(l.StartsWith("|") && l.Contains("`partDeLOmbre`"))));
            Assert.That(sans, Is.Not.EqualTo(texte), "la ligne de `partDeLOmbre` n'est pas dans le tableau : l'essai ne prouve rien");
            var fautesSans = ReglesDeLAmbianceTests.Fautes(ReglesDuHerosTests.Tableau(sans), champs);
            Assert.That(fautesSans, Has.Count.EqualTo(1), string.Join("\n", fautesSans));
            Assert.That(fautesSans[0], Does.StartWith("partDeLOmbre :"));

            string autre = string.Join("\n", texte.Split('\n').Select(l => l.StartsWith("|") && l.Contains("`epaisseurDuContour`") ? "| épaisseur du contour | `epaisseurDuContour` | 0,05 m |" : l));
            Assert.That(autre, Is.Not.EqualTo(texte), "la ligne de `epaisseurDuContour` n'est pas dans le tableau : l'essai ne prouve rien");
            var fautesAutre = ReglesDeLAmbianceTests.Fautes(ReglesDuHerosTests.Tableau(autre), champs);
            Assert.That(fautesAutre, Has.Count.EqualTo(1), string.Join("\n", fautesAutre));
            Assert.That(fautesAutre[0], Does.StartWith("epaisseurDuContour :"));

            string couleur = string.Join("\n", texte.Split('\n').Select(l => l.StartsWith("|") && l.Contains("`couleurDuContour`") ? "| couleur du contour | `couleurDuContour` | (0,08 ; 0,1 ; 0,3) |" : l));
            var fautesCouleur = ReglesDeLAmbianceTests.Fautes(ReglesDuHerosTests.Tableau(couleur), champs);
            Assert.That(fautesCouleur, Has.Count.EqualTo(1), string.Join("\n", fautesCouleur));
            Assert.That(fautesCouleur[0], Does.StartWith("couleurDuContour :"));
        }

        [Test]
        public void UnAssetDontUneValeurChangeEstVu()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDuRendu());
            SurUneCopie(c =>
            {
                c.seuilDeLOmbre += 0.1f;
                c.couleurDuContour = new Color(0.2f, c.couleurDuContour.g, c.couleurDuContour.b, 1f);
                var fautes = ReglesDeLAmbianceTests.Fautes(tableau, ReglesDeLAmbianceTests.ChampsDeLAmbiance(c));
                Assert.That(fautes.Select(f => f.Substring(0, f.IndexOf(' '))), Is.EquivalentTo(new[] { "seuilDeLOmbre", "couleurDuContour" }), string.Join("\n", fautes));
            });
        }

        [Test]
        public void NiLeContourNiLEclairNeSontDansLaFamilleDuDanger()
        {
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            var couleurs = CouleurDuDangerTests.CouleursDuReglage(CHEMIN_DES_REGLAGES).ToList();
            Assert.That(couleurs.Select(c => c.ou), Has.Some.Contains("couleurDuContour"), "la couleur du contour n'est pas lue : le contrôle ne prouve rien");
            Assert.That(couleurs.Select(c => c.ou), Has.Some.Contains("couleurDeLEclair"), "la couleur de l'éclair n'est pas lue : le contrôle ne prouve rien");
            var fautes = CouleurDuDangerTests.Fautes(couleurs, danger);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            // L'ombre garde la teinte du ton qu'elle assombrit : la couleur du danger, assombrie de la part livrée, s'y lit encore.
            var ombreDuDanger = new Color(danger.r * ReglagesLivres().partDeLOmbre, danger.g * ReglagesLivres().partDeLOmbre, danger.b * ReglagesLivres().partDeLOmbre, 1f);
            Assert.That(CouleurDuDangerTests.DansLaFamilleDuDanger(ombreDuDanger, danger), Is.True, "l'ombre d'un ton du danger ne s'y lit plus : le contrôle des tons ne verrait rien");
        }

        [Test]
        public void UnContourOuUnEclairDuDangerEstVu()
        {
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            SurUneCopie(c =>
            {
                c.couleurDuContour = CouleurDuDangerTests.UneCouleurDeLaFamille();
                c.couleurDeLEclair = CouleurDuDangerTests.UneCouleurDeLaFamille();
                var fautes = CouleurDuDangerTests.Fautes(new[] { ("couleurDuContour", c.couleurDuContour), ("couleurDeLEclair", c.couleurDeLEclair) }, danger);
                Assert.That(fautes, Has.Count.EqualTo(2), string.Join("\n", fautes));
            });
        }

        [Test]
        public void AppliquerPoseLesChiffresEnVariablesGlobales()
        {
            Assert.That(RenduAContours.Appliquer(ReglagesLivres()), Is.True);
            DesGlobalesEgalesA(ReglagesLivres());

            SurUneCopie(c =>
            {
                c.epaisseurDuContour = 0.07f;
                c.seuilDeLOmbre = 0.3f;
                c.partDeLOmbre = 0.2f;
                c.couleurDuContour = new Color(0.2f, 0.3f, 0.4f, 1f);
                c.couleurDeLEclair = new Color(0.9f, 0.95f, 1f, 1f);
                c.partDeLEclair = 0.6f;
                Assert.That(RenduAContours.Appliquer(c), Is.True);
                DesGlobalesEgalesA(c);
                Assert.That(RenduAContours.ReglagesPoses, Is.SameAs(c), "les réglages posés ne sont pas ceux qu'on vient de poser");
            });
        }

        [Test]
        public void DesReglagesNulsNeChangentRienEtLeJournalLeDit()
        {
            Assert.That(RenduAContours.Appliquer(ReglagesLivres()), Is.True);
            LogAssert.Expect(LogType.Error, new Regex("RENDU"));
            Assert.That(RenduAContours.Appliquer(null), Is.False);
            DesGlobalesEgalesA(ReglagesLivres());
        }

        static void DesGlobalesEgalesA(ReglagesDuRendu r)
        {
            Assert.That(Shader.GetGlobalFloat(RenduAContours.EPAISSEUR_DU_CONTOUR), Is.EqualTo(r.epaisseurDuContour).Within(1e-6), "épaisseur du contour");
            Assert.That(Shader.GetGlobalFloat(RenduAContours.SEUIL_DE_L_OMBRE), Is.EqualTo(r.seuilDeLOmbre).Within(1e-6), "seuil de l'ombre");
            Assert.That(Shader.GetGlobalFloat(RenduAContours.PART_DE_L_OMBRE), Is.EqualTo(r.partDeLOmbre).Within(1e-6), "part de l'ombre");
            var lue = Shader.GetGlobalColor(RenduAContours.COULEUR_DU_CONTOUR);
            var voulue = QualitySettings.activeColorSpace == ColorSpace.Linear ? r.couleurDuContour.linear : r.couleurDuContour;
            Assert.That(new[] { lue.r, lue.g, lue.b }, Is.EqualTo(new[] { voulue.r, voulue.g, voulue.b }).Within(1e-4), "couleur du contour");
            var eclair = Shader.GetGlobalColor(RenduAContours.COULEUR_DE_L_ECLAIR);
            var eclairVoulu = QualitySettings.activeColorSpace == ColorSpace.Linear ? r.couleurDeLEclair.linear : r.couleurDeLEclair;
            Assert.That(new[] { eclair.r, eclair.g, eclair.b }, Is.EqualTo(new[] { eclairVoulu.r, eclairVoulu.g, eclairVoulu.b }).Within(1e-4), "couleur de l'éclair");
            Assert.That(Shader.GetGlobalFloat(RenduAContours.PART_DE_L_ECLAIR), Is.EqualTo(r.partDeLEclair).Within(1e-6), "part de l'éclair");
        }

        // ---- Les modèles acceptés ----

        // Chaque fichier FBX des dossiers de `Modeles/` que le contrôle accepte.
        static List<string> FichiersDesModelesAcceptes()
        {
            var dossiers = ControleDesModeles.DossiersDeModeles().Where(d => ControleDesModeles.ControlerLeDossier(d).Accepte).ToList();
            Assert.That(dossiers, Is.Not.Empty, "aucun modèle accepté : le contrôle ne prouve rien");
            return dossiers.SelectMany(d => Directory.GetFiles(d, "*.fbx").Select(f => f.Replace('\\', '/'))).ToList();
        }

        [Test]
        public void ChaqueRenduDUnModeleAcceptePorteLaMatiereAContours()
        {
            int rendus = 0;
            foreach (var fichier in FichiersDesModelesAcceptes())
            {
                var modele = AssetDatabase.LoadAssetAtPath<GameObject>(fichier);
                Assert.That(modele, Is.Not.Null, fichier + " ne se charge pas");
                foreach (var rendu in modele.GetComponentsInChildren<Renderer>(true))
                {
                    rendus++;
                    foreach (var matiere in rendu.sharedMaterials)
                        Assert.That(matiere != null ? matiere.shader.name : "aucune", Is.EqualTo(RenduAContours.NOM_DU_SHADER), fichier + " : " + rendu.name);
                }
                Assert.That(ControleDesModeles.FautesDuRendu(modele), Is.Empty, fichier);
            }
            Assert.That(rendus, Is.GreaterThan(0), "aucun rendu dans les modèles acceptés : le contrôle ne prouve rien");
        }

        [Test]
        public void UnRenduALaMatiereLitEstVu()
        {
            var corps = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(ModelesTests.CORPS_DU_TEMOIN));
            var lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            try
            {
                Assert.That(ControleDesModeles.FautesDuRendu(corps), Is.Empty, "le corps du témoin est refusé tel quel");
                var rendu = corps.GetComponentInChildren<SkinnedMeshRenderer>(true);
                rendu.sharedMaterials = rendu.sharedMaterials.Select(_ => lit).ToArray();
                var fautes = ControleDesModeles.FautesDuRendu(corps);
                Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
                Assert.That(fautes[0], Does.Contain(rendu.name));

                rendu.sharedMaterials = new Material[] { null };
                Assert.That(ControleDesModeles.FautesDuRendu(corps), Has.Count.EqualTo(1), "une case de matière vide passe");
            }
            finally
            {
                Object.DestroyImmediate(corps);
                Object.DestroyImmediate(lit);
            }
        }

        [Test]
        public void LesTonsDesModelesAcceptesEtLeurOmbreNeSontPasDansLaFamilleDuDanger()
        {
            float part = ReglagesLivres().partDeLOmbre;
            var tons = new List<(string ou, Color couleur)>();
            foreach (var fichier in FichiersDesModelesAcceptes())
                foreach (var rendu in AssetDatabase.LoadAssetAtPath<GameObject>(fichier).GetComponentsInChildren<Renderer>(true))
                    foreach (var matiere in rendu.sharedMaterials.Where(m => m != null))
                    {
                        var ton = matiere.GetColor(COULEUR);
                        tons.Add((fichier + " " + matiere.name, ton));
                        tons.Add((fichier + " " + matiere.name + " à l'ombre", Fois(ton, part)));
                    }
            Assert.That(tons, Is.Not.Empty, "aucun ton lu dans les modèles acceptés : le contrôle ne prouve rien");
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            var fautes = CouleurDuDangerTests.Fautes(tons, danger);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

            var duDanger = tons.Select(t => (t.ou, couleur: danger)).ToList();
            Assert.That(CouleurDuDangerTests.Fautes(duDanger, danger), Has.Count.EqualTo(tons.Count), "un modèle peint du danger n'est pas vu");
        }

        // ---- La photo ----

        // Ce que la photo montre : ses pixels, en linéaire, et le fond sur lequel ils se lisent.
        public sealed class Photo
        {
            public Color[] pixels;
            public Color fond;
            public IEnumerable<Color> Corps => pixels.Where(p => !Proche(p, fond));
        }

        static bool Proche(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) <= TOLERANCE_DU_PIXEL && Mathf.Abs(a.g - b.g) <= TOLERANCE_DU_PIXEL && Mathf.Abs(a.b - b.b) <= TOLERANCE_DU_PIXEL;

        static float Clarte(Color c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        static Color Fois(Color c, float part) => new Color(c.r * part, c.g * part, c.b * part, 1f);

        // Rend une sphère de `matiere`, éclairée de côté par une lumière principale qui porte des ombres, avec `bloc` sur son
        // rendu s'il est donné et les réglages `reglages` posés. Tout ce qui est posé est détruit avant de rendre la main.
        static Photo Photographier(Material matiere, MaterialPropertyBlock bloc, ReglagesDuRendu reglages)
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                var rendu = sphere.GetComponent<MeshRenderer>();
                rendu.sharedMaterial = matiere;
                rendu.SetPropertyBlock(bloc);
                return Photographier(rendu, reglages);
            }
            finally
            {
                Object.DestroyImmediate(sphere);
            }
        }

        // Rend `rendu` tel qu'il est peint (sa matière, son bloc), mené le temps de la photo loin de la scène, sur une couche
        // à lui, éclairé de côté par une lumière principale qui porte des ombres, avec les réglages `reglages` posés. Le rendu
        // reprend sa place, sa couche et ses ombres ; ce qui est posé pour la photo est détruit avant de rendre la main.
        static Photo Photographier(Renderer rendu, ReglagesDuRendu reglages)
        {
            Assert.That(RenduAContours.Appliquer(reglages), Is.True);
            var objet = rendu.gameObject;
            int coucheDAvant = objet.layer;
            var placeDAvant = objet.transform.position;
            var ombresPorteesDAvant = rendu.shadowCastingMode;
            bool ombresRecuesDAvant = rendu.receiveShadows;
            var lumiere = new GameObject("Lumière de l'essai du rendu", typeof(Light));
            var objetCamera = new GameObject("Caméra de l'essai du rendu", typeof(Camera));
            var cible = new RenderTexture(COTE_PX, COTE_PX, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var image = new Texture2D(COTE_PX, COTE_PX, TextureFormat.RGBA32, false, true);
            var actifDAvant = RenderTexture.active;
            try
            {
                objet.layer = COUCHE;
                objet.transform.position += LIEU - rendu.bounds.center;
                rendu.shadowCastingMode = ShadowCastingMode.On;
                rendu.receiveShadows = true;

                // La lumière va de la gauche vers la droite de la photo : la moitié gauche de la sphère est éclairée.
                var l = lumiere.GetComponent<Light>();
                l.type = LightType.Directional;
                l.shadows = LightShadows.Hard;
                l.intensity = 1f;
                l.color = Color.white;
                lumiere.transform.rotation = Quaternion.LookRotation(Vector3.right + Vector3.forward * 0.2f);
                RenderSettings.sun = l;

                var camera = objetCamera.GetComponent<Camera>();
                camera.cullingMask = 1 << COUCHE;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = FOND;
                camera.fieldOfView = CHAMP_DEG;
                camera.nearClipPlane = 0.1f;
                camera.farClipPlane = 20f;
                camera.allowMSAA = false;
                camera.allowHDR = false;
                objetCamera.transform.SetPositionAndRotation(LIEU - Vector3.forward * DISTANCE_M, Quaternion.identity);

                RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = cible });
                RenderTexture.active = cible;
                image.ReadPixels(new Rect(0, 0, COTE_PX, COTE_PX), 0, 0);
                image.Apply();
                return new Photo { pixels = image.GetPixels(), fond = FOND };
            }
            finally
            {
                RenderTexture.active = actifDAvant;
                Object.DestroyImmediate(image);
                cible.Release();
                Object.DestroyImmediate(cible);
                Object.DestroyImmediate(objetCamera);
                Object.DestroyImmediate(lumiere);
                objet.layer = coucheDAvant;
                objet.transform.position = placeDAvant;
                rendu.shadowCastingMode = ombresPorteesDAvant;
                rendu.receiveShadows = ombresRecuesDAvant;
            }
        }

        static Material MatiereAContours(Color ton)
        {
            var shader = Shader.Find(RenduAContours.NOM_DU_SHADER);
            Assert.That(shader, Is.Not.Null, "le shader « " + RenduAContours.NOM_DU_SHADER + " » est introuvable");
            Assert.That(shader.isSupported, Is.True, "le shader « " + RenduAContours.NOM_DU_SHADER + " » ne se compile pas sur cette machine");
            var matiere = new Material(shader);
            matiere.SetColor(COULEUR, ton);
            return matiere;
        }

        // Le bloc que pose un coup reçu sur un rendu à la matière à contours.
        static MaterialPropertyBlock Eclair()
        {
            var bloc = new MaterialPropertyBlock();
            bloc.SetFloat(EclairDuCoup.ECLAIR, 1f);
            return bloc;
        }

        // Le compte des pixels du corps : ceux du ton, de l'ombre, du contour, et le total.
        public static (int ton, int ombre, int contour, int corps) Compter(Photo photo, Color ton, float partDeLOmbre, Color contour)
        {
            Color tonLineaire = ton.linear, ombre = Fois(ton.linear, partDeLOmbre), contourLineaire = contour.linear;
            int nTon = 0, nOmbre = 0, nContour = 0, nCorps = 0;
            foreach (var p in photo.Corps)
            {
                nCorps++;
                if (Proche(p, tonLineaire)) nTon++;
                else if (Proche(p, ombre)) nOmbre++;
                else if (Proche(p, contourLineaire)) nContour++;
            }
            return (nTon, nOmbre, nContour, nCorps);
        }

        // Les couleurs du corps qui ne sont ni le ton, ni l'ombre, ni le contour, les plus nombreuses d'abord : ce qu'un
        // échec montre.
        static string Inconnues(Photo photo, Color ton, float partDeLOmbre, Color contour)
        {
            Color tonLineaire = ton.linear, ombre = Fois(ton.linear, partDeLOmbre), contourLineaire = contour.linear;
            var inconnues = photo.Corps
                .Where(p => !Proche(p, tonLineaire) && !Proche(p, ombre) && !Proche(p, contourLineaire))
                .GroupBy(p => (Mathf.RoundToInt(p.r * 255), Mathf.RoundToInt(p.g * 255), Mathf.RoundToInt(p.b * 255)))
                .OrderByDescending(g => g.Count())
                .Take(5)
                .Select(g => g.Key + " × " + g.Count());
            return "attendus (sur 255) : ton " + Octets(tonLineaire) + ", ombre " + Octets(ombre) + ", contour " + Octets(contourLineaire)
                + " ; autres : " + string.Join(", ", inconnues);
        }

        static string Octets(Color c) => (Mathf.RoundToInt(c.r * 255), Mathf.RoundToInt(c.g * 255), Mathf.RoundToInt(c.b * 255)).ToString();

        // Ce que la photo dit de faux face à la promesse des deux tons et du contour ; vide si elle la tient.
        public static List<string> FautesDesDeuxTons((int ton, int ombre, int contour, int corps) compte, int pixels)
        {
            var fautes = new List<string>();
            if (compte.corps < PART_DU_CORPS_MIN * pixels)
            {
                fautes.Add("le corps couvre " + compte.corps + " pixels sur " + pixels + " : rien n'a été rendu, la photo ne prouve rien");
                return fautes;
            }
            float corps = compte.corps;
            float reconnus = (compte.ton + compte.ombre + compte.contour) / corps;
            if (reconnus < PART_RECONNUE_MIN) fautes.Add("seuls " + (reconnus * 100).ToString("0.#") + " % des pixels du corps sont le ton, l'ombre ou le contour : le rendu nuance");
            if (compte.ton / corps < PART_DU_TON_MIN) fautes.Add("le ton couvre " + (compte.ton / corps * 100).ToString("0.#") + " % du corps");
            if (compte.ombre / corps < PART_DE_L_OMBRE_MIN) fautes.Add("l'ombre couvre " + (compte.ombre / corps * 100).ToString("0.#") + " % du corps");
            if (compte.contour / corps < PART_DU_CONTOUR_MIN) fautes.Add("le contour couvre " + (compte.contour / corps * 100).ToString("0.#") + " % du corps");
            return fautes;
        }

        // Ce que l'éclair dit de faux : il doit faire monter la clarté moyenne du corps, et le corps doit avoir été rendu.
        public static List<string> FautesDeLEclair(Photo avant, Photo apres)
        {
            var fautes = new List<string>();
            var corpsAvant = avant.Corps.ToList();
            var corpsApres = apres.Corps.ToList();
            if (corpsAvant.Count < PART_DU_CORPS_MIN * avant.pixels.Length || corpsApres.Count < PART_DU_CORPS_MIN * apres.pixels.Length)
            {
                fautes.Add("le corps n'est pas rendu : la photo ne prouve rien");
                return fautes;
            }
            float montee = corpsApres.Average(Clarte) - corpsAvant.Average(Clarte);
            if (montee < MONTEE_DE_L_ECLAIR_MIN)
                fautes.Add("l'éclair fait monter la clarté du corps de " + montee.ToString("0.###") + ", il faut au moins " + MONTEE_DE_L_ECLAIR_MIN);
            return fautes;
        }

        [Test]
        public void LeModeleSePeintEnDeuxTonsEtUnContour()
        {
            var reglages = ReglagesLivres();
            var matiere = MatiereAContours(TON);
            try
            {
                var photo = Photographier(matiere, null, reglages);
                var compte = Compter(photo, TON, reglages.partDeLOmbre, reglages.couleurDuContour);
                var fautes = FautesDesDeuxTons(compte, photo.pixels.Length);
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes) + "\n(ton " + compte.ton + ", ombre " + compte.ombre + ", contour " + compte.contour + ", corps " + compte.corps + ")\n"
                    + Inconnues(photo, TON, reglages.partDeLOmbre, reglages.couleurDuContour));
            }
            finally
            {
                Object.DestroyImmediate(matiere);
            }
        }

        [Test]
        public void UnRenduQuiNuanceOuSansContourEstVu()
        {
            var reglages = ReglagesLivres();
            var matiere = MatiereAContours(TON);
            var lisse = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            try
            {
                lisse.SetColor(COULEUR, TON);
                var photoLisse = Photographier(lisse, null, reglages);
                Assert.That(FautesDesDeuxTons(Compter(photoLisse, TON, reglages.partDeLOmbre, reglages.couleurDuContour), photoLisse.pixels.Length), Is.Not.Empty, "un rendu Lit passe pour un rendu à contours");

                SurUneCopie(sansContour =>
                {
                    sansContour.epaisseurDuContour = 0;
                    var photo = Photographier(matiere, null, sansContour);
                    var compte = Compter(photo, TON, reglages.partDeLOmbre, reglages.couleurDuContour);
                    Assert.That(FautesDesDeuxTons(compte, photo.pixels.Length), Has.Some.StartWith("le contour couvre"), "un contour d'épaisseur nulle passe");

                    var livre = Compter(Photographier(matiere, null, reglages), TON, reglages.partDeLOmbre, reglages.couleurDuContour);
                    Assert.That(compte.contour, Is.LessThanOrEqualTo(PART_DU_CONTOUR_SANS_EPAISSEUR_MAX * livre.contour), "le contour ne suit pas son épaisseur : " + compte.contour + " pixels à 0 m, " + livre.contour + " à l'épaisseur livrée");
                });

                Assert.That(FautesDesDeuxTons((0, 0, 0, 10), COTE_PX * COTE_PX), Has.Some.Contains("rien n'a été rendu"));
            }
            finally
            {
                Object.DestroyImmediate(matiere);
                Object.DestroyImmediate(lisse);
            }
        }

        [Test]
        public void LEclairSePeintSurUnModeleUni()
        {
            var reglages = ReglagesLivres();
            var matiere = MatiereAContours(TON);
            try
            {
                var avant = Photographier(matiere, null, reglages);
                var apres = Photographier(matiere, Eclair(), reglages);
                var fautes = FautesDeLEclair(avant, apres);
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(matiere);
            }
        }

        // Rouge d'abord : l'éclair qu'un coup reçu pose se voit sur un modèle texturé comme sur un modèle uni. Le témoin du
        // Studio, intégré, porte une boule « Peinte » (sa texture pour ton, la matière blanche) et une boule « Unie » ; un
        // héros qui les porte reçoit un coup, et chaque boule, photographiée sans puis avec le bloc que le coup lui a laissé,
        // monte en clarté.
        [Test]
        public void LEclairDuCoupRecuSePeintSurUnModeleTexture()
        {
            var reglages = ReglagesLivres();
            var reglagesDuHeros = HerosTests.ReglageLivre();
            GameObject heros = null;
            IntegrationStudioTests.PoserLaCopieDuTemoin();
            try
            {
                IntegrationStudioTests.IntegrerLaCopie();
                var modele = AssetDatabase.LoadAssetAtPath<GameObject>(IntegrationStudioTests.COPIE_DU_TEMOIN);
                Assert.That(modele, Is.Not.Null, IntegrationStudioTests.COPIE_DU_TEMOIN + " ne se charge pas");

                heros = new GameObject("Héros de l'essai de l'éclair", typeof(MeshFilter), typeof(MeshRenderer));
                var controle = heros.AddComponent<ControleDuHeros>();
                controle.reglages = reglagesDuHeros;
                var temoin = Object.Instantiate(modele, heros.transform, false);
                var rendus = temoin.GetComponentsInChildren<MeshRenderer>(true).ToDictionary(r => r.sharedMaterial.name);
                Assert.That(rendus.Keys, Is.EquivalentTo(new[] { "Peinte", "Unie" }));
                Assert.That(rendus["Peinte"].sharedMaterial.GetTexture("_BaseMap"), Is.Not.Null, "la boule peinte n'a pas de texture : l'essai ne prouve rien");

                controle.Recevoir(1);
                Assert.That(controle.Eclaire, Is.True, "le héros touché ne s'éclaire pas : l'essai ne prouve rien");

                var fautes = new List<string>();
                foreach (var paire in rendus)
                {
                    var rendu = paire.Value;
                    var bloc = new MaterialPropertyBlock();
                    rendu.GetPropertyBlock(bloc);
                    Assert.That(bloc.isEmpty, Is.False, "le coup reçu n'a rien posé sur la boule « " + paire.Key + " »");
                    var apres = Photographier(rendu, reglages);
                    rendu.SetPropertyBlock(null);
                    var avant = Photographier(rendu, reglages);
                    rendu.SetPropertyBlock(bloc);
                    fautes.AddRange(FautesDeLEclair(avant, apres).Select(f => "la boule « " + paire.Key + " » : " + f));
                }
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            }
            finally
            {
                if (heros != null) Object.DestroyImmediate(heros);
                Object.DestroyImmediate(reglagesDuHeros);
                AssetDatabase.DeleteAsset(IntegrationStudioTests.DOSSIER_D_ESSAI);
            }
        }

        [Test]
        public void UnShaderQuiIgnoreLEclairNeSEclairePas()
        {
            var shader = Shader.Find(SHADER_QUI_IGNORE_L_ECLAIR);
            Assert.That(shader, Is.Not.Null, "le shader « " + SHADER_QUI_IGNORE_L_ECLAIR + " » est introuvable : l'essai ne prouve rien");
            var matiere = new Material(shader);
            try
            {
                var avant = Photographier(matiere, null, ReglagesLivres());
                var apres = Photographier(matiere, Eclair(), ReglagesLivres());
                Assert.That(avant.Corps.Count(), Is.GreaterThan(PART_DU_CORPS_MIN * avant.pixels.Length), "le shader d'erreur n'est pas rendu : l'essai ne prouve rien");
                Assert.That(FautesDeLEclair(avant, apres), Has.Some.StartWith("l'éclair fait monter"), "un shader qui ignore l'éclair passe pour éclairé");
            }
            finally
            {
                Object.DestroyImmediate(matiere);
            }
            var vide = new Photo { pixels = Enumerable.Repeat(FOND, 16).ToArray(), fond = FOND };
            Assert.That(FautesDeLEclair(vide, vide), Has.Some.Contains("ne prouve rien"));
        }

        // Le bloc de l'éclair suit la matière du rendu : `_Eclair` seul sur la matière à contours, dont le ton n'est pas
        // touché ; `_Eclair` et le ton mêlé de la couleur de l'éclair pour sa part sur une matière Lit, qui ignore `_Eclair` ;
        // retiré, plus aucun bloc. Une part de 0,6 et une couleur qui n'est pas blanche montrent que le mélange les suit : la
        // couleur seule, ou le ton seul, s'écarteraient du ton voulu de bien plus que la tolérance.
        [Test]
        public void LeBlocDeLEclairSuitLaMatiere()
        {
            var aContours = MatiereAContours(TON);
            var lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            var spheres = new[] { GameObject.CreatePrimitive(PrimitiveType.Sphere), GameObject.CreatePrimitive(PrimitiveType.Sphere) };
            try
            {
                lit.SetColor(COULEUR, TON);
                var rendus = spheres.Select(s => s.GetComponent<MeshRenderer>()).ToArray();
                rendus[0].sharedMaterial = aContours;
                rendus[1].sharedMaterial = lit;
                var travail = new MaterialPropertyBlock();
                var lu = new MaterialPropertyBlock();
                SurUneCopie(c =>
                {
                    c.couleurDeLEclair = new Color(0.9f, 0.95f, 1f, 1f);
                    c.partDeLEclair = 0.6f;
                    Assert.That(RenduAContours.Appliquer(c), Is.True);
                    foreach (var rendu in rendus)
                    {
                        Assert.That(EclairDuCoup.Porte(rendu), Is.False, "« " + rendu.sharedMaterial.shader.name + " » porte l'éclair avant le coup");
                        EclairDuCoup.Peindre(rendu, true, travail);
                        Assert.That(EclairDuCoup.Porte(rendu), Is.True, "« " + rendu.sharedMaterial.shader.name + " » ne porte pas l'éclair");
                    }

                    rendus[0].GetPropertyBlock(lu);
                    Assert.That(lu.HasColor(COULEUR), Is.False, "l'éclair change le ton de la matière à contours : sur un modèle texturé, il ne se verrait pas");

                    rendus[1].GetPropertyBlock(lu);
                    Assert.That(lu.HasColor(COULEUR), Is.True, "l'éclair ne peint pas la matière Lit, qui ignore _Eclair");
                    bool lineaire = QualitySettings.activeColorSpace == ColorSpace.Linear;
                    Color ton = lineaire ? TON.linear : TON, couleur = lineaire ? c.couleurDeLEclair.linear : c.couleurDeLEclair;
                    var mele = new Color(ton.r + (couleur.r - ton.r) * c.partDeLEclair, ton.g + (couleur.g - ton.g) * c.partDeLEclair, ton.b + (couleur.b - ton.b) * c.partDeLEclair, 1f);
                    var voulu = lineaire ? mele.gamma : mele;
                    var peint = lu.GetColor(COULEUR);
                    Assert.That(new[] { peint.r, peint.g, peint.b }, Is.EqualTo(new[] { voulu.r, voulu.g, voulu.b }).Within(1e-3),
                        "la matière Lit n'a pas le ton mêlé de l'éclair pour sa part");

                    foreach (var rendu in rendus)
                    {
                        EclairDuCoup.Peindre(rendu, false, travail);
                        Assert.That(rendu.HasPropertyBlock(), Is.False, "l'éclair retiré, « " + rendu.sharedMaterial.shader.name + " » garde un bloc");
                        Assert.That(EclairDuCoup.Porte(rendu), Is.False);
                    }
                });
            }
            finally
            {
                foreach (var sphere in spheres) Object.DestroyImmediate(sphere);
                Object.DestroyImmediate(aContours);
                Object.DestroyImmediate(lit);
            }
        }

        // ---- L'éclaircissement d'un corps ----

        // Une texture sombre, comme celle d'un corps livré qui se perd dans la neige de nuit, et l'os pâle vers lequel le
        // corps est tiré ; la part essayée. Le ton sombre, son ombre et le contour restent à plus de la tolérance d'un pixel
        // l'un de l'autre : plus sombre, l'ombre se confondrait avec le contour et la photo ne les compterait plus.
        static readonly Color TON_SOMBRE = new Color(0.42f, 0.38f, 0.34f, 1f);
        static readonly Color OS_PALE = new Color(0.86f, 0.84f, 0.78f, 1f);
        const float PART_D_ECLAIRCISSEMENT = 0.5f;

        // Une matière à contours blanche dont le ton est une texture unie de `ton`, lue comme une couleur (sRGB).
        static Material MatiereTexturee(Color ton, out Texture2D texture)
        {
            texture = new Texture2D(4, 4, TextureFormat.RGBA32, false, false) { filterMode = FilterMode.Point };
            texture.SetPixels(Enumerable.Repeat(ton, 16).ToArray());
            texture.Apply();
            var matiere = MatiereAContours(Color.white);
            matiere.SetTexture("_BaseMap", texture);
            return matiere;
        }

        // Une sphère de `matiere` passée à `essai`, puis détruite.
        static void AvecUneSphere(Material matiere, Action<MeshRenderer> essai)
        {
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                var rendu = sphere.GetComponent<MeshRenderer>();
                rendu.sharedMaterial = matiere;
                essai(rendu);
            }
            finally
            {
                Object.DestroyImmediate(sphere);
            }
        }

        // Le nombre de pixels de deux photos qui diffèrent de plus d'un octet sur un canal.
        static int PixelsDifferents(Photo a, Photo b)
        {
            Assert.That(a.pixels.Length, Is.EqualTo(b.pixels.Length));
            const float OCTET = 1.5f / 255f;
            int n = 0;
            for (int i = 0; i < a.pixels.Length; i++)
                if (Mathf.Abs(a.pixels[i].r - b.pixels[i].r) > OCTET || Mathf.Abs(a.pixels[i].g - b.pixels[i].g) > OCTET || Mathf.Abs(a.pixels[i].b - b.pixels[i].b) > OCTET) n++;
            return n;
        }

        // Les fautes de la photo `photo` face aux deux tons et au contour, le ton attendu étant `ton`, et de quoi les lire.
        static string DeuxTons(Photo photo, Color ton, ReglagesDuRendu reglages, out List<string> fautes)
        {
            var compte = Compter(photo, ton, reglages.partDeLOmbre, reglages.couleurDuContour);
            fautes = FautesDesDeuxTons(compte, photo.pixels.Length);
            return string.Join("\n", fautes) + "\n(ton " + compte.ton + ", ombre " + compte.ombre + ", contour " + compte.contour + ", corps " + compte.corps + ")\n"
                + Inconnues(photo, ton, reglages.partDeLOmbre, reglages.couleurDuContour);
        }

        // Une sphère à la texture sombre, éclaircie à la moitié vers un os pâle par le bloc de son instance : son ton devient
        // le mélange de la texture et de l'os, plus clair, et elle garde ses deux tons en aplat, son ombre franche et son
        // contour. Rouge d'abord : la sphère non éclaircie n'a pas ce ton, et c'est vu. La matière n'est pas touchée.
        [Test]
        public void LEclaircissementTireLeTonVersSonTonEnGardantSesDeuxTonsEtSonContour()
        {
            var reglages = ReglagesLivres();
            var matiere = MatiereTexturee(TON_SOMBRE, out var texture);
            try
            {
                var tonDAvant = matiere.GetColor(COULEUR);
                Color attendu = EclairDuCoup.Meler(TON_SOMBRE, OS_PALE, PART_D_ECLAIRCISSEMENT);
                AvecUneSphere(matiere, rendu =>
                {
                    var sombre = Photographier(rendu, reglages);
                    string lu = DeuxTons(sombre, TON_SOMBRE, reglages, out var fautesSombres);
                    Assert.That(fautesSombres, Is.Empty, "la sphère sombre n'est pas peinte de sa texture : l'essai ne prouve rien\n" + lu);
                    DeuxTons(sombre, attendu, reglages, out var sombreCommeEclaircie);
                    Assert.That(sombreCommeEclaircie, Is.Not.Empty, "la sphère non éclaircie passe pour éclaircie : le contrôle du ton ne prouve rien");

                    var e = EclaircissementDuCorps.Poser(rendu.gameObject, PART_D_ECLAIRCISSEMENT, OS_PALE, new[] { rendu });
                    Assert.That(e.rendus, Is.EqualTo(new Renderer[] { rendu }));
                    Assert.That(rendu.HasPropertyBlock(), Is.True, "l'éclaircissement ne pose pas de bloc sur le rendu");
                    var eclaircie = Photographier(rendu, reglages);
                    lu = DeuxTons(eclaircie, attendu, reglages, out var fautes);
                    Assert.That(fautes, Is.Empty, "la sphère éclaircie n'est pas en deux tons du mélange, avec son contour\n" + lu);

                    float avant = sombre.Corps.Average(Clarte), apres = eclaircie.Corps.Average(Clarte);
                    TestContext.Out.WriteLine("clarté moyenne du corps : " + avant.ToString("0.###") + " sombre, " + apres.ToString("0.###") + " éclairci à " + PART_D_ECLAIRCISSEMENT);
                    Assert.That(apres - avant, Is.GreaterThan(MONTEE_DE_L_ECLAIR_MIN), "l'éclaircissement ne fait pas monter la clarté du corps");
                    Assert.That(matiere.GetColor(COULEUR), Is.EqualTo(tonDAvant), "l'éclaircissement a touché la matière");
                    Assert.That(rendu.sharedMaterial, Is.SameAs(matiere), "l'éclaircissement a changé la matière du rendu");
                });
            }
            finally
            {
                Object.DestroyImmediate(matiere);
                Object.DestroyImmediate(texture);
            }
        }

        // À une part de 0, l'éclaircissement ne pose rien, et un bloc qui porte une part de 0 et un ton peint la même photo,
        // à l'octet près, que pas de bloc du tout : le shader ne change le ton que pour une part au-dessus de 0. Ramené à 0,
        // il ne laisse pas de bloc.
        [Test]
        public void UnEclaircissementNulNeChangeRien()
        {
            var reglages = ReglagesLivres();
            var matiere = MatiereTexturee(TON_SOMBRE, out var texture);
            try
            {
                AvecUneSphere(matiere, rendu =>
                {
                    var sansBloc = Photographier(rendu, reglages);
                    EclaircissementDuCorps.Poser(rendu.gameObject, 0, OS_PALE, new[] { rendu });
                    Assert.That(rendu.HasPropertyBlock(), Is.False, "un éclaircissement nul pose un bloc");
                    Assert.That(PixelsDifferents(sansBloc, Photographier(rendu, reglages)), Is.Zero, "un éclaircissement nul change la photo");

                    var forge = new MaterialPropertyBlock();
                    forge.SetFloat(EclairDuCoup.ECLAIRCISSEMENT, 0);
                    forge.SetVector(EclairDuCoup.TON_D_ECLAIRCISSEMENT, new Vector4(1, 1, 1, 1));
                    rendu.SetPropertyBlock(forge);
                    Assert.That(PixelsDifferents(sansBloc, Photographier(rendu, reglages)), Is.Zero, "le shader change le ton à une part de 0");
                    Assert.That(EclairDuCoup.LireLEclaircissement(rendu, null, out _), Is.Zero);
                    rendu.SetPropertyBlock(null);

                    // Rouge d'abord : la comparaison voit un éclaircissement posé.
                    var e = EclaircissementDuCorps.Poser(rendu.gameObject, PART_D_ECLAIRCISSEMENT, OS_PALE, new[] { rendu });
                    Assert.That(PixelsDifferents(sansBloc, Photographier(rendu, reglages)), Is.GreaterThan(0), "la photo éclaircie est celle du corps sombre : la comparaison ne prouve rien");
                    e.part = 0;
                    e.Appliquer();
                    Assert.That(rendu.HasPropertyBlock(), Is.False, "l'éclaircissement ramené à 0 laisse un bloc");
                    Assert.That(PixelsDifferents(sansBloc, Photographier(rendu, reglages)), Is.Zero, "l'éclaircissement ramené à 0 change encore la photo");
                });
            }
            finally
            {
                Object.DestroyImmediate(matiere);
                Object.DestroyImmediate(texture);
            }
        }

        // Le corps éclairci reçoit un coup : l'éclair se peint par-dessus l'éclaircissement et rend le corps plus clair
        // encore ; retiré, l'éclaircissement reste, sa part et son ton intacts, et la photo redevient celle du corps éclairci.
        // L'éclaircissement reposé pendant l'éclair le garde. La pièce que le corps tient, hors de la liste de ses rendus, n'est
        // jamais éclaircie : frappée puis rendue, elle n'a plus de bloc, comme avant.
        [Test]
        public void LEclairResteAuDessusDeLEclaircissementEtLeLaisseEnPlace()
        {
            var reglages = ReglagesLivres();
            var matiere = MatiereTexturee(TON_SOMBRE, out var texture);
            var piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                AvecUneSphere(matiere, rendu =>
                {
                    piece.transform.SetParent(rendu.transform, false);
                    var renduDeLaPiece = piece.GetComponent<MeshRenderer>();
                    renduDeLaPiece.sharedMaterial = matiere;
                    var e = EclaircissementDuCorps.Poser(rendu.gameObject, PART_D_ECLAIRCISSEMENT, OS_PALE, new[] { rendu });
                    Assert.That(renduDeLaPiece.HasPropertyBlock(), Is.False, "la pièce tenue est éclaircie");
                    float part = EclairDuCoup.LireLEclaircissement(rendu, null, out var ton);
                    Assert.That(part, Is.EqualTo(PART_D_ECLAIRCISSEMENT).Within(1e-6));
                    var eclaircie = Photographier(rendu, reglages);

                    var travail = new MaterialPropertyBlock();
                    EclairDuCoup.Peindre(rendu, true, travail);
                    Assert.That(EclairDuCoup.Porte(rendu), Is.True, "le corps éclairci ne porte pas l'éclair");
                    Assert.That(EclairDuCoup.LireLEclaircissement(rendu, null, out var tonSousLEclair), Is.EqualTo(part).Within(1e-6), "l'éclair efface la part de l'éclaircissement");
                    Assert.That(tonSousLEclair, Is.EqualTo(ton), "l'éclair change le ton de l'éclaircissement");
                    var eclairee = Photographier(rendu, reglages);
                    var fautes = FautesDeLEclair(eclaircie, eclairee);
                    TestContext.Out.WriteLine("clarté moyenne du corps : " + eclaircie.Corps.Average(Clarte).ToString("0.###") + " éclairci, " + eclairee.Corps.Average(Clarte).ToString("0.###") + " sous l'éclair");
                    Assert.That(fautes, Is.Empty, "l'éclair ne se voit pas sur le corps éclairci :\n" + string.Join("\n", fautes));

                    // L'éclaircissement reposé pendant l'éclair ne l'éteint pas.
                    e.Appliquer();
                    Assert.That(EclairDuCoup.Porte(rendu), Is.True, "l'éclaircissement reposé éteint l'éclair");

                    EclairDuCoup.Peindre(rendu, false, travail);
                    Assert.That(rendu.HasPropertyBlock(), Is.True, "l'éclair retiré emporte l'éclaircissement");
                    Assert.That(EclairDuCoup.Porte(rendu), Is.False, "l'éclair retiré reste posé");
                    Assert.That(EclairDuCoup.LireLEclaircissement(rendu, null, out var tonApres), Is.EqualTo(part).Within(1e-6), "l'éclair retiré change la part de l'éclaircissement");
                    Assert.That(tonApres, Is.EqualTo(ton), "l'éclair retiré change le ton de l'éclaircissement");
                    Assert.That(PixelsDifferents(eclaircie, Photographier(rendu, reglages)), Is.Zero, "l'éclair retiré, le corps n'est pas revenu à son éclaircissement");

                    EclairDuCoup.Peindre(renduDeLaPiece, true, travail);
                    Assert.That(EclairDuCoup.LireLEclaircissement(renduDeLaPiece, null, out _), Is.Zero, "l'éclair éclaircit la pièce tenue");
                    EclairDuCoup.Peindre(renduDeLaPiece, false, travail);
                    Assert.That(renduDeLaPiece.HasPropertyBlock(), Is.False, "l'éclair retiré, la pièce tenue garde un bloc");
                });
            }
            finally
            {
                Object.DestroyImmediate(piece);
                Object.DestroyImmediate(matiere);
                Object.DestroyImmediate(texture);
            }
        }
    }
}
