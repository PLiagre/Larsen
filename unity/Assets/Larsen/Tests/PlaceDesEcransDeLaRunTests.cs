using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La place des écrans de la run, aux quatre résolutions du jeu, avec le héros et la caméra de la première scène :
    //   - Les mots au-dessus des deux portes, placés par `MotsDesPortes.Placer`, le héros au seuil (devant le milieu des
    //     deux portes) puis à sa place de départ, la caméra posée comme celle du héros la pose : ils ne couvrent ni le héros
    //     ni le disque de sol autour de lui, ni la Vie, l'Ultime, la rangée du combo, les cases, le compteur de la bourse ou
    //     le bandeau, ne se couvrent pas l'un l'autre et ne sortent pas de l'écran. Au seuil, les deux ont leur place : un
    //     échantillon vide échoue. La fonction qui liste les fautes est celle de la carte et des cases, pure : un mot posé
    //     sur la Vie, sur le héros ou hors de l'écran est vu fautif.
    //   - Le mot de la porte du boss, seule porte ouverte à la troisième halte (la première porte de la salle), placé par
    //     `MotsDesPortes.Placer` à 1280 × 720 : il a une place et ne coupe aucun rectangle de l'interface ni aucune zone que
    //     les autres mots évitent. La fonction qui liste les rectangles coupés est pure : un mot décalé sur la bourse est
    //     vu, une liste vide ou un mot sans place échoue.
    //   - La barre du boss, à 1280 × 720, ne coupe aucun rectangle de l'interface de la run, bourse et cases comprises ; la
    //     même fonction la juge : une barre décalée sur la bourse est vue, une liste vide ou une barre sans taille échoue.
    //   - L'étal de la halte, posé comme le marchand le pose (`MarchandDeLaHalte.Places`), le héros à sa place de départ
    //     puis devant chaque objet : chaque forme projetée se voit dans l'écran, sous aucun écran (carte comprise), et ne
    //     couvre pas le héros ; à la place de départ, pas non plus le disque autour de lui. Un objet posé sur la Vie, la
    //     carte, la bourse, le héros ou hors de l'écran est vu fautif.
    //   - La veilleuse de la halte et son feu, posés comme le marchand les pose (`VeilleuseDeLaHalte.PlaceDuFeu`,
    //     `PlaceDeLaVeilleuse`), le héros à sa place de départ puis devant chaque objet : ni la boîte du feu (celle de son
    //     gabarit) ni celle de la veilleuse (les bornes du corps livré, sans dépendre de son regard) ne recouvrent à l'écran un
    //     objet de l'étal ni la carte du butin. Une veilleuse posée sur un objet ou sur la carte est vue fautive.
    //   - Les pierres des contraintes, posées comme elles se posent (`PierresDesContraintes.Places`), le héros à sa place de
    //     départ : chaque pierre se voit en entier dans l'écran, sous aucun écran (carte comprise), sans couvrir le héros
    //     ni, à l'œil, les deux cercles (ses coins suivis le long du regard jusqu'au sol restent hors d'eux) ;
    //     au sol, aucune ne coupe les deux cercles, le mannequin, la place de départ, l'étal ni la borne des lieux, ni n'est à
    //     portée dès la place de départ. Une pierre posée sur un de ces obstacles est vue fautive.
    //   - La borne des lieux, posée comme elle se pose (`BorneDesLieux.Place`), le héros à sa place de départ : sa forme entière
    //     (fût et tête, huit coins) se voit en entier dans l'écran, sous aucun écran (carte comprise), sans couvrir le héros
    //     ni, à l'œil, les deux cercles ; au sol, son carré ne coupe ni les deux cercles, ni le mannequin, ni la place de
    //     départ, ni l'étal, ni aucune pierre, elle n'est pas à portée dès la place de départ et aucune pierre n'est à portée en
    //     même temps qu'elle (à plus de deux fois `rayonDuButin`). Une borne posée sur un de ces obstacles, au pied d'un cercle
    //     ou contre une pierre est vue fautive. Sa carte, au plus long nom de lieu du fichier de run, tient dans sa place.
    //   - `Placer` est prouvée seule, sur de petits rectangles : le centre sur le point, ramené dans l'écran à la marge, descendu
    //     sous l'interface, faux quand rien ne tient.
    //   - L'écran de fin est un écran modal au milieu de l'image, comme celui de la mort : il couvre le héros, on ne lui
    //     demande pas le contraire. Son panneau tient dans l'écran, et ses lignes tiennent dans son panneau, avec ou sans la
    //     rangée des objets gardés, que ses réglages du butin lui donnent entre le meilleur combo et le bouton.
    //   - Le voile du passage : sa toile est strictement sous celle de chaque écran de l'interface de la run (la vie, l'ultime, le
    //     combo, les cases, la bourse, le bandeau, la barre du boss, le panneau des commandes, les mots des portes, les repères
    //     au bord), l'ordre de chacune lu sur la toile qu'il fabrique ; elle ne reçoit aucune entrée, et hors d'un passage
    //     elle n'est ni fabriquée ni allumée. Un voile au-dessus d'une jauge, ou une liste d'écrans vide, est vu fautif.
    // Les rectangles viennent des fonctions de leurs écrans, sur les réglages livrés.
    public class PlaceDesEcransDeLaRunTests
    {
        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuButin butin;
        ReglagesDeLaRun reglagesDeLaRun;
        ReglagesDeLEnnemi ennemi;
        ReglagesDuBoss reglagesDuBoss;
        int emplacements;

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            ennemi = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(ennemi, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            reglagesDuBoss = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(PlaceDeLaBarreDuBossTests.CHEMIN_DES_REGLAGES_DU_BOSS);
            Assert.That(reglagesDuBoss, Is.Not.Null, "les réglages du boss ne sont pas à " + PlaceDeLaBarreDuBossTests.CHEMIN_DES_REGLAGES_DU_BOSS);
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            emplacements = Butin.Lire(texte.text).Emplacements.Count;
        }

        [TearDown]
        public void Ranger()
        {
            Object.DestroyImmediate(reglagesDuHeros);
            Object.DestroyImmediate(temps);
            Object.DestroyImmediate(couches);
        }

        // Les zones qu'un mot ne couvre jamais : la Vie, l'Ultime, le bandeau, la rangée du combo, les cases et le compteur
        // de la bourse.
        List<(string nom, Rect zone)> ZonesAEviter(int largeur, int hauteur)
        {
            var zones = CompteurDuComboTests.ZonesDuHaut(reglagesDuHeros, largeur, hauteur);
            zones.Add(("la rangée du combo", CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, hauteur)));
            zones.Add(("les cases", EmplacementsDuHeros.Rectangle(butin, reglagesDuHeros, couches, emplacements, hauteur)));
            zones.Add(("le compteur de la bourse", BourseDuHeros.Rectangle(reglagesDeLaRun, butin, reglagesDuHeros, couches, emplacements, hauteur)));
            return zones;
        }

        List<Rect> InterfaceDeLEcran(int largeur, int hauteur) =>
            ReperesAuBord.RectanglesDeLInterface(reglagesDuHeros, couches, butin, emplacements, largeur, hauteur, reglagesDeLaRun);

        // Joue `verifier` sur la première scène, le héros posé au seuil (devant le milieu des deux portes) ou à sa place de
        // départ, la caméra à son écart de la scène : un héros et une caméra copiés, pour que la scène n'en soit pas touchée.
        internal void SurLaScene(int largeur, int hauteur, bool auSeuil, Action<Camera, ControleDeLaSalle, Vector2, List<Vector2>> verifier)
        {
            SurLaScene(largeur, hauteur, (salle, seuil, depart) =>
            {
                if (!auSeuil) return depart;
                var point = seuil.PointDuSeuil();
                point.y = depart.y;
                return point;
            }, (vue, salle, depart, pivot, autour) => verifier(vue, salle, pivot, autour));
        }

        // Joue `verifier` sur la première scène, le héros posé où `placer` le dit d'après la salle, le seuil et sa place de
        // départ, la caméra à son écart de la scène : un héros et une caméra copiés, pour que la scène n'en soit pas touchée.
        internal void SurLaScene(int largeur, int hauteur, Func<ControleDeLaSalle, ButinDuSeuil, Vector3, Vector3> placer, Action<Camera, ControleDeLaSalle, Vector3, Vector2, List<Vector2>> verifier)
        {
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var camera = CompteurDuComboTests.Premier<Camera>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var salle = CompteurDuComboTests.Premier<ControleDeLaSalle>(scene);
                var seuil = CompteurDuComboTests.Premier<ButinDuSeuil>(scene);
                var depart = heros.transform.position;
                var ou = placer(salle, seuil, depart);
                var copie = Object.Instantiate(heros.gameObject);
                var vue = new GameObject("Caméra d'essai").AddComponent<Camera>();
                try
                {
                    copie.transform.position = ou;
                    var herosCopie = copie.GetComponent<ControleDuHeros>();
                    vue.CopyFrom(camera);
                    vue.transform.rotation = camera.transform.rotation;
                    vue.transform.position = ou + (camera.transform.position - depart);
                    var (pivot, autour) = CompteurDuComboTests.PointsAutourDuHeros(vue, herosCopie, PanneauDesCommandes.BorneDuSol(ennemi, herosCopie.Corps.radius), largeur, hauteur);
                    Assert.That(pivot.x, Is.InRange(largeur / 3f, largeur * 2 / 3f), "le héros n'est pas au tiers central de la largeur : la projection est fausse");
                    Assert.That(pivot.y, Is.InRange(hauteur / 3f, hauteur * 2 / 3f), "le héros n'est pas au tiers central de la hauteur : la projection est fausse");
                    verifier(vue, salle, depart, pivot, autour);
                }
                finally
                {
                    Object.DestroyImmediate(copie);
                    Object.DestroyImmediate(vue.gameObject);
                }
            });
        }

        // Le point d'écran au-dessus de la porte `battant`, comme le fait `MotsDesPortes` : son centre relevé de
        // `hauteurDesMots`.
        internal Vector2 PointDuMot(Camera vue, Porte battant, int largeur, int hauteur)
        {
            var point = battant.transform.position + Vector3.up * reglagesDeLaRun.hauteurDesMots;
            Assert.That(vue.worldToCameraMatrix.MultiplyPoint(point).z, Is.LessThan(-vue.nearClipPlane), "la porte " + battant.name + " est derrière la caméra");
            return PanneauDesCommandes.PointALEcran(vue, largeur, hauteur, point);
        }

        // Les mots qui se couvrent l'un l'autre.
        static List<string> Recouvrements(IReadOnlyList<Rect> places)
        {
            var fautes = new List<string>();
            for (int i = 0; i < places.Count; i++)
                for (int j = i + 1; j < places.Count; j++)
                    if (places[i].Overlaps(places[j])) fautes.Add("le mot " + i + " " + places[i] + " passe sur le mot " + j + " " + places[j]);
            return fautes;
        }

        // Les places des mots des deux portes ; une porte sans place n'a pas de mot.
        internal List<Rect> PlacesDesMots(Camera vue, ControleDeLaSalle salle, int largeur, int hauteur)
        {
            var interfaceDeLEcran = InterfaceDeLEcran(largeur, hauteur);
            var places = new List<Rect>();
            foreach (var battant in new[] { salle.porte, salle.secondePorte })
            {
                Assert.That(battant, Is.Not.Null, "la salle de la scène n'a pas ses deux portes");
                if (MotsDesPortes.Placer(PointDuMot(vue, battant, largeur, hauteur), reglagesDeLaRun, interfaceDeLEcran, largeur, hauteur, out var place)) places.Add(place);
            }
            return places;
        }

        // ------------------------------- les mots des portes

        [TestCase(1280, 720, TestName = "LesMotsNeCouvrentRien_1280x720")]
        [TestCase(1600, 900, TestName = "LesMotsNeCouvrentRien_1600x900")]
        [TestCase(1920, 1080, TestName = "LesMotsNeCouvrentRien_1920x1080")]
        [TestCase(1280, 800, TestName = "LesMotsNeCouvrentRien_1280x800_SteamDeck")]
        public void LesMotsNeCouvrentNiLeHerosNiLeDisqueNiLInterfaceNiLUnLAutreAuSeuilEtAuDepart(int largeur, int hauteur)
        {
            Assert.That(reglagesDeLaRun.largeurDUnMot, Is.GreaterThan(0), "un mot n'a pas de largeur : la preuve ne prouve rien");
            Assert.That(reglagesDeLaRun.hauteurDUnMot, Is.GreaterThan(0), "un mot n'a pas de hauteur : la preuve ne prouve rien");
            foreach (bool auSeuil in new[] { true, false })
            {
                string ou = auSeuil ? "le héros au seuil" : "le héros à sa place de départ";
                SurLaScene(largeur, hauteur, auSeuil, (vue, salle, pivot, autour) =>
                {
                    var places = PlacesDesMots(vue, salle, largeur, hauteur);
                    if (auSeuil) Assert.That(places, Has.Count.EqualTo(2), "au seuil, un mot n'a pas trouvé sa place à " + largeur + " × " + hauteur);
                    var zones = ZonesAEviter(largeur, hauteur);
                    var fautes = new List<string>();
                    for (int i = 0; i < places.Count; i++)
                        fautes.AddRange(PlaceDeLaCarteEtDesCasesTests.Fautes("le mot " + i, places[i], zones, pivot, autour, largeur, hauteur));
                    fautes.AddRange(Recouvrements(places));
                    Assert.That(fautes, Is.Empty, ou + ", à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
                });
            }
        }

        // Rouge d'abord : un mot posé sur la Vie, sur les cases, sur le compteur de la bourse, sur le héros ou hors de l'écran,
        // un disque sans point et deux mots l'un sur l'autre sont vus fautifs ; un mot à sa place livrée ne l'est pas.
        [Test]
        public void UnMotPoseSurLaVieSurLesCasesSurLeHerosOuHorsDeLEcranEstVuFautif()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            SurLaScene(LARGEUR, HAUTEUR, true, (vue, salle, pivot, autour) =>
            {
                var zones = ZonesAEviter(LARGEUR, HAUTEUR);
                var places = PlacesDesMots(vue, salle, LARGEUR, HAUTEUR);
                Assert.That(places, Has.Count.EqualTo(2), "les mots livrés n'ont pas leur place : le test ne prouve rien");
                float largeur = places[0].width, hauteur = places[0].height;

                var livre = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", places[0], zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(livre, Is.Empty, "le mot livré est vu fautif : " + string.Join("\n", livre));

                foreach (var nom in new[] { "la Vie", "l'Ultime", "les cases", "le compteur de la bourse", "le bandeau" })
                {
                    var zone = zones.First(z => z.nom == nom).zone;
                    var dessus = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", new Rect(zone.x, zone.y, largeur, hauteur), zones, pivot, autour, LARGEUR, HAUTEUR);
                    Assert.That(dessus.Any(f => f.Contains(nom)), Is.True, "un mot posé sur " + nom + " n'est pas vu : " + string.Join("\n", dessus));
                }

                var surLeHeros = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", new Rect(pivot.x - largeur / 2, pivot.y - hauteur / 2, largeur, hauteur), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLeHeros.Any(f => f.Contains("héros") || f.Contains("cercle")), Is.True, "un mot posé sur le héros n'est pas vu : " + string.Join("\n", surLeHeros));

                var dehors = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", new Rect(LARGEUR - largeur / 2, places[0].y, largeur, hauteur), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(dehors.Any(f => f.Contains("sort de l'écran")), Is.True, "un mot qui sort de l'écran n'est pas vu : " + string.Join("\n", dehors));

                var sansDisque = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", places[0], zones, pivot, new List<Vector2>(), LARGEUR, HAUTEUR);
                Assert.That(sansDisque, Is.Not.Empty, "un disque sans point passe : le contrôle ne prouve rien");

                var superposes = new[] { places[0], new Rect(places[0].x + largeur / 2, places[0].y, largeur, hauteur) };
                Assert.That(Recouvrements(superposes), Is.Not.Empty, "deux mots l'un sur l'autre ne sont pas vus");
                Assert.That(Recouvrements(places), Is.Empty, "les mots livrés se couvrent");
            });
        }

        // ------------------------------- la porte du boss et sa barre

        // Les rectangles que `rect` coupe : ceux de `aEviter` qu'il chevauche. Une liste vide est une faute, et un rectangle sans
        // taille aussi : la preuve ne prouve rien.
        static List<string> RectanglesCoupes(string quoi, Rect rect, IReadOnlyList<Rect> aEviter)
        {
            var fautes = new List<string>();
            if (aEviter == null || aEviter.Count == 0)
            {
                fautes.Add("aucun rectangle d'interface à éviter : la preuve ne prouve rien");
                return fautes;
            }
            if (!(rect.width > 0) || !(rect.height > 0))
            {
                fautes.Add(quoi + " n'a pas de place " + rect + " : la preuve ne prouve rien");
                return fautes;
            }
            for (int i = 0; i < aEviter.Count; i++)
                if (rect.Overlaps(aEviter[i])) fautes.Add(quoi + " " + rect + " coupe le rectangle " + i + " de l'interface " + aEviter[i]);
            return fautes;
        }

        // À la troisième halte, la run ne propose qu'une porte, vers le boss : c'est la première porte de la salle. Son mot est
        // placé par `Placer` comme tout mot de porte, sur les rectangles de l'interface de la run et les zones que les autres
        // mots évitent.
        [Test]
        public void LeMotDeLaPorteDuBossALaTroisiemeHalteALaPlaceEtNeCoupeAucunRectangleDeLInterface()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            Assert.That(reglagesDeLaRun.largeurDUnMot, Is.GreaterThan(0), "un mot n'a pas de largeur : la preuve ne prouve rien");
            Assert.That(reglagesDeLaRun.hauteurDUnMot, Is.GreaterThan(0), "un mot n'a pas de hauteur : la preuve ne prouve rien");
            Assert.That(MotsDesPortes.Mot(PorteDeRun.VersLeBoss), Is.EqualTo(MotsDesPortes.MOT_DU_BOSS), "la porte du boss ne dit pas « boss »");
            SurLaScene(LARGEUR, HAUTEUR, true, (vue, salle, pivot, autour) =>
            {
                Assert.That(salle.porte, Is.Not.Null, "la salle de la scène n'a pas de première porte");
                var interfaceDeLEcran = InterfaceDeLEcran(LARGEUR, HAUTEUR);
                Assert.That(interfaceDeLEcran, Has.Count.GreaterThanOrEqualTo(6), "l'interface n'a pas tous ses rectangles : la preuve ne prouve rien");
                var aEviter = interfaceDeLEcran.Concat(ZonesAEviter(LARGEUR, HAUTEUR).Select(z => z.zone)).ToList();

                Assert.That(MotsDesPortes.Placer(PointDuMot(vue, salle.porte, LARGEUR, HAUTEUR), reglagesDeLaRun, interfaceDeLEcran, LARGEUR, HAUTEUR, out var place), Is.True,
                    "le mot de la porte du boss n'a pas de place à " + LARGEUR + " × " + HAUTEUR);
                var fautes = RectanglesCoupes("le mot de la porte du boss", place, aEviter);
                Assert.That(fautes, Is.Empty, "à " + LARGEUR + " × " + HAUTEUR + " :\n" + string.Join("\n", fautes));

                // Rouge d'abord : le même mot décalé sur la bourse est vu, une liste vide ou un mot sans place échoue.
                var bourse = BourseDuHeros.Rectangle(reglagesDeLaRun, butin, reglagesDuHeros, couches, emplacements, HAUTEUR);
                var surLaBourse = RectanglesCoupes("le mot de la porte du boss", new Rect(bourse.x, bourse.y, place.width, place.height), aEviter);
                Assert.That(surLaBourse, Is.Not.Empty, "un mot de la porte du boss posé sur la bourse n'est pas vu");
                Assert.That(RectanglesCoupes("le mot de la porte du boss", place, new List<Rect>()), Is.Not.Empty, "une liste vide passe : le contrôle ne prouve rien");
                Assert.That(RectanglesCoupes("le mot de la porte du boss", Rect.zero, aEviter), Is.Not.Empty, "un mot sans place passe : le contrôle ne prouve rien");
            });
            // Le héros entre dans la halte à sa place de départ : là aussi, le mot qui trouve sa place ne coupe rien ; sans
            // place, il se cache et la porte garde son losange au bord.
            SurLaScene(LARGEUR, HAUTEUR, false, (vue, salle, pivot, autour) =>
            {
                var interfaceDeLEcran = InterfaceDeLEcran(LARGEUR, HAUTEUR);
                var aEviter = interfaceDeLEcran.Concat(ZonesAEviter(LARGEUR, HAUTEUR).Select(z => z.zone)).ToList();
                if (!MotsDesPortes.Placer(PointDuMot(vue, salle.porte, LARGEUR, HAUTEUR), reglagesDeLaRun, interfaceDeLEcran, LARGEUR, HAUTEUR, out var place)) return;
                var fautes = RectanglesCoupes("le mot de la porte du boss", place, aEviter);
                Assert.That(fautes, Is.Empty, "le héros à sa place de départ, à " + LARGEUR + " × " + HAUTEUR + " :\n" + string.Join("\n", fautes));
            });
        }

        // La barre du boss, au bas de l'écran pendant le combat, ne coupe aucun rectangle de l'interface de la run : la Vie,
        // l'Ultime, la rangée du combo, les cases, la bourse, le bandeau et le rappel du panneau.
        [Test]
        public void LaBarreDuBossNeCoupeAucunRectangleDeLInterfaceDeLaRunBourseEtCasesComprises()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            Assert.That(reglagesDuBoss.largeurDeLaBarre, Is.GreaterThan(0), "la barre n'a pas de largeur : la preuve ne prouve rien");
            Assert.That(reglagesDuBoss.hauteurDeLaBarre, Is.GreaterThan(0), "la barre n'a pas de hauteur : la preuve ne prouve rien");
            var interfaceDeLEcran = InterfaceDeLEcran(LARGEUR, HAUTEUR);
            Assert.That(interfaceDeLEcran, Has.Count.GreaterThanOrEqualTo(6), "l'interface n'a pas tous ses rectangles : la preuve ne prouve rien");
            var bourse = BourseDuHeros.Rectangle(reglagesDeLaRun, butin, reglagesDuHeros, couches, emplacements, HAUTEUR);
            var cases = EmplacementsDuHeros.Rectangle(butin, reglagesDuHeros, couches, emplacements, HAUTEUR);
            Assert.That(interfaceDeLEcran, Does.Contain(bourse), "la bourse n'est pas dans l'interface de la run : la preuve ne prouve rien");
            Assert.That(interfaceDeLEcran, Does.Contain(cases), "les cases ne sont pas dans l'interface de la run : la preuve ne prouve rien");

            var barre = BarreDuBoss.Rectangle(reglagesDuBoss, LARGEUR, HAUTEUR);
            var fautes = RectanglesCoupes("la barre du boss", barre, interfaceDeLEcran);
            Assert.That(fautes, Is.Empty, "à " + LARGEUR + " × " + HAUTEUR + " :\n" + string.Join("\n", fautes));

            // Rouge d'abord : la même barre décalée sur la bourse, ou sur les cases, est vue ; une liste vide ou une barre sans taille échoue.
            Assert.That(RectanglesCoupes("la barre du boss", new Rect(bourse.x, bourse.y, barre.width, barre.height), interfaceDeLEcran), Is.Not.Empty, "une barre posée sur la bourse n'est pas vue");
            Assert.That(RectanglesCoupes("la barre du boss", new Rect(cases.x, cases.y, barre.width, barre.height), interfaceDeLEcran), Is.Not.Empty, "une barre posée sur les cases n'est pas vue");
            Assert.That(RectanglesCoupes("la barre du boss", barre, new List<Rect>()), Is.Not.Empty, "une liste vide passe : le contrôle ne prouve rien");
            Assert.That(RectanglesCoupes("la barre du boss", Rect.zero, interfaceDeLEcran), Is.Not.Empty, "une barre sans taille passe : le contrôle ne prouve rien");
        }

        // ------------------------------- l'étal de la halte

        // Devant un objet, le héros est à `rayonDuButin` moins ce pas de sa place, venu de sa place de départ.
        const float PAS_DANS_LE_RAYON = 0.3f;

        // Les places de l'étal de la scène, posées comme le marchand les pose à la halte : un objet par emplacement du butin.
        internal List<Vector3> PlacesDeLEtal(ControleDeLaSalle salle, Vector3 depart) =>
            MarchandDeLaHalte.Places(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle), emplacements);

        // Où se tient le héros : à sa place de départ (`devant` négatif), ou devant la place `devant`, à portée, venu de sa
        // place de départ.
        internal Vector3 PlaceDuHeros(ControleDeLaSalle salle, Vector3 depart, int devant)
        {
            if (devant < 0) return depart;
            var vers = MarchandDeLaHalte.VersLesPortes(depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart));
            var ou = PlacesDeLEtal(salle, depart)[devant] - vers * (butin.rayonDuButin - PAS_DANS_LE_RAYON);
            ou.y = depart.y;
            return ou;
        }

        // Le rectangle d'écran de la forme posée sur `place` : les huit coins du cube de `tailleDeLObjet`, son centre à
        // `hauteurDeLObjet` du sol, projetés par la caméra.
        internal Rect RectangleDUneForme(Camera vue, Vector3 place, int largeur, int hauteur)
        {
            var centre = place + Vector3.up * butin.hauteurDeLObjet;
            float demi = butin.tailleDeLObjet / 2;
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                    foreach (int sz in new[] { -1, 1 })
                    {
                        var coin = centre + new Vector3(sx, sy, sz) * demi;
                        Assert.That(vue.worldToCameraMatrix.MultiplyPoint(coin).z, Is.LessThan(-vue.nearClipPlane), "un objet de l'étal est derrière la caméra");
                        var point = PanneauDesCommandes.PointALEcran(vue, largeur, hauteur, coin);
                        xMin = Mathf.Min(xMin, point.x);
                        yMin = Mathf.Min(yMin, point.y);
                        xMax = Mathf.Max(xMax, point.x);
                        yMax = Mathf.Max(yMax, point.y);
                    }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        // Les zones qu'un objet de l'étal ne passe jamais sous : celles des mots, et la carte du butin, qui se montre devant
        // un objet.
        List<(string nom, Rect zone)> ZonesSurLEtal(int largeur, int hauteur)
        {
            var zones = ZonesAEviter(largeur, hauteur);
            zones.Add(("la carte", CarteDuButin.Rectangle(butin, largeur, hauteur)));
            return zones;
        }

        // Le héros à sa place de départ, puis devant chaque objet de l'étal : chaque objet se voit dans l'écran, sous aucun
        // écran (la Vie, l'Ultime, le bandeau, la rangée du combo, les cases, la bourse, la carte), et ne couvre pas le
        // héros. À la place de départ, il ne couvre pas non plus le disque de sol autour de lui ; devant un objet, le héros
        // est par construction à portée, donc l'objet dans son disque : seuls le héros, ses pieds et sa tête comptent.
        [TestCase(1280, 720, TestName = "LEtalNeCouvreRien_1280x720")]
        [TestCase(1600, 900, TestName = "LEtalNeCouvreRien_1600x900")]
        [TestCase(1920, 1080, TestName = "LEtalNeCouvreRien_1920x1080")]
        [TestCase(1280, 800, TestName = "LEtalNeCouvreRien_1280x800_SteamDeck")]
        public void LEtalSeVoitSousAucunEcranEtNeCouvrePasLeHerosAuDepartEtDevantChaqueObjet(int largeur, int hauteur)
        {
            Assert.That(emplacements, Is.GreaterThan(0), "le butin n'a aucun emplacement : la preuve ne prouve rien");
            Assert.That(reglagesDeLaRun.distanceDeLEtal, Is.GreaterThan(0), "l'étal n'a pas de distance : la preuve ne prouve rien");
            int verifies = 0;
            for (int devant = -1; devant < emplacements; devant++)
            {
                int ici = devant;
                string ou = ici < 0 ? "le héros à sa place de départ" : "le héros devant l'objet " + ici;
                SurLaScene(largeur, hauteur, (salle, seuil, depart) => PlaceDuHeros(salle, depart, ici), (vue, salle, depart, pivot, autour) =>
                {
                    var places = PlacesDeLEtal(salle, depart);
                    Assert.That(places, Has.Count.EqualTo(emplacements));
                    var cercle = ici < 0 ? autour : autour.Take(2).ToList();
                    var zones = ZonesSurLEtal(largeur, hauteur);
                    var fautes = new List<string>();
                    for (int i = 0; i < places.Count; i++)
                    {
                        fautes.AddRange(PlaceDeLaCarteEtDesCasesTests.Fautes("l'objet " + i + " de l'étal", RectangleDUneForme(vue, places[i], largeur, hauteur), zones, pivot, cercle, largeur, hauteur));
                        verifies++;
                    }
                    Assert.That(fautes, Is.Empty, ou + ", à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
                });
            }
            Assert.That(verifies, Is.EqualTo(emplacements * (emplacements + 1)), "toutes les places n'ont pas été vues : la preuve ne prouve rien");
        }

        // Rouge d'abord : un objet de l'étal posé sur la Vie, sur la carte, sur le compteur de la bourse, sur le héros ou hors
        // de l'écran est vu fautif ; à sa place livrée, il ne l'est pas.
        [Test]
        public void UnObjetDeLEtalPoseSurLaVieSurLaCarteSurLeHerosOuHorsDeLEcranEstVuFautif()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            SurLaScene(LARGEUR, HAUTEUR, (salle, seuil, depart) => depart, (vue, salle, depart, pivot, autour) =>
            {
                var zones = ZonesSurLEtal(LARGEUR, HAUTEUR);
                var livre = RectangleDUneForme(vue, PlacesDeLEtal(salle, depart)[0], LARGEUR, HAUTEUR);
                Assert.That(livre.width, Is.GreaterThan(0), "l'objet livré n'a pas de taille à l'écran : le test ne prouve rien");
                var aSaPlace = PlaceDeLaCarteEtDesCasesTests.Fautes("l'objet", livre, zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(aSaPlace, Is.Empty, "l'objet livré est vu fautif : " + string.Join("\n", aSaPlace));

                foreach (var nom in new[] { "la Vie", "la carte", "le compteur de la bourse" })
                {
                    var zone = zones.First(z => z.nom == nom).zone;
                    var dessus = PlaceDeLaCarteEtDesCasesTests.Fautes("l'objet", new Rect(zone.x, zone.y, livre.width, livre.height), zones, pivot, autour, LARGEUR, HAUTEUR);
                    Assert.That(dessus.Any(f => f.Contains(nom)), Is.True, "un objet posé sur " + nom + " n'est pas vu : " + string.Join("\n", dessus));
                }

                var surLeHeros = PlaceDeLaCarteEtDesCasesTests.Fautes("l'objet", new Rect(pivot.x - livre.width / 2, pivot.y - livre.height / 2, livre.width, livre.height), zones, pivot, autour.Take(2).ToList(), LARGEUR, HAUTEUR);
                Assert.That(surLeHeros.Any(f => f.Contains("héros")), Is.True, "un objet posé sur le héros n'est pas vu : " + string.Join("\n", surLeHeros));

                var dehors = PlaceDeLaCarteEtDesCasesTests.Fautes("l'objet", new Rect(LARGEUR - livre.width / 2, livre.y, livre.width, livre.height), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(dehors.Any(f => f.Contains("sort de l'écran")), Is.True, "un objet qui sort de l'écran n'est pas vu : " + string.Join("\n", dehors));
            });
        }

        // ------------------------------- la veilleuse de la halte

        // Le rectangle d'écran des points `coins` du monde, projetés par la caméra ; chacun est devant elle.
        Rect RectangleDesCoins(Camera vue, IEnumerable<Vector3> coins, string quoi, int largeur, int hauteur)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            int nombre = 0;
            foreach (var coin in coins)
            {
                Assert.That(vue.worldToCameraMatrix.MultiplyPoint(coin).z, Is.LessThan(-vue.nearClipPlane), quoi + " est derrière la caméra");
                var point = PanneauDesCommandes.PointALEcran(vue, largeur, hauteur, coin);
                xMin = Mathf.Min(xMin, point.x);
                yMin = Mathf.Min(yMin, point.y);
                xMax = Mathf.Max(xMax, point.x);
                yMax = Mathf.Max(yMax, point.y);
                nombre++;
            }
            Assert.That(nombre, Is.EqualTo(8), quoi + " n'a pas ses huit coins : la preuve ne prouve rien");
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        // Les huit coins d'une boîte debout sur le sol en `place`, de demi-côté `demiCote` le long des axes du rang, de
        // `haut` de hauteur, son bas à `bas` sous la hauteur de `place`.
        static IEnumerable<Vector3> CoinsDUneBoite((Vector3 long_, Vector3 travers) axes, Vector3 place, float demiCote, float bas, float haut)
        {
            foreach (int sx in new[] { -1, 1 })
                foreach (float hauteur in new[] { bas, bas + haut })
                    foreach (int sz in new[] { -1, 1 })
                        yield return place + axes.long_ * (sx * demiCote) + Vector3.up * hauteur + axes.travers * (sz * demiCote);
        }

        // Le rectangle d'écran du feu de la halte posé à sa place livrée : la boîte du gabarit du feu du décor livré (côté et
        // hauteur à taille 1), debout sur le sol, tournée vers les portes comme le marchand la tourne.
        internal Rect RectangleDuFeu(Camera vue, ControleDeLaSalle salle, Vector3 depart, int largeur, int hauteur)
        {
            var gabarit = DecorDesSallesTests.DecorLivre().GabaritDe(FormesDuDecor.CLE_FEU);
            Assert.That(gabarit, Is.Not.Null, "le décor livré n'a pas de gabarit pour " + FormesDuDecor.CLE_FEU);
            Assert.That(gabarit.cote, Is.GreaterThan(0), "le gabarit du feu n'a pas de côté : la preuve ne prouve rien");
            Assert.That(gabarit.hauteur, Is.GreaterThan(0), "le gabarit du feu n'a pas de hauteur : la preuve ne prouve rien");
            var place = VeilleuseDeLaHalte.PlaceDuFeu(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle));
            return RectangleDesCoins(vue, CoinsDUneBoite(AxesDUnePierre(salle, depart), place, gabarit.cote / 2, 0, gabarit.hauteur), "le feu", largeur, hauteur);
        }

        // Le rectangle d'écran de la veilleuse posée à sa place livrée : le corps livré, instancié et posé là, détruit ensuite ;
        // une boîte qui ne dépend pas de son regard (elle se tourne en jeu), centrée sur sa place, de demi-côté le rayon du
        // cercle au sol qui contient ses bornes tournées, du bas au haut de ses bornes en hauteur.
        internal Rect RectangleDeLaVeilleuse(Camera vue, ControleDeLaSalle salle, Vector3 depart, int largeur, int hauteur)
        {
            var corps = AssetDatabase.LoadAssetAtPath<CorpsDeLaVeilleuse>(CorpsDeLaVeilleuseAuBuild.CHEMIN);
            Assert.That(corps, Is.Not.Null, CorpsDeLaVeilleuseAuBuild.CHEMIN + " ne se charge pas");
            Assert.That(corps.corps, Is.Not.Null, "le corps de la veilleuse n'a pas de modèle");
            var place = VeilleuseDeLaHalte.PlaceDeLaVeilleuse(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle));
            var instance = Object.Instantiate(corps.corps, place, Quaternion.identity);
            try
            {
                Assert.That(HabilleurStudio.Bornes(instance, out var bornes), Is.True, "le corps de la veilleuse n'a aucun rendu : la preuve ne prouve rien");
                // Le rayon, à plat, du cercle qui contient ses bornes quel que soit son regard : de sa place au centre des
                // bornes, plus la demi-diagonale de leur rectangle au sol.
                float demi = new Vector2(bornes.center.x - place.x, bornes.center.z - place.z).magnitude + new Vector2(bornes.extents.x, bornes.extents.z).magnitude;
                Assert.That(demi, Is.GreaterThan(0), "le corps de la veilleuse n'a pas de largeur : la preuve ne prouve rien");
                Assert.That(bornes.size.y, Is.GreaterThan(0), "le corps de la veilleuse n'a pas de hauteur : la preuve ne prouve rien");
                var axes = (Vector3.right, Vector3.forward);
                return RectangleDesCoins(vue, CoinsDUneBoite(axes, place, demi, bornes.min.y - place.y, bornes.size.y), "la veilleuse", largeur, hauteur);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // Les zones nommées que `rectangle` recouvre : une phrase par zone, qui nomme `quoi` et la zone. Vide quand il n'en
        // recouvre aucune. Une fonction pure.
        static List<string> FautesDeRecouvrement(string quoi, Rect rectangle, IEnumerable<(string nom, Rect zone)> aNePasCouvrir)
        {
            var fautes = new List<string>();
            foreach (var (nom, zone) in aNePasCouvrir)
                if (rectangle.Overlaps(zone)) fautes.Add(quoi + " " + rectangle + " recouvre " + nom + " " + zone);
            return fautes;
        }

        // Les rectangles que ni la veilleuse ni son feu ne recouvrent : chaque objet de l'étal, et la carte du butin.
        List<(string nom, Rect zone)> ZonesDeLaVeilleuse(Camera vue, ControleDeLaSalle salle, Vector3 depart, int largeur, int hauteur)
        {
            var zones = new List<(string nom, Rect zone)>();
            var places = PlacesDeLEtal(salle, depart);
            for (int i = 0; i < places.Count; i++) zones.Add(("l'objet " + i + " de l'étal", RectangleDUneForme(vue, places[i], largeur, hauteur)));
            zones.Add(("la carte", CarteDuButin.Rectangle(butin, largeur, hauteur)));
            return zones;
        }

        // Le héros à sa place de départ, puis devant chaque objet de l'étal : ni le feu ni la veilleuse ne recouvrent un objet
        // de l'étal ni la carte du butin qui se montre devant lui.
        [TestCase(1280, 720, TestName = "LaVeilleuseNeCouvreRien_1280x720")]
        [TestCase(1600, 900, TestName = "LaVeilleuseNeCouvreRien_1600x900")]
        [TestCase(1920, 1080, TestName = "LaVeilleuseNeCouvreRien_1920x1080")]
        [TestCase(1280, 800, TestName = "LaVeilleuseNeCouvreRien_1280x800_SteamDeck")]
        public void LaVeilleuseEtSonFeuNeCouvrentNiLEtalNiLaCarte(int largeur, int hauteur)
        {
            Assert.That(emplacements, Is.GreaterThan(0), "le butin n'a aucun emplacement : la preuve ne prouve rien");
            int verifies = 0;
            for (int devant = -1; devant < emplacements; devant++)
            {
                int ici = devant;
                string ou = ici < 0 ? "le héros à sa place de départ" : "le héros devant l'objet " + ici;
                SurLaScene(largeur, hauteur, (salle, seuil, depart) => PlaceDuHeros(salle, depart, ici), (vue, salle, depart, pivot, autour) =>
                {
                    var zones = ZonesDeLaVeilleuse(vue, salle, depart, largeur, hauteur);
                    Assert.That(zones, Has.Count.EqualTo(emplacements + 1));
                    var feu = RectangleDuFeu(vue, salle, depart, largeur, hauteur);
                    var veilleuse = RectangleDeLaVeilleuse(vue, salle, depart, largeur, hauteur);
                    if (largeur == 1600) TestContext.WriteLine(ou + " à 1600 × 900 : le feu " + feu + ", la veilleuse " + veilleuse);
                    Assert.That(feu.width, Is.GreaterThan(0), "le feu n'a pas de taille à l'écran : la preuve ne prouve rien");
                    Assert.That(veilleuse.width, Is.GreaterThan(0), "la veilleuse n'a pas de taille à l'écran : la preuve ne prouve rien");
                    var fautes = FautesDeRecouvrement("le feu", feu, zones);
                    fautes.AddRange(FautesDeRecouvrement("la veilleuse", veilleuse, zones));
                    verifies += 2 * zones.Count;
                    Assert.That(fautes, Is.Empty, ou + ", à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
                });
            }
            Assert.That(verifies, Is.EqualTo(2 * (emplacements + 1) * (emplacements + 1)), "toutes les places n'ont pas été vues : la preuve ne prouve rien");
        }

        // Rouge d'abord : la veilleuse à sa place livrée ne recouvre rien ; sa boîte d'écran déplacée sur l'objet 0 de l'étal,
        // puis sur la carte, est vue fautive, et la faute nomme l'objet ou la carte.
        [Test]
        public void UneVeilleusePoseeSurUnObjetOuSurLaCarteEstVueFautive()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            SurLaScene(LARGEUR, HAUTEUR, (salle, seuil, depart) => depart, (vue, salle, depart, pivot, autour) =>
            {
                var zones = ZonesDeLaVeilleuse(vue, salle, depart, LARGEUR, HAUTEUR);
                var livree = RectangleDeLaVeilleuse(vue, salle, depart, LARGEUR, HAUTEUR);
                Assert.That(livree.width, Is.GreaterThan(0), "la veilleuse livrée n'a pas de taille à l'écran : le test ne prouve rien");
                var aSaPlace = FautesDeRecouvrement("la veilleuse", livree, zones);
                Assert.That(aSaPlace, Is.Empty, "la veilleuse livrée est vue fautive : " + string.Join("\n", aSaPlace));

                foreach (var nom in new[] { "l'objet 0 de l'étal", "la carte" })
                {
                    var zone = zones.First(z => z.nom == nom).zone;
                    var dessus = new Rect(zone.center - livree.size / 2, livree.size);
                    var fautes = FautesDeRecouvrement("la veilleuse", dessus, zones);
                    Assert.That(fautes.Any(f => f.Contains(nom)), Is.True, "une veilleuse posée sur " + nom + " n'est pas vue : " + string.Join("\n", fautes));
                }
                Assert.That(FautesDeRecouvrement("la veilleuse", livree, new List<(string nom, Rect zone)>()), Is.Empty, "une liste vide fait des fautes");
            });
        }

        // ------------------------------- les pierres des contraintes

        // Le nombre de contraintes du fichier de run du jeu : une pierre par contrainte.
        static int NombreDeContraintes()
        {
            var plan = PlanDeRun.LireFichier(System.IO.Path.Combine(Application.dataPath, "Larsen", "Run", "RunDuJeu.txt"));
            Assert.That(plan.Contraintes.Count, Is.GreaterThan(0), "le fichier de run du jeu ne déclare aucune contrainte : la preuve ne prouve rien");
            return plan.Contraintes.Count;
        }

        // Les places des pierres devant le cercle de la scène, posées comme les pierres les posent.
        internal List<Vector3> PlacesDesPierres(ControleDeLaSalle salle, Vector3 depart, int nombre) =>
            PierresDesContraintes.Places(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle), nombre);

        // Les trois axes d'une pierre : le long du rang, debout, en travers du rang (vers les portes).
        static (Vector3 long_, Vector3 travers) AxesDUnePierre(ControleDeLaSalle salle, Vector3 depart)
        {
            var vers = MarchandDeLaHalte.VersLesPortes(depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart));
            return (Vector3.Cross(Vector3.up, vers), vers);
        }

        // Le rectangle d'écran de la pierre posée sur `place` : les huit coins de sa forme, debout, de sa largeur le long du
        // rang, de sa hauteur et de son épaisseur en travers, projetés par la caméra.
        internal Rect RectangleDUnePierre(Camera vue, ControleDeLaSalle salle, Vector3 depart, Vector3 place, int largeur, int hauteur)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (var coin in CoinsDUnePierre(AxesDUnePierre(salle, depart), place))
            {
                Assert.That(vue.worldToCameraMatrix.MultiplyPoint(coin).z, Is.LessThan(-vue.nearClipPlane), "une pierre est derrière la caméra");
                var point = PanneauDesCommandes.PointALEcran(vue, largeur, hauteur, coin);
                xMin = Mathf.Min(xMin, point.x);
                yMin = Mathf.Min(yMin, point.y);
                xMax = Mathf.Max(xMax, point.x);
                yMax = Mathf.Max(yMax, point.y);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        // Les huit coins de la forme de la pierre posée sur `place`, debout sur le sol.
        IReadOnlyList<Vector3> CoinsDUnePierre((Vector3 long_, Vector3 travers) axes, Vector3 place)
        {
            var centre = place + Vector3.up * (reglagesDeLaRun.hauteurDUnePierre / 2);
            var coins = new List<Vector3>();
            foreach (int sx in new[] { -1, 1 })
                foreach (int sy in new[] { -1, 1 })
                    foreach (int sz in new[] { -1, 1 })
                        coins.Add(centre + axes.long_ * (sx * reglagesDeLaRun.largeurDUnePierre / 2) + Vector3.up * (sy * reglagesDeLaRun.hauteurDUnePierre / 2)
                            + axes.travers * (sz * reglagesDeLaRun.epaisseurDUnePierre / 2));
            return coins;
        }

        // Les cercles que la pierre posée sur `place` couvre à l'œil : un coin de sa forme, suivi le long du regard de la
        // caméra (`regard`) jusqu'au sol de la pierre, tombe dans un cercle, à son rayon ou en deçà. Une pierre dressée devant
        // un cercle le cache ainsi par son sommet, même quand son pied est dehors. Vide quand elle n'en couvre aucun.
        List<string> CerclesCouvertsALOeil(string quoi, Vector3 regard, Vector3 place, (Vector3 long_, Vector3 travers) axes, IEnumerable<(string nom, Vector3 centre, float rayon)> cercles) =>
            CerclesCouvertsALOeil(quoi, regard, place, CoinsDUnePierre(axes, place), cercles);

        // Les cercles que la forme posée sur `place`, dont `coins` sont les huit coins, couvre à l'œil : un coin, suivi le long
        // du regard jusqu'au sol de `place`, tombe dans un cercle, à son rayon ou en deçà. Vide quand elle n'en couvre aucun.
        List<string> CerclesCouvertsALOeil(string quoi, Vector3 regard, Vector3 place, IReadOnlyList<Vector3> coins, IEnumerable<(string nom, Vector3 centre, float rayon)> cercles)
        {
            Assert.That(regard.y, Is.LessThan(0), "la caméra ne regarde pas le sol : la preuve ne prouve rien");
            Assert.That(coins, Has.Count.EqualTo(8), "la forme n'a pas ses huit coins : la preuve ne prouve rien");
            var fautes = new List<string>();
            foreach (var (nom, centre, rayon) in cercles)
            {
                float plusPres = float.MaxValue;
                foreach (var coin in coins)
                {
                    var auSol = coin + regard * ((coin.y - place.y) / -regard.y);
                    var ecart = auSol - centre;
                    ecart.y = 0;
                    plusPres = Mathf.Min(plusPres, ecart.magnitude);
                }
                if (plusPres <= rayon) fautes.Add(quoi + " couvre à l'œil " + nom + " : un coin vu au sol à " + plusPres.ToString("0.###") + " m de son centre, son rayon est " + rayon.ToString("0.###") + " m");
            }
            return fautes;
        }

        // Le héros à sa place de départ : chaque pierre se voit en entier dans l'écran, sous aucun écran (la Vie, l'Ultime, le
        // bandeau, la rangée du combo, les cases, la bourse, la carte qui se montre devant une pierre), ne couvre ni le
        // héros, ni ses pieds, ni sa tête, ni, à l'œil, le cercle de départ ou celui du boss. Les pierres se tiennent entre les deux cercles, près du héros : son disque de sol
        // couvre déjà les cercles, il n'est pas une zone qu'elles évitent.
        [TestCase(1280, 720, TestName = "LesPierresSeVoientEnEntier_1280x720")]
        [TestCase(1600, 900, TestName = "LesPierresSeVoientEnEntier_1600x900")]
        [TestCase(1920, 1080, TestName = "LesPierresSeVoientEnEntier_1920x1080")]
        [TestCase(1280, 800, TestName = "LesPierresSeVoientEnEntier_1280x800_SteamDeck")]
        public void LesPierresSeVoientEnEntierDepuisLaPlaceDeDepartSousAucunEcranSansCouvrirLeHeros(int largeur, int hauteur)
        {
            int nombre = NombreDeContraintes();
            Assert.That(reglagesDeLaRun.hauteurDUnePierre, Is.GreaterThan(0), "une pierre n'a pas de hauteur : la preuve ne prouve rien");
            int vues = 0;
            SurLaScene(largeur, hauteur, (salle, seuil, depart) => depart, (vue, salle, depart, pivot, autour) =>
            {
                var places = PlacesDesPierres(salle, depart, nombre);
                var zones = ZonesSurLEtal(largeur, hauteur);
                var boss = CompteurDuComboTests.Premier<ControleDuBoss>(salle.gameObject.scene);
                var cercles = new List<(string nom, Vector3 centre, float rayon)>
                {
                    ("le cercle de départ", salle.depart.position, salle.reglages.rayonDuDepart),
                    ("le cercle du boss", boss.cercle.position, salle.reglages.rayonDuDepart),
                };
                var axes = AxesDUnePierre(salle, depart);
                var fautes = new List<string>();
                for (int i = 0; i < places.Count; i++)
                {
                    var rectangle = RectangleDUnePierre(vue, salle, depart, places[i], largeur, hauteur);
                    Assert.That(rectangle.width, Is.GreaterThan(0), "la pierre " + i + " n'a pas de taille à l'écran : la preuve ne prouve rien");
                    fautes.AddRange(PlaceDeLaCarteEtDesCasesTests.Fautes("la pierre " + i, rectangle, zones, pivot, autour.Take(2).ToList(), largeur, hauteur));
                    fautes.AddRange(CerclesCouvertsALOeil("la pierre " + i, vue.transform.forward, places[i], axes, cercles));
                    vues++;
                }
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));

                // Rouge d'abord : une pierre posée au pied de chaque cercle, dehors au sol, le couvre à l'œil par son sommet.
                foreach (var (nom, centre, rayon) in cercles)
                {
                    var versLeCercle = new Vector3(vue.transform.forward.x, 0, vue.transform.forward.z).normalized;
                    var devant = centre - versLeCercle * (rayon + reglagesDeLaRun.epaisseurDUnePierre);
                    devant.y = places[0].y;
                    var couverts = CerclesCouvertsALOeil("une pierre devant " + nom, vue.transform.forward, devant, axes, cercles);
                    Assert.That(couverts.Any(f => f.Contains(nom)), Is.True, "une pierre dressée devant " + nom + " ne le couvre pas à l'œil : " + string.Join("\n", couverts));
                }
            });
            Assert.That(vues, Is.EqualTo(nombre), "toutes les pierres n'ont pas été vues : la preuve ne prouve rien");
        }

        // Ce qu'une pierre ne coupe jamais au sol, dans la première scène : le cercle de départ et le cercle du boss, à leur
        // rayon, le mannequin et le héros à sa place de départ, à leur corps, et chaque objet de l'étal avec son plateau. Avec
        // `avecLaBorne`, la borne des lieux aussi : son carré au sol, à son rayon circonscrit.
        List<(string nom, Vector3 centre, float rayon)> ObstaclesAuSol(ControleDeLaSalle salle, ControleDuHeros heros, ControleDuBoss boss, Mannequin mannequin, Vector3 depart, bool avecLaBorne = false)
        {
            var corps = mannequin.GetComponent<Collider>();
            Assert.That(corps, Is.Not.Null, "le mannequin n'a pas de corps");
            var etendue = corps.bounds.extents;
            Assert.That(Mathf.Max(etendue.x, etendue.z), Is.GreaterThan(0), "le corps du mannequin n'a pas de taille : la preuve ne prouve rien");
            var obstacles = new List<(string nom, Vector3 centre, float rayon)>
            {
                ("le cercle de départ", salle.depart.position, salle.reglages.rayonDuDepart),
                ("le cercle du boss", boss.cercle.position, salle.reglages.rayonDuDepart),
                ("le mannequin", mannequin.transform.position, Mathf.Max(etendue.x, etendue.z)),
                ("la place de départ", depart, heros.Corps.radius),
            };
            float demiEtal = (butin.tailleDeLObjet / 2 + reglagesDeLaRun.debordDuPlateau) * Mathf.Sqrt(2);
            var etal = PlacesDeLEtal(salle, depart);
            for (int i = 0; i < etal.Count; i++) obstacles.Add(("l'objet " + i + " de l'étal", etal[i], demiEtal));
            if (avecLaBorne) obstacles.Add(("la borne", PlaceDeLaBorne(salle, depart), DemiCoteDeLaBorne * Mathf.Sqrt(2)));
            return obstacles;
        }

        // Les obstacles que la forme au sol d'une pierre posée sur `place` coupe : la distance, à plat, du centre de chaque
        // obstacle au rectangle de la pierre (sa largeur le long du rang, son épaisseur en travers) n'est pas plus grande que
        // son rayon. Vide quand elle n'en touche aucun.
        List<string> FautesAuSol(string quoi, Vector3 place, (Vector3 long_, Vector3 travers) axes, IEnumerable<(string nom, Vector3 centre, float rayon)> obstacles) =>
            FautesAuSolDUneEmprise(quoi, place, axes, reglagesDeLaRun.largeurDUnePierre / 2, reglagesDeLaRun.epaisseurDUnePierre / 2, obstacles);

        // Les obstacles que le rectangle au sol posé sur `place`, de demi-côtés `demiLong` le long du rang et `demiTravers` en
        // travers, coupe : la distance, à plat, du centre de chaque obstacle à ce rectangle n'est pas plus grande que son rayon.
        List<string> FautesAuSolDUneEmprise(string quoi, Vector3 place, (Vector3 long_, Vector3 travers) axes, float demiLong, float demiTravers, IEnumerable<(string nom, Vector3 centre, float rayon)> obstacles)
        {
            var fautes = new List<string>();
            foreach (var (nom, centre, rayon) in obstacles)
            {
                var ecart = centre - place;
                ecart.y = 0;
                float dx = Mathf.Max(0, Mathf.Abs(Vector3.Dot(ecart, axes.long_)) - demiLong);
                float dz = Mathf.Max(0, Mathf.Abs(Vector3.Dot(ecart, axes.travers)) - demiTravers);
                float distance = Mathf.Sqrt(dx * dx + dz * dz);
                if (distance <= rayon) fautes.Add(quoi + " coupe " + nom + " : " + distance.ToString("0.###") + " m de lui, son rayon est " + rayon.ToString("0.###") + " m");
            }
            return fautes;
        }

        // Rouge d'abord : au sol de la première scène, aucune pierre ne coupe les deux cercles, le mannequin, la place de
        // départ, l'étal ni la borne des lieux, et aucune n'est à portée du héros à sa place de départ (il s'en approche pour
        // en prendre une). Une pierre posée au centre de chacun de ces obstacles est vue fautive.
        [Test]
        public void LesPierresAuSolNeCoupentNiLesCerclesNiLeMannequinNiLaPlaceDeDepartNiLEtal()
        {
            int nombre = NombreDeContraintes();
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var salle = CompteurDuComboTests.Premier<ControleDeLaSalle>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var boss = CompteurDuComboTests.Premier<ControleDuBoss>(scene);
                var mannequin = CompteurDuComboTests.Premier<Mannequin>(scene);
                var depart = heros.transform.position;
                var obstacles = ObstaclesAuSol(salle, heros, boss, mannequin, depart, true);
                var axes = AxesDUnePierre(salle, depart);
                var places = PlacesDesPierres(salle, depart, nombre);
                Assert.That(places, Has.Count.EqualTo(nombre));
                var fautes = new List<string>();
                for (int i = 0; i < places.Count; i++)
                {
                    fautes.AddRange(FautesAuSol("la pierre " + i, places[i], axes, obstacles));
                    var aPlat = places[i] - depart;
                    aPlat.y = 0;
                    if (aPlat.magnitude <= butin.rayonDuButin) fautes.Add("la pierre " + i + " est à portée du héros dès sa place de départ (" + aPlat.magnitude.ToString("0.###") + " m)");
                }
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

                foreach (var (nom, centre, _) in obstacles)
                {
                    var dessus = FautesAuSol("une pierre", centre, axes, obstacles);
                    Assert.That(dessus.Any(f => f.Contains(nom)), Is.True, "une pierre posée sur " + nom + " n'est pas vue : " + string.Join("\n", dessus));
                }
            });
        }

        // ------------------------------- la borne des lieux

        // Le point du sol de la borne dans la première scène, posé comme la borne se pose.
        Vector3 PlaceDeLaBorne(ControleDeLaSalle salle, Vector3 depart) =>
            BorneDesLieux.Place(reglagesDeLaRun, depart, MarchandDeLaHalte.MilieuDesPortes(salle, depart), MarchandDeLaHalte.SolDe(salle));

        // La moitié du côté de la plus large des deux formes de la borne (la tête, ou le fût s'il était plus large) : son
        // emprise au sol est un carré de ce demi-côté, tourné vers les portes.
        float DemiCoteDeLaBorne => Mathf.Max(reglagesDeLaRun.largeurDeLaBorne, reglagesDeLaRun.largeurDeLaTete) / 2;

        // Les huit coins de la forme entière de la borne posée sur `place` : une boîte debout sur le sol, de la largeur de sa
        // plus large forme, du fût et de la tête ensemble en hauteur, tournée vers les portes comme elle.
        IReadOnlyList<Vector3> CoinsDeLaBorne((Vector3 long_, Vector3 travers) axes, Vector3 place)
        {
            float haut = reglagesDeLaRun.hauteurDeLaBorne + reglagesDeLaRun.hauteurDeLaTete;
            var coins = new List<Vector3>();
            foreach (int sx in new[] { -1, 1 })
                foreach (float sy in new[] { 0f, 1f })
                    foreach (int sz in new[] { -1, 1 })
                        coins.Add(place + axes.long_ * (sx * DemiCoteDeLaBorne) + Vector3.up * (sy * haut) + axes.travers * (sz * DemiCoteDeLaBorne));
            return coins;
        }

        // Le rectangle d'écran de la borne posée sur `place` : ses huit coins, projetés par la caméra.
        Rect RectangleDeLaBorne(Camera vue, (Vector3 long_, Vector3 travers) axes, Vector3 place, int largeur, int hauteur)
        {
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (var coin in CoinsDeLaBorne(axes, place))
            {
                Assert.That(vue.worldToCameraMatrix.MultiplyPoint(coin).z, Is.LessThan(-vue.nearClipPlane), "la borne est derrière la caméra");
                var point = PanneauDesCommandes.PointALEcran(vue, largeur, hauteur, coin);
                xMin = Mathf.Min(xMin, point.x);
                yMin = Mathf.Min(yMin, point.y);
                xMax = Mathf.Max(xMax, point.x);
                yMax = Mathf.Max(yMax, point.y);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        // Le héros à sa place de départ : la borne se voit en entier dans l'écran, sous aucun écran (la Vie, l'Ultime, le
        // bandeau, la rangée du combo, les cases, la bourse, la carte qui se montre devant elle), ne couvre ni le héros, ni
        // ses pieds, ni sa tête, ni, à l'œil, le cercle de départ ou celui du boss. Rouge d'abord : une borne posée au pied de
        // chaque cercle le couvre à l'œil par son sommet, et c'est vu.
        [TestCase(1280, 720, TestName = "LaBorneSeVoitEnEntier_1280x720")]
        [TestCase(1600, 900, TestName = "LaBorneSeVoitEnEntier_1600x900")]
        [TestCase(1920, 1080, TestName = "LaBorneSeVoitEnEntier_1920x1080")]
        [TestCase(1280, 800, TestName = "LaBorneSeVoitEnEntier_1280x800_SteamDeck")]
        public void LaBorneSeVoitEnEntierDepuisLaPlaceDeDepartSousAucunEcran(int largeur, int hauteur)
        {
            Assert.That(reglagesDeLaRun.hauteurDeLaBorne, Is.GreaterThan(0), "la borne n'a pas de hauteur : la preuve ne prouve rien");
            Assert.That(reglagesDeLaRun.largeurDeLaTete, Is.GreaterThan(0), "la tête de la borne n'a pas de largeur : la preuve ne prouve rien");
            int vues = 0;
            SurLaScene(largeur, hauteur, (salle, seuil, depart) => depart, (vue, salle, depart, pivot, autour) =>
            {
                var place = PlaceDeLaBorne(salle, depart);
                var zones = ZonesSurLEtal(largeur, hauteur);
                var boss = CompteurDuComboTests.Premier<ControleDuBoss>(salle.gameObject.scene);
                var cercles = new List<(string nom, Vector3 centre, float rayon)>
                {
                    ("le cercle de départ", salle.depart.position, salle.reglages.rayonDuDepart),
                    ("le cercle du boss", boss.cercle.position, salle.reglages.rayonDuDepart),
                };
                var axes = AxesDUnePierre(salle, depart);
                var rectangle = RectangleDeLaBorne(vue, axes, place, largeur, hauteur);
                Assert.That(rectangle.width, Is.GreaterThan(0), "la borne n'a pas de taille à l'écran : la preuve ne prouve rien");
                Assert.That(rectangle.height, Is.GreaterThan(0), "la borne n'a pas de hauteur à l'écran : la preuve ne prouve rien");
                var fautes = PlaceDeLaCarteEtDesCasesTests.Fautes("la borne", rectangle, zones, pivot, autour.Take(2).ToList(), largeur, hauteur);
                fautes.AddRange(CerclesCouvertsALOeil("la borne", vue.transform.forward, place, CoinsDeLaBorne(axes, place), cercles));
                vues++;
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));

                // Rouge d'abord : une borne posée au pied de chaque cercle, dehors au sol, le couvre à l'œil par son sommet. Le
                // sommet, suivi le long du regard, tombe plus loin au sol de `decalage` ; la borne est posée à la moitié de ce
                // décalage plus sa demi-largeur du bord du cercle : son pied est dehors, son sommet vu dedans.
                var regard = vue.transform.forward;
                var aPlat = new Vector3(regard.x, 0, regard.z);
                float decalage = (reglagesDeLaRun.hauteurDeLaBorne + reglagesDeLaRun.hauteurDeLaTete) * aPlat.magnitude / -regard.y;
                foreach (var (nom, centre, rayon) in cercles)
                {
                    var devant = centre - aPlat.normalized * (rayon + decalage / 2 + 2 * DemiCoteDeLaBorne);
                    devant.y = place.y;
                    var couverts = CerclesCouvertsALOeil("une borne devant " + nom, regard, devant, CoinsDeLaBorne(axes, devant), cercles);
                    Assert.That(couverts.Any(f => f.Contains(nom)), Is.True, "une borne dressée devant " + nom + " ne le couvre pas à l'œil : " + string.Join("\n", couverts));
                }
            });
            Assert.That(vues, Is.EqualTo(1), "la borne n'a pas été vue : la preuve ne prouve rien");
        }

        // Les pierres que la borne posée sur `place` coupe au sol : son carré et le rectangle de la pierre se recouvrent, ou se
        // touchent, dans les axes du rang. Vide quand elle n'en touche aucune.
        List<string> PierresCoupeesParLaBorne(string quoi, Vector3 place, (Vector3 long_, Vector3 travers) axes, IReadOnlyList<Vector3> pierres)
        {
            var fautes = new List<string>();
            for (int i = 0; i < pierres.Count; i++)
            {
                var ecart = pierres[i] - place;
                ecart.y = 0;
                float dx = Mathf.Abs(Vector3.Dot(ecart, axes.long_));
                float dz = Mathf.Abs(Vector3.Dot(ecart, axes.travers));
                if (dx <= DemiCoteDeLaBorne + reglagesDeLaRun.largeurDUnePierre / 2 && dz <= DemiCoteDeLaBorne + reglagesDeLaRun.epaisseurDUnePierre / 2)
                    fautes.Add(quoi + " coupe la pierre " + i + " : " + dx.ToString("0.###") + " m le long du rang, " + dz.ToString("0.###") + " m en travers");
            }
            return fautes;
        }

        // Ce qui laisse deux appuis du même bouton changer de lieu et prendre une contrainte : la borne posée sur `place` est à
        // portée du héros à sa place de départ, ou une pierre est à moins de deux fois `rayonDuButin` d'elle (un héros pourrait
        // les avoir à portée ensemble). Vide quand le bouton n'a jamais qu'un effet.
        List<string> FautesDePorteeDeLaBorne(string quoi, Vector3 place, Vector3 depart, IReadOnlyList<Vector3> pierres)
        {
            var fautes = new List<string>();
            var duDepart = place - depart;
            duDepart.y = 0;
            if (duDepart.magnitude <= butin.rayonDuButin) fautes.Add(quoi + " est à portée du héros dès sa place de départ (" + duDepart.magnitude.ToString("0.###") + " m)");
            for (int i = 0; i < pierres.Count; i++)
            {
                var ecart = pierres[i] - place;
                ecart.y = 0;
                if (ecart.magnitude <= 2 * butin.rayonDuButin)
                    fautes.Add(quoi + " est à " + ecart.magnitude.ToString("0.###") + " m de la pierre " + i + " : un même appui peut changer de lieu et prendre une contrainte");
            }
            return fautes;
        }

        // Rouge d'abord : au sol de la première scène, la borne ne coupe ni les deux cercles, ni le mannequin, ni la place de
        // départ, ni l'étal, ni aucune pierre ; elle n'est pas à portée du héros à sa place de départ, et aucune pierre n'est à
        // portée en même temps qu'elle. Une borne posée au centre de chacun de ces obstacles, ou sur une pierre, est vue
        // fautive, comme une borne posée sur la place de départ ou contre une pierre pour la portée.
        [Test]
        public void LaBorneAuSolNeCoupeNiLesCerclesNiLesPierresNiLeMannequinNiLaPlaceDeDepartNiLEtal()
        {
            int nombre = NombreDeContraintes();
            Assert.That(butin.rayonDuButin, Is.GreaterThan(0), "le butin n'a pas de rayon : la preuve ne prouve rien");
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var salle = CompteurDuComboTests.Premier<ControleDeLaSalle>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var boss = CompteurDuComboTests.Premier<ControleDuBoss>(scene);
                var mannequin = CompteurDuComboTests.Premier<Mannequin>(scene);
                var depart = heros.transform.position;
                var obstacles = ObstaclesAuSol(salle, heros, boss, mannequin, depart);
                var axes = AxesDUnePierre(salle, depart);
                var pierres = PlacesDesPierres(salle, depart, nombre);
                Assert.That(pierres, Has.Count.EqualTo(nombre));
                var place = PlaceDeLaBorne(salle, depart);
                var fautes = FautesAuSolDUneEmprise("la borne", place, axes, DemiCoteDeLaBorne, DemiCoteDeLaBorne, obstacles);
                fautes.AddRange(PierresCoupeesParLaBorne("la borne", place, axes, pierres));
                fautes.AddRange(FautesDePorteeDeLaBorne("la borne", place, depart, pierres));
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

                foreach (var (nom, centre, _) in obstacles)
                {
                    var dessus = FautesAuSolDUneEmprise("une borne", centre, axes, DemiCoteDeLaBorne, DemiCoteDeLaBorne, obstacles);
                    Assert.That(dessus.Any(f => f.Contains(nom)), Is.True, "une borne posée sur " + nom + " n'est pas vue : " + string.Join("\n", dessus));
                }
                for (int i = 0; i < pierres.Count; i++)
                {
                    Assert.That(PierresCoupeesParLaBorne("une borne", pierres[i], axes, pierres).Any(f => f.Contains("la pierre " + i)), Is.True, "une borne posée sur la pierre " + i + " n'est pas vue");
                    Assert.That(FautesDePorteeDeLaBorne("une borne", pierres[i], depart, pierres).Any(f => f.Contains("la pierre " + i)), Is.True, "une borne posée sur la pierre " + i + " n'est pas vue à portée d'elle");
                }
                Assert.That(FautesDePorteeDeLaBorne("une borne", depart, depart, pierres).Any(f => f.Contains("place de départ")), Is.True, "une borne posée sur la place de départ n'est pas vue à portée du héros");
            });
        }

        // La carte de la borne tient dans sa place, aux quatre tailles d'écran : son rectangle est dans l'écran, et ses deux
        // lignes (le plus long nom de lieu du fichier de run complet, puis les touches et « changer de lieu ») tiennent chacune
        // sur une ligne et ensemble dans la hauteur. Chaque lieu du fichier tient aussi. La borne est gelée hors du build : sa
        // carte se juge sur le fichier de run complet gardé (`RunDesDeuxLieux.txt`).
        [TestCase(1280, 720, TestName = "LaCarteDeLaBorneTientDansLaCarte_1280x720")]
        [TestCase(1600, 900, TestName = "LaCarteDeLaBorneTientDansLaCarte_1600x900")]
        [TestCase(1920, 1080, TestName = "LaCarteDeLaBorneTientDansLaCarte_1920x1080")]
        [TestCase(1280, 800, TestName = "LaCarteDeLaBorneTientDansLaCarte_1280x800_SteamDeck")]
        public void LaCarteDeLaBorneTientDansLaCarteAuPlusLongNomDeLieu(int largeur, int hauteur)
        {
            const string TOUCHES = "B | F";
            var rectangle = CarteDuButin.Rectangle(butin, largeur, hauteur);
            Assert.That(rectangle.xMin, Is.GreaterThanOrEqualTo(0), "la carte sort de l'écran à gauche");
            Assert.That(rectangle.yMin, Is.GreaterThanOrEqualTo(0), "la carte sort de l'écran en bas");
            Assert.That(rectangle.xMax, Is.LessThanOrEqualTo(largeur), "la carte sort de l'écran à droite");
            Assert.That(rectangle.yMax, Is.LessThanOrEqualTo(hauteur), "la carte sort de l'écran en haut");

            var plan = PlanDeRun.LireFichier(System.IO.Path.Combine(Application.dataPath, "Larsen", "Run", "RunDesDeuxLieux.txt"));
            Assert.That(plan.Lieux.Count, Is.GreaterThan(1), "le fichier de run complet a moins de deux lieux : la borne n'a pas de lieu où mener");
            Assert.That(plan.Lieux.All(l => !string.IsNullOrEmpty(l.Nom)), Is.True, "un lieu du fichier de run n'a pas de nom : le test ne prouve rien");
            var plusLong = plan.Lieux.OrderByDescending(l => l.Nom.Length).First();
            var pire = new List<string> { plusLong.Nom, TOUCHES + " : changer de lieu" };
            var fautes = PlaceDeLaCarteEtDesCasesTests.FautesDeLaCarteDUnePierre(butin, pire);
            Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + ", au plus long nom de lieu « " + plusLong.Nom + " » :\n" + string.Join("\n", fautes));
            foreach (var lieu in plan.Lieux)
            {
                var lignes = new List<string> { lieu.Nom, TOUCHES + " : changer de lieu" };
                var fautesDuLieu = PlaceDeLaCarteEtDesCasesTests.FautesDeLaCarteDUnePierre(butin, lignes);
                Assert.That(fautesDuLieu, Is.Empty, "le lieu « " + lieu.Nom + " » :\n" + string.Join("\n", fautesDuLieu));
            }

            // Rouge d'abord : un nom de lieu trop long pour la place est vu, et une carte sans ligne échoue.
            var trop = new List<string> { string.Join(" ", Enumerable.Repeat(plusLong.Nom, 12)), TOUCHES + " : changer de lieu" };
            Assert.That(PlaceDeLaCarteEtDesCasesTests.FautesDeLaCarteDUnePierre(butin, trop), Is.Not.Empty, "un nom de lieu trop long passe : le contrôle ne prouve rien");
            Assert.That(PlaceDeLaCarteEtDesCasesTests.FautesDeLaCarteDUnePierre(butin, new List<string>()), Is.Not.Empty, "une carte sans ligne passe : le contrôle ne prouve rien");
        }

        // ------------------------------- `Placer`, seule

        const int ECRAN_L = 1000, ECRAN_H = 600;

        // Un mot de 100 × 40, une marge de 10, dans un écran de 1000 × 600.
        ReglagesDeLaRun PetitsReglages()
        {
            var r = ScriptableObject.CreateInstance<ReglagesDeLaRun>();
            r.largeurDUnMot = 100;
            r.hauteurDUnMot = 40;
            r.margeDesMots = 10;
            return r;
        }

        [Test]
        public void PlacerCentreLeMotSurLePointQuandRienNeGene()
        {
            var r = PetitsReglages();
            try
            {
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 300), r, new List<Rect>(), ECRAN_L, ECRAN_H, out var place), Is.True);
                Assert.That(place.center, Is.EqualTo(new Vector2(500, 300)));
                Assert.That(place.size, Is.EqualTo(new Vector2(100, 40)));
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // Un point au-delà d'un bord ramène le mot dans l'écran, à la marge du bord.
        [TestCase(-300f, 300f, 10f, 280f, TestName = "PlacerRamene_aGauche")]
        [TestCase(5000f, 300f, 890f, 280f, TestName = "PlacerRamene_aDroite")]
        [TestCase(500f, -300f, 450f, 10f, TestName = "PlacerRamene_enBas")]
        [TestCase(500f, 5000f, 450f, 550f, TestName = "PlacerRamene_enHaut")]
        public void PlacerRamenePointHorsDeLEcranDansLEcranALaMarge(float x, float y, float xMin, float yMin)
        {
            var r = PetitsReglages();
            try
            {
                Assert.That(MotsDesPortes.Placer(new Vector2(x, y), r, new List<Rect>(), ECRAN_L, ECRAN_H, out var place), Is.True);
                Assert.That(place.xMin, Is.EqualTo(xMin).Within(1e-3f));
                Assert.That(place.yMin, Is.EqualTo(yMin).Within(1e-3f));
                Assert.That(place.xMin, Is.GreaterThanOrEqualTo(r.margeDesMots));
                Assert.That(place.xMax, Is.LessThanOrEqualTo(ECRAN_L - r.margeDesMots));
                Assert.That(place.yMax, Is.LessThanOrEqualTo(ECRAN_H - r.margeDesMots));
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // Un mot qui touche un rectangle de l'interface, élargi de la marge, descend juste sous lui ; deux rectangles l'un sous
        // l'autre le font descendre sous le second ; un rectangle qui ne le touche pas ne le déplace pas.
        [Test]
        public void PlacerDescendSousLInterfaceElargieDeLaMargeEtRecommence()
        {
            var r = PetitsReglages();
            try
            {
                var haut = new Rect(400, 400, 200, 100);
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 450), r, new[] { haut }, ECRAN_L, ECRAN_H, out var place), Is.True);
                Assert.That(place.yMax, Is.EqualTo(haut.yMin - r.margeDesMots).Within(1e-3f), "le mot ne descend pas juste sous l'interface élargie de la marge");
                Assert.That(place.x, Is.EqualTo(450f).Within(1e-3f), "le mot bouge de côté");
                Assert.That(place.Overlaps(haut), Is.False);

                var dessous = new Rect(400, 300, 200, 90);
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 450), r, new[] { haut, dessous }, ECRAN_L, ECRAN_H, out var plusBas), Is.True);
                Assert.That(plusBas.yMax, Is.EqualTo(dessous.yMin - r.margeDesMots).Within(1e-3f), "le mot ne descend pas sous le second rectangle");
                Assert.That(plusBas.Overlaps(haut) || plusBas.Overlaps(dessous), Is.False);

                var loin = new Rect(0, 0, 100, 100);
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 450), r, new[] { loin }, ECRAN_L, ECRAN_H, out var intacte), Is.True);
                Assert.That(intacte.center, Is.EqualTo(new Vector2(500, 450)), "un rectangle loin du mot le déplace");

                // À moins d'une marge d'un rectangle, le mot le touche encore : il descend jusqu'à la marge.
                var presque = new Rect(400, 420, 200, 100);
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 395), r, new[] { presque }, ECRAN_L, ECRAN_H, out var ecarte), Is.True);
                Assert.That(ecarte.yMax, Is.EqualTo(presque.yMin - r.margeDesMots).Within(1e-3f), "un mot à moins d'une marge de l'interface ne s'écarte pas");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // Aucune place ne tient : un rectangle sur tout l'écran, un écran trop petit pour un mot, des réglages absents, un mot
        // sans taille. La fonction rend faux, et sans place.
        [Test]
        public void PlacerRendFauxQuandAucunePlaceNeTient()
        {
            var r = PetitsReglages();
            try
            {
                var tout = new Rect(0, 0, ECRAN_L, ECRAN_H);
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 300), r, new[] { tout }, ECRAN_L, ECRAN_H, out var place), Is.False, "un écran couvert donne une place");
                Assert.That(place, Is.EqualTo(Rect.zero));

                // L'interface laisse moins de place sous elle qu'un mot n'en demande.
                var presque = new Rect(0, 40, ECRAN_L, ECRAN_H);
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 300), r, new[] { presque }, ECRAN_L, ECRAN_H, out _), Is.False, "un mot sans place sous l'interface tient quand même");

                Assert.That(MotsDesPortes.Placer(new Vector2(500, 300), r, new List<Rect>(), 100, ECRAN_H, out _), Is.False, "un écran plus étroit qu'un mot et ses marges donne une place");
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 300), r, new List<Rect>(), ECRAN_L, 40, out _), Is.False, "un écran plus bas qu'un mot et ses marges donne une place");
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 300), null, new List<Rect>(), ECRAN_L, ECRAN_H, out _), Is.False, "sans réglage, un mot a une place");
                r.largeurDUnMot = 0;
                Assert.That(MotsDesPortes.Placer(new Vector2(500, 300), r, new List<Rect>(), ECRAN_L, ECRAN_H, out _), Is.False, "un mot sans largeur a une place");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // Le nombre de tours est borné : une interface faite de très nombreux rectangles se règle sans boucler.
        [Test]
        public void PlacerSeTermineSurUneInterfaceFaiteDeNombreuxRectangles()
        {
            var r = PetitsReglages();
            try
            {
                var marches = new List<Rect>();
                for (int i = 0; i < 12; i++) marches.Add(new Rect(400, 500 - i * 45, 200, 40));
                bool tient = MotsDesPortes.Placer(new Vector2(500, 520), r, marches, ECRAN_L, ECRAN_H, out var place);
                if (tient) foreach (var marche in marches) Assert.That(place.Overlaps(marche), Is.False, "le mot placé couvre un rectangle de l'interface");
            }
            finally
            {
                Object.DestroyImmediate(r);
            }
        }

        // ------------------------------- les mots dits

        [Test]
        public void ChaquePorteDeLaRunADeuxMotsQuiLaDisent()
        {
            Assert.That(MotsDesPortes.Mot(PorteDeRun.VersLaHalte), Is.EqualTo("halte"));
            Assert.That(MotsDesPortes.Mot(PorteDeRun.VersLaFin), Is.EqualTo("fin"));
            Assert.That(MotsDesPortes.Mot(PorteDeRun.VersLeBoss), Is.EqualTo("boss"));
            Assert.That(MotsDesPortes.Mot(PorteDeRun.VersUneSalle(RecompenseDePorte.Cuivre)), Is.EqualTo("cuivre"));
            foreach (var emplacement in new[] { "arme", "armure", "talisman" })
                Assert.That(MotsDesPortes.Mot(PorteDeRun.VersUneSalle(RecompenseDePorte.Objet(emplacement))), Is.EqualTo(emplacement));
        }

        // ------------------------------- l'écran de fin

        // L'écran de fin se fabrique, ouvert à la main, avec le pire de ses textes : douze salles, une durée longue, un
        // meilleur combo à trois chiffres.
        [TestCase(1280, 720, TestName = "LEcranDeFinTientDansLEcran_1280x720")]
        [TestCase(1600, 900, TestName = "LEcranDeFinTientDansLEcran_1600x900")]
        [TestCase(1920, 1080, TestName = "LEcranDeFinTientDansLEcran_1920x1080")]
        [TestCase(1280, 800, TestName = "LEcranDeFinTientDansLEcran_1280x800_SteamDeck")]
        public void LePanneauDeLEcranDeFinTientDansLEcranEtSesLignesDansLePanneau(int largeur, int hauteur)
        {
            var objet = new GameObject("Écran de fin d'essai");
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            try
            {
                var horloge = morceau.AddComponent<HorlogeDuMorceau>();
                horloge.reglages = temps;
                var fin = objet.AddComponent<EcranDeFin>();
                fin.horloge = horloge;
                fin.Construire();
                Assert.That(fin.Toile, Is.Not.Null, "l'écran de fin n'a pas de toile");
                fin.Toile.gameObject.SetActive(true);
                fin.Actualiser();
                var cadre = fin.Panneau.rectTransform;

                // Les textes montrés tiennent dans le panneau, chacun sur sa ligne et sans chevaucher le suivant : ceux de la run,
                // ceux de la run à boss avec la ligne « Boss vaincu » de plus, puis ceux du mode boss, sans la ligne des salles.
                // `attendus` : le nombre de textes que le panneau doit montrer.
                Rect Verifier(string quand, int attendus)
                {
                    LayoutRebuilder.ForceRebuildLayoutImmediate(fin.Panneau.rectTransform);
                    var ecran = new Vector2(largeur * temps.hauteurDeReference / hauteur, temps.hauteurDeReference);
                    var mesure = cadre.rect;
                    Assert.That(mesure.width, Is.GreaterThan(0));
                    Assert.That(mesure.height, Is.GreaterThan(0), "le panneau n'a pas de hauteur : ses textes ne sont pas mis en page, " + quand);
                    Assert.That(mesure.width, Is.LessThanOrEqualTo(ecran.x), "le panneau déborde de l'écran en largeur à " + largeur + " × " + hauteur + ", " + quand);
                    Assert.That(mesure.height, Is.LessThanOrEqualTo(ecran.y), "le panneau déborde de l'écran en hauteur à " + largeur + " × " + hauteur + ", " + quand);

                    var textes = fin.Panneau.GetComponentsInChildren<Text>(false);
                    Assert.That(textes.Length, Is.EqualTo(attendus), "le panneau ne montre pas ses textes : une ligne est cachée ou absente, " + quand);
                    var coins = new Vector3[4];
                    var bandes = new List<Vector2>();
                    foreach (var texte in textes)
                    {
                        Assert.That(texte.text, Is.Not.Empty, texte.name + " est vide, " + quand);
                        texte.rectTransform.GetWorldCorners(coins);
                        foreach (var coin in coins)
                        {
                            var dansLePanneau = (Vector2)cadre.InverseTransformPoint(coin);
                            Assert.That(dansLePanneau.x, Is.InRange(mesure.xMin - 0.5f, mesure.xMax + 0.5f), texte.name + " sort du panneau, " + quand);
                            Assert.That(dansLePanneau.y, Is.InRange(mesure.yMin - 0.5f, mesure.yMax + 0.5f), texte.name + " sort du panneau, " + quand);
                        }
                        Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(texte.rectTransform.rect.height + 0.5f), texte.name + " déborde en hauteur : " + texte.text + ", " + quand);
                        texte.rectTransform.GetWorldCorners(coins);
                        var haut = cadre.InverseTransformPoint(coins[1]).y;
                        var bas = cadre.InverseTransformPoint(coins[0]).y;
                        bandes.Add(new Vector2(haut, bas));
                    }
                    bandes.Sort((a, b) => b.x.CompareTo(a.x));
                    for (int i = 1; i < bandes.Count; i++)
                        Assert.That(bandes[i].x, Is.LessThanOrEqualTo(bandes[i - 1].y + 0.5f), "deux lignes se chevauchent, " + quand);
                    foreach (var texte in new[] { fin.Titre, fin.Salles, fin.LigneDuBoss, fin.Duree, fin.Meilleur, fin.Bouton })
                        if (texte.gameObject.activeInHierarchy)
                            Assert.That(texte.preferredWidth, Is.LessThanOrEqualTo(texte.rectTransform.rect.width), texte.name + " revient à la ligne : " + texte.text + ", " + quand);
                    return mesure;
                }

                fin.Salles.text = string.Format(EcranDeFin.PHRASE_DES_SALLES, 12);
                fin.Duree.text = string.Format(EcranDeFin.PHRASE_DE_LA_DUREE, 123, 45);
                fin.Meilleur.text = string.Format(EcranDeFin.PHRASE_DU_COMBO, 999);
                Assert.That(fin.LigneDuBoss, Is.Not.Null, "l'écran de fin n'a pas de ligne « Boss vaincu »");
                Assert.That(fin.LigneDuBoss.gameObject.activeSelf, Is.False, "la ligne « Boss vaincu » se voit dans une run sans boss");
                var panneau = Verifier("la run finie", 6);

                // La run à boss : la ligne « Boss vaincu » entre celle des salles et celle de la durée, et un panneau plus haut.
                fin.LigneDuBoss.gameObject.SetActive(true);
                var avecLeBoss = Verifier("la run finie sur un boss", 7);
                Assert.That(fin.LigneDuBoss.text, Is.EqualTo(EcranDeFin.TITRE_DU_BOSS));
                Assert.That(avecLeBoss.height, Is.GreaterThan(panneau.height), "la ligne « Boss vaincu » n'agrandit pas le panneau : elle n'est pas mise en page");
                var cadreDuBoss = fin.LigneDuBoss.rectTransform;
                Assert.That(cadreDuBoss.GetSiblingIndex(), Is.GreaterThan(fin.Salles.rectTransform.GetSiblingIndex()), "la ligne « Boss vaincu » est avant celle des salles");
                Assert.That(cadreDuBoss.GetSiblingIndex(), Is.LessThan(fin.Duree.rectTransform.GetSiblingIndex()), "la ligne « Boss vaincu » est après celle de la durée");
                float Milieu(Text t) => cadre.InverseTransformPoint(t.rectTransform.TransformPoint(t.rectTransform.rect.center)).y;
                Assert.That(Milieu(fin.LigneDuBoss), Is.LessThan(Milieu(fin.Salles)), "la ligne « Boss vaincu » n'est pas sous celle des salles");
                Assert.That(Milieu(fin.LigneDuBoss), Is.GreaterThan(Milieu(fin.Duree)), "la ligne « Boss vaincu » n'est pas au-dessus de celle de la durée");

                // Le mode boss : « Boss vaincu », sans la ligne des salles ni celle du boss, la durée la plus longue et le combo à
                // trois chiffres.
                fin.Titre.text = EcranDeFin.TITRE_DU_BOSS;
                fin.Salles.gameObject.SetActive(false);
                fin.LigneDuBoss.gameObject.SetActive(false);
                Verifier("le boss vaincu", 5);
                Assert.That(fin.Titre.text, Is.EqualTo("Boss vaincu"));

                // Un panneau six fois plus étroit fait revenir une ligne à la ligne : le contrôle sait échouer.
                fin.Salles.gameObject.SetActive(true);
                cadre.sizeDelta = new Vector2(panneau.width / 6, 0);
                LayoutRebuilder.ForceRebuildLayoutImmediate(cadre);
                Assert.That(fin.Duree.preferredWidth, Is.GreaterThan(fin.Duree.rectTransform.rect.width), "un panneau étroit ne fait pas revenir la durée à la ligne : le contrôle ne prouve rien");
            }
            finally
            {
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(morceau);
            }
        }

        // L'écran de fin avec la rangée des objets gardés, montrée au pire (trois objets aux noms les plus longs, le répertoire
        // au plus grand, les touches du choix), avec puis sans la ligne « Boss vaincu » : le panneau tient dans l'écran, la
        // rangée et ses lignes tiennent dans le panneau, et la rangée est sous le meilleur combo et au-dessus du bouton.
        [TestCase(1280, 720, TestName = "LEcranDeFinAvecLaRangeeTientDansLEcran_1280x720")]
        [TestCase(1600, 900, TestName = "LEcranDeFinAvecLaRangeeTientDansLEcran_1600x900")]
        [TestCase(1920, 1080, TestName = "LEcranDeFinAvecLaRangeeTientDansLEcran_1920x1080")]
        [TestCase(1280, 800, TestName = "LEcranDeFinAvecLaRangeeTientDansLEcran_1280x800_SteamDeck")]
        public void LEcranDeFinAvecLaRangeeTientDansLEcranEtSesLignesDansLePanneau(int largeur, int hauteur)
        {
            var objet = new GameObject("Écran de fin d'essai");
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            try
            {
                var horloge = morceau.AddComponent<HorlogeDuMorceau>();
                horloge.reglages = temps;
                var fin = objet.AddComponent<EcranDeFin>();
                fin.horloge = horloge;
                fin.reglagesDuButin = butin;
                fin.Construire();
                Assert.That(fin.Toile, Is.Not.Null, "l'écran de fin n'a pas de toile");
                fin.Toile.gameObject.SetActive(true);
                fin.Actualiser();
                Assert.That(fin.Rangee, Is.Not.Null, "l'écran de fin n'a pas de rangée des objets gardés avec les réglages du butin");
                fin.Salles.text = string.Format(EcranDeFin.PHRASE_DES_SALLES, 12);
                fin.Duree.text = string.Format(EcranDeFin.PHRASE_DE_LA_DUREE, 123, 45);
                fin.Meilleur.text = string.Format(EcranDeFin.PHRASE_DU_COMBO, 999);
                TrancheEn1280x800Tests.MontrerTroisObjetsAuxNomsLesPlusLongs(fin.Rangee, fin.Entrees);

                var cadre = fin.Panneau.rectTransform;
                var ecran = new Vector2(largeur * temps.hauteurDeReference / hauteur, temps.hauteurDeReference);
                var blocs = new[] { fin.Rangee.Bloc };
                // Le panneau tient dans l'écran, ses textes (sans les noms de la rangée) et son bloc dans le panneau : six textes
                // d'avant, ou sept avec « Boss vaincu », plus le répertoire et les touches.
                foreach (bool avecLeBoss in new[] { false, true })
                {
                    string quand = "à " + largeur + " × " + hauteur + (avecLeBoss ? ", la run finie sur un boss" : ", la run finie");
                    fin.LigneDuBoss.gameObject.SetActive(avecLeBoss);
                    var fautes = TrancheEn1280x800Tests.FautesDuPanneau("l'écran de fin avec la rangée", cadre, TrancheEn1280x800Tests.TextesSansLesNoms(cadre, fin.Rangee), avecLeBoss ? 9 : 8, ecran, blocs);
                    fautes.AddRange(TrancheEn1280x800Tests.FautesDeLaRangee(fin.Rangee, cadre));
                    Assert.That(fautes, Is.Empty, "l'écran de fin avec la rangée ne tient pas " + quand + " :\n" + string.Join("\n", fautes));
                    Assert.That(cadre.rect.height, Is.GreaterThan(0), "le panneau n'a pas de hauteur " + quand);
                }

                // La rangée est entre le meilleur combo et le bouton : dans la pile, et sur le panneau.
                var rangee = fin.Rangee.Bloc;
                Assert.That(rangee.GetSiblingIndex(), Is.GreaterThan(fin.Meilleur.rectTransform.GetSiblingIndex()), "la rangée est avant le meilleur combo");
                Assert.That(rangee.GetSiblingIndex(), Is.LessThan(fin.Bouton.rectTransform.GetSiblingIndex()), "la rangée est après le bouton");
                float Milieu(RectTransform r) => cadre.InverseTransformPoint(r.TransformPoint(r.rect.center)).y;
                Assert.That(Milieu(rangee), Is.LessThan(Milieu(fin.Meilleur.rectTransform)), "la rangée n'est pas sous le meilleur combo");
                Assert.That(Milieu(rangee), Is.GreaterThan(Milieu(fin.Bouton.rectTransform)), "la rangée n'est pas au-dessus du bouton");
            }
            finally
            {
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(morceau);
            }
        }

        // ------------------------------- le voile du passage

        // Les fautes de l'ordre d'empilement du voile : une par écran de l'interface dont la toile n'est pas strictement au-dessus
        // de la sienne ; une seule faute sans écran, car une liste vide ne prouve rien.
        internal static List<string> FautesDOrdre(int ordreDuVoile, IReadOnlyList<(string nom, int ordre)> ecrans)
        {
            var fautes = new List<string>();
            if (ecrans == null || ecrans.Count == 0)
            {
                fautes.Add("aucun écran de l'interface : la preuve ne prouve rien");
                return fautes;
            }
            foreach (var (nom, ordre) in ecrans)
                if (ordreDuVoile >= ordre) fautes.Add("la toile du voile (ordre " + ordreDuVoile + ") n'est pas sous celle de " + nom + " (ordre " + ordre + ")");
            return fautes;
        }

        // Les fautes d'entrée d'une toile : un GraphicRaycaster sur elle ou sous elle, un graphique qui reçoit les rayons, ou
        // aucun graphique (la preuve ne prouve rien).
        static List<string> FautesDEntree(Canvas toile)
        {
            var fautes = new List<string>();
            if (toile == null)
            {
                fautes.Add("pas de toile : la preuve ne prouve rien");
                return fautes;
            }
            foreach (var raycaster in toile.GetComponentsInChildren<GraphicRaycaster>(true)) fautes.Add("la toile porte un GraphicRaycaster sur " + raycaster.name);
            var graphiques = toile.GetComponentsInChildren<Graphic>(true);
            if (graphiques.Length == 0) fautes.Add("la toile n'a aucun graphique : la preuve ne prouve rien");
            foreach (var graphique in graphiques)
                if (graphique.raycastTarget) fautes.Add("le graphique " + graphique.name + " reçoit les rayons");
            return fautes;
        }

        // Rouge d'abord : le juge voit fautif un voile à l'ordre d'une toile ou au-dessus, et une liste d'écrans vide ; il laisse
        // passer un voile strictement dessous.
        [Test]
        public void LeJugeDeLOrdreVoitFautifUnVoileQuiNEstPasStrictementSousLesEcransEtUneListeVide()
        {
            var ecrans = new List<(string nom, int ordre)> { ("une jauge", 0), ("le bandeau", -1) };
            Assert.That(FautesDOrdre(-2, ecrans), Is.Empty, "un voile sous toutes les toiles est vu fautif");
            Assert.That(FautesDOrdre(-1, ecrans).Any(f => f.Contains("le bandeau")), Is.True, "un voile à l'ordre du bandeau n'est pas vu");
            Assert.That(FautesDOrdre(1, ecrans), Has.Count.EqualTo(2), "un voile au-dessus des deux toiles n'est pas vu pour chacune");
            Assert.That(FautesDOrdre(-2, new List<(string nom, int ordre)>()), Is.Not.Empty, "une liste vide passe : le contrôle ne prouve rien");
        }

        // La toile du voile est une toile d'écran qui couvre tout l'écran par une seule image, sans GraphicRaycaster, et dont
        // l'image ne reçoit aucun rayon ; fabriquée deux fois, elle reste seule ; une toile neuve est éteinte. Rouge d'abord :
        // un GraphicRaycaster posé sur elle, ou une image qui reçoit les rayons, est vu.
        [Test]
        public void LaToileDuVoileCouvreToutLEcranEtNeRecoitAucuneEntree()
        {
            var objet = new GameObject("Voile d'essai");
            try
            {
                var voile = objet.AddComponent<VoileDuPassage>();
                voile.reglages = reglagesDeLaRun;
                voile.Fabriquer();
                var toile = voile.Toile;
                Assert.That(toile, Is.Not.Null, "le voile n'a pas de toile");
                Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay), "la toile n'est pas posée par-dessus l'écran");
                Assert.That(toile.sortingOrder, Is.EqualTo(VoileDuPassage.ORDRE_DE_LA_TOILE));
                Assert.That(voile.Visible, Is.False, "une toile neuve voile l'écran avant tout passage");

                Assert.That(voile.Voile, Is.Not.Null, "le voile n'a pas d'image");
                var rect = voile.Voile.rectTransform;
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero), "l'image du voile ne part pas du coin bas gauche");
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one), "l'image du voile ne va pas au coin haut droit");
                Assert.That(rect.offsetMin, Is.EqualTo(Vector2.zero), "l'image du voile a un décalage bas gauche");
                Assert.That(rect.offsetMax, Is.EqualTo(Vector2.zero), "l'image du voile a un décalage haut droit");
                Assert.That(toile.GetComponentsInChildren<Graphic>(true), Has.Length.EqualTo(1), "la toile du voile n'a pas une seule image");

                voile.Fabriquer();
                Assert.That(voile.Toile, Is.SameAs(toile), "la deuxième fabrication a remplacé la toile");
                Assert.That(objet.GetComponentsInChildren<Canvas>(true), Has.Length.EqualTo(1), "il y a plus d'une toile sous le voile");

                var fautes = FautesDEntree(toile);
                Assert.That(fautes, Is.Empty, "le voile reçoit des entrées :\n" + string.Join("\n", fautes));

                var raycaster = toile.gameObject.AddComponent<GraphicRaycaster>();
                Assert.That(FautesDEntree(toile), Is.Not.Empty, "un GraphicRaycaster sur la toile n'est pas vu");
                Object.DestroyImmediate(raycaster);
                voile.Voile.raycastTarget = true;
                Assert.That(FautesDEntree(toile), Is.Not.Empty, "une image qui reçoit les rayons n'est pas vue");
                voile.Voile.raycastTarget = false;
                Assert.That(FautesDEntree(toile), Is.Empty, "le voile remis en état reçoit encore des entrées");
                Assert.That(FautesDEntree(null), Is.Not.Empty, "une toile absente passe : le contrôle ne prouve rien");
            }
            finally
            {
                Object.DestroyImmediate(objet);
            }
        }

        // Hors d'un passage (une run sans run partie), le voile ne fabrique rien et n'allume rien ; une toile déjà fabriquée est
        // éteinte à l'actualisation ; sans run ni réglages, il reste éteint.
        [Test]
        public void UnVoileRelieAUneRunHorsPassageNAPasDeToileAllumee()
        {
            var objetDeLaRun = new GameObject("Run d'essai");
            var objet = new GameObject("Voile d'essai");
            try
            {
                var run = objetDeLaRun.AddComponent<ControleDeLaRun>();
                Assert.That(run.EnPassage, Is.False, "la run d'essai est en passage : le test ne prouve rien");
                Assert.That(run.OpaciteDuVoile, Is.Zero, "la run d'essai voile l'écran : le test ne prouve rien");
                var voile = objet.AddComponent<VoileDuPassage>();
                voile.reglages = reglagesDeLaRun;
                voile.run = run;

                voile.Actualiser();
                Assert.That(voile.Visible, Is.False, "le voile est allumé hors d'un passage");
                Assert.That(voile.Toile, Is.Null, "le voile fabrique sa toile hors d'un passage");
                Assert.That(voile.Opacite, Is.Zero, "le voile a une opacité hors d'un passage");

                voile.Fabriquer();
                Assert.That(voile.Toile, Is.Not.Null, "la toile n'est pas fabriquée : le test ne prouve rien");
                voile.Toile.enabled = true;
                voile.Actualiser();
                Assert.That(voile.Visible, Is.False, "une toile allumée n'est pas éteinte hors d'un passage");

                voile.run = null;
                voile.Actualiser();
                Assert.That(voile.Visible, Is.False, "le voile sans run est allumé");
            }
            finally
            {
                Object.DestroyImmediate(objet);
                Object.DestroyImmediate(objetDeLaRun);
            }
        }

        // La run ajoute le voile à son objet en jeu, une seule fois même branchée deux fois, relié à elle et à ses réglages.
        [Test]
        public void LaRunAjouteSonVoileUneSeuleFoisEtLeRelieAElleEtAuxReglages()
        {
            var objet = new GameObject("Run d'essai");
            try
            {
                var run = objet.AddComponent<ControleDeLaRun>();
                run.reglages = reglagesDeLaRun;
                run.Brancher();
                Assert.That(run.Voile, Is.Not.Null, "la run n'a pas de voile");
                Assert.That(run.Voile.gameObject, Is.SameAs(objet), "le voile n'est pas sur l'objet de la run");
                Assert.That(run.Voile.run, Is.SameAs(run), "le voile n'est pas relié à la run");
                Assert.That(run.Voile.reglages, Is.SameAs(reglagesDeLaRun), "le voile n'a pas les réglages de la run");

                var premier = run.Voile;
                run.Brancher();
                Assert.That(run.Voile, Is.SameAs(premier), "la run a changé de voile à son deuxième branchement");
                Assert.That(objet.GetComponents<VoileDuPassage>(), Has.Length.EqualTo(1), "la run a ajouté un second voile");
            }
            finally
            {
                Object.DestroyImmediate(objet);
            }
        }

        // La toile du voile est strictement sous celle de chaque écran de l'interface de la run, l'ordre de chacune lu sur la
        // toile qu'il fabrique, avec le héros, son morceau, son combo, son équipement, la salle, la run et le boss engagé de
        // l'arène d'essai. Rouge d'abord : le même voile posé à l'ordre de la vie plus un est vu fautif.
        public class LesToilesDeLInterface : BossEnSceneEnEssai
        {
            [Test]
            public void LaToileDuVoileEstSousCelleDeChaqueEcranDeLInterfaceDeLaRun()
            {
                Monter();
                Entrer();
                // L'arène d'essai donne au héros une vie qu'aucun coup ne vide : un million de marques pour la jauge. La jauge est
                // fabriquée à la vie du réglage livré.
                var livre = HerosTests.ReglageLivre();
                aDetruire.Add(livre);
                reglages.pointsDeVie = livre.pointsDeVie;

                var reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
                Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
                var butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
                Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);

                var vue = Poser(new GameObject("Caméra d'essai")).AddComponent<Camera>();
                vue.transform.position = controle.transform.position + new Vector3(0, 10, -10);
                vue.transform.LookAt(controle.transform);

                var vie = Poser(new GameObject("Vie d'essai")).AddComponent<JaugeDeVie>();
                vie.heros = controle;
                vie.Fabriquer();

                var ultime = Poser(new GameObject("Ultime d'essai")).AddComponent<JaugeDeLUltime>();
                ultime.heros = controle;
                ultime.Fabriquer();

                var compteur = Poser(new GameObject("Compteur d'essai")).AddComponent<CompteurDuCombo>();
                compteur.combo = combo;
                compteur.heros = controle;
                compteur.vue = vue;
                compteur.Fabriquer();

                var cases = Poser(new GameObject("Cases d'essai")).AddComponent<EmplacementsDuHeros>();
                cases.equipement = equipement;
                cases.reglages = butin;
                cases.combo = combo;
                cases.Fabriquer();

                var bourse = Poser(new GameObject("Bourse d'essai")).AddComponent<BourseDuHeros>();
                bourse.reglages = reglagesDeLaRun;
                bourse.run = run;
                bourse.cases = cases;
                bourse.horloge = horloge;
                bourse.Fabriquer();

                var bandeau = Poser(new GameObject("Bandeau d'essai")).AddComponent<BandeauDeLArene>();
                bandeau.heros = controle;
                bandeau.Fabriquer();

                // La barre du boss se fabrique à l'image où le boss est engagé.
                var barre = Poser(new GameObject("Barre du boss d'essai")).AddComponent<BarreDuBoss>();
                barre.boss = boss;
                barre.Actualiser();

                var panneau = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
                panneau.heros = controle;
                panneau.Fabriquer();

                var mots = Poser(new GameObject("Mots d'essai")).AddComponent<MotsDesPortes>();
                mots.reglages = reglagesDeLaRun;
                mots.Fabriquer();

                // Les repères au bord ne fabriquent leur toile que pour un point hors de l'écran.
                var reperes = Poser(new GameObject("Repères d'essai")).AddComponent<ReperesAuBord>();
                reperes.salle = salle;
                reperes.Montrer(vue, 1600, 900, new[] { vue.transform.position + vue.transform.forward * 20 + vue.transform.right * 200 });
                Assert.That(reperes.Montres, Is.Not.Empty, "aucun repère fabriqué : sa toile ne serait pas lue");

                var voile = Poser(new GameObject("Voile d'essai")).AddComponent<VoileDuPassage>();
                voile.reglages = reglagesDeLaRun;
                voile.Fabriquer();
                Assert.That(voile.Toile, Is.Not.Null, "le voile n'a pas de toile");

                var toiles = new List<(string nom, Canvas toile)>
                {
                    ("la vie", vie.Toile), ("l'ultime", ultime.Toile), ("le combo", compteur.Toile), ("les cases", cases.Toile), ("la bourse", bourse.Toile),
                    ("le bandeau", bandeau.Toile), ("la barre du boss", barre.Toile), ("le panneau des commandes", panneau.Toile),
                    ("les mots des portes", mots.Toile), ("les repères au bord", reperes.Toile),
                };
                Assert.That(toiles, Has.Count.EqualTo(10), "tous les écrans de l'interface ne sont pas passés en revue");
                foreach (var (nom, toile) in toiles) Assert.That(toile, Is.Not.Null, "la toile de " + nom + " n'est pas fabriquée : son ordre ne serait pas lu");
                var ordres = toiles.Select(t => (t.nom, ordre: t.toile.sortingOrder)).ToList();

                var fautes = FautesDOrdre(voile.Toile.sortingOrder, ordres);
                Assert.That(fautes, Is.Empty, "la toile du voile n'est pas sous celle de chaque écran :\n" + string.Join("\n", fautes));

                int ordreDeLaVie = ordres.First(o => o.nom == "la vie").ordre;
                var surLaVie = FautesDOrdre(ordreDeLaVie + 1, ordres);
                Assert.That(surLaVie.Any(f => f.Contains("la vie")), Is.True, "un voile posé au-dessus de la vie n'est pas vu : " + string.Join("\n", surLaVie));
                Assert.That(FautesDOrdre(voile.Toile.sortingOrder, new List<(string nom, int ordre)>()), Is.Not.Empty, "une liste vide passe : le contrôle ne prouve rien");
            }
        }
    }
}
