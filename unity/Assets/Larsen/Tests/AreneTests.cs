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
    // temps, fermé, un ennemi loin de lui avec sa zone cachée, la relance et l'écran de mort, la jauge de vie, le
    // combo qui ouvre les couches du morceau, le panneau des commandes et le banc de réglage, relié au héros, à la
    // relance et à ses réglages livrés. Sa salle a deux portes dans le bord nord, et
    // une run la fait jouer salle après salle. Le boss y a son contrôle, son cercle en miroir du cercle de départ, son
    // arrivée au nord et sa barre, sans corps ni zone : il n'entre que par son cercle. Aucune toile n'y est posée.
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
                var heros = Dans<ControleDuHeros>(scene);
                Assert.That(heros, Has.Length.EqualTo(1), "la scène doit porter un seul héros");
                foreach (var mannequin in mannequins)
                {
                    Assert.That(mannequin.GetComponent<Collider>(), Is.Not.Null, "le mannequin " + mannequin.name + " n'a pas de collider : le dash ne peut pas le traverser");
                    Assert.That(mannequin.reglages, Is.Not.Null, "le mannequin " + mannequin.name + " n'a pas de réglages : son nom n'est écrit qu'au premier coup");
                    Assert.That(mannequin.reglages, Is.SameAs(heros[0].reglages), "le mannequin " + mannequin.name + " n'a pas les réglages du héros de la scène");
                }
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
                // Le son d'un geste juste est la banque du Studio : l'anneau n'en a pas à lui.
                Assert.That(anneaux[0].GetComponent<AudioSource>(), Is.Null, "l'anneau a une source audio : un second son partirait sur un geste juste");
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
                Assert.That(ecrans[0].combo, Is.SameAs(Dans<ComboDuHeros>(scene)[0]), "la pause ne dit pas le combo du héros de la scène");
                Assert.That(ecrans[0].Ouvert, Is.False, "l'écran du temps est ouvert au départ");
                Assert.That(Dans<Canvas>(scene), Is.Empty, "une toile est déjà posée sur l'arène : l'écran se fabrique à son ouverture");
            });
        }

        // Les ennemis n'entrent que par les vagues de la salle : la scène n'en pose aucun, ni aucune zone du danger.
        [Test]
        public void LaSceneNePoseAucunEnnemi()
        {
            DansLaScene(scene =>
            {
                Assert.That(Dans<ControleDuHeros>(scene), Is.Not.Empty, "la scène est vide : le contrôle ne prouve rien");
                Assert.That(Dans<ControleDeLEnnemi>(scene), Is.Empty, "un ennemi est posé dans la scène : le combat partirait sans que le joueur le lance");
                Assert.That(Dans<ZoneDuDanger>(scene), Is.Empty, "une zone du danger est posée dans la scène : chaque ennemi fabriqué a la sienne");
            });
        }

        const string CHEMIN_DU_CATALOGUE = "Assets/Larsen/Ennemis/CatalogueDesEnnemis.asset";
        static readonly string[] ENTREES_DE_LA_SALLE = { "nord-est", "nord-ouest", "sud-est", "sud-ouest" };

        // La salle part sur la salle du jeu, celle des essais d'une seule salle : la run lui fait charger les siennes en jeu.
        [Test]
        public void LaSalleEstRelieeASonFichierAuCatalogueAuMorceauAuHerosEtASesDeuxPortes()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(SalleEnSceneTests.CHEMIN_DE_LA_SALLE_DU_JEU);
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            var danger = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Danger.mat");
            Assert.That(reglages, Is.Not.Null);
            Assert.That(fichier, Is.Not.Null);
            Assert.That(catalogue, Is.Not.Null);
            Assert.That(danger, Is.Not.Null);
            DansLaScene(scene =>
            {
                var salles = Dans<ControleDeLaSalle>(scene);
                Assert.That(salles, Has.Length.EqualTo(1), "l'arène doit porter une seule salle");
                var salle = salles[0];
                Assert.That(salle.reglages, Is.SameAs(reglages), "la salle n'a pas ses réglages livrés");
                Assert.That(salle.fichier, Is.SameAs(fichier), "la salle ne joue pas la salle du jeu");
                Assert.That(salle.catalogue, Is.SameAs(catalogue), "la salle ne fabrique pas ses ennemis avec le catalogue livré");
                Assert.That(salle.heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "la salle ne suit pas le héros de la scène");
                Assert.That(salle.horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]), "les vagues n'entrent pas sur le morceau de la scène");
                Assert.That(salle.depart, Is.Not.Null, "la salle n'a pas de cercle de départ : elle ne se lancerait jamais");
                Assert.That(salle.depart.position.y, Is.EqualTo(0), "le cercle de départ n'est pas au sol");
                Assert.That(salle.entrees.Select(e => e.name), Is.EquivalentTo(ENTREES_DE_LA_SALLE), "la salle n'a pas ses quatre entrées");
                var portes = Dans<Porte>(scene);
                Assert.That(portes, Has.Length.EqualTo(2), "l'arène doit porter deux portes");
                Assert.That(new[] { salle.porte, salle.secondePorte }, Is.EquivalentTo(portes), "la salle n'ouvre pas les deux portes de la scène");
                Assert.That(salle.porte, Is.Not.SameAs(salle.secondePorte), "la salle a deux fois la même porte");
                Assert.That(salle.matiereDuCercle, Is.Not.Null.And.Not.SameAs(danger), "le cercle de départ n'a pas de matière, ou celle du danger");
                Assert.That(salle.matiereDesEntrees, Is.Not.Null.And.Not.SameAs(danger), "les repères des entrées n'ont pas de matière, ou celle du danger");
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle ne part pas en attente");
                Assert.That(salle.GetComponentsInChildren<Renderer>(true), Is.Empty, "la salle a déjà un dessin dans la scène : son cercle et ses repères se fabriquent en jeu");

                // Le cœur accepte la salle du jeu avec les types du catalogue et les entrées de la scène.
                var donnees = Larsen.Coeur.Salle.Lire(fichier.text, catalogue.Noms(), salle.entrees.Select(e => e.name).ToList());
                Assert.That(donnees.Vagues.Count, Is.GreaterThan(0));
            });
        }

        // Les deux portes ferment le bord nord : d'ouest en est, un pan, la porte, un pan, la seconde porte, un pan, chacun
        // collé au suivant, sans jour, tous dans le bord. Les portes ont la même largeur, sont symétriques de part et d'autre
        // du milieu (la première à l'ouest), fermées au départ, arrêtent le héros et se franchissent vers l'extérieur. Le
        // seuil se pose entre elles, à sa distance devant leur milieu, dans la salle.
        [Test]
        public void LesDeuxPortesFermentLeBordNordSansJourEtLeSeuilEstEntreElles()
        {
            DansLaScene(scene =>
            {
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var heros = Dans<ControleDuHeros>(scene)[0];
                var seuil = Dans<ButinDuSeuil>(scene)[0];
                Physics.SyncTransforms();
                var portes = new[] { salle.porte, salle.secondePorte };
                Assert.That(portes, Has.All.Not.Null, "la salle n'a pas ses deux portes");
                foreach (var porte in portes)
                {
                    Assert.That(porte.Ouverte, Is.False, porte.name + " est ouverte au départ");
                    var corps = porte.GetComponent<Collider>();
                    Assert.That(corps, Is.Not.Null, porte.name + " n'arrête personne");
                    Assert.That(corps.enabled, Is.True);
                    Assert.That(porte.GetComponent<Renderer>().enabled, Is.True, porte.name + " fermée ne se voit pas");
                    // Son axe z va vers l'extérieur de la salle : au-delà d'elle, plus loin du héros.
                    var auDela = porte.transform.position + porte.transform.forward * 2;
                    Assert.That(Vector3.Distance(auDela, heros.transform.position), Is.GreaterThan(Vector3.Distance(porte.transform.position, heros.transform.position)), porte.name + " se franchit vers l'intérieur de la salle");
                    Assert.That(porte.transform.lossyScale.x, Is.GreaterThan(2 * heros.Corps.radius * 2), porte.name + " est trop étroite pour le héros");
                }
                Assert.That(salle.secondePorte.transform.lossyScale.x, Is.EqualTo(salle.porte.transform.lossyScale.x).Within(1e-3f), "les deux portes n'ont pas la même largeur");
                Assert.That(salle.porte.transform.position.x, Is.LessThan(0), "la première porte n'est pas à l'ouest");
                Assert.That(salle.secondePorte.transform.position.x, Is.EqualTo(-salle.porte.transform.position.x).Within(1e-3f), "les portes ne sont pas symétriques de part et d'autre du milieu");

                var bords = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("Bord Nord")).ToList();
                Assert.That(bords, Has.Count.EqualTo(3), "le bord nord n'a pas ses trois pans autour des deux portes");
                var suite = bords.Concat(portes.Select(p => p.transform)).OrderBy(t => t.position.x).ToList();
                Assert.That(suite.Select(t => t.GetComponent<Porte>() != null), Is.EqualTo(new[] { false, true, false, true, false }), "le bord nord ne va pas d'un pan à une porte, à un pan, à une porte, à un pan");
                for (int i = 1; i < suite.Count; i++)
                {
                    float droite = suite[i - 1].position.x + suite[i - 1].lossyScale.x / 2;
                    float gauche = suite[i].position.x - suite[i].lossyScale.x / 2;
                    Assert.That(gauche, Is.EqualTo(droite).Within(1e-3f), "un jour ou un chevauchement entre " + suite[i - 1].name + " et " + suite[i].name);
                    Assert.That(suite[i].position.z, Is.EqualTo(suite[0].position.z).Within(1e-3f), suite[i].name + " n'est pas dans le bord nord");
                }

                var milieu = (salle.porte.transform.position + salle.secondePorte.transform.position) / 2;
                milieu.y = salle.depart.position.y;
                var point = seuil.PointDuSeuil();
                Assert.That(Vector3.Distance(point, milieu), Is.EqualTo(seuil.reglages.distanceDuSeuil).Within(1e-4f), "le seuil n'est pas à sa distance du milieu des deux portes");
                Assert.That(Vector3.Dot(milieu - point, salle.porte.transform.forward), Is.GreaterThan(0), "le seuil est hors de la salle");
            });
        }

        // La run de la scène : une seule, reliée au fichier de run du jeu, aux vingt-quatre salles livrées des deux lieux, à
        // la place de chaque lieu (la fonderie sur le morceau des salles et l'ambiance de l'arène, les Orgues sur leur
        // morceau et leur ambiance), à la salle, au héros, au morceau, à l'équipement et au seuil ; la relance la clôt ; le
        // combo y lit la halte ; un seul marchand en montre l'étal ; une seule rangée de pierres des contraintes et une seule
        // borne des lieux sont reliées devant son cercle ; le bandeau, le panneau des commandes et l'écran de mort la lisent ;
        // elle engage le boss de la scène. Le cœur accepte le fichier du jeu avec ces salles et ce boss : un seul lieu, la
        // fonderie, et ses douze salles, si bien que la borne ne se dresse pas. Le fichier complet, gardé hors du build, se
        // joue encore sur la scène : ses deux lieux y ont leur place, et chacun son boss. Chaque salle est acceptée avec les
        // types du catalogue et les entrées de la scène.
        [Test]
        public void LaRunEstRelieeAuFichierDuJeuAuxSallesDesDeuxLieuxEtALaScene()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(RunEnSceneTests.CHEMIN_DE_LA_RUN);
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            var livrees = RunEnSceneTests.SallesLivrees();
            var lieuxLivres = RunEnSceneTests.LieuxLivres();
            Assert.That(fichier, Is.Not.Null);
            Assert.That(livrees, Has.Length.EqualTo(24));
            DansLaScene(scene =>
            {
                var runs = Dans<ControleDeLaRun>(scene);
                Assert.That(runs, Has.Length.EqualTo(1), "l'arène doit porter une seule run");
                var run = runs[0];
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                Assert.That(run.fichier, Is.SameAs(fichier), "la run ne lit pas le fichier de run du jeu");
                Assert.That(run.salles, Is.EquivalentTo(livrees), "la run n'a pas les vingt-quatre salles livrées");
                Assert.That(run.lieux, Is.Not.Null.And.Length.EqualTo(lieuxLivres.Length), "la run n'a pas une place par lieu du jeu");
                for (int l = 0; l < lieuxLivres.Length; l++)
                {
                    Assert.That(run.lieux[l].nom, Is.EqualTo(lieuxLivres[l].nom), "la place " + (l + 1) + " de la run n'est pas celle du lieu attendu");
                    Assert.That(run.lieux[l].morceau, Is.SameAs(lieuxLivres[l].morceau), "le lieu " + lieuxLivres[l].nom + " n'a pas son morceau");
                    Assert.That(run.lieux[l].ambiance, Is.SameAs(lieuxLivres[l].ambiance), "le lieu " + lieuxLivres[l].nom + " n'a pas son ambiance");
                }
                Assert.That(run.lieux[0].ambiance, Is.SameAs(Dans<AmbianceDeLArene>(scene)[0].reglages), "la fonderie n'a pas l'ambiance que l'arène porte au lancement");
                Assert.That(run.salle, Is.SameAs(salle), "la run ne joue pas la salle de la scène");
                Assert.That(run.heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "la run ne pose pas le héros de la scène");
                Assert.That(run.horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]), "la run ne lit pas sa graine sur le morceau de la scène");
                Assert.That(run.equipement, Is.SameAs(Dans<EquipementDuHeros>(scene)[0]), "la run ne donne pas son équipement au héros de la scène");
                Assert.That(run.seuil, Is.SameAs(Dans<ButinDuSeuil>(scene)[0]), "la run ne pose pas ses objets sur le seuil de la scène");
                Assert.That(Dans<Relance>(scene)[0].run, Is.SameAs(run), "la relance ne clôt pas la run de la scène");
                Assert.That(Dans<ComboDuHeros>(scene)[0].run, Is.SameAs(run), "le combo ne sait pas quand la run de la scène est à la halte : il y fondrait");
                Assert.That(Dans<EcranDuTemps>(scene)[0].run, Is.SameAs(run), "la pause ne lit pas le répertoire de la run de la scène : la page Répertoire ne s'ouvrirait pas");
                var marchands = Dans<MarchandDeLaHalte>(scene);
                Assert.That(marchands, Has.Length.EqualTo(1), "l'arène doit porter un seul marchand");
                var marchand = marchands[0];
                Assert.That(marchand.run, Is.SameAs(run), "le marchand ne montre pas l'étal de la run de la scène");
                Assert.That(marchand.heros, Is.SameAs(run.heros), "le marchand ne lit pas le bouton du héros de la scène");
                Assert.That(marchand.equipement, Is.SameAs(run.equipement), "le marchand n'annonce pas l'équipement de la scène");
                Assert.That(marchand.seuil, Is.SameAs(run.seuil), "le marchand ne fait pas sonner la note du seuil de la scène");
                Assert.That(marchand.salle, Is.SameAs(salle), "le marchand ne pose pas l'étal devant les portes de la salle de la scène");
                Assert.That(marchand.reglages, Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN)), "le marchand n'a pas les réglages de la run livrés");
                Assert.That(marchand.matiere, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Butin.mat")), "les objets de l'étal n'ont pas la matière du butin");
                var poseurDuDecor = Dans<PoseurDuDecor>(scene).Single();
                Assert.That(marchand.decor, Is.Not.Null.And.SameAs(poseurDuDecor.decor), "le feu de la veilleuse n'a pas le décor des salles livré");
                Assert.That(marchand.catalogue, Is.SameAs(poseurDuDecor.catalogue), "le feu de la veilleuse n'est pas habillé par le catalogue du décor");
                Assert.That(marchand.veilleuse, Is.SameAs(AssetDatabase.LoadAssetAtPath<CorpsDeLaVeilleuse>(CorpsDeLaVeilleuseAuBuild.CHEMIN)), "la halte n'a pas le corps livré de la veilleuse");
                Assert.That(marchand.transform.childCount, Is.EqualTo(0), "l'étal est posé dans la scène : il se fabrique en jeu");
                var lesPierres = Dans<PierresDesContraintes>(scene);
                Assert.That(lesPierres, Has.Length.EqualTo(1), "l'arène doit porter une seule rangée de pierres des contraintes");
                var pierres = lesPierres[0];
                Assert.That(pierres.run, Is.SameAs(run), "les pierres ne suivent pas la run de la scène");
                Assert.That(pierres.heros, Is.SameAs(run.heros), "les pierres ne lisent pas le bouton du héros de la scène");
                Assert.That(pierres.seuil, Is.SameAs(run.seuil), "les pierres n'ont pas le rayon du seuil de la scène");
                Assert.That(pierres.salle, Is.SameAs(salle), "les pierres ne se posent pas au sol de la salle de la scène");
                Assert.That(pierres.boss, Is.SameAs(run.boss), "les pierres ne se retirent pas quand le boss de la scène est engagé");
                Assert.That(pierres.horloge, Is.SameAs(run.horloge), "les notes des pierres ne sonnent pas sur le morceau de la scène");
                Assert.That(pierres.reglages, Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN)), "les pierres n'ont pas les réglages de la run livrés");
                Assert.That(pierres.matiere, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Butin.mat")), "les pierres n'ont pas la matière du butin, teinte par pierre");
                Assert.That(pierres.transform.childCount, Is.EqualTo(0), "les pierres sont posées dans la scène : elles se dressent en jeu");
                var bornes = Dans<BorneDesLieux>(scene);
                Assert.That(bornes, Has.Length.EqualTo(1), "l'arène doit porter une seule borne des lieux");
                var borne = bornes[0];
                Assert.That(borne.run, Is.SameAs(run), "la borne ne change pas le lieu de la run de la scène");
                Assert.That(borne.heros, Is.SameAs(run.heros), "la borne ne lit pas le bouton du héros de la scène");
                Assert.That(borne.seuil, Is.SameAs(run.seuil), "la borne n'a pas le rayon du seuil de la scène");
                Assert.That(borne.salle, Is.SameAs(salle), "la borne ne se pose pas au sol de la salle de la scène");
                Assert.That(borne.boss, Is.SameAs(run.boss), "la borne ne se retire pas quand le boss de la scène est engagé");
                Assert.That(borne.horloge, Is.SameAs(run.horloge), "la note de la borne ne sonne pas sur le morceau de la scène");
                Assert.That(borne.reglages, Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN)), "la borne n'a pas les réglages de la run livrés");
                Assert.That(borne.matiere, Is.SameAs(AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Butin.mat")), "la borne n'a pas la matière du butin, teinte par forme");
                Assert.That(borne.transform.childCount, Is.EqualTo(0), "la borne est posée dans la scène : elle se dresse en jeu");
                Assert.That(Dans<BandeauDeLArene>(scene)[0].run, Is.SameAs(run), "le bandeau ne dit pas la salle de la run de la scène");
                Assert.That(Dans<PanneauDesCommandes>(scene)[0].run, Is.SameAs(run), "le panneau des commandes ne suit pas le départ de la run de la scène");
                Assert.That(Dans<EcranDeMort>(scene)[0].run, Is.SameAs(run), "l'écran de mort ne dit pas la salle de la run de la scène");
                var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
                Assert.That(reglages, Is.Not.Null);
                Assert.That(run.reglages, Is.SameAs(reglages), "la run n'a pas ses réglages livrés : les repères au bord couvriraient la bourse");
                var bourses = Dans<BourseDuHeros>(scene);
                Assert.That(bourses, Has.Length.EqualTo(1), "l'arène doit porter une seule bourse");
                Assert.That(bourses[0].reglages, Is.SameAs(reglages), "la bourse n'a pas les réglages de la run livrés");
                Assert.That(bourses[0].run, Is.SameAs(run), "la bourse ne dit pas le cuivre de la run de la scène");
                Assert.That(bourses[0].cases, Is.SameAs(Dans<EmplacementsDuHeros>(scene)[0]), "la bourse ne se place pas contre les cases de la scène");
                Assert.That(bourses[0].horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]), "la note de la bourse ne sonne pas sur le morceau de la scène");
                Assert.That(bourses[0].transform.childCount, Is.EqualTo(0), "la toile de la bourse est posée dans la scène : elle se fabrique en jeu");

                var mots = Dans<MotsDesPortes>(scene);
                Assert.That(mots, Has.Length.EqualTo(1), "l'arène doit porter un seul jeu de mots des portes");
                Assert.That(mots[0].reglages, Is.SameAs(reglages), "les mots des portes n'ont pas les réglages de la run livrés");
                Assert.That(mots[0].run, Is.SameAs(run), "les mots ne disent pas les portes de la run de la scène");
                Assert.That(mots[0].salle, Is.SameAs(salle), "les mots ne se posent pas sur les portes de la salle de la scène");
                Assert.That(mots[0].heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "les mots ne suivent pas le héros de la scène");
                Assert.That(mots[0].vue, Is.SameAs(Dans<CameraDuHeros>(scene)[0].GetComponent<Camera>()), "les mots ne se projettent pas par la caméra qui suit le héros");
                Assert.That(mots[0].transform.childCount, Is.EqualTo(0), "la toile des mots est posée dans la scène : elle se fabrique en jeu");

                var fins = Dans<EcranDeFin>(scene);
                Assert.That(fins, Has.Length.EqualTo(1), "l'arène doit porter un seul écran de fin");
                Assert.That(fins[0].run, Is.SameAs(run), "l'écran de fin ne suit pas la run de la scène");
                Assert.That(fins[0].heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "l'écran de fin ne suit pas le héros de la scène");
                Assert.That(fins[0].horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]), "l'écran de fin n'a pas les réglages de la pause");
                Assert.That(fins[0].combo, Is.SameAs(Dans<ComboDuHeros>(scene)[0]), "l'écran de fin ne dit pas le meilleur combo de la scène");
                Assert.That(fins[0].relance, Is.SameAs(Dans<Relance>(scene)[0]), "l'écran de fin ne repart pas par la relance de la scène");
                Assert.That(fins[0].transform.childCount, Is.EqualTo(0), "la toile de l'écran de fin est posée dans la scène : elle se fabrique à la fin");
                var butinLivre = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
                Assert.That(butinLivre, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
                Assert.That(Dans<EcranDeMort>(scene)[0].reglagesDuButin, Is.SameAs(butinLivre), "l'écran de mort n'a pas les réglages du butin livrés : il n'aurait pas de rangée d'objets gardés");
                Assert.That(fins[0].reglagesDuButin, Is.SameAs(butinLivre), "l'écran de fin n'a pas les réglages du butin livrés : il n'aurait pas de rangée d'objets gardés");

                var bossDeLaScene = Dans<ControleDuBoss>(scene);
                Assert.That(bossDeLaScene, Has.Length.EqualTo(1), "l'arène doit porter un seul boss");
                Assert.That(run.boss, Is.SameAs(bossDeLaScene[0]), "la run n'engage pas le boss de la scène : sa dernière halte mènerait à une porte que la scène ne sait pas jouer");
                Assert.That(run.boss.fichier, Is.Not.Null, "le boss de la scène n'a pas de fichier de boss");
                Assert.That(run.boss.autresBoss, Is.Not.Null.And.Not.Empty, "le boss de la scène ne relie pas le sonneur");
                var nomsDesBoss = new[] { run.boss.fichier }.Concat(run.boss.autresBoss.Select(b => b.fichier)).Select(f => f.name).ToList();
                var noms = run.salles.Select(f => f.name).ToList();
                var plan = Larsen.Coeur.PlanDeRun.Lire(run.fichier.text, noms, nomsDesBoss);
                Assert.That(plan.Lieux.Select(l => l.Nom), Is.EqualTo(new[] { RunEnSceneEnEssai.FONDERIE }), "le fichier de run du jeu n'a pas pour seul lieu la fonderie : la borne se dresserait");
                Assert.That(lieuxLivres.Select(l => l.nom), Has.Member(RunEnSceneEnEssai.FONDERIE), "la fonderie n'a pas de place dans la scène");
                Assert.That(plan.Lieux.Select(l => l.NombreDeSalles), Has.All.EqualTo(12), "un lieu ne joue pas douze salles");
                Assert.That(plan.Boss, Is.EqualTo(run.boss.fichier.name), "le fichier de run du jeu ne nomme pas le boss de la scène à la fonderie");
                // Le fichier complet, gardé hors du build, se joue encore sur la scène : ses deux lieux ont leur place, et le
                // sonneur, toujours relié, est le boss des Orgues.
                var fichierComplet = AssetDatabase.LoadAssetAtPath<TextAsset>(RunEnSceneEnEssai.CHEMIN_DE_LA_RUN_COMPLETE);
                Assert.That(fichierComplet, Is.Not.Null, "le fichier de run complet n'est pas à " + RunEnSceneEnEssai.CHEMIN_DE_LA_RUN_COMPLETE);
                var complet = Larsen.Coeur.PlanDeRun.Lire(fichierComplet.text, noms, nomsDesBoss);
                Assert.That(complet.Lieux.Select(l => l.Nom), Is.EqualTo(lieuxLivres.Select(l => l.nom)), "les lieux du fichier complet ne sont pas ceux que la scène relie");
                Assert.That(complet.Lieux[1].Boss, Is.EqualTo(SonneurTests.NOM_DU_FICHIER), "le fichier complet ne nomme pas le sonneur aux Orgues");
                Assert.That(run.boss.Preparer(), Is.True, "le boss de la scène ne se prépare pas : " + run.boss.Refus);
                foreach (var lieu in complet.Lieux)
                    Assert.That(run.boss.SeJoue(lieu.Boss), Is.True, "le boss du lieu " + lieu.Nom + " ne se joue pas : " + run.boss.PourquoiIlNeSeJouePas(lieu.Boss));
                var entrees = salle.entrees.Select(e => e.name).ToList();
                foreach (var fichierDeSalle in run.salles)
                    Assert.DoesNotThrow(() => Larsen.Coeur.Salle.Lire(fichierDeSalle.text, catalogue.Noms(), entrees), "le cœur refuse " + fichierDeSalle.name + " avec le catalogue et les entrées de la scène");
            });
        }

        // Le plus près du centre du cercle d'où un geste du héros atteint le mannequin : la distance des deux, moins la
        // portée du geste et le rayon du mannequin.
        static float PlusPresDuCercleEnFrappantLeMannequin(Vector3 mannequin, float rayonDuMannequin, Vector3 depart, float portee)
        {
            var ecart = mannequin - depart;
            ecart.y = 0;
            return ecart.magnitude - portee - rayonDuMannequin;
        }

        // Le joueur lit et essaie ses gestes sur le mannequin sans lancer la salle : le héros part hors du cercle, et d'où
        // qu'il frappe le mannequin, de son attaque ou de sa spéciale, il reste hors du cercle.
        [Test]
        public void LeHerosPartHorsDuCercleEtLeMannequinSeFrappeSansLancerLaSalle()
        {
            var herosLivre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var heros = Dans<ControleDuHeros>(scene)[0];
                var mannequin = Dans<Mannequin>(scene)[0];
                Physics.SyncTransforms();
                float rayon = salle.reglages.rayonDuDepart;
                Assert.That(rayon, Is.GreaterThan(heros.Corps.radius), "le cercle de départ est plus petit que le héros");
                var duHeros = heros.transform.position - salle.depart.position;
                duHeros.y = 0;
                Assert.That(duHeros.magnitude, Is.GreaterThan(2 * rayon), "le héros part dans le cercle ou à son bord : la salle se lancerait pendant que le joueur lit");

                Assert.That(mannequin.Rayon, Is.GreaterThan(0), "le mannequin n'a pas de rayon : la borne ne prouve rien");
                float portee = Mathf.Max(herosLivre.suiteDeLAttaque[0].portee, herosLivre.porteeDeLaSpeciale);
                float plusPres = PlusPresDuCercleEnFrappantLeMannequin(mannequin.transform.position, mannequin.Rayon, salle.depart.position, portee);
                Assert.That(plusPres, Is.GreaterThan(rayon), "frapper le mannequin peut lancer la salle : on peut s'approcher à " + plusPres + " m du centre du cercle, de rayon " + rayon + " m");

                // Un mannequin rapproché du cercle est vu fautif : la borne se tire de la scène.
                var rapproche = Vector3.Lerp(mannequin.transform.position, salle.depart.position, 0.5f);
                Assert.That(PlusPresDuCercleEnFrappantLeMannequin(rapproche, mannequin.Rayon, salle.depart.position, portee), Is.LessThan(rayon), "un mannequin à mi-chemin du cercle n'est pas vu fautif");
            });
        }

        // Un ennemi de mêlée frappe autour de lui : sa zone touche son propre corps. Le tireur, dont le couloir part devant
        // lui, et le mortier, dont le disque tombe loin devant, frappent à distance : collé à eux, on est à l'abri.
        static bool DeMelee(ReglagesDeLEnnemi t) => t.formeDeLaZone == FormeDeLaZone.Disque
            ? t.avanceeDeLaZone - t.rayonDeLaZone < t.rayonDuCorps
            : t.avanceeDeLaZone < t.rayonDuCorps;

        // Un ennemi entre dans l'arène, hors des murs, et jamais à portée de frappe d'un héros resté dans le cercle : aucun
        // coup de mêlée ne s'annonce à l'image où une vague entre.
        [Test]
        public void LesEntreesSontDansLAreneEtLoinDuCercleDeDepart()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE);
            DansLaScene(scene =>
            {
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var heros = Dans<ControleDuHeros>(scene)[0];
                var types = catalogue.Noms().Select(catalogue.Trouver).ToList();
                Assert.That(types, Is.Not.Empty, "le catalogue est vide : le contrôle ne prouve rien");
                float corpsLePlusLarge = types.Max(t => t.rayonDuCorps);
                var deMelee = types.Where(DeMelee).ToList();
                Assert.That(deMelee, Is.Not.Empty, "aucun ennemi de mêlée au catalogue : le contrôle ne prouve rien");
                Assert.That(types.Where(t => !DeMelee(t)).Select(t => t.type), Is.EquivalentTo(new[] { "tireur", "mortier" }), "les ennemis qui frappent à distance ne sont plus le tireur et le mortier");
                float porteeDeMelee = deMelee.Max(t => t.porteeDeDeclenchement);
                var bords = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("Bord ")).ToList();
                Assert.That(bords.Count, Is.GreaterThanOrEqualTo(4), "l'arène n'a pas ses bords : le contrôle ne prouve rien");
                float demiCote = bords.Max(b => Mathf.Max(Mathf.Abs(b.position.x), Mathf.Abs(b.position.z))) - bords.Min(b => Mathf.Min(b.lossyScale.x, b.lossyScale.z)) / 2;
                Assert.That(salle.entrees, Has.Length.EqualTo(ENTREES_DE_LA_SALLE.Length));
                foreach (var entree in salle.entrees)
                {
                    var ici = entree.position;
                    Assert.That(ici.y, Is.EqualTo(0), "l'entrée " + entree.name + " n'est pas au sol");
                    Assert.That(Mathf.Max(Mathf.Abs(ici.x), Mathf.Abs(ici.z)) + corpsLePlusLarge, Is.LessThan(demiCote), "l'entrée " + entree.name + " pose un ennemi dans un mur");
                    var duCercle = ici - salle.depart.position;
                    duCercle.y = 0;
                    Assert.That(duCercle.magnitude - salle.reglages.rayonDuDepart, Is.GreaterThan(porteeDeMelee),
                        "l'entrée " + entree.name + " met un ennemi de mêlée à portée de frappe d'un héros resté dans le cercle");
                    var duHeros = ici - heros.transform.position;
                    duHeros.y = 0;
                    Assert.That(duHeros.magnitude, Is.GreaterThan(porteeDeMelee), "l'entrée " + entree.name + " est collée à la place de départ du héros");
                }
            });
        }

        // Le boss : la scène pose son contrôle, relié à ce qu'il joue, et sa barre, mais aucun corps ni aucune zone : le
        // boss n'entre que par son cercle. Les écrans et la relance le connaissent.
        [Test]
        public void LaScenePoseLeControleDuBossRelieMaisNiCorpsNiZone()
        {
            DansLaScene(scene =>
            {
                var controles = Dans<ControleDuBoss>(scene);
                Assert.That(controles, Has.Length.EqualTo(1), "l'arène doit porter un seul boss");
                var boss = controles[0];
                Assert.That(boss.catalogue, Is.SameAs(AssetDatabase.LoadAssetAtPath<CatalogueDesEnnemis>(CHEMIN_DU_CATALOGUE)), "le boss n'est pas relié au catalogue livré");
                Assert.That(boss.fichier, Is.SameAs(AssetDatabase.LoadAssetAtPath<TextAsset>(TroisEnnemisTests.CHEMIN_DU_FICHIER_DU_BOSS)), "le boss n'est pas relié au fichier de boss du jeu");
                Assert.That(boss.morceau, Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(SectionsEnSceneTests.CHEMIN_DU_BOSS)), "le boss n'est pas relié au morceau du boss");
                Assert.That(boss.mannequin, Is.Not.Null.And.SameAs(Dans<Mannequin>(scene)[0]), "le boss n'est pas relié au mannequin de la scène : il resterait dans l'arène pendant le combat");
                Assert.That(boss.autresBoss, Has.Length.EqualTo(1), "le boss ne relie pas un seul autre boss, le sonneur des Orgues");
                var sonneur = boss.autresBoss[0];
                Assert.That(sonneur.fichier, Is.SameAs(AssetDatabase.LoadAssetAtPath<TextAsset>(SonneurTests.CHEMIN_DU_FICHIER)), "le sonneur n'est pas relié à son fichier de boss");
                Assert.That(sonneur.morceau, Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDuSonneurTests.CHEMIN_DU_MORCEAU)), "le sonneur n'est pas relié à son morceau");
                Assert.That(sonneur.type, Is.EqualTo(AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES).type), "le sonneur n'est pas relié à son type au catalogue");
                Assert.That(boss.catalogue.TrouverLeBoss(sonneur.type), Is.SameAs(AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES)), "le catalogue n'a pas le sonneur parmi ses boss");
                Assert.That(boss.heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]));
                Assert.That(boss.horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]));
                Assert.That(boss.salle, Is.SameAs(Dans<ControleDeLaSalle>(scene)[0]));
                Assert.That(boss.run, Is.SameAs(Dans<ControleDeLaRun>(scene)[0]));
                Assert.That(boss.cercle, Is.Not.Null, "le boss n'a pas de cercle");
                Assert.That(boss.arrivee, Is.Not.Null, "le boss n'a pas de point d'arrivée");
                Assert.That(boss.Preparer(), Is.True, "le boss de la scène ne se prépare pas : " + boss.Refus);

                Assert.That(Dans<CorpsDuBoss>(scene), Is.Empty, "un corps de boss est posé dans la scène : le combat partirait sans que le joueur entre dans le cercle");
                Assert.That(Dans<ZoneDuBoss>(scene), Is.Empty, "une zone du boss est posée dans la scène");

                var barres = Dans<BarreDuBoss>(scene);
                Assert.That(barres, Has.Length.EqualTo(1), "l'arène doit porter une seule barre du boss");
                Assert.That(barres[0].boss, Is.SameAs(boss));
                Assert.That(barres[0].transform.childCount, Is.EqualTo(0), "la barre porte des enfants dans la scène : sa toile se fabrique en jeu");
                Assert.That(Dans<Relance>(scene)[0].boss, Is.SameAs(boss), "la relance ne remet pas le boss");
                Assert.That(Dans<EcranDeMort>(scene)[0].boss, Is.SameAs(boss), "l'écran de mort ne sait pas dire « Au boss »");
                Assert.That(Dans<EcranDeFin>(scene)[0].boss, Is.SameAs(boss), "l'écran de fin ne s'ouvre pas à la chute du boss");
                Assert.That(Dans<BandeauDeLArene>(scene)[0].boss, Is.SameAs(boss), "le bandeau ne dit pas « Boss »");
                Assert.That(Dans<PanneauDesCommandes>(scene)[0].boss, Is.SameAs(boss), "le panneau ne laisse pas l'écran au combat du boss");
                Assert.That(Dans<MotsDesPortes>(scene)[0].boss, Is.SameAs(boss), "le mot « boss » ne se tient pas au-dessus du cercle");
            });
        }

        // Le cercle du boss est le miroir du cercle de départ de part et d'autre de l'axe nord-sud ; le boss arrive au nord,
        // dans l'arène, loin du héros.
        [Test]
        public void LeCercleDuBossEstLeMiroirDuCercleDeDepartEtLeBossArriveAuNord()
        {
            DansLaScene(scene =>
            {
                var boss = Dans<ControleDuBoss>(scene)[0];
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var heros = Dans<ControleDuHeros>(scene)[0];
                var depart = salle.depart.position;
                Assert.That(Mathf.Abs(depart.x), Is.GreaterThan(0), "le cercle de départ est sur l'axe : son miroir le recouvrirait");
                Assert.That(boss.cercle.position.x, Is.EqualTo(-depart.x).Within(1e-4f), "le cercle du boss n'est pas le miroir du cercle de départ");
                Assert.That(boss.cercle.position.z, Is.EqualTo(depart.z).Within(1e-4f), "le cercle du boss n'est pas à la hauteur du cercle de départ");
                Assert.That(boss.cercle.position.y, Is.EqualTo(0), "le cercle du boss n'est pas au sol");

                var arrivee = boss.arrivee.position;
                Assert.That(arrivee.y, Is.EqualTo(0), "l'arrivée du boss n'est pas au sol");
                Assert.That(arrivee.z, Is.GreaterThan(heros.transform.position.z), "le boss n'arrive pas au nord du héros");
                var bords = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("Bord ")).ToList();
                Assert.That(bords.Count, Is.GreaterThanOrEqualTo(4), "l'arène n'a pas ses bords : le contrôle ne prouve rien");
                float demiCote = bords.Max(b => Mathf.Max(Mathf.Abs(b.position.x), Mathf.Abs(b.position.z))) - bords.Min(b => Mathf.Min(b.lossyScale.x, b.lossyScale.z)) / 2;
                float rayon = boss.Reglages.rayonDuCorps;
                Assert.That(Mathf.Max(Mathf.Abs(arrivee.x), Mathf.Abs(arrivee.z)) + rayon, Is.LessThan(demiCote), "le boss arrive dans un mur");
                var duCercle = arrivee - boss.cercle.position;
                duCercle.y = 0;
                Assert.That(duCercle.magnitude, Is.GreaterThan(rayon + salle.reglages.rayonDuDepart), "le boss arrive sur le héros resté dans le cercle");
            });
        }

        // Le héros part hors du cercle du boss, et frapper le mannequin ne l'y fait pas entrer.
        [Test]
        public void LeHerosPartHorsDuCercleDuBossEtLeMannequinSeFrappeSansYEntrer()
        {
            var herosLivre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            DansLaScene(scene =>
            {
                var boss = Dans<ControleDuBoss>(scene)[0];
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var heros = Dans<ControleDuHeros>(scene)[0];
                var mannequin = Dans<Mannequin>(scene)[0];
                Physics.SyncTransforms();
                float rayon = salle.reglages.rayonDuDepart;
                var duHeros = heros.transform.position - boss.cercle.position;
                duHeros.y = 0;
                Assert.That(duHeros.magnitude, Is.GreaterThan(2 * rayon), "le héros part dans le cercle du boss ou à son bord : le boss arriverait pendant que le joueur lit");
                float portee = Mathf.Max(herosLivre.suiteDeLAttaque[0].portee, herosLivre.porteeDeLaSpeciale);
                float plusPres = PlusPresDuCercleEnFrappantLeMannequin(mannequin.transform.position, mannequin.Rayon, boss.cercle.position, portee);
                Assert.That(plusPres, Is.GreaterThan(rayon), "frapper le mannequin peut faire entrer dans le cercle du boss : on peut s'approcher à " + plusPres + " m de son centre");
            });
        }

        [Test]
        public void LeBandeauEtLePanneauSuiventLaSalleEtLeHerosDeLaScene()
        {
            DansLaScene(scene =>
            {
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var bandeaux = Dans<BandeauDeLArene>(scene);
                Assert.That(bandeaux, Has.Length.EqualTo(1), "l'arène doit porter un seul bandeau");
                Assert.That(bandeaux[0].heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "le bandeau ne suit pas le héros de la scène");
                Assert.That(bandeaux[0].salle, Is.SameAs(salle), "le bandeau ne dit pas l'état de la salle de la scène");
                Assert.That(bandeaux[0].transform.childCount, Is.EqualTo(0), "le bandeau porte des enfants dans la scène : sa toile se fabrique au démarrage");
                Assert.That(Dans<PanneauDesCommandes>(scene)[0].salle, Is.SameAs(salle), "le panneau des commandes ne laisse pas l'écran au combat de la salle de la scène");
            });
        }

        [Test]
        public void LaRelanceEtLEcranDeMortSontReliesAuHerosALaSalleEtAuComboEtLaVieSAffiche()
        {
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene)[0];
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var combo = Dans<ComboDuHeros>(scene)[0];
                var relances = Dans<Relance>(scene);
                Assert.That(relances, Has.Length.EqualTo(1), "l'arène doit porter une seule relance");
                Assert.That(relances[0].heros, Is.SameAs(heros), "la relance ne relève pas le héros de la scène");
                Assert.That(relances[0].salle, Is.SameAs(salle), "la relance ne remet pas la salle de la scène");
                Assert.That(relances[0].combo, Is.SameAs(combo), "la relance ne remet pas le combo de la scène");
                var ecrans = Dans<EcranDeMort>(scene);
                Assert.That(ecrans, Has.Length.EqualTo(1), "l'arène doit porter un seul écran de mort");
                Assert.That(ecrans[0].heros, Is.SameAs(heros), "l'écran de mort ne suit pas le héros de la scène");
                Assert.That(ecrans[0].horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]), "l'écran de mort n'a pas les réglages de la pause");
                Assert.That(ecrans[0].combo, Is.SameAs(combo), "l'écran de mort ne dit pas le meilleur combo de la scène");
                Assert.That(ecrans[0].relance, Is.SameAs(relances[0]), "l'écran de mort ne relance pas la salle de la scène");
                Assert.That(ecrans[0].transform.childCount, Is.EqualTo(0), "la toile de l'écran de mort est posée dans la scène : elle se fabrique à la première chute");
                var jauges = Dans<JaugeDeVie>(scene);
                Assert.That(jauges, Has.Length.EqualTo(1), "l'arène doit porter une seule jauge de vie");
                Assert.That(jauges[0].heros, Is.SameAs(heros), "la jauge ne montre pas la vie du héros de la scène");
            });
        }

        [Test]
        public void LeBancDeReglageEstRelieAuHerosALaRelanceEtAuxReglagesLivresAllumes()
        {
            DansLaScene(scene =>
            {
                var bancs = Dans<BancDeReglage>(scene);
                Assert.That(bancs, Has.Length.EqualTo(1), "l'arène doit porter un seul banc de réglage");
                var relances = Dans<Relance>(scene);
                Assert.That(relances, Has.Length.EqualTo(1), "l'arène doit porter une seule relance");
                Assert.That(bancs[0].heros, Is.SameAs(Dans<ControleDuHeros>(scene)[0]), "le banc ne règle pas le héros de la scène");
                Assert.That(bancs[0].relance, Is.SameAs(relances[0]), "le banc ne rejoue pas par la relance de la scène");
                var livres = AssetDatabase.LoadAssetAtPath<ReglagesDuBanc>("Assets/Larsen/Ecrans/ReglagesDuBanc.asset");
                Assert.That(livres, Is.Not.Null, "les réglages du banc ne sont pas livrés");
                Assert.That(bancs[0].reglages, Is.SameAs(livres), "le banc n'a pas les réglages livrés");
                Assert.That(livres.allume, Is.True, "les réglages livrés du banc sont éteints : la touche ne ferait rien");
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

        // Le butin de l'arène : un seul équipement, lu du fichier du jeu ; le combo a son héros, son morceau, ses réglages des couches
        // et la run ; un seul seuil,
        // relié à la salle (donc à sa porte), au héros, au morceau, à l'équipement et à sa matière ; la relance garde ou vide
        // cet équipement et retire ce seuil ; la salle évite ses cases pour les repères ; la pause, les cases et la carte
        // lisent le même équipement, le même combo et le même seuil. Rien n'est fabriqué dans la scène.
        [Test]
        public void LeButinEstRelieAuHerosALaSalleAuComboALaRelanceEtAuxEcrans()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            var matiere = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Butin.mat");
            Assert.That(fichier, Is.Not.Null);
            Assert.That(reglages, Is.Not.Null);
            Assert.That(matiere, Is.Not.Null, "la matière de l'objet du seuil n'est pas dans Rendu");
            DansLaScene(scene =>
            {
                var heros = Dans<ControleDuHeros>(scene)[0];
                var salle = Dans<ControleDeLaSalle>(scene)[0];
                var combo = Dans<ComboDuHeros>(scene)[0];
                var relance = Dans<Relance>(scene)[0];

                var equipements = Dans<EquipementDuHeros>(scene);
                Assert.That(equipements, Has.Length.EqualTo(1), "l'arène doit porter un seul équipement");
                var equipement = equipements[0];
                Assert.That(equipement.fichier, Is.SameAs(fichier), "l'équipement ne lit pas le fichier des objets du jeu");
                var horloge = Dans<HorlogeDuMorceau>(scene)[0];
                Assert.That(combo.heros, Is.SameAs(heros), "le combo ne suit pas le héros de la scène");
                Assert.That(combo.horloge, Is.SameAs(horloge), "le combo ne lit pas l'horloge du morceau de la scène");
                Assert.That(combo.reglages, Is.Not.Null.And.SameAs(horloge.couches), "le combo ne lit pas les réglages des couches du morceau de la scène");
                Assert.That(combo.run, Is.SameAs(Dans<ControleDeLaRun>(scene)[0]), "le combo ne lit pas la run de la scène : ses temps ne s'arrêteraient pas à la halte");
                Assert.That(heros.equipement, Is.SameAs(equipement), "les gestes du héros ne lisent pas les effets de l'équipement de la scène");

                var seuils = Dans<ButinDuSeuil>(scene);
                Assert.That(seuils, Has.Length.EqualTo(1), "l'arène doit porter un seul seuil");
                var seuil = seuils[0];
                Assert.That(seuil.salle, Is.SameAs(salle), "le seuil n'attend pas le nettoyage de la salle de la scène");
                Assert.That(seuil.salle.porte, Is.Not.Null, "la salle du seuil n'a pas de porte devant laquelle poser l'objet");
                Assert.That(seuil.heros, Is.SameAs(heros), "le seuil ne lit pas le bouton du héros de la scène");
                Assert.That(seuil.horloge, Is.SameAs(Dans<HorlogeDuMorceau>(scene)[0]), "le seuil ne sonne pas sur l'horloge du morceau de la scène");
                Assert.That(seuil.equipement, Is.SameAs(equipement), "le seuil n'équipe pas l'équipement de la scène");
                Assert.That(seuil.reglages, Is.SameAs(reglages), "le seuil n'a pas les réglages du butin livrés");
                Assert.That(seuil.matiere, Is.SameAs(matiere), "l'objet du seuil n'a pas sa matière");
                Assert.That(salle.seuil, Is.SameAs(seuil), "la salle ne laisse pas libres les cases de l'équipement pour ses repères");

                Assert.That(relance.equipement, Is.SameAs(equipement), "la relance ne vide ni ne garde l'équipement de la scène");
                Assert.That(relance.seuil, Is.SameAs(seuil), "la relance ne retire pas l'objet du seuil");

                var pause = Dans<EcranDuTemps>(scene)[0];
                Assert.That(pause.equipement, Is.SameAs(equipement), "la pause n'écrit pas ce que porte le héros de la scène");
                Assert.That(pause.reglagesDuButin, Is.SameAs(reglages), "la pause n'a pas les réglages du butin livrés");

                var cases = Dans<EmplacementsDuHeros>(scene);
                Assert.That(cases, Has.Length.EqualTo(1), "l'arène doit porter une seule rangée de cases");
                Assert.That(cases[0].equipement, Is.SameAs(equipement));
                Assert.That(cases[0].combo, Is.SameAs(combo));
                Assert.That(cases[0].reglages, Is.SameAs(reglages));
                var cartes = Dans<CarteDuButin>(scene);
                Assert.That(cartes, Has.Length.EqualTo(1), "l'arène doit porter une seule carte du butin");
                Assert.That(cartes[0].seuil, Is.SameAs(seuil));
                Assert.That(cartes[0].reglages, Is.SameAs(reglages));
                Assert.That(cartes[0].marchand, Is.SameAs(Dans<MarchandDeLaHalte>(scene)[0]), "la carte du butin n'est pas reliée au marchand de la scène : elle ne se montrerait pas devant l'étal");
                var pierresDeLaScene = Dans<PierresDesContraintes>(scene);
                Assert.That(pierresDeLaScene, Has.Length.EqualTo(1), "l'arène doit porter une seule rangée de pierres des contraintes : la carte n'aurait pas de pierre à décrire");
                Assert.That(cartes[0].pierres, Is.SameAs(pierresDeLaScene[0]), "la carte du butin n'est pas reliée aux pierres des contraintes de la scène : elle ne se montrerait pas devant une pierre");
                var bornesDeLaScene = Dans<BorneDesLieux>(scene);
                Assert.That(bornesDeLaScene, Has.Length.EqualTo(1), "l'arène doit porter une seule borne des lieux : la carte n'aurait pas de borne à décrire");
                Assert.That(cartes[0].borne, Is.SameAs(bornesDeLaScene[0]), "la carte du butin n'est pas reliée à la borne des lieux de la scène : elle ne se montrerait pas devant la borne");

                Assert.That(seuil.transform.childCount, Is.EqualTo(0), "l'objet du seuil est posé dans la scène : il se pose au nettoyage");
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
