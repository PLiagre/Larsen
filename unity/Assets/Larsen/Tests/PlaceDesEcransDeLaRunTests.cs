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
    //   - `Placer` est prouvée seule, sur de petits rectangles : le centre sur le point, ramené dans l'écran à la marge, descendu
    //     sous l'interface, faux quand rien ne tient.
    //   - L'écran de fin est un écran modal au milieu de l'image, comme celui de la mort : il couvre le héros, on ne lui
    //     demande pas le contraire. Son panneau tient dans l'écran, et ses lignes tiennent dans son panneau.
    // Les rectangles viennent des fonctions de leurs écrans, sur les réglages livrés.
    public class PlaceDesEcransDeLaRunTests
    {
        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuButin butin;
        ReglagesDeLaRun reglagesDeLaRun;
        ReglagesDeLEnnemi ennemi;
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
        void SurLaScene(int largeur, int hauteur, bool auSeuil, Action<Camera, ControleDeLaSalle, Vector2, List<Vector2>> verifier)
        {
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var camera = CompteurDuComboTests.Premier<Camera>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var salle = CompteurDuComboTests.Premier<ControleDeLaSalle>(scene);
                var seuil = CompteurDuComboTests.Premier<ButinDuSeuil>(scene);
                var depart = heros.transform.position;
                var ou = depart;
                if (auSeuil)
                {
                    ou = seuil.PointDuSeuil();
                    ou.y = depart.y;
                }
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
                    verifier(vue, salle, pivot, autour);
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
        Vector2 PointDuMot(Camera vue, Porte battant, int largeur, int hauteur)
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
        List<Rect> PlacesDesMots(Camera vue, ControleDeLaSalle salle, int largeur, int hauteur)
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
                fin.Salles.text = string.Format(EcranDeFin.PHRASE_DES_SALLES, 12);
                fin.Duree.text = string.Format(EcranDeFin.PHRASE_DE_LA_DUREE, 123, 45);
                fin.Meilleur.text = string.Format(EcranDeFin.PHRASE_DU_COMBO, 999);
                LayoutRebuilder.ForceRebuildLayoutImmediate(fin.Panneau.rectTransform);

                var toile = new Vector2(largeur * temps.hauteurDeReference / hauteur, temps.hauteurDeReference);
                var cadre = fin.Panneau.rectTransform;
                var panneau = cadre.rect;
                Assert.That(panneau.width, Is.GreaterThan(0));
                Assert.That(panneau.height, Is.GreaterThan(0), "le panneau n'a pas de hauteur : ses textes ne sont pas mis en page");
                Assert.That(panneau.width, Is.LessThanOrEqualTo(toile.x), "le panneau déborde de l'écran en largeur à " + largeur + " × " + hauteur);
                Assert.That(panneau.height, Is.LessThanOrEqualTo(toile.y), "le panneau déborde de l'écran en hauteur à " + largeur + " × " + hauteur);

                var textes = fin.Panneau.GetComponentsInChildren<Text>(true);
                Assert.That(textes.Length, Is.GreaterThanOrEqualTo(6), "le panneau n'a pas ses textes : le contrôle ne prouve rien");
                var coins = new Vector3[4];
                foreach (var texte in textes)
                {
                    Assert.That(texte.text, Is.Not.Empty, texte.name + " est vide");
                    texte.rectTransform.GetWorldCorners(coins);
                    foreach (var coin in coins)
                    {
                        var dansLePanneau = (Vector2)cadre.InverseTransformPoint(coin);
                        Assert.That(dansLePanneau.x, Is.InRange(panneau.xMin - 0.5f, panneau.xMax + 0.5f), texte.name + " sort du panneau");
                        Assert.That(dansLePanneau.y, Is.InRange(panneau.yMin - 0.5f, panneau.yMax + 0.5f), texte.name + " sort du panneau");
                    }
                    Assert.That(texte.preferredHeight, Is.LessThanOrEqualTo(texte.rectTransform.rect.height + 0.5f), texte.name + " déborde en hauteur : " + texte.text);
                }
                foreach (var texte in new[] { fin.Titre, fin.Salles, fin.Duree, fin.Meilleur, fin.Bouton })
                    Assert.That(texte.preferredWidth, Is.LessThanOrEqualTo(texte.rectTransform.rect.width), texte.name + " revient à la ligne : " + texte.text);

                // Un panneau six fois plus étroit fait revenir une ligne à la ligne : le contrôle sait échouer.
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
    }
}
