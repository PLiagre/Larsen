using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La couleur du danger ne sert qu'aux attaques ennemies : rien d'autre à l'écran ne tombe dans sa famille de
    // teintes. Le parcours lit toutes les couleurs que l'écran peut montrer (matières, réglages, première scène,
    // jauge de vie, compteur du combo, panneau des commandes et repères au bord fabriqués, mots compris), hors la matière du danger
    // elle-même, et une palette qui en contient une est une faute. Il parcourt aussi les réglages du boss (les trois couleurs
    // de sa barre) ; la barre du boss fabriquée, pleine puis entamée, est jugée par la même fonction dans
    // `PlaceDeLaBarreDuBossTests`, où un boss est engagé. Le parcours du décor pose chaque salle attendue sur la première
    // scène, en compte les salles posées et échoue s'il en a lu moins ; il lit aussi la neige posée de cette scène, et le
    // voile du passage fabriqué est jugé à part, sur la couleur de ses graphiques.
    // La famille se dérive de la matière du danger, un vert spectral : la braise et le rouge n'en sont pas, et restent permis
    // hors des attaques. L'auto-test prouve que le contrôle sait échouer : une palette où un effet du joueur est vert est
    // refusée, une palette froide et une palette de braise passent. Chaque couleur forgée pour être vue fautive est tirée de
    // la matière du danger (`UneCouleurDeLaFamille`), jamais écrite en dur.
    public class CouleurDuDangerTests
    {
        const string CHEMIN_DU_DANGER = "Assets/Larsen/Rendu/Danger.mat";
        const string DOSSIER_DU_JEU = "Assets/Larsen";
        const string MOT_CLE_D_EMISSION = "_EMISSION";
        const int COULEURS_MIN = 10;

        static readonly string[] CHEMINS_DES_REGLAGES =
        {
            HerosTests.CHEMIN_DU_REGLAGE,
            HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES,
            EnnemiTests.CHEMIN_DU_REGLAGE,
            CouchesEnSceneTests.CHEMIN_DES_COUCHES,
            SalleEnSceneTests.CHEMIN_DES_REGLAGES,
            ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES,
            RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN,
            PlaceDeLaBarreDuBossTests.CHEMIN_DES_REGLAGES_DU_BOSS,
            ReglagesDeLAmbianceTests.CHEMIN_DES_REGLAGES,
            AmbianceDesOrguesTests.CHEMIN,
            RenduAContoursTests.CHEMIN_DES_REGLAGES,
            NeigeQuiTombeTests.CHEMIN_DES_REGLAGES,
            AnimationDuModeleTests.CHEMIN_DES_REGLAGES,
        };

        // Vrai quand `couleur` se lit comme `danger` : la famille est celle de la mesure sur l'image
        // (`LisibiliteDuLieu.DansLaFamilleDuDanger`), pour que l'écran et l'image soient jugés par les mêmes seuils.
        public static bool DansLaFamilleDuDanger(Color couleur, Color danger) => LisibiliteDuLieu.DansLaFamilleDuDanger(couleur, danger);

        // Une faute par couleur de la famille du danger, avec son origine et sa valeur ; une seule faute si rien n'a
        // été lu, car un parcours vide ne prouve rien.
        public static List<string> Fautes(IEnumerable<(string ou, Color couleur)> couleurs, Color danger)
        {
            var lues = couleurs.ToList();
            if (lues.Count == 0) return new List<string> { "aucune couleur lue : le parcours ne prouve rien" };
            return lues
                .Where(c => DansLaFamilleDuDanger(c.couleur, danger))
                .Select(c => c.ou + " = " + Texte(c.couleur) + " est dans la famille de la couleur du danger " + Texte(danger))
                .ToList();
        }

        static string Texte(Color c) =>
            "(" + c.r.ToString("0.###", CultureInfo.InvariantCulture) + ", " + c.g.ToString("0.###", CultureInfo.InvariantCulture)
            + ", " + c.b.ToString("0.###", CultureInfo.InvariantCulture) + ", a " + c.a.ToString("0.###", CultureInfo.InvariantCulture) + ")";

        static Material LeDanger()
        {
            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null, "la matière du danger n'est pas à " + CHEMIN_DU_DANGER);
            return danger;
        }

        public static Color CouleurDuDanger() => LeDanger().GetColor("_BaseColor");

        // La part de la valeur que garde une couleur forgée dans la famille : un peu plus sombre que la matière, pour qu'un
        // contrôle qui ne verrait que la couleur exacte du danger soit pris en défaut.
        const float PART_DE_LA_COULEUR_FORGEE = 0.85f;

        // Une couleur de la famille du danger, opaque, tirée de la matière livrée : ce qu'un contrôle forge pour prouver qu'il
        // voit le danger. Elle suit la matière quand sa couleur change.
        public static Color UneCouleurDeLaFamille()
        {
            var danger = CouleurDuDanger();
            var forgee = new Color(danger.r * PART_DE_LA_COULEUR_FORGEE, danger.g * PART_DE_LA_COULEUR_FORGEE, danger.b * PART_DE_LA_COULEUR_FORGEE, 1);
            Assert.That(DansLaFamilleDuDanger(forgee, danger), Is.True, "la couleur forgée " + Texte(forgee) + " n'est pas de la famille du danger : un contrôle qui la prend ne prouverait rien");
            return forgee;
        }

        // Les couleurs qu'une matière peut montrer : la base, la teinte, et l'émission si elle est allumée.
        static IEnumerable<(string ou, Color couleur)> CouleursDeLaMatiere(string ou, Material matiere)
        {
            foreach (var propriete in new[] { "_BaseColor", "_Color" })
                if (matiere.HasProperty(propriete)) yield return (ou + " " + propriete, matiere.GetColor(propriete));
            if (matiere.HasProperty("_EmissionColor") && matiere.IsKeywordEnabled(MOT_CLE_D_EMISSION))
                yield return (ou + " _EmissionColor", matiere.GetColor("_EmissionColor"));
        }

        static string PremiereScene()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            return scenes[0];
        }

        // Joue `lire` sur la première scène du build. Une scène que l'éditeur tient déjà ouverte n'est ni rouverte ni
        // refermée : le test ne touche pas au travail en cours de celui qui le lance.
        static void DansLaScene(Action<Scene> lire)
        {
            string chemin = PremiereScene();
            bool dejaOuverte = SceneManager.GetSceneByPath(chemin).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemin) : EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                lire(scene);
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        static T[] Dans<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();

        // Les champs publics de type `Color`, ou tableau de `Color` (une couleur par rareté), d'un asset de réglage, lus par
        // réflexion : un champ ajouté plus tard entre tout seul. Un champ d'une classe sérialisable du jeu (une ambiance) est
        // lu de même, ses couleurs nommées « <champ> <couleur> », et une liste de ces classes (les types des réglages des
        // modèles et leur ton d'éclaircissement) case par case, « <champ>[<rang>] <couleur> ».
        public static IEnumerable<(string ou, Color couleur)> CouleursDuReglage(string chemin)
        {
            var reglage = AssetDatabase.LoadMainAssetAtPath(chemin);
            Assert.That(reglage, Is.Not.Null, "le réglage n'est pas à " + chemin);
            return CouleursDesChamps(chemin, reglage);
        }

        static IEnumerable<(string ou, Color couleur)> CouleursDesChamps(string ou, object objet)
        {
            foreach (var champ in objet.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var valeur = champ.GetValue(objet);
                if (champ.FieldType == typeof(Color)) yield return (ou + " " + champ.Name, (Color)valeur);
                else if (champ.FieldType == typeof(Color[]))
                {
                    var tableau = (Color[])valeur ?? new Color[0];
                    for (int i = 0; i < tableau.Length; i++) yield return (ou + " " + champ.Name + "[" + i + "]", tableau[i]);
                }
                else if (valeur != null && ClasseDuJeu(champ.FieldType))
                    foreach (var c in CouleursDesChamps(ou + " " + champ.Name, valeur)) yield return c;
                else if (valeur is System.Collections.IList liste && champ.FieldType.IsGenericType && ClasseDuJeu(champ.FieldType.GetGenericArguments()[0]))
                    for (int i = 0; i < liste.Count; i++)
                        if (liste[i] != null)
                            foreach (var c in CouleursDesChamps(ou + " " + champ.Name + "[" + i + "]", liste[i])) yield return c;
            }
        }

        // Une classe sérialisable du jeu qui n'est pas un objet d'Unity : ses champs se lisent comme ceux du réglage.
        static bool ClasseDuJeu(Type type) =>
            type.IsClass && type.IsSerializable && type.Namespace == typeof(ReglagesDeLAmbiance).Namespace && !typeof(Object).IsAssignableFrom(type);

        static IEnumerable<(string ou, Color couleur)> CouleursDeLaScene(Scene scene, Material danger)
        {
            string nom = "scène " + scene.name;
            foreach (var rendu in Dans<Renderer>(scene))
                foreach (var matiere in rendu.sharedMaterials)
                    if (matiere != null && matiere != danger)
                        foreach (var c in CouleursDeLaMatiere(nom + " : " + rendu.name + " matière " + matiere.name, matiere)) yield return c;
            foreach (var lumiere in Dans<Light>(scene)) yield return (nom + " : " + lumiere.name + " Light.color", lumiere.color);
            foreach (var camera in Dans<Camera>(scene))
                if (camera.clearFlags == CameraClearFlags.SolidColor) yield return (nom + " : " + camera.name + " Camera.backgroundColor", camera.backgroundColor);
            foreach (var graphique in Dans<Graphic>(scene)) yield return (nom + " : " + graphique.name + " Graphic.color", graphique.color);
        }

        // L'ambiance de la scène : RenderSettings ne lit que la scène active, qu'on rend active le temps de la lecture.
        static IEnumerable<(string ou, Color couleur)> CouleursDeLAmbiance(Scene scene)
        {
            var avant = SceneManager.GetActiveScene();
            var lues = new List<(string ou, Color couleur)>();
            SceneManager.SetActiveScene(scene);
            try
            {
                string nom = "scène " + scene.name + " : ambiance RenderSettings.";
                lues.Add((nom + "ambientSkyColor", RenderSettings.ambientSkyColor));
                lues.Add((nom + "ambientEquatorColor", RenderSettings.ambientEquatorColor));
                lues.Add((nom + "ambientGroundColor", RenderSettings.ambientGroundColor));
                lues.Add((nom + "ambientLight", RenderSettings.ambientLight));
                if (RenderSettings.fog) lues.Add((nom + "fogColor", RenderSettings.fogColor));
            }
            finally
            {
                if (avant.IsValid() && avant.isLoaded) SceneManager.SetActiveScene(avant);
            }
            return lues;
        }

        // Les marques de la jauge de vie fabriquée pour un héros d'essai, le héros plein puis après un point perdu.
        static IEnumerable<(string ou, Color couleur)> CouleursDeLaJauge()
        {
            var lues = new List<(string ou, Color couleur)>();
            var reglages = HerosTests.ReglageLivre();
            var objet = new GameObject("Héros d'essai");
            objet.AddComponent<MeshRenderer>();
            var controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(new Vector3(300, 1, -300));
            var jauge = new GameObject("Jauge d'essai").AddComponent<JaugeDeVie>();
            jauge.heros = controle;
            try
            {
                jauge.Fabriquer();
                for (int i = 0; i < jauge.Marques.Count; i++) lues.Add(("jauge de vie fabriquée, héros plein, marque " + i, jauge.Marques[i].color));
                controle.Recevoir(1);
                jauge.Actualiser();
                for (int i = 0; i < jauge.Marques.Count; i++) lues.Add(("jauge de vie fabriquée, un point perdu, marque " + i, jauge.Marques[i].color));
                Assert.That(jauge.MotVie, Is.Not.Null, "la jauge n'a pas de mot « Vie » : sa couleur ne serait pas lue");
                foreach (var graphique in jauge.Toile.GetComponentsInChildren<Graphic>(true)) lues.Add(("jauge de vie fabriquée, " + graphique.name, graphique.color));
            }
            finally
            {
                Object.DestroyImmediate(jauge.gameObject);
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(reglages);
            }
            return lues;
        }

        // Le nombre du compteur du combo fabriqué pour un héros d'essai, le combo monté pour qu'il se montre.
        static IEnumerable<(string ou, Color couleur)> CouleursDuCompteur()
        {
            var lues = new List<(string ou, Color couleur)>();
            var reglages = HerosTests.ReglageLivre();
            var couches = CouchesEnSceneTests.CouchesLivrees();
            var objet = new GameObject("Héros d'essai");
            var controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(new Vector3(300, 1, -300));
            var vue = new GameObject("Caméra d'essai").AddComponent<Camera>();
            vue.transform.position = controle.transform.position + new Vector3(0, 10, -10);
            vue.transform.LookAt(controle.transform);
            var combo = new GameObject("Combo d'essai").AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.reglages = couches;
            var compteur = new GameObject("Compteur d'essai").AddComponent<CompteurDuCombo>();
            compteur.combo = combo;
            compteur.heros = controle;
            compteur.vue = vue;
            try
            {
                combo.Combo.GesteJuste(0, 0);
                compteur.Fabriquer();
                compteur.Actualiser();
                Assert.That(compteur.Visible, Is.True, "le compteur ne se montre pas : sa couleur ne se lirait pas à l'écran");
                lues.Add(("compteur du combo fabriqué, nombre", compteur.Couleur));
                Assert.That(compteur.MotVisible, Is.True, "le mot « combo » ne se montre pas : sa couleur ne se lirait pas à l'écran");
                foreach (var texte in compteur.Toile.GetComponentsInChildren<Graphic>(true)) lues.Add(("compteur du combo fabriqué, " + texte.name, texte.color));
            }
            finally
            {
                Object.DestroyImmediate(compteur.gameObject);
                Object.DestroyImmediate(combo.gameObject);
                Object.DestroyImmediate(vue.gameObject);
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(reglages);
                Object.DestroyImmediate(couches);
            }
            return lues;
        }

        // Le panneau des commandes fabriqué pour un héros d'essai et son morceau, dans chaque famille de boutons : son fond,
        // chaque icône (sa teinte et chaque couleur de sa texture), chaque signe, tels que le joueur les voit, puis le
        // pictogramme d'un coup allumé.
        static IEnumerable<(string ou, Color couleur)> CouleursDuPanneau()
        {
            var lues = new List<(string ou, Color couleur)>();
            foreach (FamilleDAppareil famille in Enum.GetValues(typeof(FamilleDAppareil))) lues.AddRange(CouleursDuPanneau(famille));
            return lues;
        }

        // Les couleurs opaques d'une texture d'icône, chacune une fois.
        static IEnumerable<Color> CouleursDeLaTexture(Texture texture)
        {
            var lisible = texture as Texture2D;
            Assert.That(lisible, Is.Not.Null, "une icône n'a pas de texture lisible : sa couleur ne serait pas lue");
            return lisible.GetPixels().Where(p => p.a > 0).Select(p => new Color(p.r, p.g, p.b, 1)).Distinct();
        }

        static IEnumerable<(string ou, Color couleur)> CouleursDuPanneau(FamilleDAppareil famille)
        {
            var lues = new List<(string ou, Color couleur)>();
            var reglages = HerosTests.ReglageLivre();
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            var objet = new GameObject("Héros d'essai");
            var controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.Placer(new Vector3(300, 1, -300));
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            var horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            controle.horloge = horloge;
            var panneau = new GameObject("Panneau d'essai").AddComponent<PanneauDesCommandes>();
            panneau.heros = controle;
            panneau.FamilleImposee = famille;
            string ou = "panneau des commandes fabriqué (" + famille + "), ";
            try
            {
                panneau.Fabriquer();
                Assert.That(panneau.Fond, Is.Not.Null, "le panneau n'a pas de fond : sa couleur ne serait pas lue");
                Assert.That(panneau.Icones, Is.Not.Empty, "le panneau n'a aucune icône : sa couleur ne serait pas lue");
                foreach (var graphique in panneau.Toile.GetComponentsInChildren<Graphic>(true)) lues.Add((ou + graphique.name, graphique.color));
                foreach (var image in panneau.Toile.GetComponentsInChildren<RawImage>(true))
                    foreach (var couleur in CouleursDeLaTexture(image.texture))
                        lues.Add((ou + image.name + ", sa texture teintée", couleur * image.color));
                // Le coup qui part allume son pictogramme : sa couleur se lit aussi.
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.right), Is.True, "l'attaque d'essai ne part pas");
                var allumee = panneau.Icones.Where(i => !i.donnee.EstUnBouton && i.donnee.coup == panneau.CoupAllume).ToList();
                Assert.That(allumee, Is.Not.Empty, "aucun pictogramme ne s'allume : sa couleur ne serait pas lue");
                foreach (var icone in allumee) lues.Add((ou + icone.image.name + ", allumé", icone.image.color));
            }
            finally
            {
                Object.DestroyImmediate(panneau.gameObject);
                Object.DestroyImmediate(morceau);
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(reglages);
                Object.DestroyImmediate(temps);
            }
            return lues;
        }

        // Les repères au bord de l'écran fabriqués pour une salle d'essai, un point hors de l'écran à repérer : chaque
        // losange tel que le joueur le voit.
        static IEnumerable<(string ou, Color couleur)> CouleursDesReperes()
        {
            var lues = new List<(string ou, Color couleur)>();
            var reglages = SalleEnSceneTests.ReglagesLivres();
            var objet = new GameObject("Salle d'essai");
            var salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglages;
            var reperes = objet.AddComponent<ReperesAuBord>();
            reperes.salle = salle;
            var vue = new GameObject("Caméra d'essai").AddComponent<Camera>();
            vue.transform.position = new Vector3(300, 10, -310);
            vue.transform.LookAt(new Vector3(300, 0, -300));
            try
            {
                reperes.Montrer(vue, 1600, 900, new[] { vue.transform.position + vue.transform.forward * 20 + vue.transform.right * 200 });
                Assert.That(reperes.Montres, Is.Not.Empty, "aucun repère fabriqué : sa couleur ne serait pas lue");
                foreach (var graphique in reperes.Toile.GetComponentsInChildren<Graphic>(true)) lues.Add(("repère au bord fabriqué, " + graphique.name, graphique.color));
            }
            finally
            {
                Object.DestroyImmediate(vue.gameObject);
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(reglages);
            }
            return lues;
        }

        // La toile des mots des portes fabriquée pour les réglages livrés de la run : le fond et le texte d'un mot, tels que le
        // joueur les voit.
        static IEnumerable<(string ou, Color couleur)> CouleursDesMotsDesPortes()
        {
            var lues = new List<(string ou, Color couleur)>();
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglages, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            var objet = new GameObject("Mots d'essai");
            var mots = objet.AddComponent<MotsDesPortes>();
            mots.reglages = reglages;
            try
            {
                mots.Fabriquer();
                Assert.That(mots.Toile, Is.Not.Null, "les mots n'ont pas de toile : leur couleur ne serait pas lue");
                var graphiques = mots.Toile.GetComponentsInChildren<Graphic>(true);
                Assert.That(graphiques, Is.Not.Empty, "la toile des mots n'a aucun graphique : sa couleur ne serait pas lue");
                foreach (var graphique in graphiques) lues.Add(("mots des portes fabriqués, " + graphique.name, graphique.color));
            }
            finally
            {
                Object.DestroyImmediate(objet);
            }
            return lues;
        }

        // L'écran de fin fabriqué pour les réglages livrés du temps : le voile, le panneau et chaque ligne, le bouton éteint puis
        // allumé.
        static IEnumerable<(string ou, Color couleur)> CouleursDeLEcranDeFin()
        {
            var lues = new List<(string ou, Color couleur)>();
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            var objet = new GameObject("Écran de fin d'essai");
            try
            {
                var horloge = morceau.AddComponent<HorlogeDuMorceau>();
                horloge.reglages = temps;
                var fin = objet.AddComponent<EcranDeFin>();
                fin.horloge = horloge;
                fin.Construire();
                Assert.That(fin.Toile, Is.Not.Null, "l'écran de fin n'a pas de toile : sa couleur ne serait pas lue");
                fin.Actualiser();
                var graphiques = fin.Toile.GetComponentsInChildren<Graphic>(true);
                Assert.That(graphiques, Is.Not.Empty, "la toile de l'écran de fin n'a aucun graphique : sa couleur ne serait pas lue");
                foreach (var graphique in graphiques) lues.Add(("écran de fin fabriqué, " + graphique.name, graphique.color));
            }
            finally
            {
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(morceau);
                Object.DestroyImmediate(temps);
            }
            return lues;
        }

        // Le texte du mannequin fabriqué pour un mannequin d'essai, avant tout coup (son nom) puis touché une fois :
        // chaque graphique de sa toile tel que le joueur le voit.
        static IEnumerable<(string ou, Color couleur)> CouleursDuMannequin()
        {
            var lues = new List<(string ou, Color couleur)>();
            var reglages = HerosTests.ReglageLivre();
            var objet = new GameObject("Mannequin d'essai", typeof(CapsuleCollider));
            var mannequin = objet.AddComponent<Mannequin>();
            mannequin.reglages = reglages;
            try
            {
                mannequin.Fabriquer();
                Assert.That(mannequin.Toile, Is.Not.Null, "aucune toile du nom fabriquée : sa couleur ne serait pas lue");
                var graphiquesDuNom = mannequin.Toile.GetComponentsInChildren<Graphic>(true);
                Assert.That(graphiquesDuNom, Is.Not.Empty, "la toile du nom du mannequin n'a aucun graphique : sa couleur ne serait pas lue");
                foreach (var graphique in graphiquesDuNom) lues.Add(("texte du nom du mannequin, " + graphique.name, graphique.color));

                mannequin.Encaisser(reglages, reglages.suiteDeLAttaque[0].degats);
                Assert.That(mannequin.Toile, Is.Not.Null, "aucune toile fabriquée : sa couleur ne serait pas lue");
                var graphiques = mannequin.Toile.GetComponentsInChildren<Graphic>(true);
                Assert.That(graphiques, Is.Not.Empty, "la toile du mannequin n'a aucun graphique : sa couleur ne serait pas lue");
                foreach (var graphique in graphiques) lues.Add(("texte du mannequin fabriqué, " + graphique.name, graphique.color));
            }
            finally
            {
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(reglages);
            }
            return lues;
        }

        // Le socle que l'habilleur du Studio pose sous un objet du butin qui a son modèle, fabriqué une fois par rareté, de la
        // couleur que le seuil lui donne : sa teinte et les couleurs de sa matière (celle de la forme du seuil, ici aucune).
        static IEnumerable<(string ou, Color couleur)> CouleursDuSocle()
        {
            var lues = new List<(string ou, Color couleur)>();
            var butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            var couleurs = butin.couleursDesRaretes ?? new Color[0];
            for (int i = 0; i < couleurs.Length; i++) lues.AddRange(CouleursDUnSocle("socle d'un objet de rareté " + i, couleurs[i]));
            return lues;
        }

        static List<(string ou, Color couleur)> CouleursDUnSocle(string ou, Color couleur)
        {
            var lues = new List<(string ou, Color couleur)>();
            var butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            var forme = GameObject.CreatePrimitive(PrimitiveType.Cube);
            forme.transform.position = new Vector3(300, 0.5f, -300);
            var modele = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            modele.transform.position = new Vector3(310, 0, -300);
            try
            {
                Assert.That(HabilleurStudio.HabillerObjet(forme, modele, couleur, butin, ReglagesDuDecorTests.ReglagesLivres()), Is.Not.Null, "aucun modèle posé : le socle ne serait pas lu");
                var socle = forme.transform.Find(HabilleurStudio.NOM_SOCLE);
                Assert.That(socle, Is.Not.Null, "aucun socle fabriqué : sa couleur ne serait pas lue");
                var rendu = socle.GetComponent<MeshRenderer>();
                var bloc = new MaterialPropertyBlock();
                rendu.GetPropertyBlock(bloc);
                lues.Add((ou + " fabriqué, teinte", bloc.GetColor("_BaseColor")));
                foreach (var matiere in rendu.sharedMaterials)
                    if (matiere != null) lues.AddRange(CouleursDeLaMatiere(ou + " fabriqué, matière " + matiere.name, matiere));
            }
            finally
            {
                Object.DestroyImmediate(modele);
                Object.DestroyImmediate(forme);
            }
            return lues;
        }

        // Les matières des modèles d'objets, d'armes et de décor que le catalogue livré du Studio range : ce que l'habilleur
        // pose sur le seuil, l'étal et autour de l'arène.
        static IEnumerable<(string ou, Color couleur)> CouleursDesModelesDuCatalogue()
        {
            var catalogue = AssetDatabase.LoadAssetAtPath<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.CHEMIN_ASSET);
            Assert.That(catalogue, Is.Not.Null, "le catalogue du Studio n'est pas à " + CatalogueDesAssetsStudio.CHEMIN_ASSET);
            foreach (var entree in catalogue.objets ?? new List<EntreeObjetStudio>())
            {
                if (entree.modele == null) continue;
                foreach (var rendu in entree.modele.GetComponentsInChildren<Renderer>(true))
                    foreach (var matiere in rendu.sharedMaterials)
                        if (matiere != null)
                            foreach (var c in CouleursDeLaMatiere("modèle du Studio " + entree.cle + " : " + rendu.name + " matière " + matiere.name, matiere))
                                yield return c;
            }
        }

        // Les panneaux posés dans la scène : on lit les couleurs que leur donnent les réglages du héros qu'ils suivent.
        static IEnumerable<(string ou, Color couleur)> CouleursDesPanneauxDeLaScene(Scene scene)
        {
            foreach (var panneau in Dans<PanneauDesCommandes>(scene))
            {
                if (panneau.heros == null || panneau.heros.reglages == null) continue;
                yield return ("scène " + scene.name + " : " + panneau.name + " couleur du fond", panneau.heros.reglages.couleurDuFondDuPanneau);
                yield return ("scène " + scene.name + " : " + panneau.name + " couleur du texte", panneau.heros.reglages.couleurDuTexteDuPanneau);
            }
        }

        // Le compteur posé dans la scène, s'il y en a un : on lit la couleur qu'il donnerait à son nombre, celle des
        // réglages des couches de son combo.
        static IEnumerable<(string ou, Color couleur)> CouleursDesCompteursDeLaScene(Scene scene)
        {
            foreach (var compteur in Dans<CompteurDuCombo>(scene))
            {
                if (compteur.combo == null || compteur.combo.reglages == null) continue;
                yield return ("scène " + scene.name + " : " + compteur.name + " couleur du nombre", compteur.combo.reglages.couleurDuCompteur);
                yield return ("scène " + scene.name + " : " + compteur.name + " couleur du mot combo", compteur.combo.reglages.couleurDuMotCombo);
            }
        }

        // La jauge posée dans la scène, s'il y en a une : la fabriquer écrirait dans la scène, on lit donc les couleurs
        // qu'elle donnerait à ses marques, celles du réglage du héros qu'elle suit.
        static IEnumerable<(string ou, Color couleur)> CouleursDesJaugesDeLaScene(Scene scene)
        {
            foreach (var jauge in Dans<JaugeDeVie>(scene))
            {
                if (jauge.heros == null || jauge.heros.reglages == null) continue;
                yield return ("scène " + scene.name + " : " + jauge.name + " couleur d'un point de vie", jauge.heros.reglages.couleurDUnPointDeVie);
                yield return ("scène " + scene.name + " : " + jauge.name + " couleur d'un point perdu", jauge.heros.reglages.couleurDUnPointPerdu);
                yield return ("scène " + scene.name + " : " + jauge.name + " couleur du mot Vie", jauge.heros.reglages.couleurDuMotVie);
            }
        }

        // Toutes les couleurs que l'écran peut montrer, hors celles de la matière du danger.
        static List<(string ou, Color couleur)> CouleursDeLEcran()
        {
            var danger = LeDanger();
            var lues = new List<(string ou, Color couleur)>();

            foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { DOSSIER_DU_JEU }))
            {
                string chemin = AssetDatabase.GUIDToAssetPath(guid);
                if (chemin == CHEMIN_DU_DANGER) continue;
                var matiere = AssetDatabase.LoadAssetAtPath<Material>(chemin);
                if (matiere != null) lues.AddRange(CouleursDeLaMatiere(chemin, matiere));
            }

            foreach (var chemin in CHEMINS_DES_REGLAGES) lues.AddRange(CouleursDuReglage(chemin));

            DansLaScene(scene =>
            {
                lues.AddRange(CouleursDeLaScene(scene, danger));
                lues.AddRange(CouleursDeLAmbiance(scene));
                lues.AddRange(CouleursDesJaugesDeLaScene(scene));
                lues.AddRange(CouleursDesCompteursDeLaScene(scene));
                lues.AddRange(CouleursDesPanneauxDeLaScene(scene));
            });

            lues.AddRange(CouleursDeLaJauge());
            lues.AddRange(CouleursDuCompteur());
            lues.AddRange(CouleursDuPanneau());
            lues.AddRange(CouleursDesReperes());
            lues.AddRange(CouleursDesMotsDesPortes());
            lues.AddRange(CouleursDeLEcranDeFin());
            lues.AddRange(CouleursDuMannequin());
            lues.AddRange(CouleursDuSocle());
            lues.AddRange(CouleursDesModelesDuCatalogue());
            return lues;
        }

        // Ce que le butin du Studio pose ne prend jamais la couleur du danger : le socle fabriqué pour chaque rareté, et les
        // matières des modèles d'objets, d'armes et de décor du catalogue livré. Un socle teint de la couleur du danger serait
        // vu.
        [Test]
        public void LeSocleEtLesModelesDuStudioNeSontPasDeLaFamilleDuDanger()
        {
            var butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            var socles = CouleursDuSocle().ToList();
            Assert.That(socles.Count(c => c.ou.EndsWith("teinte")), Is.EqualTo(butin.couleursDesRaretes.Length), "un socle par rareté n'est pas lu : le contrôle ne prouve rien");
            var modeles = CouleursDesModelesDuCatalogue().ToList();
            Assert.That(modeles, Is.Not.Empty, "aucune matière lue sur les modèles d'objets du catalogue livré : le contrôle ne prouve rien");
            var fautes = Fautes(socles.Concat(modeles), CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "le butin du Studio se lit comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = CouleursDUnSocle("socle du danger", UneCouleurDeLaFamille()).Where(c => c.ou.EndsWith("teinte")).ToList();
            Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(1), "un socle de la couleur du danger n'est pas vu");
        }

        // Les fautes d'un parcours des salles du décor : une faute par salle attendue qui n'a pas été posée, avec son nom et le
        // compte des salles posées ; une seule faute si aucune n'a été posée, car un parcours vide ne prouve rien.
        public static List<string> FautesDuParcoursDesSalles(IEnumerable<string> lues, IEnumerable<string> attendues)
        {
            var posees = new HashSet<string>(lues ?? Enumerable.Empty<string>());
            var voulues = (attendues ?? Enumerable.Empty<string>()).Distinct().ToList();
            if (posees.Count == 0) return new List<string> { "aucune salle posée : le parcours ne prouve rien" };
            return voulues
                .Where(salle => !posees.Contains(salle))
                .Select(salle => "la salle « " + salle + " » n'a pas été posée : " + posees.Count + " salles posées sur " + voulues.Count + " attendues")
                .ToList();
        }

        // Les couleurs de la neige posée dans la scène : la matière du rendu de ses flocons et leur couleur de départ. La neige
        // est appliquée, comme au lancement, pour que ses flocons existent hors du jeu.
        static IEnumerable<(string ou, Color couleur)> CouleursDeLaNeige(Scene scene)
        {
            var neige = Dans<NeigeQuiTombe>(scene).Single();
            Assert.That(neige.Appliquer(), Is.True, "la neige de la scène ne s'applique pas : ses couleurs ne seraient pas lues");
            Assert.That(neige.Systeme, Is.Not.Null, "la neige n'a pas de flocons : ses couleurs ne seraient pas lues");
            string nom = "scène " + scene.name + " : " + neige.name + " flocons";
            var matiere = neige.Systeme.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            Assert.That(matiere, Is.Not.Null, "les flocons n'ont pas de matière : leur couleur ne serait pas lue");
            var lues = CouleursDeLaMatiere(nom + " matière " + matiere.name, matiere).ToList();
            lues.Add((nom + " couleur de départ", neige.Systeme.main.startColor.color));
            return lues;
        }

        // Les formes simples et les feux du décor des salles ne prennent jamais la couleur du danger : la base et l'émission de
        // la matière de chaque clé, la matière de chaque feu et la couleur de sa lumière tels que le poseur de la première
        // scène les pose dans chaque salle, et la couleur que la lueur de chaque ambiance donne aux feux, au repos et au
        // plafond du battement. La neige posée de la même scène est lue aussi : la matière du rendu de ses flocons et leur
        // couleur de départ. Le parcours compte les salles posées et échoue s'il en a lu moins qu'il n'y a de salles
        // attendues (les fichiers de la run, le départ, la halte et le boss), la salle manquante nommée. Une forme simple
        // forgée verte est vue.
        [Test]
        public void LesFormesEtLesFeuxDuDecorNeSontPasDeLaFamilleDuDanger()
        {
            var decor = DecorDesSallesTests.DecorLivre();
            var lues = new List<(string ou, Color couleur)>();
            foreach (var gabarit in decor.gabarits)
            {
                Assert.That(gabarit.matiere, Is.Not.Null, "la clé « " + gabarit.cle + " » n'a pas de matière : le contrôle ne la lit pas");
                lues.AddRange(CouleursDeLaMatiere("forme simple de « " + gabarit.cle + " »", gabarit.matiere));
            }
            Assert.That(lues.Count, Is.GreaterThanOrEqualTo(decor.gabarits.Length), "les matières des formes simples ne sont pas lues : le contrôle ne prouve rien");

            string chemin = PremiereScene();
            if (SceneManager.GetSceneByPath(chemin).isLoaded) Assert.Inconclusive("la scène " + chemin + " est ouverte dans l'éditeur : le test y poserait le décor");
            int feux = 0, deLaNeige = 0;
            var posees = new List<string>();
            DansLaScene(scene =>
            {
                var poseur = Dans<PoseurDuDecor>(scene).Single();
                foreach (var salle in poseur.decor.salles)
                {
                    Assert.That(poseur.Poser(salle.salle), Is.True, "le décor de « " + salle.salle + " » ne se pose pas");
                    posees.Add(salle.salle);
                    foreach (var rendu in poseur.RendusDesFeux)
                        foreach (var matiere in rendu.sharedMaterials)
                            if (matiere != null) lues.AddRange(CouleursDeLaMatiere(salle.salle + " : " + rendu.name + " matière " + matiere.name, matiere));
                    foreach (var lumiere in poseur.LumieresDesFeux)
                    {
                        lues.Add((salle.salle + " : " + lumiere.name + " Light.color", lumiere.color));
                        feux++;
                    }
                }
                var neige = CouleursDeLaNeige(scene).ToList();
                deLaNeige = neige.Count;
                lues.AddRange(neige);
            });
            Assert.That(feux, Is.GreaterThan(0), "aucun feu posé : le contrôle ne prouve rien");
            Assert.That(deLaNeige, Is.GreaterThan(0), "aucune couleur lue sur la neige posée : le contrôle ne prouve rien");
            var attendues = DecorDesSallesTests.FichiersDesSalles().Concat(DecorDesSalles.SALLES_HORS_DE_LA_RUN).ToList();
            var fautesDuParcours = FautesDuParcoursDesSalles(posees, attendues);
            Assert.That(fautesDuParcours, Is.Empty, "le parcours des salles du décor est incomplet :\n" + string.Join("\n", fautesDuParcours));

            var r = ReglagesDeLAmbianceTests.ReglagesLivres();
            float sommet = 1 + r.amplitudeMaximale;
            foreach (var (lieu, ambiance) in new[] { ("salle", r.salle), ("halte", r.halte), ("boss", r.boss) })
            {
                var lueur = ambiance.lueurDuDecor;
                lues.Add(("lumière d'un feu, " + lieu + ", au repos", lueur));
                lues.Add(("lumière d'un feu, " + lieu + ", au sommet", new Color(lueur.r * sommet, lueur.g * sommet, lueur.b * sommet, lueur.a)));
            }
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "le décor des salles se lit comme le danger :\n" + string.Join("\n", fautes));

            var verte = Object.Instantiate(decor.GabaritDe(FormesDuDecor.CLE_TERTRE).matiere);
            try
            {
                // Une matière Lit suit sa couleur de base dans `_Color` : la forme verte est vue par l'une et par l'autre.
                verte.SetColor("_BaseColor", UneCouleurDeLaFamille());
                var vues = Fautes(CouleursDeLaMatiere("tertre vert", verte), CouleurDuDanger());
                Assert.That(vues, Has.Some.StartWith("tertre vert _BaseColor"), "une forme simple verte n'est pas vue :\n" + string.Join("\n", vues));
                Assert.That(vues, Has.All.StartWith("tertre vert"), "une autre couleur que celle de la forme verte est vue");
            }
            finally
            {
                Object.DestroyImmediate(verte);
            }
        }

        // Les couleurs qu'un sol peut montrer : celles de sa matière, et chaque couleur de sa texture (`_BaseMap`, lue dans son
        // fichier) fois sa couleur de base.
        static IEnumerable<(string ou, Color couleur)> CouleursDuSol(string ou, Material sol)
        {
            foreach (var couleur in CouleursDeLaMatiere(ou, sol)) yield return couleur;
            var texture = sol.HasProperty("_BaseMap") ? sol.GetTexture("_BaseMap") as Texture2D : null;
            if (texture == null) yield break;
            var teinte = sol.GetColor("_BaseColor");
            string chemin = AssetDatabase.GetAssetPath(texture);
            Assert.That(chemin, Is.Not.Empty, "la texture de « " + sol.name + " » n'a pas de fichier : ses couleurs ne se lisent pas");
            var lue = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
            try
            {
                Assert.That(lue.LoadImage(System.IO.File.ReadAllBytes(chemin)), Is.True, "la texture " + chemin + " ne se lit pas");
                foreach (var texel in new HashSet<Color32>(lue.GetPixels32()))
                {
                    Color c = texel;
                    yield return (ou + " texel " + Texte(c), new Color(c.r * teinte.r, c.g * teinte.g, c.b * teinte.b, 1));
                }
            }
            finally
            {
                Object.DestroyImmediate(lue);
            }
        }

        // Le sol de chaque enclos (sa matière, et chaque couleur de sa texture fois sa couleur de base) et la matière du muret
        // ne sont pas de la famille du danger. Rouge d'abord : la matière du sol de l'enclos forgée verte, sa texture gardée,
        // est vue par sa couleur de base et par ses texels.
        [Test]
        public void LeSolDeLEnclosEtLeMuretNeSontPasDeLaFamilleDuDanger()
        {
            var decor = DecorDesSallesTests.DecorLivre();
            Assert.That(decor.enclos, Is.Not.Empty, "aucun enclos livré : le contrôle ne prouve rien");
            var lues = new List<(string ou, Color couleur)>();
            foreach (var enclos in decor.enclos)
            {
                Assert.That(enclos.matiereDuSol, Is.Not.Null, "l'enclos de « " + enclos.salle + " » n'a pas de matière du sol");
                var couleurs = CouleursDuSol("sol de l'enclos de « " + enclos.salle + " »", enclos.matiereDuSol).ToList();
                Assert.That(couleurs.Any(c => c.ou.Contains(" texel ")), Is.True, "la texture du sol de l'enclos de « " + enclos.salle + " » n'est pas lue : le contrôle ne la juge pas");
                lues.AddRange(couleurs);
            }
            var muret = decor.GabaritDe(FormesDuDecor.CLE_MURET);
            Assert.That(muret, Is.Not.Null, "le décor n'a pas de gabarit pour " + FormesDuDecor.CLE_MURET);
            lues.AddRange(CouleursDeLaMatiere("muret", muret.matiere));
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "le sol de l'enclos ou le muret se lit comme le danger :\n" + string.Join("\n", fautes));

            var verte = Object.Instantiate(decor.enclos[0].matiereDuSol);
            try
            {
                verte.SetColor("_BaseColor", UneCouleurDeLaFamille());
                var vues = Fautes(CouleursDuSol("sol vert", verte), CouleurDuDanger());
                Assert.That(vues, Has.Some.StartWith("sol vert _BaseColor"), "un sol d'enclos vert n'est pas vu par sa couleur de base :\n" + string.Join("\n", vues));
                Assert.That(vues, Has.Some.StartWith("sol vert texel"), "un sol d'enclos vert n'est pas vu par ses texels :\n" + string.Join("\n", vues));
            }
            finally
            {
                Object.DestroyImmediate(verte);
            }
        }

        // Le parcours des salles sait échouer : une salle attendue qui n'a pas été posée est nommée, un parcours vide échoue, et
        // le parcours complet ne donne rien.
        [Test]
        public void UnParcoursDesSallesIncompletOuVideEchoue()
        {
            var attendues = DecorDesSallesTests.FichiersDesSalles().Concat(DecorDesSalles.SALLES_HORS_DE_LA_RUN).ToList();
            Assert.That(attendues, Is.Not.Empty, "aucune salle attendue : le contrôle ne prouve rien");
            Assert.That(attendues, Is.Unique, "deux salles attendues portent le même nom : le compte ne prouve rien");

            Assert.That(FautesDuParcoursDesSalles(attendues, attendues), Is.Empty, "le parcours complet donne des fautes");
            foreach (var manquante in attendues)
            {
                var fautes = FautesDuParcoursDesSalles(attendues.Where(s => s != manquante), attendues);
                Assert.That(fautes, Has.Count.EqualTo(1), "le parcours privé de « " + manquante + " » ne donne pas exactement une faute :\n" + string.Join("\n", fautes));
                Assert.That(fautes[0], Does.Contain("« " + manquante + " »"), "la faute ne nomme pas la salle manquante : " + fautes[0]);
            }
            var vide = FautesDuParcoursDesSalles(new List<string>(), attendues);
            Assert.That(vide, Has.Count.EqualTo(1), "un parcours vide doit donner une seule faute");
            Assert.That(vide[0], Does.Contain("aucune salle posée"), "la faute ne dit pas que rien n'a été posé : " + vide[0]);
        }

        // La veilleuse et son feu de la halte ne prennent jamais la couleur du danger : chaque matière de chaque rendu du corps
        // livré de la veilleuse, et, pour le feu tel que le marchand de la première scène le fabrique, chaque matière de ses
        // rendus et la couleur de sa lumière. Une matière de la veilleuse teinte de la famille du danger est vue.
        [Test]
        public void LaVeilleuseEtSonFeuNeSontPasDeLaFamilleDuDanger()
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDeLaVeilleuse>(CorpsDeLaVeilleuseAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, "le corps de la veilleuse n'est pas à " + CorpsDeLaVeilleuseAuBuild.CHEMIN);
            Assert.That(corps.corps, Is.Not.Null, "le corps de la veilleuse n'a pas de modèle : le contrôle ne prouve rien");
            var lues = new List<(string ou, Color couleur)>();
            Material uneMatiere = null;
            foreach (var rendu in corps.corps.GetComponentsInChildren<Renderer>(true))
                foreach (var matiere in rendu.sharedMaterials)
                {
                    if (matiere == null) continue;
                    uneMatiere = matiere;
                    lues.AddRange(CouleursDeLaMatiere("veilleuse : " + rendu.name + " matière " + matiere.name, matiere));
                }
            Assert.That(uneMatiere, Is.Not.Null, "aucune matière lue sur la veilleuse : le contrôle ne prouve rien");
            Assert.That(lues.Select(c => c.ou.Substring(0, c.ou.IndexOf(" _", StringComparison.Ordinal))).Distinct().Count(), Is.GreaterThanOrEqualTo(2),
                "moins de deux matières lues sur la veilleuse (« Peau » et « Robe ») : le contrôle ne prouve rien");

            string chemin = PremiereScene();
            if (SceneManager.GetSceneByPath(chemin).isLoaded) Assert.Inconclusive("la scène " + chemin + " est ouverte dans l'éditeur : le test y lirait le marchand de la scène");
            int deLaVeilleuse = lues.Count;
            DansLaScene(scene =>
            {
                var marchand = Dans<MarchandDeLaHalte>(scene).Single();
                var feu = new GameObject(MarchandDeLaHalte.NOM_DU_FEU);
                try
                {
                    Assert.That(PoseurDuDecor.Habiller(feu.transform, FormesDuDecor.CLE_FEU, 1, marchand.decor, marchand.catalogue, out var lumiere), Is.True,
                        "le feu de la veilleuse ne se fabrique pas : le décor ou le gabarit du feu manque");
                    var rendus = feu.GetComponentsInChildren<Renderer>(true);
                    Assert.That(rendus, Is.Not.Empty, "le feu n'a aucun rendu : le contrôle ne prouve rien");
                    foreach (var rendu in rendus)
                        foreach (var matiere in rendu.sharedMaterials)
                            if (matiere != null) lues.AddRange(CouleursDeLaMatiere("feu de la veilleuse : " + rendu.name + " matière " + matiere.name, matiere));
                    Assert.That(lumiere, Is.Not.Null, "le feu n'a pas de lumière : le contrôle ne la lit pas");
                    lues.Add(("feu de la veilleuse : " + lumiere.name + " Light.color", lumiere.color));
                }
                finally
                {
                    Object.DestroyImmediate(feu);
                }
            });
            Assert.That(lues.Count, Is.GreaterThan(deLaVeilleuse), "aucune couleur lue sur le feu de la veilleuse : le contrôle ne prouve rien");
            TestContext.WriteLine(lues.Count + " couleurs lues :\n" + string.Join("\n", lues.Select(c => c.ou + " = " + Texte(c.couleur))));

            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "la veilleuse ou son feu se lit comme le danger :\n" + string.Join("\n", fautes));

            var teinte = Object.Instantiate(uneMatiere);
            try
            {
                teinte.SetColor("_BaseColor", UneCouleurDeLaFamille());
                var vues = Fautes(CouleursDeLaMatiere("veilleuse verte", teinte), CouleurDuDanger());
                Assert.That(vues, Has.Some.StartWith("veilleuse verte _BaseColor"), "une matière de la veilleuse teinte du danger n'est pas vue :\n" + string.Join("\n", vues));
                Assert.That(vues, Has.All.StartWith("veilleuse verte"), "une autre couleur que celle de la matière teinte est vue");
            }
            finally
            {
                Object.DestroyImmediate(teinte);
            }
        }

        [Test]
        public void AucuneCouleurDeLEcranNestDeLaFamilleDuDanger()
        {
            var lues = CouleursDeLEcran();
            TestContext.WriteLine(lues.Count + " couleurs lues :\n" + string.Join("\n", lues.Select(c => c.ou + " = " + Texte(c.couleur))));
            Assert.That(lues.Count, Is.GreaterThanOrEqualTo(COULEURS_MIN),
                "le parcours n'a lu que " + lues.Count + " couleurs : il ne prouve rien");
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "des couleurs de l'écran se lisent comme le danger :\n" + string.Join("\n", fautes));
        }

        // Les teintes des chiffres des dégâts (le blanc chaud, l'or, le rouge clair d'un coup reçu, le contour), des
        // pictogrammes, des boutons, du bouton allumé, des signes et de l'allumage d'une icône sont lues par le parcours de
        // l'écran, et aucune ne se lit comme le danger ; le panneau fabriqué montre l'allumage. Un allumage ou un chiffre
        // forgé dans la famille du danger est vu.
        [Test]
        public void LesTeintesDesChiffresEtDesIconesSontLuesEtNeSontPasDeLaFamilleDuDanger()
        {
            var heros = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(heros, Is.Not.Null, "les réglages du héros ne sont pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            var attendues = new (string champ, Color couleur)[]
            {
                ("couleurDuChiffre", heros.couleurDuChiffre),
                ("couleurDuChiffreDore", heros.couleurDuChiffreDore),
                ("couleurDuChiffreRecu", heros.couleurDuChiffreRecu),
                ("couleurDuContourDuChiffre", heros.couleurDuContourDuChiffre),
                ("couleurDesPictogrammes", heros.couleurDesPictogrammes),
                ("couleurDeLAllumage", heros.couleurDeLAllumage),
                ("couleurDesBoutons", heros.couleurDesBoutons),
                ("couleurDuBoutonAllume", heros.couleurDuBoutonAllume),
                ("couleurDesSignes", heros.couleurDesSignes),
            };
            var danger = CouleurDuDanger();
            var lues = CouleursDeLEcran();
            foreach (var (champ, couleur) in attendues)
            {
                Assert.That(lues.Any(l => l.ou.EndsWith(champ, StringComparison.Ordinal) && l.couleur == couleur), Is.True, champ + " n'est pas lue par le parcours de l'écran");
                Assert.That(DansLaFamilleDuDanger(couleur, danger), Is.False, champ + " " + Texte(couleur) + " se lit comme le danger");
            }
            var duPanneau = CouleursDuPanneau().ToList();
            Assert.That(duPanneau.Any(l => l.ou.EndsWith(", allumé", StringComparison.Ordinal) && l.couleur == heros.couleurDeLAllumage), Is.True, "l'allumage du panneau fabriqué n'est pas lu");
            Assert.That(Fautes(duPanneau, danger), Is.Empty, "une couleur du panneau fabriqué se lit comme le danger");

            var forgees = new List<(string ou, Color couleur)>
            {
                ("allumage forgé", UneCouleurDeLaFamille()),
                ("chiffre reçu forgé", UneCouleurDeLaFamille()),
                ("chiffre livré", heros.couleurDuChiffre),
            };
            Assert.That(Fautes(forgees, danger), Has.Count.EqualTo(2), "un allumage ou un chiffre de la famille du danger n'est pas vu");
        }
        // Un tableau de couleurs d'un réglage est lu élément par élément : les couleurs des raretes entrent dans le parcours,
        // et une rareté de la couleur du danger serait vue.
        [Test]
        public void LesCouleursDUnTableauDeReglageSontLues()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(asset.couleursDesRaretes, Is.Not.Empty, "le réglage n'a aucune couleur de rareté : le contrôle ne prouve rien");
            var lues = CouleursDuReglage(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES).ToList();
            for (int i = 0; i < asset.couleursDesRaretes.Length; i++)
            {
                string ou = ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES + " couleursDesRaretes[" + i + "]";
                int rang = i;
                Assert.That(lues.Any(l => l.ou == ou && l.couleur == asset.couleursDesRaretes[rang]), Is.True, "la couleur de la rareté " + i + " n'est pas lue");
            }
            Assert.That(CouleursDeLEcran().Any(c => c.ou.Contains("couleursDesRaretes[0]")), Is.True, "le parcours de l'écran ne lit pas les raretés");

            var duDanger = new List<(string ou, Color couleur)> { ("rareté", Color.white), ("rareté du danger", UneCouleurDeLaFamille()) };
            var fautes = Fautes(duDanger, CouleurDuDanger());
            Assert.That(fautes, Has.Count.EqualTo(1), "une couleur de rareté du danger n'est pas vue");
        }

        // La traînée de lame et les éclats du héros (l'or et la braise), les éclats du pillard qui éclate (froids) et la matière
        // des traces sont lus par le parcours de l'écran, se voient, et aucun ne se lit comme le danger ; une traînée de la
        // couleur du danger serait vue. La matière des traces passe avant celle du danger.
        [Test]
        public void LesCouleursDesTracesEtDeLEclatementSontLuesEtNeSontPasDeLaFamilleDuDanger()
        {
            var heros = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            var pillard = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(heros, Is.Not.Null, "les réglages du héros ne sont pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(pillard, Is.Not.Null, "les réglages du pillard ne sont pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(heros.matiereDesTraces, Is.Not.Null, "les réglages du héros n'ont pas de matière des traces");
            string matiere = AssetDatabase.GetAssetPath(heros.matiereDesTraces);
            var attendues = new[]
            {
                (ou: HerosTests.CHEMIN_DU_REGLAGE + " couleurDeLaLame", couleur: heros.couleurDeLaLame),
                (ou: HerosTests.CHEMIN_DU_REGLAGE + " couleurDesEclats", couleur: heros.couleurDesEclats),
                (ou: EnnemiTests.CHEMIN_DU_REGLAGE + " couleurDesEclatsDeLEclatement", couleur: pillard.couleurDesEclatsDeLEclatement),
                (ou: matiere + " _BaseColor", couleur: heros.matiereDesTraces.GetColor("_BaseColor")),
            };
            Assert.That(attendues.Select(a => a.couleur.a), Is.All.GreaterThan(0f), "une couleur des traces est transparente : elle ne se voit pas, le contrôle ne prouve rien");

            var ecran = CouleursDeLEcran();
            var lues = new List<(string ou, Color couleur)>();
            foreach (var (ou, couleur) in attendues)
            {
                var vue = ecran.Where(c => c.ou == ou).ToList();
                Assert.That(vue, Has.Count.EqualTo(1), "le parcours de l'écran ne lit pas " + ou + " : le contrôle ne prouve rien");
                Assert.That(vue[0].couleur, Is.EqualTo(couleur), "le parcours de l'écran lit une autre couleur pour " + ou);
                lues.AddRange(vue);
            }
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "une couleur des traces se lit comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = new List<(string ou, Color couleur)> { (attendues[0].ou, UneCouleurDeLaFamille()), (attendues[1].ou, attendues[1].couleur) };
            Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(1), "une traînée de lame de la couleur du danger n'est pas vue");

            var danger = AssetDatabase.LoadAssetAtPath<Material>(CHEMIN_DU_DANGER);
            Assert.That(danger, Is.Not.Null, "la matière du danger n'est pas à " + CHEMIN_DU_DANGER);
            Assert.That(heros.matiereDesTraces.renderQueue, Is.LessThan(danger.renderQueue), "la matière des traces ne passe pas avant celle du danger");
        }

        // Le cadre de l'objet choisi sur l'écran de mort et l'écran de fin, et la marque « nouveau » de la carte, sont lus dans
        // les réglages du butin, entrent dans le parcours de l'écran, et aucun ne se lit comme le danger ; un cadre de la couleur
        // du danger serait vu.
        [Test]
        public void LesCouleursDuCadreDuChoixEtDeLaMarqueNouveauSontLuesEtNeSontPasDeLaFamilleDuDanger()
        {
            string chemin = ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES;
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(chemin);
            Assert.That(asset, Is.Not.Null, "les réglages du butin ne sont pas à " + chemin);
            var attendues = new[]
            {
                (ou: chemin + " couleurDuCadreDuChoix", couleur: asset.couleurDuCadreDuChoix),
                (ou: chemin + " couleurDeLaMarqueNouveau", couleur: asset.couleurDeLaMarqueNouveau),
            };
            Assert.That(attendues.Select(a => a.couleur.a), Is.All.GreaterThan(0f), "une couleur du butin est transparente : elle ne se voit pas, le contrôle ne prouve rien");

            var ecran = CouleursDeLEcran();
            var lues = new List<(string ou, Color couleur)>();
            foreach (var (ou, couleur) in attendues)
            {
                var vue = ecran.Where(c => c.ou == ou).ToList();
                Assert.That(vue, Has.Count.EqualTo(1), "le parcours de l'écran ne lit pas " + ou + " : le contrôle ne prouve rien");
                Assert.That(vue[0].couleur, Is.EqualTo(couleur), "le parcours de l'écran lit une autre couleur pour " + ou);
                lues.AddRange(vue);
            }
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "le cadre du choix ou la marque « nouveau » se lit comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = new List<(string ou, Color couleur)> { (attendues[0].ou, UneCouleurDeLaFamille()), (attendues[1].ou, attendues[1].couleur) };
            Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(1), "un cadre du choix de la couleur du danger n'est pas vu");

            // Une marque « nouveau » vert d'eau est dans la famille du vert spectral : elle serait vue.
            var ancienneMarque = new List<(string ou, Color couleur)> { (attendues[1].ou, new Color(0.45f, 0.95f, 0.85f, 1)) };
            Assert.That(Fautes(ancienneMarque, CouleurDuDanger()), Has.Count.EqualTo(1), "la marque « nouveau » vert d'eau n'est pas vue");
        }

        // La case d'un objet inconnu sur la page du répertoire de la pause est lue dans les réglages du butin, entre dans le
        // parcours de l'écran, est froide et sombre (ni celle du panneau, ni celle d'une case vide), et ne se lit pas comme le
        // danger ; la même case teinte de la couleur du danger serait vue.
        [Test]
        public void LaCouleurDUnObjetInconnuEstLueEtNEstPasDeLaFamilleDuDanger()
        {
            string chemin = ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES;
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(chemin);
            Assert.That(asset, Is.Not.Null, "les réglages du butin ne sont pas à " + chemin);
            string ou = chemin + " couleurDUnObjetInconnu";
            Assert.That(asset.couleurDUnObjetInconnu.a, Is.GreaterThan(0f), "la couleur de l'inconnu est transparente : elle ne se voit pas, le contrôle ne prouve rien");
            Assert.That(asset.couleurDUnObjetInconnu.b, Is.GreaterThan(asset.couleurDUnObjetInconnu.r), "la couleur de l'inconnu n'est pas froide");

            var vue = CouleursDeLEcran().Where(c => c.ou == ou).ToList();
            Assert.That(vue, Has.Count.EqualTo(1), "le parcours de l'écran ne lit pas " + ou + " : le contrôle ne prouve rien");
            Assert.That(vue[0].couleur, Is.EqualTo(asset.couleurDUnObjetInconnu), "le parcours de l'écran lit une autre couleur pour " + ou);
            var fautes = Fautes(vue, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "la case d'un objet inconnu se lit comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = new List<(string ou, Color couleur)> { (ou, UneCouleurDeLaFamille()) };
            Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(1), "une case d'objet inconnu de la couleur du danger n'est pas vue");
        }

        // Les neuf couleurs des réglages de la run en scène (le compteur de la bourse, le texte et le fond des mots des
        // portes, le plateau de l'étal, les pierres des contraintes éteintes et allumées, le fût et la tête de la borne des
        // lieux, le voile du passage) sont lues, et aucune ne se lit comme le danger ; chacune teinte de la couleur du danger
        // serait vue.
        [Test]
        public void LesCouleursDeLaRunEnSceneNeSontPasDeLaFamilleDuDanger()
        {
            string chemin = RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN;
            var lues = CouleursDuReglage(chemin).ToList();
            Assert.That(lues.Select(l => l.ou), Is.EquivalentTo(new[]
            {
                chemin + " couleurDuCompteur", chemin + " couleurDesMots", chemin + " couleurDuFondDesMots", chemin + " couleurDuPlateau",
                chemin + " couleurDUnePierreEteinte", chemin + " couleurDUnePierreAllumee",
                chemin + " couleurDeLaBorne", chemin + " couleurDeLaTete", chemin + " couleurDuVoile",
            }), "les couleurs lues ne sont pas celles des réglages de la run : le contrôle ne prouve rien");
            Assert.That(lues.Select(l => l.couleur.a), Is.All.GreaterThan(0f), "une couleur de la run est transparente : elle ne se voit pas, le contrôle ne prouve rien");
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "des couleurs de la run en scène se lisent comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = lues.Select(l => (l.ou, couleur: UneCouleurDeLaFamille())).ToList();
            Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(lues.Count), "un compteur, des mots, une pierre, une borne ou un voile de la couleur du danger ne sont pas vus");
        }

        // Les trois couleurs de la barre du boss (la part, le fond d'une part, la part éteinte) sont lues dans les réglages du
        // boss, entrent dans le parcours de l'écran, et aucune ne se lit comme le danger ; chacune teinte de la couleur du danger
        // serait vue.
        [Test]
        public void LesCouleursDeLaBarreDuBossSontLuesEtNeSontPasDeLaFamilleDuDanger()
        {
            string chemin = PlaceDeLaBarreDuBossTests.CHEMIN_DES_REGLAGES_DU_BOSS;
            var lues = CouleursDuReglage(chemin).ToList();
            Assert.That(lues.Select(l => l.ou), Is.EquivalentTo(new[]
            {
                chemin + " couleurDeLaPart", chemin + " couleurDuFondDeLaPart", chemin + " couleurDUnePartEteinte",
            }), "les couleurs lues ne sont pas celles de la barre du boss : le contrôle ne prouve rien");
            Assert.That(lues.Select(l => l.couleur.a), Is.All.GreaterThan(0f), "une couleur de la barre est transparente : elle ne se voit pas, le contrôle ne prouve rien");
            Assert.That(CouleursDeLEcran().Select(c => c.ou), Has.Some.EqualTo(chemin + " couleurDeLaPart"), "le parcours de l'écran ne lit pas les réglages du boss");
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "des couleurs de la barre du boss se lisent comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = lues.Select(l => (l.ou, couleur: UneCouleurDeLaFamille())).ToList();
            Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(lues.Count), "une barre de la couleur du danger n'est pas vue");
        }

        // Le ton d'éclaircissement du corps de chaque type d'ennemi, rangé dans la liste `ennemis` des réglages des modèles,
        // est lu case par case et entre dans le parcours de l'écran ; aucun ne se lit comme le danger, et un ton du danger
        // serait vu.
        [Test]
        public void LesTonsDEclaircissementDesCorpsSontLusEtNeSontPasDeLaFamilleDuDanger()
        {
            string chemin = AnimationDuModeleTests.CHEMIN_DES_REGLAGES;
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDesModeles>(chemin);
            Assert.That(reglages, Is.Not.Null, "les réglages des modèles ne sont pas à " + chemin);
            var lues = CouleursDuReglage(chemin).ToList();
            var attendues = Enumerable.Range(0, reglages.ennemis.Count).Select(i => chemin + " ennemis[" + i + "] tonDEclaircissement").ToList();
            Assert.That(attendues, Is.Not.Empty, "les réglages des modèles n'ont aucun type : le contrôle ne prouve rien");
            Assert.That(lues.Select(l => l.ou), Is.EquivalentTo(attendues), "les couleurs lues ne sont pas les tons d'éclaircissement des types");
            Assert.That(CouleursDeLEcran().Select(c => c.ou), Is.SupersetOf(attendues), "le parcours de l'écran ne lit pas les tons d'éclaircissement");
            var fautes = Fautes(lues, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "un ton d'éclaircissement se lit comme le danger :\n" + string.Join("\n", fautes));

            var duDanger = lues.Select(l => (l.ou, couleur: UneCouleurDeLaFamille())).ToList();
            Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(lues.Count), "un ton de la couleur du danger n'est pas vu");
        }

        // Les couleurs des trois ambiances (lumière, éclairage ambiant, lueur du décor) et les teintes des quatre sections du
        // boss sont lues dans leurs réglages et entrent dans le parcours de l'écran. L'éclairage ambiant et la lueur du décor
        // montent avec le battement : ils sont jugés au repos et au plafond du battement. Aucune ne se lit comme le danger ;
        // une lueur verte ou une teinte vert d'eau vif serait vue.
        [Test]
        public void LesCouleursDesAmbiancesSontLuesEtNeSontPasDeLaFamilleDuDanger()
        {
            string chemin = ReglagesDeLAmbianceTests.CHEMIN_DES_REGLAGES;
            var reglages = ReglagesDeLAmbianceTests.ReglagesLivres();
            var lues = CouleursDuReglage(chemin).ToList();
            var attendues = new List<string>();
            foreach (var lieu in new[] { "salle", "halte", "boss" })
                foreach (var couleur in new[] { "couleurDeLaLumiere", "couleurAmbiante", "lueurDuDecor" })
                    attendues.Add(chemin + " " + lieu + " " + couleur);
            for (int i = 0; i < reglages.teintesDesSections.Length; i++) attendues.Add(chemin + " teintesDesSections[" + i + "]");
            Assert.That(reglages.teintesDesSections, Has.Length.EqualTo(AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(SectionsEnSceneTests.CHEMIN_DU_BOSS).sections.Length), "il manque des teintes de section : le contrôle ne prouve rien");
            Assert.That(lues.Select(l => l.ou), Is.EquivalentTo(attendues), "les couleurs lues ne sont pas celles des ambiances : le contrôle ne prouve rien");
            Assert.That(CouleursDeLEcran().Select(c => c.ou), Has.Some.EqualTo(chemin + " salle lueurDuDecor"), "le parcours de l'écran ne lit pas les ambiances");

            float sommet = 1 + reglages.amplitudeMaximale;
            var auSommet = lues.Where(l => l.ou.EndsWith("couleurAmbiante") || l.ou.EndsWith("lueurDuDecor"))
                .Select(l => (l.ou + " au sommet du battement", couleur: new Color(l.couleur.r * sommet, l.couleur.g * sommet, l.couleur.b * sommet, l.couleur.a))).ToList();
            Assert.That(auSommet, Has.Count.EqualTo(6));
            var fautes = Fautes(lues.Concat(auSommet), CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "des couleurs des ambiances se lisent comme le danger :\n" + string.Join("\n", fautes));

            var forgees = new List<(string ou, Color couleur)>
            {
                ("lueur verte", new Color(0.1f, 0.5f, 0.25f)),
                ("teinte vert d'eau vif", new Color(0.2f, 1, 0.75f)),
            };
            Assert.That(Fautes(forgees, CouleurDuDanger()), Has.Count.EqualTo(2), "une lueur verte ou une teinte vert d'eau vif n'est pas vue");
        }

        // Les couleurs lues qui ne sont pas parmi `permises` : une faute par couleur, avec son origine ; une seule faute si rien
        // n'a été lu.
        static List<string> HorsDesReglages(IEnumerable<(string ou, Color couleur)> lues, IReadOnlyCollection<Color> permises)
        {
            var liste = lues.ToList();
            if (liste.Count == 0) return new List<string> { "aucune couleur lue : le parcours ne prouve rien" };
            return liste.Where(c => !permises.Contains(c.couleur)).Select(c => c.ou + " = " + Texte(c.couleur) + " n'est pas une couleur des réglages").ToList();
        }

        // La toile des mots des portes n'a que le texte et le fond des réglages de la run ; l'écran de fin n'a que les couleurs
        // de la pause, dans les réglages du temps : aucune couleur à part, donc aucune dans la famille du danger. Une couleur
        // posée à la main sur un mot est vue.
        [Test]
        public void LaToileDesMotsEtLEcranDeFinNUtilisentQueDesCouleursDesReglages()
        {
            var run = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(run, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            try
            {
                var mots = CouleursDesMotsDesPortes().ToList();
                Assert.That(mots.Select(m => m.couleur), Has.Member(run.couleurDesMots).And.Member(run.couleurDuFondDesMots), "les mots n'ont pas leurs deux couleurs : le contrôle ne prouve rien");
                var fautesDesMots = HorsDesReglages(mots, new[] { run.couleurDesMots, run.couleurDuFondDesMots });
                Assert.That(fautesDesMots, Is.Empty, "un mot a une couleur qui n'est pas celle des réglages :\n" + string.Join("\n", fautesDesMots));
                Assert.That(Fautes(mots, CouleurDuDanger()), Is.Empty, "un mot se lit comme le danger");

                var permises = new[] { temps.couleurDuFondDeLEcran, temps.couleurDuPanneau, temps.couleurDuTexte, temps.couleurDuChoix, temps.couleurDesPhrases, temps.couleurDeLaFlecheEteinte };
                var fin = CouleursDeLEcranDeFin().ToList();
                Assert.That(fin.Count, Is.GreaterThanOrEqualTo(8), "l'écran de fin n'a pas ses graphiques : le contrôle ne prouve rien");
                var fautesDeLaFin = HorsDesReglages(fin, permises);
                Assert.That(fautesDeLaFin, Is.Empty, "l'écran de fin a une couleur qui n'est pas celle des réglages :\n" + string.Join("\n", fautesDeLaFin));
                Assert.That(Fautes(fin, CouleurDuDanger()), Is.Empty, "l'écran de fin se lit comme le danger");

                var duDanger = mots.Select(m => (m.ou, couleur: UneCouleurDeLaFamille())).ToList();
                Assert.That(HorsDesReglages(duDanger, new[] { run.couleurDesMots, run.couleurDuFondDesMots }), Has.Count.EqualTo(mots.Count), "un mot de la couleur du danger n'est pas vu comme une couleur à part");
                Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(mots.Count), "un mot de la couleur du danger n'est pas vu comme le danger");
                Assert.That(HorsDesReglages(new List<(string ou, Color couleur)>(), permises), Has.Count.EqualTo(1), "un parcours vide passe");
            }
            finally
            {
                Object.DestroyImmediate(temps);
            }
        }

        // La toile du voile du passage, fabriquée pour les réglages livrés de la run : chaque graphique a la couleur du voile des
        // réglages (rouge, vert, bleu : seul l'alpha suit le passage), aucun n'est de la famille du danger, et chacun teint de
        // la couleur du danger serait vu. Un parcours sans graphique échoue.
        [Test]
        public void LeVoileDuPassageNUtiliseQueLaCouleurDuVoileDesReglagesEtPasCelleDuDanger()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglages, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglages.couleurDuVoile.a, Is.GreaterThan(0f), "le voile des réglages est transparent : il ne se voit pas, le contrôle ne prouve rien");
            var objet = new GameObject("Voile d'essai");
            try
            {
                var voile = objet.AddComponent<VoileDuPassage>();
                voile.reglages = reglages;
                voile.Fabriquer();
                Assert.That(voile.Toile, Is.Not.Null, "le voile n'a pas de toile : sa couleur ne serait pas lue");
                var graphiques = voile.Toile.GetComponentsInChildren<Graphic>(true);
                Assert.That(graphiques, Is.Not.Empty, "la toile du voile n'a aucun graphique : sa couleur ne serait pas lue");

                // L'alpha d'une toile fabriquée ne dit rien du passage : la couleur se juge opaque, comme au plus noir.
                var lues = graphiques.Select(g => (ou: "voile du passage fabriqué, " + g.name, couleur: new Color(g.color.r, g.color.g, g.color.b, 1f))).ToList();
                var voulue = reglages.couleurDuVoile;
                foreach (var graphique in graphiques)
                {
                    Assert.That(graphique.color.r, Is.EqualTo(voulue.r), "le rouge de « " + graphique.name + " » n'est pas celui du voile des réglages");
                    Assert.That(graphique.color.g, Is.EqualTo(voulue.g), "le vert de « " + graphique.name + " » n'est pas celui du voile des réglages");
                    Assert.That(graphique.color.b, Is.EqualTo(voulue.b), "le bleu de « " + graphique.name + " » n'est pas celui du voile des réglages");
                }
                var fautes = Fautes(lues, CouleurDuDanger());
                Assert.That(fautes, Is.Empty, "le voile du passage se lit comme le danger :\n" + string.Join("\n", fautes));

                var duDanger = lues.Select(l => (l.ou, couleur: UneCouleurDeLaFamille())).ToList();
                Assert.That(Fautes(duDanger, CouleurDuDanger()), Has.Count.EqualTo(lues.Count), "un voile de la couleur du danger n'est pas vu");
            }
            finally
            {
                Object.DestroyImmediate(objet);
            }
        }

        // Une zone d'ennemi ou une zone du boss : les seules attaques que la couleur du danger annonce.
        public static bool EstUneZoneDAttaque(Component rendu) =>
            rendu.GetComponentInParent<ZoneDuDanger>(true) != null || rendu.GetComponentInParent<ZoneDuBoss>(true) != null;

        [Test]
        public void SeuleLaZoneDUneAttaquePorteLaMatiereDuDanger()
        {
            var danger = LeDanger();
            DansLaScene(scene =>
            {
                foreach (var rendu in Dans<Renderer>(scene))
                    if (rendu.sharedMaterials.Contains(danger))
                        Assert.That(EstUneZoneDAttaque(rendu), Is.True,
                            "le rendu " + rendu.name + " porte la matière du danger sans être dans la zone d'un ennemi ou du boss");
                foreach (var zone in Dans<ZoneDuDanger>(scene))
                    Assert.That(zone.matiere, Is.SameAs(danger), "la zone " + zone.name + " n'a pas la matière du danger");
            });

            foreach (var chemin in CHEMINS_DES_REGLAGES)
            {
                var reglage = AssetDatabase.LoadMainAssetAtPath(chemin);
                Assert.That(reglage, Is.Not.Null, "le réglage n'est pas à " + chemin);
                foreach (var champ in reglage.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                    if (typeof(Material).IsAssignableFrom(champ.FieldType))
                        Assert.That(champ.GetValue(reglage), Is.Not.SameAs(danger), "le champ " + champ.Name + " de " + chemin + " pointe sur la matière du danger");
            }
        }

        // La trace du coup de chaque arme (sans arme, l'estoc, la masse), dessinée pendant le coup, est d'une couleur froide,
        // hors de la famille du danger, pas plus opaque que le plafond, et plus bas que la zone du danger de chaque type
        // d'ennemi et du boss : elle ne masque jamais une attaque ennemie. L'estoc et la masse sont gelés hors du build : leurs
        // armes se prennent dans le fichier d'objets à genres gardé (`ObjetsAGenres.txt`).
        [TestCase(null)]
        [TestCase("lance-a-bobine")]
        [TestCase("masse-de-ferraille")]
        public void LaTraceDuCoupEstFroideEtPasseSousLaZoneDuDangerDeChaqueEnnemiEtDuBoss(string arme)
        {
            var reglages = HerosTests.ReglageLivre();
            var poses = new List<Object> { reglages };
            try
            {
                var heros = new GameObject("Héros d'essai");
                poses.Add(heros);
                var controle = heros.AddComponent<ControleDuHeros>();
                controle.reglages = reglages;
                controle.Placer(new Vector3(300, 1, -300));
                Physics.SyncTransforms();
                if (arme != null)
                {
                    var porteur = new GameObject("Équipement d'essai");
                    poses.Add(porteur);
                    var equipement = porteur.AddComponent<EquipementDuHeros>();
                    var fichier = new TextAsset(ArmesDuHerosTests.TexteAGenres());
                    poses.Add(fichier);
                    equipement.fichier = fichier;
                    var objet = equipement.Butin.Trouver(arme);
                    Assert.That(objet, Is.Not.Null.And.Property("Genre").Not.Null, "« " + arme + " » n'est pas une arme à genre du fichier d'objets à genres : le test ne prouve rien");
                    equipement.Echanger(objet.Emplacement, objet);
                    controle.equipement = equipement;
                }
                var plan = new GameObject("Effets d'essai");
                poses.Add(plan);
                var effets = plan.AddComponent<EffetsDuHeros>();
                effets.heros = controle;
                effets.matiere = AssetDatabase.LoadAssetAtPath<Material>(EffetsDuHerosTests.CHEMIN_DE_LA_MATIERE);
                Assert.That(effets.matiere, Is.Not.Null, "la matière des effets du héros n'est pas à " + EffetsDuHerosTests.CHEMIN_DE_LA_MATIERE);

                var a = controle.Automate.Arme;
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
                controle.Avancer(a.elan + a.coup / 2);
                effets.Actualiser();
                poses.Add(effets.MaillageDeLEventail);
                poses.Add(effets.MaillageDeLOnde);
                poses.Add(effets.MaillageDeLaTrace);
                poses.Add(effets.MaillageDeLaTrainee);
                Assert.That(effets.TraceVisible, Is.True, "la trace ne se voit pas pendant le coup : le test ne prouve rien");

                var bloc = new MaterialPropertyBlock();
                effets.RenduDeLaTrace.GetPropertyBlock(bloc);
                var couleur = bloc.GetColor("_BaseColor");
                Assert.That(DansLaFamilleDuDanger(couleur, CouleurDuDanger()), Is.False, "la trace " + Texte(couleur) + " est de la famille du danger");
                Assert.That(couleur.b, Is.GreaterThan(couleur.r), "la trace " + Texte(couleur) + " n'est pas froide");
                Assert.That(couleur.a, Is.LessThanOrEqualTo(reglages.opaciteMaximaleDesEffets + 1e-4f), "la trace est plus opaque que le plafond");
                Assert.That(effets.RenduDeLaTrace.sharedMaterial, Is.Not.SameAs(LeDanger()), "la trace porte la matière du danger");

                float hauteur = effets.RenduDeLaTrace.transform.position.y - controle.Corps.bounds.min.y;
                Assert.That(hauteur, Is.GreaterThan(0), "la trace se confond avec le sol");
                var catalogue = TroisEnnemisTests.CatalogueLivre();
                Assert.That(catalogue.types, Is.Not.Empty, "aucun type d'ennemi : le test ne prouve rien");
                foreach (var type in catalogue.types)
                    Assert.That(hauteur, Is.LessThan(type.hauteurDeLaZone), "la trace se dessine au-dessus de la zone du " + type.type);
                Assert.That(catalogue.boss, Is.Not.Null, "le catalogue n'a pas de boss : le test ne prouve rien");
                Assert.That(hauteur, Is.LessThan(catalogue.boss.hauteurDeLaZone), "la trace se dessine au-dessus de la zone du boss");
            }
            finally
            {
                foreach (var objet in poses)
                    if (objet != null) Object.DestroyImmediate(objet);
            }
        }

        [Test]
        public void LaMatiereDuDangerEstElleMemeDeLaFamille()
        {
            var danger = CouleurDuDanger();
            Assert.That(DansLaFamilleDuDanger(danger, danger), Is.True,
                "la _BaseColor de la matière du danger " + Texte(danger) + " n'est pas dans sa propre famille : les seuils ne voient rien");
        }

        [Test]
        public void UnEffetVertDuJoueurEstUneFaute()
        {
            var palette = new List<(string ou, Color couleur)>
            {
                ("anneau du temps", new Color(0.2f, 0.25f, 0.34f)),
                ("éclat du joueur", new Color(0.2f, 1, 0.5f)),
                ("sol", new Color(0.5f, 0.5f, 0.5f)),
                ("jauge", new Color(0.3f, 0.5f, 0.9f)),
                ("braise du coup", new Color(1, 0.45f, 0.1f)),
            };
            var fautes = Fautes(palette, CouleurDuDanger());
            Assert.That(fautes, Has.Count.EqualTo(1), "la palette où un effet est vert doit donner exactement une faute :\n" + string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("éclat du joueur"), "la faute ne nomme pas l'effet vert : " + fautes[0]);
        }

        // La braise et le rouge ne disent pas « danger » : une palette chaude ne donne aucune faute.
        [Test]
        public void UnePaletteDeBraiseNeDonneAucuneFaute()
        {
            var palette = new List<(string ou, Color couleur)>
            {
                ("braise", new Color(1, 0.45f, 0.1f)),
                ("rouge pur", new Color(1, 0, 0)),
                ("orange", new Color(1, 0.5f, 0)),
                ("or", new Color(1, 0.8f, 0.2f)),
                ("rouge sombre mais vif", new Color(0.6f, 0.1f, 0.05f)),
            };
            var fautes = Fautes(palette, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "la palette de braise donne des fautes :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UnePaletteFroideNeDonneAucuneFaute()
        {
            var palette = new List<(string ou, Color couleur)>
            {
                ("bleu glacier", new Color(0.55f, 0.85f, 1)),
                ("bleu nuit", new Color(0.2f, 0.25f, 0.34f)),
                ("blanc", Color.white),
                ("gris moyen", new Color(0.5f, 0.5f, 0.5f)),
                ("brun terne", new Color(0.4f, 0.3f, 0.25f)),
            };
            var fautes = Fautes(palette, CouleurDuDanger());
            Assert.That(fautes, Is.Empty, "la palette froide donne des fautes :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void UnePaletteVideDonneLaFauteAucuneCouleurLue()
        {
            var fautes = Fautes(new List<(string ou, Color couleur)>(), CouleurDuDanger());
            Assert.That(fautes, Has.Count.EqualTo(1), "une palette vide doit donner une seule faute");
            Assert.That(fautes[0], Does.Contain("aucune couleur lue"), "la faute ne dit pas que rien n'a été lu : " + fautes[0]);
        }

        [TestCase(0.35f, 1f, 0.6f, 1f, TestName = "DansLaFamille_vert_spectral")]
        [TestCase(0.1f, 0.9f, 0.3f, 1f, TestName = "DansLaFamille_vert_vif")]
        [TestCase(0.2f, 1f, 0.75f, 1f, TestName = "DansLaFamille_vert_d_eau_vif")]
        [TestCase(0.1f, 0.5f, 0.25f, 1f, TestName = "DansLaFamille_vert_sombre_mais_vif")]
        public void UneCouleurDeLaFamilleEstReconnue(float r, float g, float b, float a)
        {
            var couleur = new Color(r, g, b, a);
            Assert.That(DansLaFamilleDuDanger(couleur, CouleurDuDanger()), Is.True, "la couleur " + Texte(couleur) + " devrait se lire comme le danger");
        }

        [TestCase(1f, 1f, 1f, 1f, TestName = "HorsDeLaFamille_blanc")]
        [TestCase(0f, 0f, 0f, 1f, TestName = "HorsDeLaFamille_noir")]
        [TestCase(1f, 0.8f, 0.75f, 1f, TestName = "HorsDeLaFamille_rose_pale")]
        [TestCase(0.8f, 1f, 0.85f, 1f, TestName = "HorsDeLaFamille_vert_pale")]
        [TestCase(0.05f, 0.2f, 0.1f, 1f, TestName = "HorsDeLaFamille_vert_presque_noir")]
        [TestCase(1f, 0f, 0f, 1f, TestName = "HorsDeLaFamille_rouge_pur")]
        [TestCase(1f, 0.5f, 0f, 1f, TestName = "HorsDeLaFamille_orange")]
        [TestCase(1f, 0.45f, 0.1f, 1f, TestName = "HorsDeLaFamille_braise")]
        [TestCase(0.55f, 0.85f, 1f, 1f, TestName = "HorsDeLaFamille_bleu_glacier")]
        [TestCase(0.35f, 1f, 0.6f, 0f, TestName = "HorsDeLaFamille_alpha_nul")]
        public void UneCouleurHorsDeLaFamilleNEstPasReconnue(float r, float g, float b, float a)
        {
            var couleur = new Color(r, g, b, a);
            Assert.That(DansLaFamilleDuDanger(couleur, CouleurDuDanger()), Is.False, "la couleur " + Texte(couleur) + " ne devrait pas se lire comme le danger");
        }
    }
}
