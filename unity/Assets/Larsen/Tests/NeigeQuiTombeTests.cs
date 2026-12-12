using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La neige qui tombe sur l'arène : ses réglages livrés sont entièrement réglés, chacun de leurs refus est prouvé sur une
    // copie et nomme son champ, et le plafond de l'opacité reste sous l'alpha de la zone du danger : la neige n'est jamais
    // plus opaque qu'une attaque. La première scène porte une seule neige, reliée aux réglages livrés et à sa matière, sans
    // collisionneur ; `Appliquer` donne au système de particules la densité, la taille, l'opacité, la couleur et la chute des
    // réglages, sans collision ni ombre, et des réglages au-dessus d'un plafond n'allument rien. Le tableau « La neige » de
    // docs/REGLES.md dit, valeur par valeur, ce que dit l'asset.
    public class NeigeQuiTombeTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Ambiance/ReglagesDeLaNeige.asset";
        const string CHEMIN_DE_LA_MATIERE = "Assets/Larsen/Rendu/Neige.mat";
        const string CHEMIN_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
        const string NOM_DE_LA_NEIGE = "Neige";
        const string TITRE_DE_LA_SECTION = "## L'ambiance";
        const string TITRE_DE_LA_NEIGE = "### La neige";
        const float TOLERANCE = 1e-4f;

        static ReglagesDeLaNeige Livres()
        {
            var r = AssetDatabase.LoadAssetAtPath<ReglagesDeLaNeige>(CHEMIN_DES_REGLAGES);
            Assert.That(r, Is.Not.Null, "les réglages de la neige ne sont pas à " + CHEMIN_DES_REGLAGES);
            return r;
        }

        static Material Matiere()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DE_LA_MATIERE);
            Assert.That(m, Is.Not.Null, "la matière de la neige n'est pas à " + CHEMIN_DE_LA_MATIERE);
            return m;
        }

        static void SurUneCopie(Action<ReglagesDeLaNeige> abimer, Action<ReglagesDeLaNeige> verifier)
        {
            var copie = Object.Instantiate(Livres());
            try
            {
                abimer(copie);
                verifier(copie);
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // Ce que les réglages ont de faux face à la zone du danger : un plafond d'opacité qui n'est pas sous son alpha.
        public static List<string> FautesFaceAuDanger(ReglagesDeLaNeige r, float alphaDuDanger)
        {
            var fautes = new List<string>();
            if (!(r.opaciteMaximale < alphaDuDanger))
                fautes.Add("opaciteMaximale (" + r.opaciteMaximale + ") n'est pas sous l'alpha de la zone du danger (" + alphaDuDanger + ") : un flocon pourrait couvrir une attaque");
            return fautes;
        }

        [Test]
        public void LesReglagesLivresSontEntierementRegles()
        {
            var fautes = Livres().Fautes();
            Assert.That(fautes, Is.Empty, "les réglages de la neige livrés ont des fautes :\n" + string.Join("\n", fautes));
        }

        static IEnumerable<TestCaseData> Refus()
        {
            Action<ReglagesDeLaNeige> a;
            a = r => r.densite = r.densiteMaximale * 2;
            yield return new TestCaseData(a, "densite").SetName("Refus_densite_au_dela_du_plafond");
            a = r => r.densite = 0;
            yield return new TestCaseData(a, "densite").SetName("Refus_densite_a_zero");
            a = r => r.densite = float.NaN;
            yield return new TestCaseData(a, "densite").SetName("Refus_NaN_densite");
            a = r => r.densiteMaximale = 0;
            yield return new TestCaseData(a, "densiteMaximale").SetName("Refus_plafond_de_densite_a_zero");
            a = r => r.taille = r.tailleMaximale * 2;
            yield return new TestCaseData(a, "taille").SetName("Refus_taille_au_dela_du_plafond");
            a = r => r.taille = 0;
            yield return new TestCaseData(a, "taille").SetName("Refus_taille_a_zero");
            a = r => r.tailleMaximale = float.NaN;
            yield return new TestCaseData(a, "tailleMaximale").SetName("Refus_NaN_plafond_de_taille");
            a = r => r.opacite = r.opaciteMaximale + 0.1f;
            yield return new TestCaseData(a, "opacite").SetName("Refus_opacite_au_dela_du_plafond");
            a = r => r.opacite = float.NaN;
            yield return new TestCaseData(a, "opacite").SetName("Refus_NaN_opacite");
            a = r => r.opaciteMaximale = 1.5f;
            yield return new TestCaseData(a, "opaciteMaximale").SetName("Refus_plafond_d_opacite_au_dela_de_un");
            a = r => r.vitesseDeChute = 0;
            yield return new TestCaseData(a, "vitesseDeChute").SetName("Refus_chute_a_zero");
            a = r => r.vitesseDeChute = float.NaN;
            yield return new TestCaseData(a, "vitesseDeChute").SetName("Refus_NaN_chute");
            a = r => r.couleur = new Color(1, 1, 1, 0);
            yield return new TestCaseData(a, "couleur").SetName("Refus_couleur_non_reglee");
            a = r => r.coteDuVolume = 0;
            yield return new TestCaseData(a, "coteDuVolume").SetName("Refus_volume_a_zero");
            a = r => r.hauteurDeChute = float.NaN;
            yield return new TestCaseData(a, "hauteurDeChute").SetName("Refus_NaN_hauteur_de_chute");
        }

        [TestCaseSource(nameof(Refus))]
        public void UneFauteEstRefuseeEtNommeSonChamp(Action<ReglagesDeLaNeige> abimer, string champ)
        {
            SurUneCopie(abimer, copie =>
            {
                var fautes = copie.Fautes();
                Assert.That(fautes, Is.Not.Empty, "la copie abîmée (" + champ + ") n'est pas refusée");
                Assert.That(fautes.Any(f => f.StartsWith(champ + " ")), Is.True, "aucune faute ne nomme « " + champ + " » :\n" + string.Join("\n", fautes));
            });
        }

        // La neige n'est jamais plus opaque que la zone du danger ; un plafond égal ou au-dessus de son alpha est vu.
        [Test]
        public void LePlafondDOpaciteResteSousLAlphaDuDanger()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null, "la matière du danger n'est pas à " + CHEMIN_DU_DANGER);
            float alpha = danger.GetColor("_BaseColor").a;
            Assert.That(alpha, Is.GreaterThan(0), "la zone du danger est invisible : le contrôle ne prouve rien");
            Assert.That(FautesFaceAuDanger(Livres(), alpha), Is.Empty, string.Join("\n", FautesFaceAuDanger(Livres(), alpha)));

            SurUneCopie(r => r.opaciteMaximale = alpha, copie => Assert.That(FautesFaceAuDanger(copie, alpha), Has.Count.EqualTo(1), "un plafond égal à l'alpha du danger n'est pas vu"));
            SurUneCopie(r => r.opaciteMaximale = alpha + 0.1f, copie => Assert.That(FautesFaceAuDanger(copie, alpha), Has.Count.EqualTo(1), "un plafond au-dessus de l'alpha du danger n'est pas vu"));
        }

        [Test]
        public void LaScenePorteUneSeuleNeigeRelieeAuxReglagesLivresSansCollision()
        {
            var chemin = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).First();
            bool dejaOuverte = SceneManager.GetSceneByPath(chemin).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemin) : EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                var neiges = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<NeigeQuiTombe>(true)).ToList();
                Assert.That(neiges, Has.Count.EqualTo(1), "la scène ne porte pas une seule neige");
                var neige = neiges[0];
                Assert.That(neige.name, Is.EqualTo(NOM_DE_LA_NEIGE));
                Assert.That(neige.transform.parent, Is.Null, "la neige n'est pas une racine de la scène");
                Assert.That(neige.reglages, Is.SameAs(Livres()), "la neige n'a pas les réglages livrés");
                Assert.That(neige.matiere, Is.SameAs(Matiere()), "la neige n'a pas sa matière");
                Assert.That(neige.GetComponentsInChildren<Collider>(true), Is.Empty, "la neige a un collisionneur : elle toucherait au jeu");
                Assert.That(neige.transform.childCount, Is.EqualTo(0), "les flocons sont posés dans la scène : ils se fabriquent en jeu");
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [Test]
        public void LaMatiereDesFloconsEstNonEclaireeEtTransparente()
        {
            var m = Matiere();
            Assert.That(m.shader.name, Is.EqualTo("Universal Render Pipeline/Particles/Unlit"), "les flocons ne sont pas des particules non éclairées");
            Assert.That(m.GetFloat("_Surface"), Is.EqualTo(1), "les flocons ne sont pas transparents");
            var c = m.GetColor("_BaseColor");
            Assert.That(c.b, Is.GreaterThanOrEqualTo(c.r), "la matière des flocons n'est pas froide");
        }

        // Une neige d'essai, ses flocons fabriqués par `Appliquer`, puis détruite.
        static void AvecUneNeige(ReglagesDeLaNeige reglages, Action<NeigeQuiTombe, bool> verifier)
        {
            var objet = new GameObject("Neige d'essai");
            try
            {
                var neige = objet.AddComponent<NeigeQuiTombe>();
                neige.reglages = reglages;
                neige.matiere = Matiere();
                verifier(neige, neige.Appliquer());
            }
            finally
            {
                Object.DestroyImmediate(objet);
            }
        }

        [Test]
        public void AppliquerDonneAuxFloconsLesReglages()
        {
            var r = Livres();
            AvecUneNeige(r, (neige, appliquee) =>
            {
                Assert.That(appliquee, Is.True, "les réglages livrés ne s'appliquent pas");
                var s = neige.Systeme;
                Assert.That(s, Is.Not.Null, "aucun système de particules fabriqué");
                Assert.That(s.transform.parent, Is.SameAs(neige.transform));
                var principal = s.main;
                Assert.That(s.emission.enabled, Is.True);
                Assert.That(s.emission.rateOverTime.constant, Is.EqualTo(r.densite).Within(TOLERANCE), "la densité n'est pas celle des réglages");
                Assert.That(principal.startSize.constant, Is.EqualTo(r.taille).Within(TOLERANCE), "la taille n'est pas celle des réglages");
                var couleur = principal.startColor.color;
                Assert.That(couleur.a, Is.EqualTo(r.opacite).Within(TOLERANCE), "l'opacité n'est pas celle des réglages");
                Assert.That(new[] { couleur.r, couleur.g, couleur.b }, Is.EqualTo(new[] { r.couleur.r, r.couleur.g, r.couleur.b }).Within(TOLERANCE), "la couleur n'est pas celle des réglages");
                Assert.That(s.velocityOverLifetime.enabled, Is.True);
                Assert.That(s.velocityOverLifetime.y.constant, Is.EqualTo(-r.vitesseDeChute).Within(TOLERANCE), "la chute n'est pas celle des réglages");
                Assert.That(principal.startLifetime.constant * r.vitesseDeChute, Is.EqualTo(r.hauteurDeChute).Within(TOLERANCE), "un flocon ne meurt pas au sol");
                Assert.That(s.transform.position.y - neige.transform.position.y, Is.EqualTo(r.hauteurDeChute).Within(TOLERANCE), "les flocons ne naissent pas à la hauteur de chute");
                Assert.That(s.shape.scale.x, Is.EqualTo(r.coteDuVolume).Within(TOLERANCE));
                Assert.That(s.shape.scale.z, Is.EqualTo(r.coteDuVolume).Within(TOLERANCE));
                Assert.That(principal.simulationSpace, Is.EqualTo(ParticleSystemSimulationSpace.World), "les flocons suivraient leur volume");
                Assert.That(principal.prewarm && principal.loop, Is.True, "la neige n'est pas déjà là au lancement");
                Assert.That(principal.maxParticles, Is.GreaterThanOrEqualTo(Mathf.CeilToInt(r.densite * r.DureeDeChute)), "le système ne tient pas une chute entière de flocons");
                Assert.That(s.collision.enabled, Is.False, "les flocons entrent en collision");
                Assert.That(neige.GetComponentsInChildren<Collider>(true), Is.Empty, "la neige fabriquée a un collisionneur");
                var rendu = s.GetComponent<ParticleSystemRenderer>();
                Assert.That(rendu.sharedMaterial, Is.SameAs(Matiere()), "les flocons n'ont pas leur matière");
                Assert.That(rendu.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), "les flocons portent une ombre");
            });
        }

        // Le plafond n'est jamais dépassé à l'écran : des réglages au-dessus d'un plafond n'allument aucune neige.
        [Test]
        public void DesReglagesAuDelaDUnPlafondNAllumentRien()
        {
            SurUneCopie(r => r.densite = r.densiteMaximale * 2, copie =>
                AvecUneNeige(copie, (neige, appliquee) =>
                {
                    Assert.That(appliquee, Is.False, "une densité au-delà du plafond s'applique");
                    Assert.That(neige.Systeme == null || !neige.Systeme.emission.enabled, Is.True, "une neige au-delà du plafond tombe");
                }));
        }

        static string TexteDeLaNeige()
        {
            string chemin = ReglesDuHerosTests.CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DE_LA_NEIGE);
            Assert.That(sousSection, Is.Not.Null, "la section « L'ambiance » n'a pas de sous-section « " + TITRE_DE_LA_NEIGE + " »");
            return sousSection;
        }

        [Test]
        public void LeTableauDeLaNeigeEstEgalALAsset()
        {
            var tableau = ReglesDuHerosTests.Tableau(TexteDeLaNeige());
            Assert.That(tableau, Is.Not.Empty, "aucune ligne de tableau dans « La neige » : le contrôle ne prouve rien");
            var champs = ReglesDeLAmbianceTests.ChampsDeLAmbiance(Livres());
            Assert.That(champs.Select(c => c.champ), Is.EquivalentTo(new[]
            {
                "densite", "densiteMaximale", "taille", "tailleMaximale", "opacite", "opaciteMaximale", "vitesseDeChute", "couleur", "coteDuVolume", "hauteurDeChute",
            }), "la lecture de l'asset ne donne pas les champs attendus");
            var fautes = ReglesDeLAmbianceTests.Fautes(tableau, champs);
            Assert.That(fautes, Is.Empty, "le tableau « La neige » dit autre chose que l'asset :\n" + string.Join("\n", fautes));

            // Le contrôle sait échouer : un asset dont la densité change n'est plus celui du tableau.
            SurUneCopie(r => r.densite += 1, copie =>
            {
                var autres = ReglesDeLAmbianceTests.Fautes(tableau, ReglesDeLAmbianceTests.ChampsDeLAmbiance(copie));
                Assert.That(autres, Has.Count.EqualTo(1).And.Some.StartsWith("densite :"), string.Join("\n", autres));
            });
        }
    }
}
