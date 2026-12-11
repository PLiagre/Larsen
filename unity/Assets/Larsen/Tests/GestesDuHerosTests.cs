using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les gestes du héros sans squelette, sur son habit, image par image, avec ses formes simples (la capsule de la racine et
    // sa visière) et avec le modèle du Studio sans squelette (`heros-guerrier.fbx`, chargé par son chemin) :
    //   - chacune des cinq actions, le coup reçu et la chute donnent une pose distincte du repos pendant leur état, l'habit
    //     vu bouge, et le repos revient ensuite ;
    //   - à chaque image, l'habit ne déborde pas de son corps au-delà du débord maximal, même avec un geste démesuré ;
    //   - l'arrêt sur image fige la pose ;
    //   - poser l'habit ne déplace jamais le corps : la racine, son CharacterController et son centre restent où l'image
    //     les a mis.
    public class GestesDuHerosTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-700, 1, 700);
        const float IMAGE_S = 1f / 60;
        // Plus d'images qu'aucun geste n'en demande : un héros qui ne revient pas libre échoue au lieu de tourner.
        const int IMAGES_MAX = 600;
        const float AU_REPOS_M = 1e-4f;
        const float ECARTE_M = 0.01f;
        // Ce que la pose peut déplacer le corps : rien, à l'arrondi près.
        const float IMMOBILE_M = 1e-5f;

        ControleDuHeros controle;
        GestesDuHeros gestes;
        ReglagesDesCorps corps;
        Transform habitVu;
        Vector3 positionAuRepos;
        Quaternion rotationAuRepos;
        Vector3 tailleAuRepos;
        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        // Un héros comme celui de l'arène : sa capsule sur la racine, une visière, un éclat d'impact éteint ; habillé du
        // modèle du Studio si `modele`. Ses gestes lisent `reglagesDesCorps`, sinon les réglages livrés.
        void Monter(bool modele, ReglagesDesCorps reglagesDesCorps = null)
        {
            var reglages = HerosTests.ReglageLivre();
            aDetruire.Add(reglages);
            var source = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            var objet = new GameObject("Héros des gestes", typeof(MeshFilter), typeof(MeshRenderer));
            aDetruire.Add(objet);
            objet.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            objet.GetComponent<MeshRenderer>().sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(source);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = reglages;

            var visiere = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(visiere.GetComponent<Collider>());
            visiere.name = "Visière";
            visiere.transform.SetParent(objet.transform, false);
            visiere.transform.localPosition = new Vector3(0, 0.45f, 0.4f);
            visiere.transform.localScale = new Vector3(0.6f, 0.2f, 0.3f);
            var eclat = new GameObject("Éclat", typeof(MeshFilter), typeof(MeshRenderer));
            eclat.transform.SetParent(objet.transform, false);
            controle.eclat = eclat.GetComponent<MeshRenderer>();
            controle.eclat.enabled = false;
            controle.Placer(AILLEURS);

            if (modele)
            {
                // Le modèle du Studio sans squelette, sorti du build, garde les poses d'un héros sans squelette.
                var modeleSansSquelette = AssetDatabase.LoadAssetAtPath<GameObject>(ModelesTests.HEROS_ACTUEL);
                Assert.That(modeleSansSquelette, Is.Not.Null, ModelesTests.HEROS_ACTUEL + " ne se charge pas : le test ne prouve rien");
                Assert.That(HabilleurStudio.HabillerHeros(controle, modeleSansSquelette), Is.Not.Null);
            }

            gestes = controle.Gestes;
            Assert.That(gestes, Is.Not.Null);
            Assert.That(controle.Gestes, Is.SameAs(gestes), "le héros porte deux composants de gestes");
            corps = reglagesDesCorps != null ? reglagesDesCorps : PosesDuCorpsTests.CorpsLivres();
            gestes.reglages = corps;
            Image(0);

            var silhouette = objet.transform.Find(HabitDuCorps.SILHOUETTE_DU_HEROS);
            Assert.That(silhouette, Is.Not.Null, "la capsule du héros n'est pas devenue sa silhouette");
            Assert.That(objet.GetComponent<MeshRenderer>().enabled, Is.False, "la capsule de la racine reste allumée sous l'habit");
            Assert.That(visiere.transform.parent, Is.SameAs(silhouette), "la visière ne suit pas la silhouette");
            Assert.That(eclat.transform.parent, Is.SameAs(objet.transform), "l'éclat d'impact est passé dans l'habit");
            Assert.That(silhouette.gameObject.activeSelf, Is.EqualTo(!modele), modele ? "la silhouette se voit sous le modèle du Studio" : "la silhouette est cachée sans modèle");
            habitVu = modele ? objet.transform.Find(HabilleurStudio.NOM_MODELE) : silhouette;
            Assert.That(gestes.Habit.Parties(), Is.EqualTo(new[] { habitVu }), "l'habit n'est pas celui qu'on voit");
            positionAuRepos = habitVu.localPosition;
            rotationAuRepos = habitVu.localRotation;
            tailleAuRepos = habitVu.localScale;
            AuRepos("au départ");
        }

        // Une image du jeu : le héros avance de `dt`, puis ses gestes posent l'habit. La pose ne déplace ni la racine, ni
        // son corps, et l'habit ne déborde jamais au-delà du plafond.
        void Image(float dt)
        {
            controle.Avancer(dt);
            var t = controle.transform;
            var position = t.position;
            var rotation = t.rotation;
            var centre = controle.Corps.center;
            var bornes = controle.Corps.bounds.center;
            gestes.Actualiser(dt);
            Assert.That(Vector3.Distance(t.position, position), Is.LessThan(IMMOBILE_M), "la pose déplace le corps du héros");
            Assert.That(Quaternion.Angle(t.rotation, rotation), Is.LessThan(IMMOBILE_M), "la pose tourne le corps du héros");
            Assert.That(Vector3.Distance(controle.Corps.center, centre), Is.LessThan(IMMOBILE_M), "la pose déplace le centre du corps");
            Assert.That(Vector3.Distance(controle.Corps.bounds.center, bornes), Is.LessThan(IMMOBILE_M), "la pose déplace le CharacterController");
            Assert.That(gestes.Debord, Is.LessThanOrEqualTo(corps.debordMaximal + IMMOBILE_M), "l'habit déborde de son corps au-delà du plafond");
        }

        // L'habit qu'on voit a quitté sa place de repos.
        bool HabitBouge() =>
            Vector3.Distance(habitVu.localPosition, positionAuRepos) > ECARTE_M / 10
            || Quaternion.Angle(habitVu.localRotation, rotationAuRepos) > ECARTE_M
            || Vector3.Distance(habitVu.localScale, tailleAuRepos) > ECARTE_M / 10;

        void AuRepos(string quand)
        {
            Assert.That(gestes.Ecart, Is.LessThan(AU_REPOS_M), "l'habit n'est pas au repos " + quand);
            Assert.That(Vector3.Distance(habitVu.localPosition, positionAuRepos), Is.LessThan(AU_REPOS_M), "l'habit vu n'est pas à sa place " + quand);
            Assert.That(Quaternion.Angle(habitVu.localRotation, rotationAuRepos), Is.LessThan(AU_REPOS_M * 100), "l'habit vu n'a pas sa rotation " + quand);
        }

        // Joue des images tant que `encore` est vrai ; rend le plus grand écart vu, et vrai si l'habit vu a bougé.
        (float ecart, bool bouge, float part) Jouer(System.Func<bool> encore, string quoi)
        {
            float ecart = 0;
            float part = 0;
            bool bouge = false;
            int images = 0;
            while (encore())
            {
                Assert.That(++images, Is.LessThan(IMAGES_MAX), quoi + " ne finit jamais");
                Image(IMAGE_S);
                ecart = Mathf.Max(ecart, gestes.Ecart);
                part = Mathf.Max(part, gestes.Part);
                bouge |= HabitBouge();
            }
            return (ecart, bouge, part);
        }

        [Test]
        public void ChaqueActionDonneUnePoseDistincteDuReposPuisRendLeRepos([Values(false, true)] bool modele, [Values] ActionDuHeros action)
        {
            Monter(modele);
            if (action == ActionDuHeros.Ultime)
                for (int i = 0; i < controle.Automate.ChargeQuIlFaut; i++) controle.Automate.Charger();
            Assert.That(controle.Commander(action), Is.True, action + " ne part pas");
            var (ecart, bouge, part) = Jouer(() => controle.Automate.Etat != EtatDuHeros.Libre, action.ToString());
            Assert.That(ecart, Is.GreaterThan(ECARTE_M), action + " ne quitte pas le repos");
            Assert.That(part, Is.GreaterThan(0), action + " n'a pas de part");
            Assert.That(bouge, Is.True, action + " : l'habit qu'on voit ne bouge pas");
            Image(IMAGE_S);
            AuRepos("après " + action);
        }

        [Test]
        public void LeCoupRecuFaitReculerPuisRendLeRepos([Values(false, true)] bool modele)
        {
            Monter(modele);
            controle.Recevoir(1);
            Assert.That(controle.Tombe, Is.False);
            int images = Mathf.CeilToInt(corps.coupRecu.duree / IMAGE_S) + 2;
            var (ecart, bouge, _) = Jouer(() => images-- > 0, "le coup reçu");
            Assert.That(ecart, Is.GreaterThan(ECARTE_M), "le coup reçu ne fait pas reculer le héros");
            Assert.That(bouge, Is.True, "le coup reçu : l'habit qu'on voit ne bouge pas");
            AuRepos("après le coup reçu");
        }

        [Test]
        public void LaChuteEffondreLHerosJusquALaRelance([Values(false, true)] bool modele)
        {
            Monter(modele);
            controle.Recevoir(controle.PointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            int images = Mathf.CeilToInt(corps.chute.duree / IMAGE_S) * 2;
            var (ecart, bouge, _) = Jouer(() => images-- > 0, "la chute");
            Assert.That(ecart, Is.GreaterThan(ECARTE_M), "la chute ne bouge pas l'habit");
            Assert.That(bouge, Is.True);
            Assert.That(gestes.Part, Is.EqualTo(1), "le héros tombé n'est pas effondré");
            Assert.That(PoseDuCorps.Ecart(gestes.Pose + corps.chute.pleine * -1, controle.Corps.height, controle.Corps.radius), Is.LessThan(AU_REPOS_M), "le héros tombé n'a pas la pose de sa chute");

            controle.Relever(AILLEURS, Quaternion.identity);
            Image(IMAGE_S);
            AuRepos("après la relance");
        }

        [Test]
        public void LArretSurImageFigeLaPose([Values(false, true)] bool modele)
        {
            Monter(modele);
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.True);
            Image(IMAGE_S);
            controle.Recevoir(1);
            Image(IMAGE_S);
            Image(IMAGE_S);
            controle.Arret.Declencher(IMAGE_S * 20);
            Image(IMAGE_S);
            var figee = gestes.Pose;
            Assert.That(gestes.Ecart, Is.GreaterThan(ECARTE_M), "le geste ne se voit pas : l'arrêt ne prouve rien");
            for (int i = 0; i < 10; i++)
            {
                Image(IMAGE_S);
                Assert.That(controle.Arret.EnCours, Is.True);
                Assert.That(PoseDuCorps.Ecart(gestes.Pose + figee * -1, controle.Corps.height, controle.Corps.radius), Is.LessThan(AU_REPOS_M), "la pose bouge pendant l'arrêt sur image");
            }
            int images = 0;
            while (controle.Arret.EnCours && images++ < IMAGES_MAX) Image(IMAGE_S);
            Image(IMAGE_S);
            Assert.That(PoseDuCorps.Ecart(gestes.Pose + figee * -1, controle.Corps.height, controle.Corps.radius), Is.GreaterThan(AU_REPOS_M), "la pose reste figée après l'arrêt");
        }

        [Test]
        public void UnGesteDemesureNeDebordePasAuDelaDuPlafond([Values(false, true)] bool modele)
        {
            var demesure = Object.Instantiate(PosesDuCorpsTests.CorpsLivres());
            aDetruire.Add(demesure);
            demesure.attaque.pleine = new PoseDuCorps { avancee = 10, inclinaison = 80, ecrasement = 3 };
            Assert.That(PoseDuCorps.Debord(demesure.attaque.pleine, 2, 0.5f), Is.GreaterThan(demesure.debordMaximal), "le geste démesuré tient sans la borne : le test ne prouve rien");
            Monter(modele, demesure);
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.True);
            // Chaque image vérifie le débord.
            var (ecart, bouge, _) = Jouer(() => controle.Automate.Etat != EtatDuHeros.Libre, "l'attaque démesurée");
            Assert.That(ecart, Is.GreaterThan(ECARTE_M), "la borne réduit le geste au repos");
            Assert.That(bouge, Is.True);
        }
    }
}
