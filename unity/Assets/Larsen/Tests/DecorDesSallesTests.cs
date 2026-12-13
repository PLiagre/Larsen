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

        // La salle la plus chargée du décor livré est celle qui a le plus de places (puis le plus de feux, puis la première
        // de la donnée) ; une autre salle qui reçoit une place de plus la dépasse.
        [Test]
        public void LaSalleLaPlusChargeeEstCelleQuiALePlusDePlaces()
        {
            var decor = DecorLivre();
            string nom = MesureDeLaCadence.SalleLaPlusChargee(decor);
            var attendue = decor.salles.OrderByDescending(s => s.places.Length).ThenByDescending(Feux).First();
            Assert.That(nom, Is.EqualTo(attendue.salle));
            Assert.That(decor.salles.Max(s => s.places.Length), Is.EqualTo(decor.DecorDe(nom).places.Length), "la salle rendue n'a pas le plus de places");

            var copie = Copie();
            int plus = copie.DecorDe(nom).places.Length;
            var autre = copie.salles.First(s => s.salle != nom && s.places.Length < plus);
            autre.places = Enumerable.Range(0, plus + 1).Select(_ => Cloner(autre.places[0])).ToArray();
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(copie), Is.EqualTo(autre.salle), "une salle qui a une place de plus n'est pas la plus chargée");
        }

        // À places égales, le plus de feux départage ; à feux égaux, la première de la donnée.
        [Test]
        public void ALEgaliteDePlacesLePlusDeFeuxPuisLOrdreDeLaDonneeDepartagent()
        {
            var copie = Copie();
            PlaceDuDecor Tertre() => new PlaceDuDecor { cle = FormesDuDecor.CLE_TERTRE, x = 0, z = 0, angle = 0, taille = 1 };
            PlaceDuDecor Feu() => new PlaceDuDecor { cle = FormesDuDecor.CLE_FEU, x = 0, z = 0, angle = 0, taille = 1 };
            copie.salles = new[]
            {
                new DecorDUneSalle { salle = "a", places = new[] { Tertre(), Tertre() } },
                new DecorDUneSalle { salle = "b", places = new[] { Tertre(), Feu() } },
                new DecorDUneSalle { salle = "c", places = new[] { Tertre(), Feu() } },
            };
            Assert.That(MesureDeLaCadence.SalleLaPlusChargee(copie), Is.EqualTo("b"));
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
    //     de la run.
    public class DecorDesSallesEnSceneTests : RunEnSceneEnEssai
    {
        const float TOLERANCE_M = 1e-3f;

        PoseurDuDecor poseur;

        public override void Setup()
        {
            base.Setup();
            poseur = Poser(new GameObject("Poseur d'essai")).AddComponent<PoseurDuDecor>();
            poseur.decor = DecorDesSallesTests.DecorLivre();
            poseur.salle = salle;
            poseur.run = run;
            poseur.boss = boss;
            poseur.Actualiser();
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
    // Les contrôles sont des fonctions qui rendent leurs fautes, prouvées sur un tertre forgé posé sur le sol, puis sur un
    // tertre forgé haut, hors des bords, devant la caméra au sud-ouest : elles savent échouer.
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
        // sud-ouest, ne coupe pas le sol mais cache le sol à la caméra, et c'est vu.
        [Test]
        public void UnTertreForgeSurLeSolOuDevantLaCameraEstVu()
        {
            var forge = Object.Instantiate(DecorDesSallesTests.DecorLivre());
            try
            {
                var gabarit = forge.GabaritDe(FormesDuDecor.CLE_TERTRE);
                gabarit.hauteur = 6;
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
                    var lecture = Lire(scene);

                    Assert.That(poseur.Poser("tertre sur le sol"), Is.True);
                    Assert.That(FautesDuSol(poseur, lecture.arene, "tertre sur le sol"), Is.Not.Empty, "un tertre sur le sol passe le contrôle du sol");

                    Assert.That(poseur.Poser("tertre devant la caméra"), Is.True);
                    Assert.That(FautesDuSol(poseur, lecture.arene, "tertre devant la caméra"), Is.Empty, "le tertre forgé devant la caméra coupe le sol : l'essai ne prouve rien");
                    Assert.That(FautesDesCollisions(poseur, "tertre devant la caméra"), Is.Empty);
                    var vue = FautesDeLaVue(poseur, lecture, "tertre devant la caméra");
                    Assert.That(vue, Has.Some.Contains("il cache le sol"), "un tertre haut devant la caméra passe le contrôle de la vue :\n" + string.Join("\n", vue));
                });
            }
            finally
            {
                Object.DestroyImmediate(forge);
            }
        }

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
    }
}
