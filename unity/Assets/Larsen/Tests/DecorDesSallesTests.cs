using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le décor des salles, en données (`Lieu/DecorDesSalles.asset`) :
    //   - chaque fichier de salle de la run, le départ, la halte et le boss ont leur décor, et la donnée livrée n'a aucune
    //     faute ; une donnée forgée sans une salle, avec deux salles au même arrangement (dans un autre ordre), une clé
    //     inconnue, une taille nulle ou un plafond dépassé est vue ;
    //   - le plafond de feux ne dépasse pas les lumières qu'un objet reçoit dans le pipeline de rendu du projet ;
    //   - la salle la plus chargée, que la mesure de la cadence impose au poseur, est celle qui a le plus de places, puis le
    //     plus de feux, puis la première de la donnée.
    public class DecorDesSallesTests
    {
        public const string CHEMIN_DU_DECOR = "Assets/Larsen/Lieu/DecorDesSalles.asset";
        // La première salle de toute run : le départ est le même endroit.
        public const string SALLE_DU_DEPART = "serie-1-salle-1";

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
        }

        // Le décor livré, tel que la scène le relie.
        public static DecorDesSalles DecorLivre()
        {
            var decor = AssetDatabase.LoadAssetAtPath<DecorDesSalles>(CHEMIN_DU_DECOR);
            Assert.That(decor, Is.Not.Null, "le décor des salles n'est pas à " + CHEMIN_DU_DECOR);
            return decor;
        }

        // Les lumières additionnelles qu'un objet reçoit dans le pipeline de rendu du projet.
        public static int LumieresParObjet()
        {
            var pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Assert.That(pipeline, Is.Not.Null, "le projet ne rend pas par le pipeline universel : le plafond des feux ne se lit pas");
            Assert.That(pipeline.maxAdditionalLightsCount, Is.GreaterThan(0), "le pipeline ne donne aucune lumière additionnelle par objet : un feu n'éclairerait rien");
            return pipeline.maxAdditionalLightsCount;
        }

        // Les noms des fichiers de salle de la run, dans l'ordre de leur nom.
        public static string[] FichiersDesSalles() => RunEnSceneEnEssai.SallesDuDossier(RunEnSceneEnEssai.DOSSIER_DES_SALLES).Select(f => f.name).ToArray();

        DecorDesSalles Copie()
        {
            var copie = Object.Instantiate(DecorLivre());
            aDetruire.Add(copie);
            return copie;
        }

        static PlaceDuDecor Cloner(PlaceDuDecor p) => new PlaceDuDecor { cle = p.cle, x = p.x, z = p.z, angle = p.angle, taille = p.taille };

        // Rouge d'abord : chaque fichier de la run, la halte et le boss ont un décor qui pose au moins une place, et la donnée
        // livrée n'a aucune faute.
        [Test]
        public void ChaqueSalleDeLaRunLaHalteEtLeBossOntLeurDecor()
        {
            var decor = DecorLivre();
            var fichiers = FichiersDesSalles();
            Assert.That(fichiers, Has.Length.EqualTo(12), "la run n'a pas ses douze fichiers de salle : le test ne prouve rien");
            foreach (string nom in fichiers.Concat(DecorDesSalles.SALLES_HORS_DE_LA_RUN))
            {
                var decorDeLaSalle = decor.DecorDe(nom);
                Assert.That(decorDeLaSalle, Is.Not.Null, "la salle « " + nom + " » n'a pas de décor");
                Assert.That(decorDeLaSalle.places, Is.Not.Empty, "le décor de « " + nom + " » n'a aucune place");
            }
            var fautes = decor.Fautes(fichiers, LumieresParObjet());
            Assert.That(fautes, Is.Empty, "le décor des salles livré a des fautes :\n" + string.Join("\n", fautes));
            Assert.That(decor.DecorDe("depart"), Is.Null, "le départ a encore un décor à lui : l'arrivée et la première salle seraient deux endroits");
        }

        // Rouge d'abord : le départ et la première salle de la run sont le même endroit. La salle du départ est
        // `serie-1-salle-1`, elle a son décor et son enclos : la matière de son sol, et des murets sur ses quatre bords, au
        // plus de la hauteur permise à chaque bord (0,6 m du côté de la caméra).
        [Test]
        public void LaSalleDuDepartEstLaPremiereSalleEtElleASonEnclos()
        {
            var decor = DecorLivre();
            Assert.That(decor.salleDuDepart, Is.EqualTo(SALLE_DU_DEPART), "le départ n'est pas la première salle de la run");
            Assert.That(decor.DecorDe(decor.salleDuDepart), Is.Not.Null, "la salle du départ n'a pas de décor");
            var enclos = decor.EnclosDe(decor.salleDuDepart);
            Assert.That(enclos, Is.Not.Null, "la salle du départ n'a pas d'enclos");
            Assert.That(enclos.matiereDuSol, Is.Not.Null, "l'enclos de la salle du départ n'a pas de matière du sol");
            var muret = decor.GabaritDe(FormesDuDecor.CLE_MURET);
            Assert.That(muret, Is.Not.Null, "le décor n'a pas de gabarit pour " + FormesDuDecor.CLE_MURET);
            foreach (var bord in DecorDesSalles.BORDS)
            {
                float taille = DecorDesSalles.TailleDuBord(enclos, bord);
                Assert.That(taille, Is.GreaterThan(0f), "le bord " + bord + " de l'enclos n'a pas de murets");
                Assert.That(muret.hauteur * taille, Is.LessThanOrEqualTo(decor.HauteurDUnMuretAuPlus(bord) + 1e-4f), "les murets du bord " + bord + " passent la hauteur permise");
            }
            Assert.That(decor.HauteurDUnMuretAuPlus(BordDeLEnclos.Sud), Is.EqualTo(decor.hauteurDUnMuretCoteCameraAuPlus), "le sud n'est pas jugé du côté de la caméra");
            Assert.That(decor.HauteurDUnMuretAuPlus(BordDeLEnclos.Ouest), Is.EqualTo(decor.hauteurDUnMuretCoteCameraAuPlus), "l'ouest n'est pas jugé du côté de la caméra");
            Assert.That(decor.HauteurDUnMuretAuPlus(BordDeLEnclos.Nord), Is.EqualTo(decor.hauteurDUnMuretAuPlus));
            Assert.That(decor.HauteurDUnMuretAuPlus(BordDeLEnclos.Est), Is.EqualTo(decor.hauteurDUnMuretAuPlus));
            Assert.That(decor.salles.SelectMany(s => s.places).Where(p => p.cle == FormesDuDecor.CLE_MURET), Is.Empty, "un muret est posé sur une place");
        }

        // Un muret du côté de la caméra forgé à taille 2 (1,2 m) passe la hauteur permise au sud : c'est vu, et c'est la seule
        // faute. Au nord, la même taille tient.
        [Test]
        public void UnMuretForgeHautDuCoteDeLaCameraEstVu()
        {
            var decor = Copie();
            var enclos = decor.EnclosDe(decor.salleDuDepart);
            enclos.tailleSud = 2;
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("au bord Sud").And.Contain("au-dessus"));

            enclos.tailleSud = 1;
            enclos.tailleNord = 2;
            Assert.That(decor.Fautes(FichiersDesSalles(), LumieresParObjet()), Is.Empty, "un muret nord de 1,2 m est refusé");
            enclos.tailleNord = 2.5f;
            Assert.That(decor.Fautes(FichiersDesSalles(), LumieresParObjet()), Has.Some.Contains("au bord Nord"), "un muret nord de 1,5 m passe");
        }

        // Un muret posé sur une place est vu : les murets habillent les bords d'un enclos, ils ne sont pas des places.
        [Test]
        public void UnMuretPoseCommeUnePlaceEstVu()
        {
            var decor = Copie();
            decor.DecorDe("serie-2-salle-1").places[0].cle = FormesDuDecor.CLE_MURET;
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("« serie-2-salle-1 »").And.Contain("pose un muret sur une place"));
        }

        // Une salle du départ qui n'est pas un fichier de la run, ou qui n'est pas réglée, est vue.
        [TestCase("depart")]
        [TestCase("halte")]
        [TestCase("")]
        public void UneSalleDuDepartInconnueEstVue(string salle)
        {
            var decor = Copie();
            decor.salleDuDepart = salle;
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain(salle == "" ? "salleDuDepart n'est pas réglée" : "« " + salle + " » n'est pas un fichier de la run"));
        }

        // Un plafond de murets à 0, une hauteur de muret ou une épaisseur de gabarit à 0 sont vus, chacun par sa faute.
        [Test]
        public void UnPlafondDeMuretsOuUneEpaisseurAZeroEstVu()
        {
            var decor = Copie();
            decor.muretsAuPlus = 0;
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("muretsAuPlus n'est pas réglé"));

            decor = Copie();
            decor.GabaritDe(FormesDuDecor.CLE_TERTRE).epaisseur = 0;
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("« decor:tertre »").And.Contain("épaisseur"));

            decor = Copie();
            decor.hauteurDUnMuretCoteCameraAuPlus = 0;
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Some.StartWith("hauteurDUnMuretCoteCameraAuPlus n'est pas réglée"), string.Join("\n", fautes));

            decor = Copie();
            decor.contrasteDuSol = 1;
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("contrasteDuSol"));
        }

        // Un enclos sur une salle sans décor, sans matière du sol, ou en double est vu ; sans gabarit de muret aussi.
        [Test]
        public void UnEnclosFauxEstVu()
        {
            var decor = Copie();
            var premier = decor.EnclosDe(decor.salleDuDepart);
            decor.enclos = decor.enclos.Concat(new[]
            {
                new EnclosDUneSalle { salle = "nulle-part", matiereDuSol = premier.matiereDuSol, tailleNord = 1, tailleEst = 1, tailleSud = 1, tailleOuest = 1 },
            }).ToArray();
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("« nulle-part »").And.Contain("sans décor"));

            decor = Copie();
            decor.EnclosDe(decor.salleDuDepart).matiereDuSol = null;
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("pas de matière du sol"));

            decor = Copie();
            decor.enclos = decor.enclos.Concat(decor.enclos).ToArray();
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Some.Contains("a deux enclos"), string.Join("\n", fautes));

            decor = Copie();
            decor.gabarits = decor.gabarits.Where(g => g.cle != FormesDuDecor.CLE_MURET).ToArray();
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("pas de gabarit de « " + FormesDuDecor.CLE_MURET + " »"));
        }

        [TestCase("serie-2-salle-3")]
        [TestCase(DecorDesSalles.HALTE)]
        public void UneSalleSansDecorEstVue(string nom)
        {
            var decor = Copie();
            decor.salles = decor.salles.Where(s => s.salle != nom).ToArray();
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("« " + nom + " » n'a pas de décor"));
        }

        // Deux salles qui posent les mêmes places, dans un autre ordre, ont le même arrangement : c'est vu, et c'est la seule
        // faute.
        [Test]
        public void DeuxSallesAuMemeArrangementSontVues()
        {
            var decor = Copie();
            var premiere = decor.DecorDe("serie-1-salle-1");
            var seconde = decor.DecorDe("serie-1-salle-2");
            seconde.places = premiere.places.Reverse().Select(Cloner).ToArray();
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("serie-1-salle-1").And.Contain("serie-1-salle-2").And.Contain("même arrangement"));

            // Une place déplacée d'un mètre suffit à les distinguer.
            seconde.places[0].x += 1;
            Assert.That(decor.Fautes(FichiersDesSalles(), LumieresParObjet()), Is.Empty, "deux arrangements distincts sont pris pour un seul");
        }

        [Test]
        public void UneCleInconnueEstVue()
        {
            var decor = Copie();
            decor.DecorDe("serie-3-salle-2").places[0].cle = "decor:torche";
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("clé inconnue").And.Contain("decor:torche"));
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void UneTailleQuiNEstPasAuDessusDeZeroEstVue(float taille)
        {
            var decor = Copie();
            decor.DecorDe(DecorDesSalles.BOSS).places[1].taille = taille;
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("« boss »").And.Contain("taille"));
        }

        // Une salle qui pose plus de décors que le plafond, puis plus de feux, est vue ; un plafond de feux au-delà des
        // lumières qu'un objet reçoit aussi.
        [Test]
        public void UnPlafondDepasseEstVu()
        {
            var decor = Copie();
            decor.decorsParSalleAuPlus = decor.DecorDe(SALLE_DU_DEPART).places.Length - 1;
            var fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Some.Contains("« " + SALLE_DU_DEPART + " »").And.Some.Contains("decorsParSalleAuPlus"), string.Join("\n", fautes));

            decor = Copie();
            decor.feuxParSalleAuPlus = 1;
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Some.Contains("« " + SALLE_DU_DEPART + " »").And.Some.Contains("feuxParSalleAuPlus"), string.Join("\n", fautes));
            Assert.That(fautes, Has.All.Contains("feuxParSalleAuPlus"), "un plafond de feux abaissé donne une autre faute");

            decor = Copie();
            decor.feuxParSalleAuPlus = LumieresParObjet() + 1;
            fautes = decor.Fautes(FichiersDesSalles(), LumieresParObjet());
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("lumières qu'un objet reçoit"));
        }

        static int Feux(DecorDUneSalle salle) => salle.places.Count(p => p.cle == FormesDuDecor.CLE_FEU);

        // La salle la plus chargée du décor livré est celle qui a un enclos, puis le plus de places (puis le plus de feux,
        // puis la première de la donnée) : c'est la salle du départ. Une autre salle qui reçoit plus de places ne la dépasse
        // pas tant que l'enclos lui reste ; sans enclos, c'est elle qui est rendue.
        [Test]
        public void LaSalleLaPlusChargeeEstCelleQuiAUnEnclosPuisLePlusDePlaces()
        {
            var decor = DecorLivre();
            string nom = MesureDeLaCadence.SalleLaPlusChargee(decor);
            var attendue = decor.salles
                .OrderByDescending(s => decor.EnclosDe(s.salle) != null)
                .ThenByDescending(s => s.places.Length)
                .ThenByDescending(Feux)
                .First();
            Assert.That(nom, Is.EqualTo(attendue.salle));
            Assert.That(nom, Is.EqualTo(SALLE_DU_DEPART), "la salle rendue n'est pas celle qui a un enclos");
            Assert.That(decor.EnclosDe(nom), Is.Not.Null, "la salle rendue n'a pas d'enclos");

            var copie = Copie();
            int plus = copie.DecorDe(nom).places.Length;
            var autre = copie.salles.First(s => s.salle != nom && s.places.Length < plus);
            autre.places = Enumerable.Range(0, plus + 1).Select(_ => Cloner(autre.places[0])).ToArray();
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(copie), Is.EqualTo(nom), "une salle qui a plus de places dépasse la salle à enclos");
            copie.enclos = new EnclosDUneSalle[0];
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(copie), Is.EqualTo(autre.salle), "sans enclos, la salle qui a le plus de places n'est pas la plus chargée");
        }

        // Une salle à enclos passe devant ; sinon, à places égales, le plus de feux départage ; à feux égaux, la première de
        // la donnée.
        [Test]
        public void ALEgaliteDePlacesLePlusDeFeuxPuisLOrdreDeLaDonneeDepartagent()
        {
            var copie = Copie();
            copie.enclos = new EnclosDUneSalle[0];
            PlaceDuDecor Tertre() => new PlaceDuDecor { cle = FormesDuDecor.CLE_TERTRE, x = 0, z = 0, angle = 0, taille = 1 };
            PlaceDuDecor Feu() => new PlaceDuDecor { cle = FormesDuDecor.CLE_FEU, x = 0, z = 0, angle = 0, taille = 1 };
            copie.salles = new[]
            {
                new DecorDUneSalle { salle = "a", places = new[] { Tertre(), Tertre() } },
                new DecorDUneSalle { salle = "b", places = new[] { Tertre(), Feu() } },
                new DecorDUneSalle { salle = "c", places = new[] { Tertre(), Feu() } },
            };
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(copie), Is.EqualTo("b"));
            copie.enclos = new[] { new EnclosDUneSalle { salle = "a" } };
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(copie), Is.EqualTo("a"), "une salle à enclos, la moins fournie en feux, n'est pas la plus chargée");
            copie.salles = new DecorDUneSalle[0];
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(copie), Is.Null, "un décor sans salle rend une salle");
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(null), Is.Null);
        }
    }

    // Le décor posé dans la scène d'essai de la run, par le poseur relié à sa salle, sa run et son boss :
    //   - avant le cercle, c'est le décor de la salle du départ, la première de la run ; entrer dans le cercle, qui charge
    //     cette salle, ne retire ni ne repose rien ;
    //   - chaque salle que la run charge ensuite pose son décor à l'image où elle se charge, et celui d'avant est retiré : un
    //     seul décor est dans la scène ;
    //   - la halte et le boss posent le leur, et la relance rend celui de la salle du départ ;
    //   - chaque place est au sol de la salle, à x et z de son pivot, tournée de son angle ; chaque feu a sa lumière ;
    //   - une salle sans décor se dit au journal, et rien ne se pose ;
    //   - une salle imposée au poseur garde son décor quand la run part dans le cercle, et la remettre à nul rend la salle
    //     de la run ;
    //   - la salle du départ porte son enclos, sur les bords et le sol de la première scène du build copiés autour de la
    //     salle d'essai : ses murets couvrent les bords, sauf les portes, les rendus des bords sont éteints et le sol a la
    //     matière de l'enclos ; une salle sans enclos rallume les bords et rend sa matière au sol. Entrer dans le cercle ne
    //     retire ni ne repose aucun objet, et un plafond de murets trop bas se voit et se dit.
    public class DecorDesSallesEnSceneTests : RunEnSceneEnEssai
    {
        const float TOLERANCE_M = 1e-3f;

        PoseurDuDecor poseur;

        Material matiereDuSol;
        List<Renderer> rendusDesBords;

        public override void Setup()
        {
            base.Setup();
            poseur = Poser(new GameObject("Poseur d'essai")).AddComponent<PoseurDuDecor>();
            poseur.decor = DecorDesSallesTests.DecorLivre();
            poseur.salle = salle;
            poseur.run = run;
            poseur.boss = boss;
            CopierLesBordsEtLeSol(out poseur.bords, out poseur.sol);
            matiereDuSol = poseur.sol.sharedMaterial;
            rendusDesBords = DecorDesSallesSurLaSceneTests.CorpsDesBords(poseur.bords).SelectMany(c => c.corps.GetComponentsInChildren<Renderer>(true)).ToList();
            Assert.That(rendusDesBords, Is.Not.Empty, "les bords copiés n'ont aucun rendu : le test ne prouve rien");
            poseur.Actualiser();
        }

        // Copie dans la scène d'essai, autour de sa salle, les bords et le sol de la première scène du build : les portes des
        // bords retirées (la salle d'essai a les siennes) et les corps éteints, pour que la copie ne change rien au jeu
        // d'essai. Le poseur lit les boîtes des corps, même éteints.
        void CopierLesBordsEtLeSol(out Transform bords, out Renderer sol)
        {
            var chemin = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).First();
            bool dejaOuverte = SceneManager.GetSceneByPath(chemin).isLoaded;
            var scene = dejaOuverte ? SceneManager.GetSceneByPath(chemin) : EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                GameObject Copier(string nom)
                {
                    var original = scene.GetRootGameObjects().Single(o => o.name == nom);
                    var copie = Poser(Object.Instantiate(original));
                    copie.name = nom + " d'essai";
                    SceneManager.MoveGameObjectToScene(copie, SceneManager.GetActiveScene());
                    copie.transform.position = original.transform.position + salle.transform.position;
                    foreach (var porte in copie.GetComponentsInChildren<Porte>(true)) Object.DestroyImmediate(porte.gameObject);
                    foreach (var corps in copie.GetComponentsInChildren<Collider>(true)) corps.enabled = false;
                    return copie;
                }
                bords = Copier("Bords").transform;
                sol = Copier("Sol").GetComponent<Renderer>();
            }
            finally
            {
                if (!dejaOuverte) EditorSceneManager.CloseScene(scene, true);
            }
        }

        // L'enclos de la salle du départ est posé : ses murets couvrent ses bords, les rendus des bords sont éteints, le sol a
        // la matière de l'enclos.
        void LEnclosEstPose(string ou)
        {
            var enclos = poseur.decor.EnclosDe(poseur.decor.salleDuDepart);
            Assert.That(poseur.EnclosPose, Is.SameAs(enclos), "l'enclos de la salle du départ n'est pas posé, " + ou);
            var fautes = DecorDesSallesSurLaSceneTests.FautesDeLaCouverture(poseur);
            Assert.That(fautes, Is.Empty, "les murets ne couvrent pas les bords, " + ou + " :\n" + string.Join("\n", fautes));
            Assert.That(rendusDesBords.Where(r => r.enabled).Select(r => r.name), Is.Empty, "un bord reste allumé sous les murets, " + ou);
            Assert.That(poseur.sol.sharedMaterial, Is.SameAs(enclos.matiereDuSol), "le sol n'a pas la matière de l'enclos, " + ou);
        }

        // Aucun enclos n'est posé : aucun muret, les bords allumés, le sol dans sa matière.
        void AucunEnclosNEstPose(string ou)
        {
            Assert.That(poseur.EnclosPose, Is.Null, "un enclos est posé, " + ou);
            Assert.That(poseur.Murets, Is.Empty, "des murets restent, " + ou);
            Assert.That(poseur.RacineDesMurets == null, Is.True, "la racine des murets reste, " + ou);
            Assert.That(rendusDesBords.Where(r => !r.enabled).Select(r => r.name), Is.Empty, "un bord reste éteint, " + ou);
            Assert.That(poseur.sol.sharedMaterial, Is.SameAs(matiereDuSol), "le sol ne reprend pas sa matière, " + ou);
        }

        // Ce que le poseur a posé, dans l'ordre : la racine des places, celle des murets, chaque objet posé, chaque tronçon,
        // et la matière du sol.
        public static List<Object> Releve(PoseurDuDecor poseur)
        {
            var releve = new List<Object> { poseur.Racine, poseur.RacineDesMurets };
            releve.AddRange(poseur.Poses);
            releve.AddRange(poseur.Murets.Select(m => m.objet));
            if (poseur.sol != null) releve.Add(poseur.sol.sharedMaterial);
            return releve;
        }

        // Ce qui a changé d'un relevé à l'autre : un objet du premier détruit, ou remplacé par un autre, ou un compte qui
        // diffère.
        public static List<string> FautesDeLaPermanence(IReadOnlyList<Object> avant, IReadOnlyList<Object> apres)
        {
            var fautes = new List<string>();
            if (avant.Count != apres.Count) fautes.Add("le premier relevé a " + avant.Count + " objets, le second " + apres.Count);
            for (int i = 0; i < Mathf.Min(avant.Count, apres.Count); i++)
            {
                if (avant[i] == null) fautes.Add("l'objet " + i + " du premier relevé est détruit");
                else if (!ReferenceEquals(avant[i], apres[i])) fautes.Add("l'objet " + i + " (" + avant[i].name + ") est remplacé par " + (apres[i] != null ? apres[i].name : "rien"));
            }
            return fautes;
        }

        // Rouge d'abord : entrer dans le cercle, qui charge la salle du départ, ne retire ni ne repose rien : la racine des
        // places, celle des murets, chaque objet posé, chaque tronçon et la matière du sol sont les mêmes qu'avant, aucun
        // détruit. Un poseur forcé à reposer la même salle entre les deux relevés est vu.
        [Test]
        public void EntrerDansLeCercleNeRetireNiNeReposeRien()
        {
            LEnclosEstPose("avant le cercle");
            var avant = Releve(poseur);
            Assert.That(avant.Any(o => o == null), Is.False, "un objet du relevé manque avant le cercle : le test ne prouve rien");
            Assert.That(poseur.Murets, Is.Not.Empty, "aucun muret avant le cercle : le test ne prouve rien");

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            poseur.Actualiser();
            Assert.That(run.Partie, Is.True, "la run n'est pas partie : le test ne prouve rien");
            Assert.That(salle.fichier.name, Is.EqualTo(poseur.decor.salleDuDepart), "la run n'a pas chargé la salle du départ : le test ne prouve rien");
            var fautes = FautesDeLaPermanence(avant, Releve(poseur));
            Assert.That(fautes, Is.Empty, "le décor change à l'entrée dans le cercle :\n" + string.Join("\n", fautes));
            LEnclosEstPose("dans le cercle");

            poseur.Poser(poseur.SalleEnCours);
            Assert.That(FautesDeLaPermanence(avant, Releve(poseur)), Is.Not.Empty, "un décor reposé passe pour le même");
        }

        // Avec un plafond forgé à un muret de moins que ceux qu'il faut, le dernier bord n'est pas couvert jusqu'au bout, et
        // la salle se dit au journal.
        [Test]
        public void UnPlafondDeMuretsTropBasEstVuEtSeDit()
        {
            int tous = poseur.Murets.Count;
            Assert.That(tous, Is.GreaterThan(1), "trop peu de murets posés : le test ne prouve rien");
            var forge = Object.Instantiate(poseur.decor);
            aDetruire.Add(forge);
            forge.muretsAuPlus = tous - 1;
            poseur.decor = forge;
            LogAssert.Expect(LogType.Warning, PoseurDuDecor.PHRASE_MURETS_AU_PLUS + forge.salleDuDepart);
            Assert.That(poseur.Poser(forge.salleDuDepart), Is.True);
            Assert.That(poseur.Murets, Has.Count.EqualTo(tous - 1), "le plafond des murets n'est pas tenu");
            var fautes = DecorDesSallesSurLaSceneTests.FautesDeLaCouverture(poseur);
            Assert.That(fautes, Has.Some.Contains("il n'est pas couvert"), "un bord à qui manque un muret passe la couverture :\n" + string.Join("\n", fautes));
        }

        // Le décor posé est celui de `nom`, seul dans la scène, chaque place à sa place.
        void LeDecorEstCeluiDe(string nom, string ou)
        {
            var voulu = poseur.decor.DecorDe(nom);
            Assert.That(voulu, Is.Not.Null, "la salle « " + nom + " » n'a pas de décor, " + ou);
            Assert.That(poseur.SalleEnCours, Is.EqualTo(nom), "le décor n'est pas celui de la salle, " + ou);
            Assert.That(poseur.Racine, Is.Not.Null, "aucun décor n'est posé, " + ou);
            var racines = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(t => t.name.StartsWith(PoseurDuDecor.PREFIXE_RACINE)).ToList();
            Assert.That(racines, Has.Count.EqualTo(1), "il n'y a pas un seul décor dans la scène, " + ou + " : " + string.Join(", ", racines.Select(r => r.name)));
            Assert.That(poseur.Places, Is.EqualTo(voulu.places), "les places posées ne sont pas celles du décor de « " + nom + " », " + ou);

            var pivot = salle.transform.position;
            float sol = MarchandDeLaHalte.SolDe(salle);
            int feux = 0;
            for (int i = 0; i < poseur.Poses.Count; i++)
            {
                var place = poseur.Places[i];
                var pose = poseur.Poses[i];
                var attendue = new Vector3(pivot.x + place.x, sol, pivot.z + place.z);
                Assert.That(Vector3.Distance(pose.position, attendue), Is.LessThan(TOLERANCE_M), pose.name + " n'est pas à sa place, " + ou);
                Assert.That(Quaternion.Angle(pose.rotation, Quaternion.Euler(0, place.angle, 0)), Is.LessThan(0.01f), pose.name + " n'a pas son angle, " + ou);
                Assert.That(pose.IsChildOf(poseur.Racine.transform), Is.True, pose.name + " n'est pas sous le décor posé, " + ou);
                if (place.cle == FormesDuDecor.CLE_FEU) feux++;
            }
            Assert.That(poseur.LumieresDesFeux, Has.Count.EqualTo(feux), "chaque feu n'a pas sa lumière, " + ou);
            Assert.That(poseur.LumieresDesFeux.Select(l => l.type), Has.All.EqualTo(UnityEngine.LightType.Point), ou);
            Assert.That(poseur.LumieresDesFeux.Select(l => l.shadows), Has.All.EqualTo(UnityEngine.LightShadows.None), "la lumière d'un feu porte des ombres, " + ou);
            Assert.That(poseur.RendusDesFeux.Count > 0, Is.EqualTo(feux > 0), "les rendus des feux ne sont pas relevés, " + ou);
            Assert.That(poseur.Racine.GetComponentsInChildren<Collider>(true), Is.Empty, "un décor a une collision, " + ou);
        }

        [Test]
        public void AvantLeCercleCestLeDecorDeLaSalleDuDepart()
        {
            LeDecorEstCeluiDe(poseur.decor.salleDuDepart, "avant le cercle");
            Assert.That(poseur.decor.salleDuDepart, Is.EqualTo(DecorDesSallesTests.SALLE_DU_DEPART));
            LEnclosEstPose("avant le cercle");
            // Une seconde lecture ne repose rien.
            var racine = poseur.Racine;
            poseur.Actualiser();
            Assert.That(poseur.Racine, Is.SameAs(racine), "le décor est reposé sans que la salle change");
        }

        // Rouge d'abord : la première salle, chargée par la run à l'entrée dans le cercle, est la salle du départ et garde le
        // décor posé avant le cercle ; chaque salle suivante de la première série pose son décor à l'image où elle se charge,
        // et retire le décor d'avant.
        [Test]
        public void ChaqueSalleChargeePoseSonDecorEtRetireLAncien()
        {
            var depart = poseur.Racine;
            Assert.That(depart, Is.Not.Null, "aucun décor n'est posé avant le cercle : le test ne prouve rien");
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            poseur.Actualiser();
            Assert.That(salle.fichier.name, Is.EqualTo(run.Plan.Lieux[0].PremiereSalle), "la run n'a pas chargé sa première salle : le test ne prouve rien");
            Assert.That(salle.fichier.name, Is.EqualTo(poseur.decor.salleDuDepart), "la première salle de la run n'est pas la salle du départ");
            Assert.That(poseur.Racine, Is.SameAs(depart), "le décor posé avant le cercle est reposé quand la première salle se charge");
            LeDecorEstCeluiDe(salle.fichier.name, "dans la première salle");

            var vues = new List<string> { salle.fichier.name };
            int choix = 0;
            while (true)
            {
                Nettoyer();
                if (seuil.AuSol != null) EquiperAuSeuil();
                if (run.Run.Portes[0].Destination == DestinationDePorte.Halte) break;
                var avant = poseur.Racine;
                string nomAvant = salle.fichier.name;
                Franchir(Choisir(run.Run.Portes, choix++));
                Assert.That(salle.fichier.name, Is.Not.EqualTo(nomAvant), "la porte ne charge pas une autre salle : le test ne prouve rien");
                poseur.Actualiser();
                Assert.That(avant == null, Is.True, "le décor de « " + nomAvant + " » reste quand « " + salle.fichier.name + " » se charge");
                LeDecorEstCeluiDe(salle.fichier.name, "dans la salle " + run.NumeroDeLaSalle);
                if (poseur.decor.EnclosDe(salle.fichier.name) == null) AucunEnclosNEstPose("dans la salle " + run.NumeroDeLaSalle);
                vues.Add(salle.fichier.name);
            }
            Assert.That(vues.Count, Is.GreaterThanOrEqualTo(2), "la série n'a pas mené dans deux salles : le test ne prouve rien");
        }

        // La halte et le boss posent leur décor ; la relance face au boss rend celui du départ.
        [Test]
        public void LaHalteEtLeBossPosentLeurDecorEtLaRelanceRendCeluiDuDepart()
        {
            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            int haltes = 0;
            JouerJusquALaHalteDuBoss(ou =>
            {
                poseur.Actualiser();
                if (run.EnHalte)
                {
                    LeDecorEstCeluiDe(DecorDesSalles.HALTE, ou);
                    haltes++;
                }
                else LeDecorEstCeluiDe(salle.fichier.name, ou);
            });
            poseur.Actualiser();
            LeDecorEstCeluiDe(DecorDesSalles.HALTE, "à la halte du boss");
            Assert.That(haltes, Is.GreaterThan(0), "aucune halte avant celle du boss : le test ne prouve rien");

            Franchir(0);
            Assert.That(boss.Combat, Is.Not.Null, "la porte du boss n'engage pas le boss : le test ne prouve rien");
            poseur.Actualiser();
            LeDecorEstCeluiDe(DecorDesSalles.BOSS, "face au boss");

            relance.Relancer();
            poseur.Actualiser();
            LeDecorEstCeluiDe(poseur.decor.salleDuDepart, "après la relance");
            LEnclosEstPose("après la relance");
        }

        // Une salle imposée garde son décor, sans le reposer, quand la run part dans le cercle ; remise à nul, le décor de la
        // salle de la run revient.
        [Test]
        public void UneSalleImposeeGardeSonDecorQuandLaRunPartDansLeCercle()
        {
            poseur.SalleImposee = DecorDesSalles.BOSS;
            poseur.Actualiser();
            LeDecorEstCeluiDe(DecorDesSalles.BOSS, "la salle imposée, avant le cercle");
            var racine = poseur.Racine;

            EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
            poseur.Actualiser();
            Assert.That(run.Partie, Is.True, "la run n'est pas partie : le test ne prouve rien");
            Assert.That(salle.fichier, Is.Not.Null, "la run n'a chargé aucune salle : le test ne prouve rien");
            Assert.That(poseur.Racine, Is.SameAs(racine), "le décor imposé est reposé quand la run charge sa salle");
            LeDecorEstCeluiDe(DecorDesSalles.BOSS, "la salle imposée, dans le cercle");

            poseur.SalleImposee = null;
            poseur.Actualiser();
            LeDecorEstCeluiDe(salle.fichier.name, "la salle imposée remise à nul");
        }

        // Un décor forgé sans la halte : la salle se dit au journal, et rien ne se pose.
        [Test]
        public void UneSalleSansDecorSeDitEtNePoseRien()
        {
            var forge = Object.Instantiate(poseur.decor);
            aDetruire.Add(forge);
            forge.salles = forge.salles.Where(s => s.salle != DecorDesSalles.HALTE).ToArray();
            poseur.decor = forge;
            LogAssert.Expect(LogType.Warning, PoseurDuDecor.PHRASE_SANS_DECOR + DecorDesSalles.HALTE);
            Assert.That(poseur.Poser(DecorDesSalles.HALTE), Is.False, "un décor absent se pose");
            Assert.That(poseur.Racine, Is.Null, "un décor reste posé pour une salle sans décor");
            Assert.That(poseur.Poses, Is.Empty);
        }
    }

    // Le décor ne change jamais le jeu, sur la première scène du build ouverte à côté du test, chaque salle posée par le
    // poseur de la scène avec le catalogue qu'elle relie :
    //   - aucun décor n'a de collision ;
    //   - les bornes de chaque décor sont hors du rectangle (x, z) que couvrent le sol et ses bords lus dans la scène ;
    //   - la caméra garde l'écart au héros où la scène l'a posée, et sa rotation. Le héros aux quatre coins du sol puis au
    //     centre, chaque point d'une grille du sol jouable que la caméra voit dans une image de 1600 × 900 est visé depuis
    //     elle : aucun segment de la caméra au point ne traverse les bornes d'un décor.
    // Les murets de l'enclos de la salle du départ, posés sur les bords de la scène :
    //   - ils couvrent chaque corps des bords qui n'est pas une porte sur toute sa longueur, bout à bout, la face intérieure
    //     sur celle du corps, et aucun ne mord sur une porte ; aucun n'a de collision ;
    //   - du côté de la caméra (le bord dont l'extérieur va dans le sens de l'écart de la caméra au héros), aucun ne monte
    //     au-dessus de `hauteurDUnMuretCoteCameraAuPlus`, et aucun rendu ne sort de la boîte du corps du bord qu'il habille :
    //     il ne cache aucun point du sol jouable que le bord ne cachait déjà, jusqu'à la face intérieure du bord ;
    //   - aucun ne passe entre la caméra et le centre du héros, posé sur une grille du sol réduit aux faces intérieures des
    //     bords et à son rayon ;
    //   - les rendus des bords s'éteignent, leurs corps restent, le sol prend la matière de l'enclos ; la halte les rend.
    // Les contrôles sont des fonctions qui rendent leurs fautes, prouvées sur un tertre forgé posé sur le sol, puis sur un
    // tertre forgé haut, hors des bords, devant la caméra au sud-ouest, et sur un muret sud forgé à 3 m : elles savent
    // échouer. Le muret forgé est posé sans modèle au catalogue, en pavé qui remplit sa boîte, et sa hauteur rendue est
    // mesurée avant que les contrôles soient jugés : un modèle ramené dans sa boîte en gardant ses proportions n'atteint
    // pas la hauteur forgée.
    public class DecorDesSallesSurLaSceneTests
    {
        // Le pas de la grille des points du sol visés depuis la caméra.
        const float PAS_DE_LA_GRILLE_M = 0.5f;
        const float TOLERANCE_M = 1e-3f;

        // Ce que les contrôles lisent de la scène : le rectangle du sol et de ses bords, les bornes du sol jouable, la caméra,
        // son écart au héros et les places du héros.
        struct Lecture
        {
            public Rect arene;
            public Bounds sol;
            public Camera camera;
            public Vector3 ecart;
            public Vector3[] places;
        }

        // Joue `verifier` sur la première scène du build, ouverte à côté et refermée sans rien garder. Une scène que
        // l'éditeur tient déjà ouverte n'est pas touchée.
        static void DansLaScene(System.Action<Scene> verifier)
        {
            var chemin = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).FirstOrDefault();
            Assert.That(chemin, Is.Not.Null, "aucune scène au build");
            if (SceneManager.GetSceneByPath(chemin).isLoaded) Assert.Inconclusive("la scène " + chemin + " est ouverte dans l'éditeur : le test y poserait le décor");
            var scene = EditorSceneManager.OpenScene(chemin, OpenSceneMode.Additive);
            try
            {
                verifier(scene);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
            }
        }

        static T Unique<T>(Scene scene) where T : Component
        {
            var trouves = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<T>(true)).ToArray();
            Assert.That(trouves, Has.Length.EqualTo(1), "la scène n'a pas un seul " + typeof(T).Name);
            return trouves[0];
        }

        static Lecture Lire(Scene scene)
        {
            var sol = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Sol");
            var bords = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Bords");
            Assert.That(sol, Is.Not.Null, "la scène n'a pas de « Sol »");
            Assert.That(bords, Is.Not.Null, "la scène n'a pas de « Bords »");
            var rendusDesBords = bords.GetComponentsInChildren<Renderer>(true);
            Assert.That(rendusDesBords, Is.Not.Empty, "les bords n'ont aucun rendu : le contrôle ne prouve rien");
            var bornesDuSol = sol.GetComponent<Renderer>().bounds;
            var tout = bornesDuSol;
            foreach (var rendu in rendusDesBords) tout.Encapsulate(rendu.bounds);

            var suiveuse = Unique<CameraDuHeros>(scene);
            Assert.That(suiveuse.heros, Is.SameAs(Unique<ControleDuHeros>(scene)), "la caméra ne suit pas le héros de la scène");
            var camera = suiveuse.GetComponent<Camera>();
            var heros = suiveuse.heros.transform.position;
            var places = new[]
            {
                new Vector3(bornesDuSol.min.x, heros.y, bornesDuSol.min.z),
                new Vector3(bornesDuSol.min.x, heros.y, bornesDuSol.max.z),
                new Vector3(bornesDuSol.max.x, heros.y, bornesDuSol.min.z),
                new Vector3(bornesDuSol.max.x, heros.y, bornesDuSol.max.z),
                new Vector3(bornesDuSol.center.x, heros.y, bornesDuSol.center.z),
            };
            return new Lecture
            {
                arene = new Rect(tout.min.x, tout.min.z, tout.size.x, tout.size.z),
                sol = bornesDuSol,
                camera = camera,
                ecart = camera.transform.position - heros,
                places = places,
            };
        }

        // Les bornes des rendus de chaque décor posé, avec son nom ; une faute pour un décor sans rendu.
        static List<(string nom, Bounds bornes)> BornesDesDecors(PoseurDuDecor poseur, string salle, List<string> fautes)
        {
            var bornes = new List<(string nom, Bounds bornes)>();
            foreach (var pose in poseur.Poses)
            {
                if (HabilleurStudio.Bornes(pose.gameObject, out var b)) bornes.Add((pose.name, b));
                else fautes.Add(salle + ", " + pose.name + " : il n'a aucun rendu");
            }
            return bornes;
        }

        // Les collisions du décor posé.
        public static List<string> FautesDesCollisions(PoseurDuDecor poseur, string salle)
        {
            var collisions = poseur.Racine != null ? poseur.Racine.GetComponentsInChildren<Collider>(true) : new Collider[0];
            return collisions.Select(c => salle + ", " + c.name + " : il a une collision").ToList();
        }

        // Les décors posés dont les bornes coupent le rectangle (x, z) `arene`.
        public static List<string> FautesDuSol(PoseurDuDecor poseur, Rect arene, string salle)
        {
            var fautes = new List<string>();
            foreach (var (nom, b) in BornesDesDecors(poseur, salle, fautes))
            {
                var aPlat = new Rect(b.min.x, b.min.z, b.size.x, b.size.z);
                if (aPlat.Overlaps(arene)) fautes.Add(salle + ", " + nom + " : il est sur le sol jouable ou ses bords (" + aPlat + " coupe " + arene + ")");
            }
            return fautes;
        }

        // Les décors posés qui se mettent entre la caméra et un point du sol jouable qu'elle voit : la caméra posée à `ecart`
        // de chaque place du héros, avec sa rotation, en image de 1600 × 900 ; les points du sol en grille de
        // `PAS_DE_LA_GRILLE_M`. Une place du héros d'où la caméra ne voit aucun point est une faute. La caméra est rendue à
        // sa place.
        static List<string> FautesDeLaVue(PoseurDuDecor poseur, Lecture lecture, string salle)
        {
            var fautes = new List<string>();
            var decors = BornesDesDecors(poseur, salle, fautes);
            var camera = lecture.camera;
            var avant = camera.transform.position;
            float aspectAvant = camera.aspect;
            camera.aspect = (float)Capture.LARGEUR / Capture.HAUTEUR;
            try
            {
                foreach (var heros in lecture.places)
                {
                    camera.transform.position = heros + lecture.ecart;
                    var origine = camera.transform.position;
                    int vus = 0;
                    var devant = new HashSet<string>();
                    for (float x = lecture.sol.min.x; x <= lecture.sol.max.x + TOLERANCE_M; x += PAS_DE_LA_GRILLE_M)
                        for (float z = lecture.sol.min.z; z <= lecture.sol.max.z + TOLERANCE_M; z += PAS_DE_LA_GRILLE_M)
                        {
                            var point = new Vector3(x, lecture.sol.max.y, z);
                            var v = camera.WorldToViewportPoint(point);
                            if (!(v.z > 0) || v.x < 0 || v.x > 1 || v.y < 0 || v.y > 1) continue;
                            vus++;
                            var vers = point - origine;
                            float longueur = vers.magnitude;
                            var rayon = new Ray(origine, vers / longueur);
                            foreach (var (nom, b) in decors)
                                if (b.IntersectRay(rayon, out float distance) && distance < longueur - TOLERANCE_M && devant.Add(nom))
                                    fautes.Add(salle + ", " + nom + " : il cache le sol en " + point.ToString("F1") + " au héros posé en " + heros.ToString("F1"));
                        }
                    if (vus == 0) fautes.Add(salle + " : la caméra, le héros en " + heros.ToString("F1") + ", ne voit aucun point du sol : le contrôle ne prouve rien");
                }
            }
            finally
            {
                camera.transform.position = avant;
                camera.aspect = aspectAvant;
            }
            return fautes;
        }

        // Rouge d'abord : chaque salle du décor livré, posée par le poseur de la scène, n'a aucune collision, reste hors du
        // sol et de ses bords, et ne cache aucun point du sol à la caméra, où que soit le héros.
        [Test]
        public void LeDecorDeChaqueSalleNeChangeJamaisLeJeu()
        {
            DansLaScene(scene =>
            {
                var poseur = Unique<PoseurDuDecor>(scene);
                Assert.That(poseur.decor, Is.SameAs(DecorDesSallesTests.DecorLivre()), "le poseur de la scène n'a pas le décor livré");
                var lecture = Lire(scene);
                var fautes = new List<string>();
                int salles = 0;
                foreach (var decorDeLaSalle in poseur.decor.salles)
                {
                    string nom = decorDeLaSalle.salle;
                    Assert.That(poseur.Poser(nom), Is.True, "le décor de « " + nom + " » ne se pose pas");
                    Assert.That(poseur.Poses, Is.Not.Empty, "aucune place posée pour « " + nom + " » : le contrôle ne prouve rien");
                    fautes.AddRange(FautesDesCollisions(poseur, nom));
                    fautes.AddRange(FautesDuSol(poseur, lecture.arene, nom));
                    fautes.AddRange(FautesDeLaVue(poseur, lecture, nom));
                    salles++;
                }
                Assert.That(salles, Is.EqualTo(DecorDesSallesTests.FichiersDesSalles().Length + DecorDesSalles.SALLES_HORS_DE_LA_RUN.Length), "chaque salle n'est pas jugée");
                Assert.That(fautes, Is.Empty, "un décor change le jeu :\n" + string.Join("\n", fautes));
            });
        }

        // Un décor forgé : un tertre au milieu du sol est vu par le contrôle du sol ; un tertre haut, hors des bords au
        // sud-ouest, ne coupe pas le sol mais cache le sol à la caméra, et c'est vu. Les tertres forgés sont posés sans modèle
        // au catalogue, en forme simple qui monte au haut de sa boîte, et la hauteur rendue du tertre haut est mesurée avant
        // que la vue soit jugée.
        [Test]
        public void UnTertreForgeSurLeSolOuDevantLaCameraEstVu()
        {
            var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
            CatalogueDesAssetsStudio sansTertre = null;
            try
            {
                var gabarit = forge.GabaritDe(FormesDuDecor.CLE_TERTRE);
                gabarit.hauteur = HAUTEUR_DU_TERTRE_FORGE_M;
                PlaceDuDecor Tertre(float x, float z) => new PlaceDuDecor { cle = FormesDuDecor.CLE_TERTRE, x = x, z = z, angle = 0, taille = 1 };
                forge.salles = forge.salles.Concat(new[]
                {
                    new DecorDUneSalle { salle = "tertre sur le sol", places = new[] { Tertre(0, 0) } },
                    new DecorDUneSalle { salle = "tertre devant la caméra", places = new[] { Tertre(-13.5f, -13.5f) } },
                }).ToArray();
                DansLaScene(scene =>
                {
                    var poseur = Unique<PoseurDuDecor>(scene);
                    poseur.decor = forge;
                    sansTertre = CatalogueSansModele(poseur.catalogue, FormesDuDecor.CLE_TERTRE);
                    poseur.catalogue = sansTertre;
                    var lecture = Lire(scene);

                    Assert.That(poseur.Poser("tertre sur le sol"), Is.True);
                    Assert.That(FautesDuSol(poseur, lecture.arene, "tertre sur le sol"), Is.Not.Empty, "un tertre sur le sol passe le contrôle du sol");

                    Assert.That(poseur.Poser("tertre devant la caméra"), Is.True);
                    Assert.That(FautesDuSol(poseur, lecture.arene, "tertre devant la caméra"), Is.Empty, "le tertre forgé devant la caméra coupe le sol : l'essai ne prouve rien");
                    Assert.That(FautesDesCollisions(poseur, "tertre devant la caméra"), Is.Empty);
                    float haut = HautDeLaPlace(poseur, 0, MarchandDeLaHalte.SolDe(poseur.salle));
                    Assert.That(haut, Is.GreaterThanOrEqualTo(HAUTEUR_DU_TERTRE_FORGE_M - TOLERANCE_M),
                        "le tertre forgé ne monte qu'à " + haut.ToString("0.00") + " m au lieu de " + HAUTEUR_DU_TERTRE_FORGE_M.ToString("0.00") + " m : l'essai ne prouve rien");
                    var vue = FautesDeLaVue(poseur, lecture, "tertre devant la caméra");
                    Assert.That(vue, Has.Some.Contains("il cache le sol"), "un tertre haut devant la caméra passe le contrôle de la vue :\n" + string.Join("\n", vue));
                });
            }
            finally
            {
                Object.DestroyImmediate(forge);
                if (sansTertre != null) Object.DestroyImmediate(sansTertre);
            }
        }

        // La hauteur du tertre forgé haut.
        const float HAUTEUR_DU_TERTRE_FORGE_M = 6f;

        // Le haut rendu de la place posée de rang `rang`, au-dessus du sol `niveauDuSol` ; -1 sans place ou sans rendu.
        public static float HautDeLaPlace(PoseurDuDecor poseur, int rang, float niveauDuSol) =>
            rang < poseur.Poses.Count && HabilleurStudio.Bornes(poseur.Poses[rang].gameObject, out var bornes) ? bornes.max.y - niveauDuSol : -1;

        // Une collision ajoutée à un décor posé est vue.
        [Test]
        public void UneCollisionDansLeDecorEstVue()
        {
            DansLaScene(scene =>
            {
                var poseur = Unique<PoseurDuDecor>(scene);
                string depart = poseur.decor.salleDuDepart;
                Assert.That(poseur.Poser(depart), Is.True);
                Assert.That(FautesDesCollisions(poseur, depart), Is.Empty);
                poseur.Poses[0].gameObject.AddComponent<BoxCollider>();
                Assert.That(FautesDesCollisions(poseur, depart), Has.Count.EqualTo(1), "une collision dans le décor n'est pas vue");
            });
        }

        // ----- les murets de l'enclos -----

        // L'emprise, dans le monde, de la boîte d'un tronçon posé : longueur en x, hauteur, épaisseur en z dans son repère,
        // debout sur le sol de son objet.
        public static Bounds Emprise(TronconDeMuret muret)
        {
            var emprise = new Bounds(muret.objet.position, Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var coin = new Vector3(((i & 1) == 0 ? -0.5f : 0.5f) * muret.boite.x, (i & 2) == 0 ? 0 : muret.boite.y, ((i & 4) == 0 ? -0.5f : 0.5f) * muret.boite.z);
                emprise.Encapsulate(muret.objet.TransformPoint(coin));
            }
            return emprise;
        }

        // Le bord de l'enclos qu'un corps des bords habille, d'après le pivot : nord ou sud s'il s'allonge en x, est ou ouest
        // sinon.
        public static BordDeLEnclos BordDuCorps(Bounds corps, Vector3 pivot) =>
            corps.size.x >= corps.size.z ? (corps.center.z > pivot.z ? BordDeLEnclos.Nord : BordDeLEnclos.Sud)
                                         : (corps.center.x > pivot.x ? BordDeLEnclos.Est : BordDeLEnclos.Ouest);

        // La direction, à plat, qui va vers l'extérieur de la salle au bord `bord`.
        public static Vector3 VersLExterieur(BordDeLEnclos bord)
        {
            switch (bord)
            {
                case BordDeLEnclos.Nord: return Vector3.forward;
                case BordDeLEnclos.Est: return Vector3.right;
                case BordDeLEnclos.Sud: return Vector3.back;
                default: return Vector3.left;
            }
        }

        // Les corps des bords que des murets habillent : chaque enfant de la racine des bords qui n'est pas une porte, avec sa
        // boîte.
        public static List<(Transform corps, Bounds boite)> CorpsDesBords(Transform bords)
        {
            var corps = new List<(Transform, Bounds)>();
            foreach (Transform enfant in bords)
            {
                if (enfant.GetComponentInChildren<Porte>(true) != null) continue;
                Assert.That(PoseurDuDecor.BoiteDuCorps(enfant, out var boite), Is.True, enfant.name + " n'a pas de corps : la couverture ne se juge pas");
                corps.Add((enfant, boite));
            }
            return corps;
        }

        // Les fautes de la couverture des bords par les murets posés : chaque corps des bords qui n'est pas une porte est
        // couvert sur toute sa longueur, bout à bout, par les tronçons posés sur lui, chacun du bord que le pivot donne, sa face
        // intérieure sur celle du corps et épaissi vers l'extérieur ; aucun tronçon ne mord sur une porte. Sans tronçon, ou
        // sans corps à couvrir, une faute.
        public static List<string> FautesDeLaCouverture(PoseurDuDecor poseur)
        {
            var fautes = new List<string>();
            Assert.That(poseur.bords, Is.Not.Null, "le poseur n'a pas de bords : la couverture ne se juge pas");
            if (poseur.Murets.Count == 0) fautes.Add("aucun muret n'est posé");
            var pivot = poseur.salle.transform.position;
            var corpsDesBords = CorpsDesBords(poseur.bords);
            if (corpsDesBords.Count == 0) fautes.Add("aucun corps des bords à couvrir : la couverture ne prouve rien");
            foreach (var (corps, boite) in corpsDesBords)
            {
                var bord = BordDuCorps(boite, pivot);
                bool leLongDeX = boite.size.x >= boite.size.z;
                var siens = poseur.Murets.Where(m => m.corps == corps).Select(m => (muret: m, emprise: Emprise(m)))
                    .OrderBy(e => leLongDeX ? e.emprise.center.x : e.emprise.center.z).ToList();
                float atteint = leLongDeX ? boite.min.x : boite.min.z;
                float fin = leLongDeX ? boite.max.x : boite.max.z;
                foreach (var (muret, emprise) in siens)
                {
                    if (muret.bord != bord) fautes.Add(corps.name + ", " + muret.objet.name + " : il se dit du bord " + muret.bord + " au lieu de " + bord);
                    float debut = leLongDeX ? emprise.min.x : emprise.min.z;
                    if (debut > atteint + TOLERANCE_M) fautes.Add(corps.name + " : un jour sans muret de " + atteint.ToString("0.00") + " à " + debut.ToString("0.00"));
                    atteint = Mathf.Max(atteint, leLongDeX ? emprise.max.x : emprise.max.z);

                    var dehors = VersLExterieur(bord);
                    // La face intérieure de l'emprise, et celle du corps, le long de la direction vers l'extérieur.
                    float faceDuMuret = Vector3.Dot(dehors, emprise.center) - Vector3.Dot(Abs(dehors), emprise.extents);
                    float faceDuCorps = Vector3.Dot(dehors, boite.center) - Vector3.Dot(Abs(dehors), boite.extents);
                    if (Mathf.Abs(faceDuMuret - faceDuCorps) > TOLERANCE_M)
                        fautes.Add(corps.name + ", " + muret.objet.name + " : sa face intérieure n'est pas sur celle du bord (" + faceDuMuret.ToString("0.000") + " pour " + faceDuCorps.ToString("0.000") + ")");
                }
                if (atteint < fin - TOLERANCE_M) fautes.Add(corps.name + " : il n'est pas couvert de " + atteint.ToString("0.00") + " à " + fin.ToString("0.00"));
            }
            foreach (var porte in poseur.bords.GetComponentsInChildren<Porte>(true))
            {
                Assert.That(PoseurDuDecor.BoiteDuCorps(porte.transform, out var boiteDeLaPorte), Is.True, porte.name + " n'a pas de corps");
                var aPlatDeLaPorte = Rect.MinMaxRect(boiteDeLaPorte.min.x + TOLERANCE_M, boiteDeLaPorte.min.z + TOLERANCE_M, boiteDeLaPorte.max.x - TOLERANCE_M, boiteDeLaPorte.max.z - TOLERANCE_M);
                foreach (var muret in poseur.Murets)
                {
                    var e = Emprise(muret);
                    if (Rect.MinMaxRect(e.min.x, e.min.z, e.max.x, e.max.z).Overlaps(aPlatDeLaPorte)) fautes.Add(muret.objet.name + " : il mord sur " + porte.name);
                }
            }
            return fautes;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        // Les collisions des murets posés.
        public static List<string> FautesDesCollisionsDesMurets(PoseurDuDecor poseur)
        {
            var collisions = poseur.RacineDesMurets != null ? poseur.RacineDesMurets.GetComponentsInChildren<Collider>(true) : new Collider[0];
            return collisions.Select(c => c.name + " : un muret a une collision").ToList();
        }

        // Les murets du côté de la caméra (le bord dont l'extérieur va dans le sens de l'écart de la caméra au héros) dont
        // le haut rendu passe `hauteurAuPlus` au-dessus du sol `niveauDuSol`. Rend aussi le nombre de murets jugés.
        public static List<string> FautesDeLaHauteurCoteCamera(PoseurDuDecor poseur, Vector3 ecart, float niveauDuSol, float hauteurAuPlus, out int juges)
        {
            var fautes = new List<string>();
            juges = 0;
            var aPlat = new Vector3(ecart.x, 0, ecart.z);
            foreach (var muret in poseur.Murets)
            {
                if (!(Vector3.Dot(VersLExterieur(muret.bord), aPlat) > 0)) continue;
                juges++;
                if (!HabilleurStudio.Bornes(muret.objet.gameObject, out var bornes))
                {
                    fautes.Add(muret.objet.name + " : il n'a aucun rendu");
                    continue;
                }
                float haut = bornes.max.y - niveauDuSol;
                if (haut > hauteurAuPlus + TOLERANCE_M)
                    fautes.Add(muret.objet.name + " (bord " + muret.bord + ", du côté de la caméra) : il monte à " + haut.ToString("0.00") + " m, au-dessus de " + hauteurAuPlus.ToString("0.00") + " m");
            }
            return fautes;
        }

        // Les murets du côté de la caméra dont le rendu sort de la boîte du corps du bord qu'ils habillent : plus haut que
        // lui, plus loin vers l'extérieur, en deçà de sa face intérieure, ou au-delà de ses bouts. Un muret qui tient dans
        // cette boîte ne cache aucun point du sol jouable que le bord ne cachait déjà. Rend aussi le nombre de murets jugés.
        public static List<string> FautesDesMuretsHorsDeLeurCorps(PoseurDuDecor poseur, Vector3 ecart, out int juges)
        {
            var fautes = new List<string>();
            juges = 0;
            var aPlat = new Vector3(ecart.x, 0, ecart.z);
            foreach (var muret in poseur.Murets)
            {
                if (!(Vector3.Dot(VersLExterieur(muret.bord), aPlat) > 0)) continue;
                juges++;
                Assert.That(PoseurDuDecor.BoiteDuCorps(muret.corps, out var corps), Is.True, muret.corps.name + " n'a pas de corps");
                if (!HabilleurStudio.Bornes(muret.objet.gameObject, out var bornes))
                {
                    fautes.Add(muret.objet.name + " : il n'a aucun rendu");
                    continue;
                }
                if (bornes.min.x < corps.min.x - TOLERANCE_M || bornes.max.x > corps.max.x + TOLERANCE_M
                    || bornes.min.z < corps.min.z - TOLERANCE_M || bornes.max.z > corps.max.z + TOLERANCE_M || bornes.max.y > corps.max.y + TOLERANCE_M)
                    fautes.Add(muret.objet.name + " (bord " + muret.bord + ", du côté de la caméra) : son rendu " + bornes.min.ToString("F2") + " – " + bornes.max.ToString("F2")
                        + " sort de la boîte de " + muret.corps.name + " " + corps.min.ToString("F2") + " – " + corps.max.ToString("F2"));
            }
            return fautes;
        }

        // Les murets qui passent entre la caméra et le centre du héros, où qu'il se tienne sur le sol jouable : le sol réduit
        // aux faces intérieures des corps des bords et au rayon `rayon` du héros, en grille de `PAS_DE_LA_GRILLE_M`, le centre
        // à la hauteur `hauteurDuCentre`, la caméra à `ecart` de lui. Rend aussi le nombre de places jugées.
        public static List<string> FautesDuHerosCacheParUnMuret(PoseurDuDecor poseur, Vector3 ecart, float hauteurDuCentre, float rayon, out int places)
        {
            var fautes = new List<string>();
            places = 0;
            var pivot = poseur.salle.transform.position;
            float xMin = float.NegativeInfinity, xMax = float.PositiveInfinity, zMin = float.NegativeInfinity, zMax = float.PositiveInfinity;
            foreach (var (_, boite) in CorpsDesBords(poseur.bords))
            {
                switch (BordDuCorps(boite, pivot))
                {
                    case BordDeLEnclos.Nord: zMax = Mathf.Min(zMax, boite.min.z); break;
                    case BordDeLEnclos.Sud: zMin = Mathf.Max(zMin, boite.max.z); break;
                    case BordDeLEnclos.Est: xMax = Mathf.Min(xMax, boite.min.x); break;
                    default: xMin = Mathf.Max(xMin, boite.max.x); break;
                }
            }
            if (float.IsInfinity(xMin) || float.IsInfinity(xMax) || float.IsInfinity(zMin) || float.IsInfinity(zMax))
            {
                fautes.Add("les bords ne ferment pas le sol sur ses quatre côtés : la vue ne se juge pas");
                return fautes;
            }
            var bornesDesMurets = new List<(string nom, Bounds bornes)>();
            foreach (var muret in poseur.Murets)
                if (HabilleurStudio.Bornes(muret.objet.gameObject, out var b)) bornesDesMurets.Add((muret.objet.name, b));
            var vus = new HashSet<string>();
            for (float x = xMin + rayon; x <= xMax - rayon + TOLERANCE_M; x += PAS_DE_LA_GRILLE_M)
                for (float z = zMin + rayon; z <= zMax - rayon + TOLERANCE_M; z += PAS_DE_LA_GRILLE_M)
                {
                    places++;
                    var centre = new Vector3(x, hauteurDuCentre, z);
                    var camera = centre + ecart;
                    var vers = centre - camera;
                    float longueur = vers.magnitude;
                    var rayonDeVue = new Ray(camera, vers / longueur);
                    foreach (var (nom, b) in bornesDesMurets)
                        if (b.IntersectRay(rayonDeVue, out float distance) && distance < longueur - TOLERANCE_M && vus.Add(nom))
                            fautes.Add(nom + " : il cache le centre du héros posé en " + centre.ToString("F1"));
                }
            return fautes;
        }

        // Le rayon du corps du héros de la scène.
        static float RayonDuHeros(ControleDuHeros heros)
        {
            var corps = heros.GetComponent<CharacterController>();
            Assert.That(corps, Is.Not.Null, "le héros de la scène n'a pas de corps : son rayon ne se lit pas");
            return corps.radius;
        }

        // Rouge d'abord : la salle du départ, posée par le poseur de la scène, porte ses murets. Ils couvrent les quatre bords
        // sur toute leur longueur, sauf les portes, sans collision ; du côté de la caméra, aucun ne monte au-dessus de la
        // hauteur permise ; aucun ne cache le centre du héros, où qu'il se tienne. Les rendus des bords s'éteignent, leurs
        // corps restent, et le sol prend la matière de l'enclos ; la halte, sans enclos, rend les bords et le sol.
        [Test]
        public void LesMuretsDeLaPremiereSalleHabillentSesBordsSansChangerLeJeu()
        {
            DansLaScene(scene =>
            {
                var poseur = Unique<PoseurDuDecor>(scene);
                var decor = poseur.decor;
                Assert.That(decor, Is.SameAs(DecorDesSallesTests.DecorLivre()), "le poseur de la scène n'a pas le décor livré");
                var racineDesBords = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Bords");
                Assert.That(poseur.bords, Is.Not.Null.And.SameAs(racineDesBords != null ? racineDesBords.transform : null), "le poseur n'a pas les bords de la scène");
                var racineDuSol = scene.GetRootGameObjects().FirstOrDefault(o => o.name == "Sol");
                Assert.That(poseur.sol, Is.Not.Null.And.SameAs(racineDuSol != null ? racineDuSol.GetComponent<Renderer>() : null), "le poseur n'a pas le sol de la scène");
                var lecture = Lire(scene);
                var heros = Unique<ControleDuHeros>(scene);
                var matiereDuSol = poseur.sol.sharedMaterial;
                var corps = CorpsDesBords(poseur.bords);
                var rendusDesBords = corps.SelectMany(c => c.corps.GetComponentsInChildren<Renderer>(true)).ToList();
                var collisionsDesBords = corps.SelectMany(c => c.corps.GetComponentsInChildren<Collider>(true)).ToList();
                Assert.That(rendusDesBords.All(r => r.enabled), Is.True, "un bord est éteint avant la pose : le test ne prouve rien");

                string depart = decor.salleDuDepart;
                Assert.That(poseur.Poser(depart), Is.True, "le décor de la salle du départ ne se pose pas");
                var enclos = decor.EnclosDe(depart);
                Assert.That(poseur.EnclosPose, Is.SameAs(enclos), "l'enclos de la salle du départ n'est pas posé");
                Assert.That(poseur.Murets.Count, Is.LessThanOrEqualTo(decor.muretsAuPlus), "plus de murets que le plafond");
                var fautes = new List<string>();
                fautes.AddRange(FautesDeLaCouverture(poseur));
                fautes.AddRange(FautesDesCollisionsDesMurets(poseur));
                float niveauDuSol = MarchandDeLaHalte.SolDe(poseur.salle);
                fautes.AddRange(FautesDeLaHauteurCoteCamera(poseur, lecture.ecart, niveauDuSol, decor.hauteurDUnMuretCoteCameraAuPlus, out int juges));
                Assert.That(juges, Is.GreaterThan(0), "aucun muret du côté de la caméra : la hauteur ne se juge pas");
                fautes.AddRange(FautesDesMuretsHorsDeLeurCorps(poseur, lecture.ecart, out int dansLeCorps));
                Assert.That(dansLeCorps, Is.EqualTo(juges), "les murets du côté de la caméra ne sont pas tous jugés dans leur corps");
                fautes.AddRange(FautesDuHerosCacheParUnMuret(poseur, lecture.ecart, heros.transform.position.y, RayonDuHeros(heros), out int places));
                Assert.That(places, Is.GreaterThan(0), "aucune place du héros jugée : la vue ne prouve rien");
                Assert.That(fautes, Is.Empty, "les murets de la salle du départ ne tiennent pas la règle :\n" + string.Join("\n", fautes));
                TestContext.WriteLine("haut rendu des murets livrés : " + string.Join(", ", new[] { BordDeLEnclos.Nord, BordDeLEnclos.Est, BordDeLEnclos.Sud, BordDeLEnclos.Ouest }
                    .Select(b => b + " " + HautDesMurets(poseur, b, niveauDuSol).ToString("0.00") + " m (boîte " + poseur.Murets.Where(m => m.bord == b).Select(m => m.boite.y).DefaultIfEmpty(-1).Max().ToString("0.00") + " m)")));

                Assert.That(rendusDesBords.Where(r => r.enabled).Select(r => r.name), Is.Empty, "la forme simple d'un bord reste allumée sous les murets");
                Assert.That(collisionsDesBords.Where(c => !c.enabled).Select(c => c.name), Is.Empty, "le corps d'un bord s'éteint sous les murets : il n'arrêterait plus le héros");
                Assert.That(poseur.sol.sharedMaterial, Is.SameAs(enclos.matiereDuSol), "le sol n'a pas la matière de l'enclos");

                Assert.That(poseur.Poser(DecorDesSalles.HALTE), Is.True);
                Assert.That(poseur.EnclosPose, Is.Null, "la halte a un enclos");
                Assert.That(poseur.Murets, Is.Empty, "des murets restent à la halte");
                Assert.That(poseur.RacineDesMurets, Is.Null, "la racine des murets reste à la halte");
                Assert.That(rendusDesBords.Where(r => !r.enabled).Select(r => r.name), Is.Empty, "un bord reste éteint à la halte");
                Assert.That(poseur.sol.sharedMaterial, Is.SameAs(matiereDuSol), "le sol ne reprend pas sa matière à la halte");
            });
        }

        // L'écart toléré entre la hauteur rendue d'un muret et celle que la donnée donne à son bord.
        const float ECART_DE_HAUTEUR_DU_MURET_M = 0.05f;
        // L'écart relatif toléré entre une proportion du gabarit du muret et celle de son modèle.
        const float ECART_DE_PROPORTION_DU_MURET = 0.05f;

        // Les murets dont le haut rendu, au-dessus du sol `niveauDuSol`, s'écarte de plus de `ECART_DE_HAUTEUR_DU_MURET_M`
        // de la hauteur que la donnée donne à leur bord (la hauteur du gabarit fois la taille du bord), et les bords sans
        // muret. Rend aussi le nombre de murets jugés.
        public static List<string> FautesDeLaHauteurDesMurets(PoseurDuDecor poseur, DecorDesSalles decor, float niveauDuSol, out int juges)
        {
            var fautes = new List<string>();
            juges = 0;
            var gabarit = decor.GabaritDe(FormesDuDecor.CLE_MURET);
            var enclos = poseur.EnclosPose;
            if (gabarit == null || enclos == null)
            {
                fautes.Add("aucun enclos posé ou aucun gabarit de muret : la hauteur ne se juge pas");
                return fautes;
            }
            foreach (var bord in DecorDesSalles.BORDS)
            {
                float voulue = gabarit.hauteur * DecorDesSalles.TailleDuBord(enclos, bord);
                var siens = poseur.Murets.Where(m => m.bord == bord).ToList();
                if (siens.Count == 0) fautes.Add("aucun muret au bord " + bord);
                foreach (var muret in siens)
                {
                    juges++;
                    if (!HabilleurStudio.Bornes(muret.objet.gameObject, out var bornes))
                    {
                        fautes.Add(muret.objet.name + " : il n'a aucun rendu");
                        continue;
                    }
                    float haut = bornes.max.y - niveauDuSol;
                    if (Mathf.Abs(haut - voulue) > ECART_DE_HAUTEUR_DU_MURET_M)
                        fautes.Add(muret.objet.name + " (bord " + bord + ") : il monte à " + haut.ToString("0.00") + " m, la donnée lui donne " + voulue.ToString("0.00") + " m");
                }
            }
            return fautes;
        }

        // Les proportions du gabarit du muret qui s'écartent de plus de `ECART_DE_PROPORTION_DU_MURET` de celles du modèle de
        // taille `modele` (longueur en x, hauteur, épaisseur en z) : sa longueur et son épaisseur rapportées à sa hauteur.
        public static List<string> FautesDesProportionsDuMuret(GabaritDUneCle gabarit, Vector3 modele)
        {
            var fautes = new List<string>();
            if (gabarit == null || !(gabarit.hauteur > 0) || !(modele.y > 0))
            {
                fautes.Add("aucun gabarit ou aucun modèle de muret mesurable : les proportions ne se jugent pas");
                return fautes;
            }
            void Juger(string quoi, float duGabarit, float duModele)
            {
                if (!(Mathf.Abs(duGabarit / duModele - 1) <= ECART_DE_PROPORTION_DU_MURET))
                    fautes.Add("le gabarit du muret a une " + quoi + " de " + duGabarit.ToString("0.000") + " fois sa hauteur, le modèle " + duModele.ToString("0.000"));
            }
            Juger("longueur", gabarit.cote / gabarit.hauteur, modele.x / modele.y);
            Juger("épaisseur", gabarit.epaisseur / gabarit.hauteur, modele.z / modele.y);
            return fautes;
        }

        // La taille des bornes du modèle sous la clé `cle` du catalogue, posé à l'origine ; zéro sans modèle ou sans rendu.
        static Vector3 TailleDuModele(CatalogueDesAssetsStudio catalogue, string cle)
        {
            var modele = catalogue != null ? catalogue.ModeleObjet(cle) : null;
            if (modele == null) return Vector3.zero;
            var instance = Object.Instantiate(modele);
            try
            {
                instance.transform.position = Vector3.zero;
                return HabilleurStudio.Bornes(instance, out var bornes) ? bornes.size : Vector3.zero;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // Rouge d'abord : les murets livrés de la salle du départ, avec le vrai catalogue de la scène, montent sur chaque bord
        // à la hauteur que la donnée donne à ce bord, à `ECART_DE_HAUTEUR_DU_MURET_M` près ; chacun porte le modèle du
        // catalogue. Le gabarit livré a les proportions du modèle ; un gabarit forgé aux mesures d'avant (2 × 0,5 × 0,6 m)
        // est vu.
        [Test]
        public void LesMuretsDeChaqueBordMontentALaHauteurDeLaDonnee()
        {
            DansLaScene(scene =>
            {
                var poseur = Unique<PoseurDuDecor>(scene);
                var decor = poseur.decor;
                Assert.That(decor, Is.SameAs(DecorDesSallesTests.DecorLivre()), "le poseur de la scène n'a pas le décor livré");
                var modele = TailleDuModele(poseur.catalogue, FormesDuDecor.CLE_MURET);
                Assert.That(modele.y, Is.GreaterThan(0), "le catalogue de la scène n'a pas de modèle de muret : l'essai ne prouve rien");
                Assert.That(poseur.Poser(decor.salleDuDepart), Is.True, "le décor de la salle du départ ne se pose pas");
                Assert.That(poseur.Murets.All(m => m.objet.Find(HabilleurStudio.NOM_MODELE) != null), Is.True, "un muret ne porte pas le modèle du catalogue : l'essai ne prouve rien");
                float sol = MarchandDeLaHalte.SolDe(poseur.salle);
                var hauteur = FautesDeLaHauteurDesMurets(poseur, decor, sol, out int juges);
                Assert.That(juges, Is.GreaterThan(0), "aucun muret jugé : l'essai ne prouve rien");
                Assert.That(hauteur, Is.Empty, "les murets ne montent pas à la hauteur de la donnée :\n" + string.Join("\n", hauteur));
                TestContext.WriteLine("modèle du muret : " + modele.ToString("F3") + " ; haut rendu des murets : "
                    + string.Join(", ", DecorDesSalles.BORDS.Select(b => b + " " + HautDesMurets(poseur, b, sol).ToString("0.00") + " m (" + poseur.Murets.Count(m => m.bord == b) + " tronçons)")));

                var proportions = FautesDesProportionsDuMuret(decor.GabaritDe(FormesDuDecor.CLE_MURET), modele);
                Assert.That(proportions, Is.Empty, "le gabarit livré n'a pas les proportions du modèle :\n" + string.Join("\n", proportions));
                var ancien = new GabaritDUneCle { cle = FormesDuDecor.CLE_MURET, cote = 2, hauteur = 0.6f, epaisseur = 0.5f };
                Assert.That(FautesDesProportionsDuMuret(ancien, modele), Is.Not.Empty, "un gabarit de 2 × 0,5 × 0,6 m passe pour avoir les proportions du modèle");
            });
        }

        // Un muret plus bas que la donnée est vu par le contrôle de la hauteur : les murets livrés posés, la donnée jugée
        // demande au sud des murets plus hauts de 0,3 m.
        [Test]
        public void UnMuretQuiNeMontePasALaHauteurDeLaDonneeEstVu()
        {
            var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
            try
            {
                DansLaScene(scene =>
                {
                    var poseur = Unique<PoseurDuDecor>(scene);
                    poseur.decor = forge;
                    Assert.That(poseur.Poser(forge.salleDuDepart), Is.True);
                    float sol = MarchandDeLaHalte.SolDe(poseur.salle);
                    Assert.That(FautesDeLaHauteurDesMurets(poseur, forge, sol, out _), Is.Empty, "les murets livrés ne tiennent pas la hauteur : l'essai ne prouve rien");
                    var enclos = forge.EnclosDe(forge.salleDuDepart);
                    enclos.tailleSud += 0.3f / forge.GabaritDe(FormesDuDecor.CLE_MURET).hauteur;
                    var fautes = FautesDeLaHauteurDesMurets(poseur, forge, sol, out _);
                    Assert.That(fautes, Has.Some.Contains("bord Sud"), "un muret plus bas que la donnée passe :\n" + string.Join("\n", fautes));
                    Assert.That(fautes, Has.None.Contains("bord Nord"), "un bord à sa hauteur est vu comme faux");
                });
            }
            finally
            {
                Object.DestroyImmediate(forge);
            }
        }

        // Une copie de `source` sans modèle sous la clé `cle` : la clé y garde sa forme simple. Sans source, un catalogue
        // vide. L'appelant détruit la copie.
        public static CatalogueDesAssetsStudio CatalogueSansModele(CatalogueDesAssetsStudio source, string cle)
        {
            var copie = source != null ? Object.Instantiate(source) : ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            copie.objets.RemoveAll(o => string.Equals(o.cle, cle, System.StringComparison.OrdinalIgnoreCase));
            return copie;
        }

        // Le plus bas des hauts rendus des tronçons posés au bord `bord`, au-dessus du sol `niveauDuSol` ; -1 si aucun n'a
        // de rendu.
        public static float HautDesMurets(PoseurDuDecor poseur, BordDeLEnclos bord, float niveauDuSol)
        {
            float haut = float.PositiveInfinity;
            foreach (var muret in poseur.Murets)
                if (muret.bord == bord && HabilleurStudio.Bornes(muret.objet.gameObject, out var bornes))
                    haut = Mathf.Min(haut, bornes.max.y - niveauDuSol);
            return float.IsInfinity(haut) ? -1 : haut;
        }

        // La hauteur du muret sud forgé.
        const float HAUTEUR_DU_MURET_FORGE_M = 3f;

        // Un enclos forgé dont le muret sud monte à `HAUTEUR_DU_MURET_FORGE_M`, posé sans modèle au catalogue pour remplir
        // sa boîte, sa hauteur rendue mesurée d'abord : du côté de la caméra, il passe la hauteur permise, sort de la boîte
        // de son bord et cache le centre du héros ; les trois contrôles le voient.
        [Test]
        public void UnMuretForgeA3MAuSudEstVu()
        {
            var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
            CatalogueDesAssetsStudio sansMuret = null;
            try
            {
                var enclos = forge.EnclosDe(forge.salleDuDepart);
                enclos.tailleSud = HAUTEUR_DU_MURET_FORGE_M / forge.GabaritDe(FormesDuDecor.CLE_MURET).hauteur;
                DansLaScene(scene =>
                {
                    var poseur = Unique<PoseurDuDecor>(scene);
                    poseur.decor = forge;
                    sansMuret = CatalogueSansModele(poseur.catalogue, FormesDuDecor.CLE_MURET);
                    poseur.catalogue = sansMuret;
                    var lecture = Lire(scene);
                    var heros = Unique<ControleDuHeros>(scene);
                    Assert.That(poseur.Poser(forge.salleDuDepart), Is.True);
                    Assert.That(poseur.Murets.Where(m => m.bord == BordDeLEnclos.Sud), Is.Not.Empty, "aucun muret au sud : l'essai ne prouve rien");
                    float haut = HautDesMurets(poseur, BordDeLEnclos.Sud, MarchandDeLaHalte.SolDe(poseur.salle));
                    Assert.That(haut, Is.GreaterThanOrEqualTo(HAUTEUR_DU_MURET_FORGE_M - TOLERANCE_M),
                        "le muret sud forgé ne monte qu'à " + haut.ToString("0.00") + " m au lieu de " + HAUTEUR_DU_MURET_FORGE_M.ToString("0.00") + " m : l'essai ne prouve rien");
                    var hauteur = FautesDeLaHauteurCoteCamera(poseur, lecture.ecart, MarchandDeLaHalte.SolDe(poseur.salle), forge.hauteurDUnMuretCoteCameraAuPlus, out _);
                    Assert.That(hauteur, Has.Some.Contains("bord Sud"), "un muret sud de 3 m passe le contrôle de la hauteur :\n" + string.Join("\n", hauteur));
                    Assert.That(hauteur, Has.None.Contains("bord Nord").And.None.Contains("bord Est"), "un muret qui n'est pas du côté de la caméra est jugé comme s'il l'était");
                    var horsDuCorps = FautesDesMuretsHorsDeLeurCorps(poseur, lecture.ecart, out _);
                    Assert.That(horsDuCorps, Has.Some.Contains("bord Sud"), "un muret sud de 3 m tient dans la boîte de son bord :\n" + string.Join("\n", horsDuCorps));
                    var vue = FautesDuHerosCacheParUnMuret(poseur, lecture.ecart, heros.transform.position.y, RayonDuHeros(heros), out _);
                    Assert.That(vue, Has.Some.Contains("il cache le centre du héros"), "un muret sud de 3 m passe le contrôle de la vue :\n" + string.Join("\n", vue));
                });
            }
            finally
            {
                Object.DestroyImmediate(forge);
                if (sansMuret != null) Object.DestroyImmediate(sansMuret);
            }
        }
    }
}
