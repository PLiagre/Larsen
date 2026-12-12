using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Lieu = Larsen.AmbianceDeLArene.Lieu;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'ambiance suit l'état du jeu : la salle en combat, la halte à la halte, le boss dès l'entrée par le cercle ou par la
    // porte de la run, sa teinte celle de la section entendue (jamais celle qui n'est que demandée), et la relance rend la
    // salle tout de suite. Le fondu se compte sur l'horloge audio. Ce qui est vu au repos et ce qui est appliqué (la lumière,
    // l'éclairage ambiant, la lueur des feux et la couleur de leurs lumières, battement compris) sont comparés aux réglages
    // livrés ; les collisions et les places de la scène ne bougent pas quand l'ambiance change.
    public class AmbianceDeLAreneTests
    {
        const float TOLERANCE = 1e-4f;
        public const string CHEMIN_DU_DECOR = "Assets/Larsen/Rendu/Decor.mat";
        static readonly int EMISSION = Shader.PropertyToID("_EmissionColor");

        public const string SALLE_DU_FEU_D_ESSAI = "feu d'essai";

        // Un décor des salles d'essai, loin de tout : le décor livré, réduit à une salle d'un seul feu, posé autour d'une salle
        // vide par un poseur.
        public static PoseurDuDecor PoserUnFeu(List<Object> aDetruire, Vector3 loin)
        {
            var decor = Object.Instantiate(DecorDesSallesTests.DecorLivre());
            aDetruire.Add(decor);
            decor.salles = new[]
            {
                new DecorDUneSalle { salle = SALLE_DU_FEU_D_ESSAI, places = new[] { new PlaceDuDecor { cle = FormesDuDecor.CLE_FEU, x = 0, z = 0, angle = 0, taille = 1 } } },
            };
            var salleVide = new GameObject("Salle du feu d'essai");
            salleVide.transform.position = loin;
            aDetruire.Add(salleVide);
            var poseur = new GameObject("Décor d'essai").AddComponent<PoseurDuDecor>();
            aDetruire.Add(poseur.gameObject);
            poseur.decor = decor;
            poseur.salle = salleVide.AddComponent<ControleDeLaSalle>();
            Assert.That(poseur.Poser(SALLE_DU_FEU_D_ESSAI), Is.True, "le feu d'essai ne se pose pas");
            Assert.That(poseur.RendusDesFeux, Is.Not.Empty, "le feu d'essai n'a aucun rendu");
            Assert.That(poseur.LumieresDesFeux, Has.Count.EqualTo(1), "le feu d'essai n'a pas sa lumière");
            return poseur;
        }

        // L'ambiance d'essai : une lumière, un feu loin de tout, et la copie des réglages livrés.
        public static AmbianceDeLArene PoserLAmbiance(List<Object> aDetruire, Vector3 loin, HorlogeDuMorceau horloge, ControleDeLaRun run, ControleDuBoss boss, Relance relance)
        {
            var reglages = Object.Instantiate(ReglagesDeLAmbianceTests.ReglagesLivres());
            aDetruire.Add(reglages);
            var lumiere = new GameObject("Lumière d'essai").AddComponent<Light>();
            lumiere.type = LightType.Directional;
            aDetruire.Add(lumiere.gameObject);
            var feu = PoserUnFeu(aDetruire, loin + new Vector3(0, -60, 0));
            var objet = new GameObject("Ambiance d'essai");
            aDetruire.Add(objet);
            var ambiance = objet.AddComponent<AmbianceDeLArene>();
            ambiance.reglages = reglages;
            ambiance.horloge = horloge;
            ambiance.run = run;
            ambiance.boss = boss;
            ambiance.relance = relance;
            ambiance.lumiere = lumiere;
            ambiance.decorDesSalles = feu;
            ambiance.Brancher();
            return ambiance;
        }

        internal static bool Proche(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < TOLERANCE && Mathf.Abs(a.g - b.g) < TOLERANCE && Mathf.Abs(a.b - b.b) < TOLERANCE;

        static void MemeCouleur(Color lue, Color voulue, string quoi) =>
            Assert.That(Proche(lue, voulue), Is.True, quoi + " : " + lue + " au lieu de " + voulue);

        static Color Monter(Color c, float b) => new Color(c.r * (1 + b), c.g * (1 + b), c.b * (1 + b), c.a);

        // Le fondu fini, l'ambiance est au repos celle de `lieu` (au boss, la lumière a la teinte de `section`), et ce qui est
        // appliqué à la lumière, à l'éclairage ambiant, à l'émission de chaque rendu des feux et à la couleur de leurs
        // lumières est ce repos monté du battement lu ; l'intensité d'un feu reste celle de la donnée du décor.
        public static void EstLAmbianceDe(AmbianceDeLArene a, Lieu lieu, int section, string ou)
        {
            var r = a.reglages;
            var voulue = lieu == Lieu.Boss ? r.boss : lieu == Lieu.Halte ? r.halte : r.salle;
            Color lumiere = lieu == Lieu.Boss ? r.teintesDesSections[section] : voulue.couleurDeLaLumiere;
            Assert.That(a.LieuEnCours, Is.EqualTo(lieu), ou);
            Assert.That(a.Section, Is.EqualTo(lieu == Lieu.Boss ? section : -1), "la section visée, " + ou);
            Assert.That(a.PartDuFondu, Is.EqualTo(1), "le fondu n'est pas fini, " + ou);

            MemeCouleur(a.CouleurDeLaLumiere, lumiere, "la lumière au repos, " + ou);
            Assert.That(a.IntensiteAuRepos, Is.EqualTo(voulue.intensiteDeLaLumiere).Within(TOLERANCE), "l'intensité au repos, " + ou);
            MemeCouleur(a.CouleurAmbianteAuRepos, voulue.couleurAmbiante, "l'éclairage ambiant au repos, " + ou);
            MemeCouleur(a.LueurAuRepos, voulue.lueurDuDecor, "la lueur du décor au repos, " + ou);

            float b = a.Battement;
            Assert.That(b, Is.InRange(0f, r.amplitudeMaximale), "le battement appliqué, " + ou);
            MemeCouleur(a.lumiere.color, lumiere, "la couleur de la lumière, " + ou);
            Assert.That(a.lumiere.intensity, Is.EqualTo(voulue.intensiteDeLaLumiere * (1 + b)).Within(TOLERANCE), "l'intensité de la lumière, " + ou);
            MemeCouleur(RenderSettings.ambientLight, Monter(voulue.couleurAmbiante, b), "l'éclairage ambiant de la scène, " + ou);
            var feux = a.decorDesSalles;
            Assert.That(feux.RendusDesFeux, Is.Not.Empty, "aucun feu ne porte la lueur : le contrôle ne prouve rien, " + ou);
            var bloc = new MaterialPropertyBlock();
            foreach (var rendu in feux.RendusDesFeux)
            {
                rendu.GetPropertyBlock(bloc);
                MemeCouleur(bloc.GetColor(EMISSION), Monter(voulue.lueurDuDecor, b), "la lueur de " + rendu.name + ", " + ou);
            }
            foreach (var feu in feux.LumieresDesFeux)
            {
                MemeCouleur(feu.color, Monter(voulue.lueurDuDecor, b), "la couleur de la lumière d'un feu, " + ou);
                Assert.That(feu.intensity, Is.EqualTo(feux.decor.intensiteDUnFeu).Within(TOLERANCE), "l'intensité de la lumière d'un feu, " + ou);
            }
        }

        // Les trois ambiances livrées et les teintes des deux premières sections se distinguent : sinon, aucun test de lieu
        // ne prouverait rien.
        [Test]
        public void LesAmbiancesLivreesSeDistinguent()
        {
            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            var lumieres = new[] { r.salle.couleurDeLaLumiere, r.halte.couleurDeLaLumiere, r.boss.couleurDeLaLumiere, r.teintesDesSections[0], r.teintesDesSections[1] };
            for (int i = 0; i < lumieres.Length; i++)
                for (int j = i + 1; j < lumieres.Length; j++)
                    Assert.That(Proche(lumieres[i], lumieres[j]), Is.False, "deux lumières livrées sont égales (" + i + ", " + j + ")");
            Assert.That(Proche(r.salle.couleurAmbiante, r.halte.couleurAmbiante) && Proche(r.salle.lueurDuDecor, r.halte.lueurDuDecor), Is.False, "la halte ne se distingue pas de la salle");
        }

        // Figée, l'ambiance est au repos du lieu et de la teinte imposés, sans fondu, au battement imposé borné à 0 et au
        // plafond, sans horloge ni jeu ; libérée, elle reprend sans fondu le lieu du jeu, la salle quand aucune run n'est là.
        [Test]
        public void FigeeElleEstAuReposDuLieuImposeAuBattementBorneEtLibereeElleSuitLeJeu()
        {
            var aDetruire = new List<Object>();
            try
            {
                var a = PoserLAmbiance(aDetruire, new Vector3(0, -500, 0), null, null, null, null);
                var r = a.reglages;
                Assert.That(a.Figee, Is.False, "l'ambiance est figée avant tout appel");

                a.Figer(Lieu.Halte, -1, r.amplitudeMaximale);
                Assert.That(a.Figee, Is.True, "l'ambiance ne se dit pas figée");
                Assert.That(a.Battement, Is.EqualTo(r.amplitudeMaximale).Within(TOLERANCE), "le battement imposé n'est pas appliqué");
                EstLAmbianceDe(a, Lieu.Halte, -1, "la halte figée au sommet");

                a.Figer(Lieu.Boss, 2, r.amplitudeMaximale * 4);
                Assert.That(a.Battement, Is.EqualTo(r.amplitudeMaximale).Within(TOLERANCE), "un battement au-dessus du plafond n'est pas borné");
                EstLAmbianceDe(a, Lieu.Boss, 2, "le boss figé à la teinte du pont");

                a.Figer(Lieu.Salle, -1, -r.amplitudeMaximale);
                Assert.That(a.Battement, Is.EqualTo(0f), "un battement négatif n'est pas borné à 0");
                EstLAmbianceDe(a, Lieu.Salle, -1, "la salle figée au creux");

                a.Figer(Lieu.Halte, -1, r.amplitudeMaximale);
                a.Liberer();
                Assert.That(a.Figee, Is.False, "l'ambiance libérée se dit encore figée");
                Assert.That(a.Battement, Is.EqualTo(0f), "sans morceau, l'ambiance libérée bat encore");
                EstLAmbianceDe(a, Lieu.Salle, -1, "libérée sans run, l'ambiance rend la salle");
            }
            finally
            {
                foreach (var objet in aDetruire)
                    if (objet != null) Object.DestroyImmediate(objet);
            }
        }

        // La première scène pose une ambiance, reliée aux réglages livrés, au morceau, à la run, au boss, à la relance et au
        // décor des salles de la scène, qui fait battre sa seule lumière directionnelle et la lueur des feux. Les bords ne
        // luisent plus : la matière du décor n'a pas d'émission. Au repos, la scène est déjà celle de la salle : sa lumière et
        // son éclairage ambiant uni en ont les couleurs.
        [Test]
        public void LaScenePoseLAmbianceRelieeAuJeuEtDejaAuReposDeLaSalle()
        {
            var chemin = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).First();
            bool dejaOuverte = SceneManager.GetSceneByPath(chemin).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemin) : EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            var active = SceneManager.GetActiveScene();
            try
            {
                T[] Dans<T>() where T : Component => scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
                var ambiances = Dans<AmbianceDeLArene>();
                Assert.That(ambiances, Has.Length.EqualTo(1), "la scène n'a pas une ambiance");
                var a = ambiances[0];
                Assert.That(a.reglages, Is.SameAs(ReglagesDeLAmbianceTests.ReglagesLivres()), "l'ambiance n'a pas les réglages livrés");
                Assert.That(a.horloge, Is.SameAs(Dans<HorlogeDuMorceau>().Single()), "l'ambiance ne lit pas le morceau de la scène");
                Assert.That(a.run, Is.SameAs(Dans<ControleDeLaRun>().Single()), "l'ambiance ne lit pas la run de la scène");
                Assert.That(a.boss, Is.SameAs(Dans<ControleDuBoss>().Single()), "l'ambiance ne lit pas le boss de la scène");
                Assert.That(a.relance, Is.SameAs(Dans<Relance>().Single()), "l'ambiance n'écoute pas la relance de la scène");

                var directionnelles = Dans<Light>().Where(l => l.type == LightType.Directional).ToList();
                Assert.That(directionnelles, Has.Count.EqualTo(1), "la scène n'a pas une seule lumière principale");
                Assert.That(a.lumiere, Is.SameAs(directionnelles[0]), "l'ambiance ne fait pas battre la lumière principale");

                Assert.That(a.decorDesSalles, Is.SameAs(Dans<PoseurDuDecor>().Single()), "l'ambiance ne fait pas battre les feux du décor des salles de la scène");

                var decor = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DECOR);
                Assert.That(decor, Is.Not.Null, "la matière du décor n'est pas à " + CHEMIN_DU_DECOR);
                var enDecor = Dans<Renderer>().Where(r => r.sharedMaterials.Contains(decor)).ToList();
                Assert.That(enDecor, Is.Not.Empty, "aucun rendu de la scène ne porte la matière du décor : le contrôle des bords ne prouve rien");
                Assert.That(decor.IsKeywordEnabled("_EMISSION"), Is.False, "la matière des bords a encore son émission : les bords luiraient");
                MemeCouleur(decor.GetColor(EMISSION), Color.black, "l'émission de la matière des bords");

                var salle = a.reglages.salle;
                MemeCouleur(a.lumiere.color, salle.couleurDeLaLumiere, "la lumière de la scène au repos");
                Assert.That(a.lumiere.intensity, Is.EqualTo(salle.intensiteDeLaLumiere).Within(TOLERANCE), "l'intensité de la lumière de la scène au repos");
                SceneManager.SetActiveScene(scene);
                Assert.That(RenderSettings.ambientMode, Is.EqualTo(UnityEngine.Rendering.AmbientMode.Flat), "la scène ne s'éclaire pas d'un ambiant uni : l'ambiance ne le règle pas");
                MemeCouleur(RenderSettings.ambientLight, salle.couleurAmbiante, "l'éclairage ambiant de la scène au repos");
            }
            finally
            {
                if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        // Les collisions et les places de la scène : chaque collisionneur (actif, déclencheur, boîte) et chaque transformée.
        static List<string> Monde()
        {
            Physics.SyncTransforms();
            var collisions = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID)
                .Select(c => c.GetInstanceID() + " " + c.enabled + " " + c.isTrigger + " " + c.bounds.center.ToString("F5") + " " + c.bounds.size.ToString("F5"));
            var places = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.InstanceID)
                .Select(t => t.GetInstanceID() + " " + t.position.ToString("F5") + " " + t.rotation.ToString("F5") + " " + t.lossyScale.ToString("F5"));
            return collisions.Concat(places).ToList();
        }

        // ------------------------------- face au boss, entré par le cercle

        public class FaceAuBoss : BossEnSceneEnEssai
        {
            AmbianceDeLArene ambiance;
            Color ambianteDeLaScene;

            [SetUp]
            public void Preparer()
            {
                ambianteDeLaScene = RenderSettings.ambientLight;
                Monter();
                ambiance = PoserLAmbiance(aDetruire, AILLEURS, horloge, run, boss, null);
                ambiance.Actualiser();
            }

            public override void Ranger()
            {
                base.Ranger();
                RenderSettings.ambientLight = ambianteDeLaScene;
            }

            void ImageEtAmbiance()
            {
                Image(ProchaineImage);
                ambiance.Actualiser();
            }

            // Joue jusqu'à la fin du fondu en cours ; au-delà de sa durée sur l'horloge audio, plus une marge, le test échoue.
            void FinirLeFondu()
            {
                double fin = source.TempsDsp + ambiance.reglages.dureeDuFondu + 0.5;
                while (ambiance.PartDuFondu < 1)
                {
                    Assert.That(source.TempsDsp, Is.LessThan(fin), "le fondu ne finit pas en sa durée");
                    ImageEtAmbiance();
                }
            }

            [Test]
            public void AvantLeCercleCestLaSallePuisLeBossDesLEntree()
            {
                EstLAmbianceDe(ambiance, Lieu.Salle, -1, "avant le cercle");

                Entrer();
                double entree = source.TempsDsp;
                ambiance.Actualiser();
                Assert.That(ambiance.LieuEnCours, Is.EqualTo(Lieu.Boss), "l'ambiance n'est pas celle du boss dès l'entrée");
                Assert.That(ambiance.Section, Is.EqualTo(0), "le boss ne part pas sur la teinte du couplet");
                Assert.That(ambiance.PartDuFondu, Is.EqualTo(0), "le fondu ne part pas de l'entrée");
                MemeCouleur(ambiance.CouleurDeLaLumiere, ambiance.reglages.salle.couleurDeLaLumiere, "à l'entrée, la lumière part de celle de la salle");

                // Le fondu se compte sur l'horloge audio : à chaque image, sa part est le temps audio passé sur sa durée.
                int milieu = 0;
                while (ambiance.PartDuFondu < 1)
                {
                    Assert.That(source.TempsDsp - entree, Is.LessThan(ambiance.reglages.dureeDuFondu + 0.5), "le fondu ne finit pas en sa durée");
                    ImageEtAmbiance();
                    double voulue = Math.Min(1, (source.TempsDsp - entree) / ambiance.reglages.dureeDuFondu);
                    Assert.That(ambiance.PartDuFondu, Is.EqualTo(voulue).Within(TOLERANCE), "la part du fondu ne suit pas l'horloge audio");
                    if (ambiance.PartDuFondu > 0 && ambiance.PartDuFondu < 1) milieu++;
                }
                Assert.That(milieu, Is.GreaterThan(1), "aucune image au milieu du fondu : il ne prouve rien");
                EstLAmbianceDe(ambiance, Lieu.Boss, 0, "au boss, au couplet");
            }

            [Test]
            public void LaTeinteEstCelleDeLaSectionEntendueEtNonDeLaSectionDemandee()
            {
                Entrer();
                AttendreLaPremierePhase();
                ambiance.Actualiser();
                FinirLeFondu();
                EstLAmbianceDe(ambiance, Lieu.Boss, 0, "au couplet");
                var sections = horloge.MorceauEnSections.Sections;
                Assert.That(sections[0].Nom, Is.EqualTo("couplet"));
                Assert.That(sections[1].Nom, Is.EqualTo("refrain"));

                ViderLaPart();
                Assert.That(horloge.PlanDesSections.SectionVoulue, Is.EqualTo(1), "la part vidée ne demande pas le refrain : le test ne prouve rien");
                ambiance.Actualiser();
                Assert.That(ambiance.Section, Is.EqualTo(0), "la teinte suit la section demandée avant qu'elle s'entende");

                int avantLeRefrain = 0;
                double fin = source.TempsDsp + 5;
                while (ambiance.Section != 1)
                {
                    Assert.That(source.TempsDsp, Is.LessThan(fin), "le refrain ne s'entend pas");
                    ImageEtAmbiance();
                    Assert.That(ambiance.Section, Is.EqualTo(horloge.PlanDesSections.SectionEntendue(horloge.EchantillonsJoues)), "la teinte n'est pas celle de la section entendue");
                    if (ambiance.Section == 0) avantLeRefrain++;
                }
                Assert.That(avantLeRefrain, Is.GreaterThan(0), "aucune image entre la demande et le refrain : le test ne prouve rien");
                FinirLeFondu();
                EstLAmbianceDe(ambiance, Lieu.Boss, 1, "au refrain");
            }

            // L'ambiance change de lieu et de teinte sans que l'horloge du jeu ne fasse rien d'autre : aucun collisionneur et
            // aucune place ne bouge.
            [Test]
            public void LAmbianceNeToucheNiAuxCollisionsNiAuxPlaces()
            {
                Entrer();
                var avant = Monde();
                Assert.That(avant, Is.Not.Empty, "aucun collisionneur ni aucune place lus : le test ne prouve rien");
                Assert.That(Object.FindObjectsByType<Collider>(FindObjectsSortMode.None), Is.Not.Empty, "aucun collisionneur dans la scène : le test ne prouve rien");
                var lumiereAvant = ambiance.lumiere.color;

                double fin = source.TempsDsp + ambiance.reglages.dureeDuFondu + 0.5;
                while (source.TempsDsp < fin)
                {
                    source.Avancer(ProchaineImage);
                    ambiance.Actualiser();
                }

                Assert.That(ambiance.LieuEnCours, Is.EqualTo(Lieu.Boss), "l'ambiance n'a pas changé : le test ne prouve rien");
                Assert.That(Proche(ambiance.lumiere.color, lumiereAvant), Is.False, "la lumière n'a pas changé : le test ne prouve rien");
                Assert.That(Monde(), Is.EqualTo(avant), "l'ambiance a déplacé ou changé un collisionneur ou une place");
            }
        }

        // ------------------------------- dans la run : la halte, la porte du boss, la relance

        public class DansLaRun : RunEnSceneEnEssai
        {
            AmbianceDeLArene ambiance;
            Color ambianteDeLaScene;

            public override void Setup()
            {
                ambianteDeLaScene = RenderSettings.ambientLight;
                base.Setup();
                ambiance = PoserLAmbiance(aDetruire, AILLEURS, horloge, run, boss, relance);
                ambiance.Actualiser();
            }

            public override void TearDown()
            {
                base.TearDown();
                RenderSettings.ambientLight = ambianteDeLaScene;
            }

            // Joue assez de temps du morceau en cours pour finir un fondu, puis lit l'ambiance.
            void FinirLeFondu()
            {
                Jouer(atteint + PAS, atteint + ambiance.reglages.dureeDuFondu / DureeDUnTempsEnCours + 1);
                ambiance.Actualiser();
            }

            [Test]
            public void EnCombatCestLAmbianceDeLaSalle()
            {
                EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
                ambiance.Actualiser();
                FinirLeFondu();
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
                EstLAmbianceDe(ambiance, Lieu.Salle, -1, "en combat");
            }

            [Test]
            public void ALaHalteCestLAmbianceDeLaHaltePuisLaSalleRevient()
            {
                AllerJusquALaPorteDeLaHalte();
                ambiance.Actualiser();
                Assert.That(ambiance.LieuEnCours, Is.EqualTo(Lieu.Salle), "avant la halte");

                EntrerDansLaHalte();
                ambiance.Actualiser();
                Assert.That(ambiance.LieuEnCours, Is.EqualTo(Lieu.Halte), "l'ambiance n'est pas celle de la halte dès la porte passée");
                FinirLeFondu();
                EstLAmbianceDe(ambiance, Lieu.Halte, -1, "à la halte");

                Franchir(Choisir(run.Run.Portes, 0));
                Assert.That(run.EnHalte, Is.False, "la porte de la halte ne la quitte pas : le test ne prouve rien");
                ambiance.Actualiser();
                FinirLeFondu();
                EstLAmbianceDe(ambiance, run.AuBoss ? Lieu.Boss : Lieu.Salle, 0, "la halte quittée");
            }

            [Test]
            public void ParLaPorteDuBossCestLeBossEtLaRelanceRendLaSalle()
            {
                EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
                JouerJusquALaHalteDuBoss();
                ambiance.Actualiser();
                Assert.That(ambiance.LieuEnCours, Is.EqualTo(Lieu.Halte), "à la halte du boss");

                Franchir(0);
                Assert.That(run.AuBoss, Is.True, "la porte du boss ne mène pas au boss : le test ne prouve rien");
                Assert.That(boss.Engage, Is.True, "la porte du boss n'engage pas le boss : le test ne prouve rien");
                ambiance.Actualiser();
                Assert.That(ambiance.LieuEnCours, Is.EqualTo(Lieu.Boss), "l'ambiance n'est pas celle du boss dès la porte passée");
                Assert.That(ambiance.Section, Is.EqualTo(0));
                FinirLeFondu();
                EstLAmbianceDe(ambiance, Lieu.Boss, 0, "au boss par la porte");

                relance.Relancer();
                EstLAmbianceDe(ambiance, Lieu.Salle, -1, "tout de suite après la relance face au boss");
                Image(atteint + PAS);
                ambiance.Actualiser();
                EstLAmbianceDe(ambiance, Lieu.Salle, -1, "à l'image qui suit la relance");
            }

            [Test]
            public void LaRelanceALaHalteRendLaSalle()
            {
                AllerJusquALaPorteDeLaHalte();
                EntrerDansLaHalte();
                ambiance.Actualiser();
                FinirLeFondu();
                EstLAmbianceDe(ambiance, Lieu.Halte, -1, "à la halte");

                relance.Relancer();
                EstLAmbianceDe(ambiance, Lieu.Salle, -1, "tout de suite après la relance à la halte");
            }
        }
    }
}
