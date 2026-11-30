using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le répit de la salle livrée : un héros qui lance la salle et reste immobile dans le cercle n'est pas touché avant
    // `tempsAvantLePremierCoup` temps du morceau après l'ouverture. La salle se joue loin de l'arène, mais à ses
    // mesures : le cercle de départ, les entrées et le mannequin, qui se dresse sur le chemin, sont posés là où la
    // première scène du build les met. Le fichier est celui que le build embarque, le catalogue et les réglages sont les
    // livrés. L'horloge audio est posée par le test, seize images par temps ; à chaque image, la salle puis chaque ennemi
    // avancent d'une image. La mesure va du temps d'ouverture au premier coup résolu ; un relevé sans coup est une
    // faute, et le même fichier avec quatre temps avant la première vague tombe sous le plancher : la preuve sait
    // échouer.
    public class PremierCoupTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-600, 0, 600);
        const int IMAGES_PAR_TEMPS = 16;
        // Le temps du morceau au milieu duquel le héros entre dans le cercle : la salle s'ouvre au temps suivant.
        const double TEMPS_DE_L_ENTREE = 8.5;
        // Les temps joués après l'ouverture : bien plus que ce qu'il faut à la première vague pour entrer et frapper.
        const int TEMPS_JOUES = 48;
        // La première vague de la salle d'avant, qui frappait trop tôt.
        const int APRES_D_AVANT = 4;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        // Ce que la première scène du build dit de la salle : la hauteur du héros, le centre du cercle, les entrées par
        // leur nom.
        sealed class MesuresDeLaScene
        {
            public float HauteurDuHeros;
            public Vector3 Depart;
            public readonly List<(string nom, Vector3 position)> Entrees = new List<(string nom, Vector3 position)>();
        }

        // Le premier coup d'une salle jouée : le temps d'ouverture, et le temps du morceau, fractions comprises, de l'image
        // où le premier coup s'est résolu (-1 sans coup).
        public readonly struct Releve
        {
            public long Ouverture { get; }
            public double PremierCoup { get; }
            public string Auteur { get; }

            public Releve(long ouverture, double premierCoup, string auteur)
            {
                Ouverture = ouverture;
                PremierCoup = premierCoup;
                Auteur = auteur;
            }

            // De l'ouverture au premier coup, en temps du morceau ; -1 sans coup.
            public double Ecart => PremierCoup < 0 || Ouverture < 0 ? -1 : PremierCoup - Ouverture;

            public override string ToString() => "ouverture au temps " + Ouverture + ", premier coup " + (PremierCoup < 0 ? "jamais" : "au temps " + PremierCoup.ToString("0.###") + " par " + Auteur);
        }

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        T Poser<T>(T objet) where T : Object
        {
            aDetruire.Add(objet);
            return objet;
        }

        // Les fautes d'un relevé jugé contre `plancher` temps : aucune quand le premier coup tombe au plus tôt au plancher.
        public static List<string> Fautes(Releve releve, int plancher)
        {
            var fautes = new List<string>();
            if (plancher <= 0) fautes.Add("le plancher n'est pas réglé : " + plancher);
            if (releve.Ecart < 0) fautes.Add("aucun coup résolu : le relevé ne prouve rien (" + releve + ")");
            else if (releve.Ecart < plancher) fautes.Add("le premier coup tombe " + releve.Ecart.ToString("0.###") + " temps après l'ouverture, sous le plancher de " + plancher + " (" + releve + ")");
            return fautes;
        }

        static ReglagesDeLaSalle ReglagesLivres() => AssetDatabase.LoadAssetAtPath<ReglagesDeLaSalle>(SalleEnSceneTests.CHEMIN_DES_REGLAGES);

        static string TexteLivre()
        {
            var fichier = AssetDatabase.LoadAssetAtPath<TextAsset>(SalleEnSceneTests.CHEMIN_DE_LA_SALLE_DU_JEU);
            Assert.That(fichier, Is.Not.Null, "la salle du jeu n'est pas à " + SalleEnSceneTests.CHEMIN_DE_LA_SALLE_DU_JEU);
            return fichier.text;
        }

        // Le texte livré, la première vague partant `apres` temps après l'ouverture : seul son délai change.
        static string AvecLaPremiereApres(string texte, int apres)
        {
            var premiere = new Regex(@"^(\s*vague\b[^:\n]*\bapres\s+)\d+", RegexOptions.Multiline);
            Assert.That(premiere.IsMatch(texte), Is.True, "la première vague de la salle du jeu n'a pas de délai « apres » à changer");
            return premiere.Replace(texte, "${1}" + apres, 1);
        }

        // Lit les mesures de la première scène du build, et y copie le mannequin, décalé de `AILLEURS` : il reste quand la
        // scène se referme. Une scène que l'éditeur tient ouverte n'est ni rouverte ni refermée.
        MesuresDeLaScene LireLaScene()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            bool dejaOuverte = SceneManager.GetSceneByPath(scenes[0]).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(scenes[0]) : EditorSceneManager.OpenScene(scenes[0], OpenSceneMode.Additive);
            var mesures = new MesuresDeLaScene();
            try
            {
                T Seul<T>() where T : Component
                {
                    var trouves = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
                    Assert.That(trouves, Has.Length.EqualTo(1), "la scène n'a pas un seul " + typeof(T).Name);
                    return trouves[0];
                }
                var salle = Seul<ControleDeLaSalle>();
                var heros = Seul<ControleDuHeros>();
                var mannequin = Seul<Mannequin>();
                Assert.That(salle.depart, Is.Not.Null, "la salle de la scène n'a pas de cercle de départ");
                mesures.HauteurDuHeros = heros.transform.position.y;
                mesures.Depart = salle.depart.position;
                foreach (var entree in salle.entrees) mesures.Entrees.Add((entree.name, entree.position));
                var copie = Poser(Object.Instantiate(mannequin.gameObject));
                SceneManager.MoveGameObjectToScene(copie, SceneManager.GetActiveScene());
                copie.transform.position = mannequin.transform.position + AILLEURS;
                Assert.That(copie.GetComponent<Collider>(), Is.Not.Null, "le mannequin copié n'a pas de corps : il n'est pas un obstacle");
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
            Assert.That(mesures.Entrees, Is.Not.Empty, "la salle de la scène n'a aucune entrée");
            return mesures;
        }

        // Joue la salle de fichier `texte` aux mesures de la scène, le héros immobile dans le cercle dès l'image où il y
        // entre, jusqu'au premier coup résolu ou `TEMPS_JOUES` temps après l'ouverture.
        Releve Jouer(string texte, ReglagesDeLaSalle reglages)
        {
            var mesures = LireLaScene();
            var reglagesDuHeros = Poser(HerosTests.ReglageLivre());
            var temps = Poser(HorlogeDuMorceauTests.ReglagesLivres());
            var couches = Poser(CouchesEnSceneTests.CouchesLivrees());

            var controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglagesDuHeros;

            var horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            var source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True, "le morceau ne part pas");
            controle.horloge = horloge;

            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = AILLEURS;
            var salle = objet.AddComponent<ControleDeLaSalle>();
            salle.reglages = reglages;
            salle.fichier = Poser(new TextAsset(texte));
            salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            salle.heros = controle;
            salle.horloge = horloge;
            var depart = new GameObject("Départ");
            depart.transform.SetParent(objet.transform, false);
            depart.transform.position = mesures.Depart + AILLEURS;
            salle.depart = depart.transform;
            salle.entrees = mesures.Entrees.Select(e =>
            {
                var entree = new GameObject(e.nom);
                entree.transform.SetParent(objet.transform, false);
                entree.transform.position = e.position + AILLEURS;
                return entree.transform;
            }).ToArray();
            salle.Sortir = () => { };

            long ouverture = -1;
            double premier = -1;
            string auteur = null;
            double maintenant = 0;
            var suivis = new HashSet<ControleDeLEnnemi>();
            salle.UneVagueEstPartie += _ =>
            {
                foreach (var ennemi in salle.Ennemis)
                {
                    if (!suivis.Add(ennemi)) continue;
                    var lui = ennemi;
                    lui.UnCoupEstResolu += issue =>
                    {
                        if (premier >= 0) return;
                        premier = maintenant;
                        auteur = lui.reglages.type + " (" + issue + ")";
                    };
                }
            };

            controle.Placer(salle.depart.position + Vector3.up * mesures.HauteurDuHeros);
            Physics.SyncTransforms();
            Assert.That(salle.HerosDansLeCercle(), Is.True, "le héros n'est pas dans le cercle : il ne lance pas la salle");
            double duree = 60.0 / temps.tempo;
            float image = (float)(duree / IMAGES_PAR_TEMPS);
            for (int i = 0; premier < 0; i++)
            {
                maintenant = TEMPS_DE_L_ENTREE + (double)i / IMAGES_PAR_TEMPS;
                if (ouverture >= 0 && maintenant > ouverture + TEMPS_JOUES) break;
                source.TempsDsp = horloge.Depart + maintenant * duree;
                salle.Actualiser();
                if (ouverture < 0) ouverture = salle.TempsDOuverture;
                Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                foreach (var ennemi in salle.Ennemis.ToList()) ennemi.Avancer(image);            }
            Assert.That(salle.VaguesParties, Is.GreaterThan(0), "aucune vague n'est entrée : le relevé ne prouve rien");
            Assert.That(Vector3.Distance(controle.transform.position, salle.depart.position + Vector3.up * mesures.HauteurDuHeros), Is.LessThan(1e-3f), "le héros a bougé : il n'est plus immobile dans le cercle");
            return new Releve(ouverture, premier, auteur);
        }

        // Rouge d'abord : la salle livrée laisse au moins le plancher de la donnée entre l'ouverture et le premier coup.
        [Test]
        public void LaSalleLivreeLaissePasserLePlancherAvantLePremierCoup()
        {
            var reglages = ReglagesLivres();
            Assert.That(reglages, Is.Not.Null, "les réglages de la salle ne sont pas à " + SalleEnSceneTests.CHEMIN_DES_REGLAGES);
            var releve = Jouer(TexteLivre(), reglages);
            TestContext.WriteLine("salle livrée : " + releve + " ; plancher " + reglages.tempsAvantLePremierCoup + " temps");
            var fautes = Fautes(releve, reglages.tempsAvantLePremierCoup);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            // Le même relevé jugé contre un plancher juste au-dessus de lui est fautif : le contrôle lit la mesure.
            Assert.That(Fautes(releve, (int)Math.Floor(releve.Ecart) + 1), Is.Not.Empty, "un plancher au-dessus de la mesure ne la voit pas trop tôt");
        }

        // La salle d'avant, sa première vague quatre temps après l'ouverture : le premier coup tombe sous le plancher.
        [Test]
        public void AvecQuatreTempsAvantLaPremiereVagueLePremierCoupTombeSousLePlancher()
        {
            var reglages = ReglagesLivres();
            var releve = Jouer(AvecLaPremiereApres(TexteLivre(), APRES_D_AVANT), reglages);
            TestContext.WriteLine("première vague après " + APRES_D_AVANT + " : " + releve);
            Assert.That(releve.Ecart, Is.GreaterThanOrEqualTo(0), "aucun coup résolu : le relevé ne prouve rien");
            Assert.That(Fautes(releve, reglages.tempsAvantLePremierCoup), Is.Not.Empty, "la salle d'avant, qui frappait " + releve.Ecart.ToString("0.###") + " temps après l'ouverture, passe le plancher : la preuve ne sait pas échouer");
        }

        [Test]
        public void UnReleveSansCoupEstUneFaute()
        {
            var fautes = Fautes(new Releve(9, -1, null), 12);
            Assert.That(fautes, Has.Count.EqualTo(1));
            Assert.That(fautes[0], Does.Contain("aucun coup"));
            Assert.That(Fautes(new Releve(-1, 20, "contact"), 12), Is.Not.Empty, "un relevé sans ouverture passe");
            Assert.That(Fautes(new Releve(9, 21, "contact"), 12), Is.Empty, "un coup au plancher pile est vu trop tôt");
            Assert.That(Fautes(new Releve(9, 20.9, "contact"), 12), Is.Not.Empty, "un coup juste sous le plancher passe");
        }
    }
}
