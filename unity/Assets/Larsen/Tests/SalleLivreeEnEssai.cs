using System;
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
    // Une salle jouée loin de l'arène, mais à ses mesures : le cercle de départ, les entrées et le mannequin (copié, il se
    // dresse sur le chemin) sont posés là où la première scène du build les met, décalés de `ailleurs`. Le héros, le
    // morceau, le catalogue et les réglages sont les livrés ; la caméra a l'objectif de celle de la scène et suit le héros
    // à l'écart où la scène l'a posée, comme `CameraDuHeros`. L'horloge audio est posée par le test : chaque image règle
    // l'horloge, actualise la salle, puis fait avancer chaque ennemi d'une image.
    public sealed class SalleLivreeEnEssai : IDisposable
    {
        public const int IMAGES_PAR_TEMPS = 16;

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

        readonly List<Object> aDetruire = new List<Object>();
        readonly SourceAudioPosee source = new SourceAudioPosee { TempsDsp = 10 };
        readonly Vector3 ecartDeLaCamera;
        // Les quatre bords de l'arène, copiés éteints : `PoserLesBords` les allume pour les essais qui marchent jusqu'à eux.
        readonly GameObject bords;

        public ControleDuHeros Heros { get; }
        public HorlogeDuMorceau Horloge { get; }
        public ControleDeLaSalle Salle { get; }
        public Camera Camera { get; }
        // Le mannequin de la scène, copié à sa place décalée.
        public Mannequin Mannequin { get; }
        // Où la scène pose le héros au départ, décalé comme le reste.
        public Vector3 DepartDuHeros { get; }
        public float HauteurDuHeros { get; }
        public double DureeDUnTemps { get; }
        // Le temps du morceau, fractions comprises, de la dernière image jouée.
        public double Maintenant { get; private set; }

        T Poser<T>(T objet) where T : Object
        {
            aDetruire.Add(objet);
            return objet;
        }

        // La salle au texte `texte`, jugée avec `reglages`, posée aux mesures de la première scène décalées de `ailleurs`.
        // Avec un `tempo` positif, le morceau des salles joue à ce tempo (sa copie des réglages du temps le prend) : une salle
        // d'un autre lieu se juge au tempo de son morceau. Sans lui, le tempo est celui des réglages livrés.
        public SalleLivreeEnEssai(string texte, ReglagesDeLaSalle reglages, Vector3 ailleurs, double tempo = 0)
        {
            Vector3 depart = default;
            Vector3 departDuHeros = default;
            Mannequin mannequinCopie = null;
            GameObject bordsCopies = null;
            var entrees = new List<(string nom, Vector3 position)>();
            Camera camera = null;
            float hauteur = 0;
            var ecart = Vector3.zero;
            // La salle d'essai tient les réglages avant que la scène s'ouvre : l'ouverture peut décharger les assets que rien
            // n'atteint dans la hiérarchie, et la variable du test qui les tient n'en est pas.
            bool avecReglages = reglages != null;
            var objet = Poser(new GameObject("Salle d'essai"));
            objet.transform.position = ailleurs;
            Salle = objet.AddComponent<ControleDeLaSalle>();
            Salle.reglages = reglages;
            DansLaScene(scene =>
            {
                T Seul<T>() where T : Component
                {
                    var trouves = scene.GetRootGameObjects().Where(o => o != objet).SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
                    Assert.That(trouves, Has.Length.EqualTo(1), "la scène n'a pas un seul " + typeof(T).Name);
                    return trouves[0];
                }
                var salle = Seul<ControleDeLaSalle>();
                var heros = Seul<ControleDuHeros>();
                var mannequin = Seul<Mannequin>();
                var vue = Seul<CameraDuHeros>().GetComponent<Camera>();
                Assert.That(salle.depart, Is.Not.Null, "la salle de la scène n'a pas de cercle de départ");
                depart = salle.depart.position;
                foreach (var entree in salle.entrees) entrees.Add((entree.name, entree.position));
                hauteur = heros.transform.position.y;
                departDuHeros = heros.transform.position + ailleurs;
                ecart = vue.transform.position - heros.transform.position;

                camera = Poser(new GameObject("Caméra d'essai")).AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = vue.fieldOfView;
                camera.nearClipPlane = vue.nearClipPlane;
                camera.farClipPlane = vue.farClipPlane;
                camera.transform.rotation = vue.transform.rotation;

                var copie = Poser(Object.Instantiate(mannequin.gameObject));
                SceneManager.MoveGameObjectToScene(copie, SceneManager.GetActiveScene());
                copie.transform.position = mannequin.transform.position + ailleurs;
                Assert.That(copie.GetComponent<Collider>(), Is.Not.Null, "le mannequin copié n'a pas de corps : il n'est pas un obstacle");
                mannequinCopie = copie.GetComponent<Mannequin>();
                var bords = Poser(Object.Instantiate(scene.GetRootGameObjects().Single(o => o.name == "Bords")));
                bords.SetActive(false);
                SceneManager.MoveGameObjectToScene(bords, SceneManager.GetActiveScene());
                bords.transform.position += ailleurs;
                bordsCopies = bords;
            });
            Assert.That(entrees, Is.Not.Empty, "la salle de la scène n'a aucune entrée");
            Assert.That(!avecReglages || Salle.reglages != null, Is.True, "les réglages de la salle ont été déchargés à l'ouverture de la scène");
            Mannequin = mannequinCopie;
            bords = bordsCopies;
            DepartDuHeros = departDuHeros;
            Camera = camera;
            HauteurDuHeros = hauteur;
            ecartDeLaCamera = ecart;

            var reglagesDuHeros = Poser(HerosTests.ReglageLivre());
            var temps = Poser(HorlogeDuMorceauTests.ReglagesLivres());
            if (tempo > 0) temps.tempo = (float)tempo;
            var couches = Poser(CouchesEnSceneTests.CouchesLivrees());
            DureeDUnTemps = 60.0 / temps.tempo;

            Heros = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            Heros.reglages = reglagesDuHeros;
            Heros.Placer(ailleurs + Vector3.up * HauteurDuHeros);

            Horloge = Poser(new GameObject("Morceau d'essai", typeof(AudioSource))).AddComponent<HorlogeDuMorceau>();
            Horloge.reglages = temps;
            Horloge.couches = couches;
            Horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            Horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            Assert.That(Horloge.Demarrer(source), Is.True, "le morceau ne part pas");
            Heros.horloge = Horloge;

            Salle.fichier = Poser(new TextAsset(texte));
            Salle.catalogue = TroisEnnemisTests.CatalogueLivre();
            Salle.heros = Heros;
            Salle.horloge = Horloge;
            Salle.matiereDuCercle = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Anneau.mat");
            Salle.matiereDesEntrees = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Repere.mat");
            var cercle = new GameObject("Départ");
            cercle.transform.SetParent(objet.transform, false);
            cercle.transform.position = depart + ailleurs;
            Salle.depart = cercle.transform;
            Salle.entrees = entrees.Select(e =>
            {
                var entree = new GameObject(e.nom);
                entree.transform.SetParent(objet.transform, false);
                entree.transform.position = e.position + ailleurs;
                return entree.transform;
            }).ToArray();
            Salle.Sortir = () => { };
            Physics.SyncTransforms();
            Suivre();
        }

        // Joue `lire` sur la première scène du build. Une scène que l'éditeur tient déjà ouverte n'est ni rouverte ni
        // refermée.
        static void DansLaScene(Action<Scene> lire)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            Assert.That(scenes, Is.Not.Empty, "aucune scène au build");
            bool dejaOuverte = SceneManager.GetSceneByPath(scenes[0]).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(scenes[0]) : EditorSceneManager.OpenScene(scenes[0], OpenSceneMode.Additive);
            try
            {
                lire(scene);
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        // La place du héros immobile dans le cercle de départ.
        public Vector3 DansLeCercle => Salle.depart.position + Vector3.up * HauteurDuHeros;

        public void PlacerLeHerosDansLeCercle()
        {
            Heros.Placer(DansLeCercle);
            Physics.SyncTransforms();
            Suivre();
        }

        // Le héros à sa place de départ dans la scène.
        public void PlacerLeHerosAuDepart()
        {
            Heros.Placer(DepartDuHeros);
            Physics.SyncTransforms();
            Suivre();
        }

        // Allume les bords de l'arène : le héros qui marche s'y arrête.
        public void PoserLesBords()
        {
            bords.SetActive(true);
            Physics.SyncTransforms();
        }

        // La caméra suit le héros, à l'écart de la scène.
        public void Suivre() => Camera.transform.position = Heros.transform.position + ecartDeLaCamera;

        // Une image au temps `t` du morceau (fractions comprises) : l'horloge, la salle, puis chaque ennemi d'une image.
        public void Image(double t)
        {
            Maintenant = t;
            source.TempsDsp = Horloge.Depart + t * DureeDUnTemps;
            Salle.Actualiser();
            float image = (float)(DureeDUnTemps / IMAGES_PAR_TEMPS);
            foreach (var ennemi in Salle.Ennemis.ToList()) ennemi.Avancer(image);
            Suivre();
        }

        // Pose l'horloge audio au temps `t` du morceau (fractions comprises), sans jouer d'image : un geste pressé ensuite est
        // jugé à cet instant.
        public void PoserLHorloge(double t)
        {
            Maintenant = t;
            source.TempsDsp = Horloge.Depart + t * DureeDUnTemps;
        }

        // Les temps qu'un ennemi de ce type passe dans la neige à son entrée, sa marque puis sa sortie ; 0 pour un type qui
        // apparaît d'un coup.
        public static int TempsDansLaNeige(ReglagesDeLEnnemi reglages) =>
            reglages.tempsDeLaMarque > 0 && reglages.tempsDeLaSortie > 0 ? reglages.tempsDeLaMarque + reglages.tempsDeLaSortie : 0;

        // Les tests qui ne font pas avancer les ennemis à chaque image les font avancer d'une image nulle avant de les
        // frapper : l'automate lit sur l'horloge posée la fin de sa sortie de la neige, sans marcher. Vrai si l'ennemi est
        // sorti, donc touchable ; faux s'il est encore dans la neige à cette horloge.
        public static bool FinirLaSortie(ControleDeLEnnemi ennemi)
        {
            if (ennemi.SortDuSol) ennemi.Avancer(0);
            return !ennemi.SortDuSol;
        }

        public void Dispose()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }
    }
}
