using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // La barre du boss : sa place à l'écran, aux deux résolutions de la preuve, et ce qu'elle montre pendant le combat.
    //   - Le rectangle de la barre, calculé des réglages du boss livrés, ne coupe aucun rectangle de l'interface que les
    //     repères au bord lisent sans boss (la Vie, l'Ultime, la rangée du combo, les cases, la bourse, le bandeau, le rappel
    //     du panneau) et ne sort pas de l'écran. La fonction qui liste les fautes est pure : une barre posée sur la Vie, ou
    //     hors de l'écran, est vue fautive, et une liste d'interface vide échoue, car elle ne prouve rien.
    //   - Les couleurs de la barre ne sont pas de la famille du danger, jugées par la fonction de `CouleurDuDangerTests` : celles
    //     des réglages livrés, et celles de la barre fabriquée, pleine puis entamée ; une part de la couleur du danger,
    //     sur une copie des réglages, est vue fautive.
    //   - Le mot « boss » au-dessus du cercle du boss, vu de la place de départ du héros dans la première scène, ne couvre ni le
    //     héros ni le disque de sol autour de lui ni aucun rectangle de l'interface, panneau des commandes entier compris, et
    //     ne sort pas de l'écran ; un mot posé sur la Vie, sur le héros ou hors de l'écran est vu fautif.
    //   - Avec le boss, la liste des rectangles de l'interface est celle d'avant plus la barre, en dernier.
    //   - En combat (`EnCombat`), dans l'arène du boss montée loin de l'arène : la barre est cachée avant l'entrée, se voit
    //     pendant le combat avec quatre parts à la mesure des vies du plan, n'allume que la part de la phase entendue, la
    //     vide à mesure des coups, l'éteint quand le boss chancelle, passe à la part suivante à l'entrée de sa phase, et se
    //     cache après la remise ; le corps du boss est repéré au bord de l'écran pendant le combat ; le mot « boss » se tient au-
    //     dessus du cercle avant l'entrée et après la remise, et se cache pendant le combat, la run partie et sous la pause. Le
    //     héros promené sur tout le sol de l'arène de départ, la caméra posée comme celle de la scène, aux quatre tailles
    //     d'écran, le mot ne coupe jamais le panneau des commandes entier ; la liste d'avant, qui ne portait que son rappel,
    //     l'y pose à chaque taille.
    public class PlaceDeLaBarreDuBossTests
    {
        public const string CHEMIN_DES_REGLAGES_DU_BOSS = "Assets/Larsen/Boss/ReglagesDuBoss.asset";

        // Ce que la barre couvre : un rectangle de l'interface qu'elle chevauche, ou l'écran de `largeur` × `hauteur` qu'elle
        // dépasse. Une interface vide est une faute : la preuve ne prouve rien.
        public static List<string> Fautes(Rect barre, IReadOnlyList<Rect> interfaceDeLEcran, int largeur, int hauteur)
        {
            var fautes = new List<string>();
            if (interfaceDeLEcran == null || interfaceDeLEcran.Count == 0)
            {
                fautes.Add("aucun rectangle d'interface à éviter : la preuve ne prouve rien");
                return fautes;
            }
            for (int i = 0; i < interfaceDeLEcran.Count; i++)
                if (barre.Overlaps(interfaceDeLEcran[i])) fautes.Add("la barre " + barre + " passe sur le rectangle " + i + " de l'interface " + interfaceDeLEcran[i]);
            if (barre.xMin < 0 || barre.yMin < 0 || barre.xMax > largeur || barre.yMax > hauteur) fautes.Add("la barre " + barre + " sort de l'écran");
            return fautes;
        }

        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuBoss reglagesDuBoss;
        ReglagesDesCouches couches;
        ReglagesDuButin butin;
        ReglagesDeLaRun reglagesDeLaRun;
        int emplacements;

        [SetUp]
        public void Preparer()
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            couches = CouchesEnSceneTests.CouchesLivrees();
            reglagesDuBoss = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(CHEMIN_DES_REGLAGES_DU_BOSS);
            Assert.That(reglagesDuBoss, Is.Not.Null, "les réglages du boss ne sont pas à " + CHEMIN_DES_REGLAGES_DU_BOSS);
            butin = AssetDatabase.LoadAssetAtPath<ReglagesDuButin>(ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            Assert.That(butin, Is.Not.Null, "les réglages du butin ne sont pas à " + ButinSurLeSeuilTests.CHEMIN_DES_REGLAGES);
            reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
            var texte = AssetDatabase.LoadAssetAtPath<TextAsset>(ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            Assert.That(texte, Is.Not.Null, "le fichier d'objets du jeu n'est pas à " + ButinSurLeSeuilTests.CHEMIN_DES_OBJETS);
            emplacements = Butin.Lire(texte.text).Emplacements.Count;
        }

        [TearDown]
        public void Ranger()
        {
            Object.DestroyImmediate(reglagesDuHeros);
            Object.DestroyImmediate(couches);
        }

        // Les rectangles de l'interface que les repères au bord lisent sans boss, sur les réglages livrés.
        List<Rect> InterfaceSansBoss(int largeur, int hauteur) =>
            ReperesAuBord.RectanglesDeLInterface(reglagesDuHeros, couches, butin, emplacements, largeur, hauteur, reglagesDeLaRun);

        // ------------------------------- la place

        [TestCase(1280, 720, TestName = "LaBarreDuBossNeCoupeRien_1280x720")]
        [TestCase(1600, 900, TestName = "LaBarreDuBossNeCoupeRien_1600x900")]
        public void LaBarreDuBossNeCoupeAucunRectangleDeLInterfaceNiNeSortDeLEcran(int largeur, int hauteur)
        {
            Assert.That(reglagesDuBoss.largeurDeLaBarre, Is.GreaterThan(0), "la barre n'a pas de largeur : la preuve ne prouve rien");
            Assert.That(reglagesDuBoss.hauteurDeLaBarre, Is.GreaterThan(0), "la barre n'a pas de hauteur : la preuve ne prouve rien");
            var interfaceDeLEcran = InterfaceSansBoss(largeur, hauteur);
            Assert.That(interfaceDeLEcran, Has.Count.GreaterThanOrEqualTo(6), "l'interface n'a pas tous ses rectangles : la preuve ne prouve rien");
            var fautes = Fautes(BarreDuBoss.Rectangle(reglagesDuBoss, largeur, hauteur), interfaceDeLEcran, largeur, hauteur);
            Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
        }

        // Rouge d'abord : une barre posée sur la Vie est vue fautive, une liste vide échoue, une barre hors de l'écran est vue ;
        // la barre livrée ne l'est pas.
        [Test]
        public void UneBarrePoseeSurLaVieOuHorsDeLEcranEstVueFautiveEtUneListeVideEchoue()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            var interfaceDeLEcran = InterfaceSansBoss(LARGEUR, HAUTEUR);
            var livree = BarreDuBoss.Rectangle(reglagesDuBoss, LARGEUR, HAUTEUR);
            Assert.That(Fautes(livree, interfaceDeLEcran, LARGEUR, HAUTEUR), Is.Empty, "la barre livrée est vue fautive");

            var vie = JaugeDeVie.Rectangle(reglagesDuHeros, HAUTEUR);
            var surLaVie = Fautes(new Rect(vie.x, vie.y, livree.width, livree.height), interfaceDeLEcran, LARGEUR, HAUTEUR);
            Assert.That(surLaVie, Is.Not.Empty, "une barre posée sur la Vie n'est pas vue");

            Assert.That(Fautes(livree, new List<Rect>(), LARGEUR, HAUTEUR), Is.Not.Empty, "une liste vide passe : le contrôle ne prouve rien");

            var dehors = Fautes(new Rect(LARGEUR - livree.width / 2, livree.y, livree.width, livree.height), interfaceDeLEcran, LARGEUR, HAUTEUR);
            Assert.That(dehors.Any(f => f.Contains("sort de l'écran")), Is.True, "une barre qui sort de l'écran n'est pas vue : " + string.Join("\n", dehors));
        }

        [Test]
        public void LaBarreEstAuMilieuDeLaLargeurAMargeDuBas()
        {
            foreach (var (largeur, hauteur) in new[] { (1280, 720), (1600, 900) })
            {
                var barre = BarreDuBoss.Rectangle(reglagesDuBoss, largeur, hauteur);
                Assert.That(barre.center.x, Is.EqualTo(largeur / 2f).Within(0.01f), "la barre n'est pas au milieu de l'écran à " + largeur);
                Assert.That(barre.yMin, Is.EqualTo(reglagesDuBoss.margeDeLaBarre), "la barre n'est pas à sa marge du bas à " + largeur);
                Assert.That(barre.size, Is.EqualTo(new Vector2(reglagesDuBoss.largeurDeLaBarre, reglagesDuBoss.hauteurDeLaBarre)));
            }
        }

        [Test]
        public void LesPartsRemplissentLaBarreAvecLeursEcartsEtSuiventLaVie()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            var vies = new List<int> { 250, 300, 200, 350 };
            var barre = BarreDuBoss.Rectangle(reglagesDuBoss, LARGEUR, HAUTEUR);
            float somme = 0;
            for (int i = 0; i < vies.Count; i++)
            {
                var part = BarreDuBoss.RectangleDUnePart(reglagesDuBoss, vies, i, LARGEUR, HAUTEUR);
                Assert.That(part.width, Is.GreaterThan(0));
                Assert.That(part.yMin, Is.EqualTo(barre.yMin));
                Assert.That(part.height, Is.EqualTo(barre.height));
                if (i > 0)
                {
                    var avant = BarreDuBoss.RectangleDUnePart(reglagesDuBoss, vies, i - 1, LARGEUR, HAUTEUR);
                    Assert.That(part.xMin - avant.xMax, Is.EqualTo(reglagesDuBoss.ecartEntreLesParts).Within(0.01f), "l'écart entre les parts " + (i - 1) + " et " + i);
                    Assert.That(part.width / avant.width, Is.EqualTo(vies[i] / (float)vies[i - 1]).Within(0.001f), "la part " + i + " n'est pas à la mesure de sa vie");
                }
                somme += part.width;
            }
            Assert.That(BarreDuBoss.RectangleDUnePart(reglagesDuBoss, vies, 0, LARGEUR, HAUTEUR).xMin, Is.EqualTo(barre.xMin).Within(0.01f));
            Assert.That(BarreDuBoss.RectangleDUnePart(reglagesDuBoss, vies, vies.Count - 1, LARGEUR, HAUTEUR).xMax, Is.EqualTo(barre.xMax).Within(0.01f));
            Assert.That(somme + (vies.Count - 1) * reglagesDuBoss.ecartEntreLesParts, Is.EqualTo(barre.width).Within(0.01f));
            Assert.That(BarreDuBoss.RectangleDUnePart(reglagesDuBoss, vies, vies.Count, LARGEUR, HAUTEUR), Is.EqualTo(Rect.zero), "un rang hors du plan a une place");
        }

        // ------------------------------- les couleurs

        // Les trois couleurs de la barre, telles que les réglages `r` les donnent.
        static List<(string ou, Color couleur)> CouleursDeLaBarre(ReglagesDuBoss r) => new List<(string ou, Color couleur)>
        {
            ("couleur de la part", r.couleurDeLaPart),
            ("couleur du fond d'une part", r.couleurDuFondDeLaPart),
            ("couleur d'une part éteinte", r.couleurDUnePartEteinte),
        };

        // Rouge d'abord : les couleurs livrées ne sont pas du danger, et une copie des réglages dont la part a la couleur du
        // danger est vue fautive, sans toucher l'asset.
        [Test]
        public void UnePartDuDangerEstVueFautiveEtLesCouleursLivreesNeLeSontPas()
        {
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            Assert.That(CouleurDuDangerTests.Fautes(CouleursDeLaBarre(reglagesDuBoss), danger), Is.Empty, "une couleur livrée de la barre se lit comme le danger");
            var copie = Object.Instantiate(reglagesDuBoss);
            try
            {
                copie.couleurDeLaPart = CouleurDuDangerTests.UneCouleurDeLaFamille();
                var fautes = CouleurDuDangerTests.Fautes(CouleursDeLaBarre(copie), danger);
                Assert.That(fautes, Has.Count.EqualTo(1), "une part de la couleur du danger n'est pas vue :\n" + string.Join("\n", fautes));
                Assert.That(fautes[0], Does.Contain("couleur de la part"));
                Assert.That(reglagesDuBoss.couleurDeLaPart, Is.Not.EqualTo(copie.couleurDeLaPart), "l'asset livré a été touché");
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // ------------------------------- le mot du boss

        // Les zones qu'un mot ne couvre jamais : la Vie, l'Ultime, le bandeau, la rangée du combo, les cases, le compteur de
        // la bourse, le rappel du panneau, et le panneau des commandes entier, qui se montre tant que le mot du boss se voit.
        List<(string nom, Rect zone)> ZonesAEviter(int largeur, int hauteur)
        {
            var zones = CompteurDuComboTests.ZonesDuHaut(reglagesDuHeros, largeur, hauteur);
            zones.Add(("la rangée du combo", CompteurDuCombo.RectangleDeLaRangee(reglagesDuHeros, couches, hauteur)));
            zones.Add(("les cases", EmplacementsDuHeros.Rectangle(butin, reglagesDuHeros, couches, emplacements, hauteur)));
            zones.Add(("le compteur de la bourse", BourseDuHeros.Rectangle(reglagesDeLaRun, butin, reglagesDuHeros, couches, emplacements, hauteur)));
            zones.Add(("le rappel du panneau", PanneauDesCommandes.RectangleDuRappel(reglagesDuHeros)));
            zones.Add(("le panneau des commandes", PanneauEntier()));
            return zones;
        }

        // Le rectangle du panneau des commandes entier, tiré des lignes des liaisons livrées et des réglages du héros.
        Rect PanneauEntier()
        {
            var temps = AssetDatabase.LoadAssetAtPath<ReglagesDuTemps>(HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            Assert.That(temps, Is.Not.Null, "les réglages du temps ne sont pas à " + HorlogeDuMorceauTests.CHEMIN_DES_REGLAGES);
            using (var heros = new EntreesDuHeros())
            using (var pause = new EntreesDuTemps())
                return PanneauDesCommandes.Rectangle(reglagesDuHeros, LegendesDesCommandes.Lignes(heros, pause, temps, touche => touche));
        }

        // L'interface que le mot du boss évite avant la run : celle des repères au bord, plus le panneau entier.
        List<Rect> InterfaceAvantLaRun(int largeur, int hauteur)
        {
            var liste = InterfaceSansBoss(largeur, hauteur);
            liste.Add(PanneauEntier());
            return liste;
        }

        // Joue `verifier` sur la première scène, le héros à sa place de départ, la caméra de la scène : le point d'écran du mot du
        // boss (le centre de son cercle, en miroir du cercle de départ de la salle, relevé de `hauteurDesMots`), le pivot du héros
        // et les points du disque de sol autour de lui.
        void SurLaScene(int largeur, int hauteur, System.Action<Vector2, Vector2, List<Vector2>> verifier)
        {
            var ennemi = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(EnnemiTests.CHEMIN_DU_REGLAGE);
            Assert.That(ennemi, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + EnnemiTests.CHEMIN_DU_REGLAGE);
            CompteurDuComboTests.DansLaScene(scene =>
            {
                var camera = CompteurDuComboTests.Premier<Camera>(scene);
                var heros = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                var salle = CompteurDuComboTests.Premier<ControleDeLaSalle>(scene);
                var (pivot, autour) = CompteurDuComboTests.PointsAutourDuHeros(camera, heros, PanneauDesCommandes.BorneDuSol(ennemi, heros.Corps.radius), largeur, hauteur);
                Assert.That(pivot.x, Is.InRange(largeur / 3f, largeur * 2 / 3f), "le héros n'est pas au tiers central de la largeur : la projection est fausse");
                Assert.That(pivot.y, Is.InRange(hauteur / 3f, hauteur * 2 / 3f), "le héros n'est pas au tiers central de la hauteur : la projection est fausse");

                // Le cercle du boss est celui de départ, en miroir autour de l'axe nord-sud de la salle.
                var depart = salle.depart.position;
                var cercle = new Vector3(2 * salle.transform.position.x - depart.x, depart.y, depart.z);
                var point = cercle + Vector3.up * reglagesDeLaRun.hauteurDesMots;
                Assert.That(camera.worldToCameraMatrix.MultiplyPoint(point).z, Is.LessThan(-camera.nearClipPlane), "le cercle du boss est derrière la caméra");
                verifier(PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, point), pivot, autour);
            });
        }

        [TestCase(1280, 720, TestName = "LeMotDuBossNeCouvreRien_1280x720")]
        [TestCase(1600, 900, TestName = "LeMotDuBossNeCouvreRien_1600x900")]
        public void LeMotDuBossNeCouvreNiLeHerosNiLeDisqueNiLInterfaceNiNeSortDeLEcran(int largeur, int hauteur)
        {
            Assert.That(reglagesDeLaRun.largeurDUnMot, Is.GreaterThan(0), "un mot n'a pas de largeur : la preuve ne prouve rien");
            Assert.That(reglagesDeLaRun.hauteurDUnMot, Is.GreaterThan(0), "un mot n'a pas de hauteur : la preuve ne prouve rien");
            SurLaScene(largeur, hauteur, (ecran, pivot, autour) =>
            {
                Assert.That(MotsDesPortes.Placer(ecran, reglagesDeLaRun, InterfaceAvantLaRun(largeur, hauteur), largeur, hauteur, out var place), Is.True,
                    "le mot du boss n'a pas de place à " + largeur + " × " + hauteur);
                var fautes = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot du boss", place, ZonesAEviter(largeur, hauteur), pivot, autour, largeur, hauteur);
                Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes));
            });
        }

        // Rouge d'abord : un mot posé sur la Vie, sur le héros ou hors de l'écran est vu fautif ; le mot placé ne l'est pas.
        [Test]
        public void UnMotDuBossPoseSurLaVieSurLeHerosOuHorsDeLEcranEstVuFautif()
        {
            const int LARGEUR = 1280, HAUTEUR = 720;
            SurLaScene(LARGEUR, HAUTEUR, (ecran, pivot, autour) =>
            {
                var zones = ZonesAEviter(LARGEUR, HAUTEUR);
                Assert.That(MotsDesPortes.Placer(ecran, reglagesDeLaRun, InterfaceAvantLaRun(LARGEUR, HAUTEUR), LARGEUR, HAUTEUR, out var place), Is.True);
                Assert.That(PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", place, zones, pivot, autour, LARGEUR, HAUTEUR), Is.Empty, "le mot placé est vu fautif");

                var vie = zones.First(z => z.nom == "la Vie").zone;
                var surLaVie = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", new Rect(vie.x, vie.y, place.width, place.height), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLaVie.Any(f => f.Contains("la Vie")), Is.True, "un mot posé sur la Vie n'est pas vu : " + string.Join("\n", surLaVie));

                var surLeHeros = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", new Rect(pivot.x - place.width / 2, pivot.y - place.height / 2, place.width, place.height), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(surLeHeros.Any(f => f.Contains("héros") || f.Contains("cercle")), Is.True, "un mot posé sur le héros n'est pas vu : " + string.Join("\n", surLeHeros));

                var dehors = PlaceDeLaCarteEtDesCasesTests.Fautes("le mot", new Rect(LARGEUR - place.width / 2, place.y, place.width, place.height), zones, pivot, autour, LARGEUR, HAUTEUR);
                Assert.That(dehors.Any(f => f.Contains("sort de l'écran")), Is.True, "un mot qui sort de l'écran n'est pas vu : " + string.Join("\n", dehors));
            });
        }

        // ------------------------------- dans la liste de l'interface

        [Test]
        public void LaListeDeLInterfaceAvecLeBossEstCelleDAvantPlusLaBarreEnDernier()
        {
            foreach (var (largeur, hauteur) in new[] { (1280, 720), (1600, 900) })
            {
                var sans = InterfaceSansBoss(largeur, hauteur);
                Assert.That(sans, Is.Not.Empty, "l'interface est vide : le test ne prouve rien");
                var avec = ReperesAuBord.RectanglesDeLInterface(reglagesDuHeros, couches, butin, emplacements, largeur, hauteur, reglagesDeLaRun, reglagesDuBoss);
                Assert.That(avec, Has.Count.EqualTo(sans.Count + 1), "la barre n'est pas ajoutée à la liste, à " + largeur + " × " + hauteur);
                Assert.That(avec.Take(sans.Count), Is.EqualTo(sans), "la liste change autre chose que la barre");
                Assert.That(avec.Last(), Is.EqualTo(BarreDuBoss.Rectangle(reglagesDuBoss, largeur, hauteur)), "la barre n'est pas la dernière de la liste");
                Assert.That(ReperesAuBord.RectanglesDeLInterface(reglagesDuHeros, couches, butin, emplacements, largeur, hauteur, reglagesDeLaRun, null), Is.EqualTo(sans),
                    "sans boss, la liste n'est pas celle d'avant");
            }
        }

        // ------------------------------- en combat

        // La barre sur le boss d'essai : cachée avant l'entrée, puis allumée part par part au fil des phases.
        public class EnCombat : BossEnSceneEnEssai
        {
            const int LARGEUR_DE_L_ECRAN = 1280, HAUTEUR_DE_L_ECRAN = 720;

            BarreDuBoss barre;
            MotsDesPortes mots;
            ReglagesDeLaRun reglagesDeLaRun;

            // Monte l'arène du boss et pose la barre, reliée au boss, puis les mots, sous une caméra au-dessus de la salle
            // d'essai tournée vers le cercle du boss.
            void Preparer()
            {
                Monter();
                barre = Poser(new GameObject("Barre du boss d'essai")).AddComponent<BarreDuBoss>();
                barre.boss = boss;
                barre.Actualiser();

                reglagesDeLaRun = AssetDatabase.LoadAssetAtPath<ReglagesDeLaRun>(RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
                Assert.That(reglagesDeLaRun, Is.Not.Null, "les réglages de la run ne sont pas à " + RunEnSceneTests.CHEMIN_DES_REGLAGES_DE_LA_RUN);
                var vue = Poser(new GameObject("Caméra d'essai")).AddComponent<Camera>();
                vue.transform.position = salle.transform.position + new Vector3(0, 12, 2);
                vue.transform.LookAt(boss.cercle.position + new Vector3(0, 0.5f, 0));
                mots = Poser(new GameObject("Mots d'essai")).AddComponent<MotsDesPortes>();
                mots.reglages = reglagesDeLaRun;
                mots.run = run;
                mots.salle = salle;
                mots.heros = controle;
                mots.boss = boss;
                mots.vue = vue;
                mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            }

            // Une image du jeu, puis celle des mots.
            void ImageEtMots()
            {
                Image(ProchaineImage);
                mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
            }

            // Une image du jeu, puis celle de la barre.
            void ImageEtBarre()
            {
                Image(ProchaineImage);
                barre.Actualiser();
            }

            List<int> Vies() => Plan.Phases.Select(p => p.Vie).ToList();

            // Toutes les parts sont éteintes, sauf `allumee` quand elle est lue ; chaque couleur est celle des réglages.
            void VerifierLesParts(int allumee)
            {
                var r = boss.Reglages;
                Assert.That(barre.Fonds, Has.Count.EqualTo(Plan.Phases.Count));
                Assert.That(barre.Remplissages, Has.Count.EqualTo(Plan.Phases.Count));
                for (int i = 0; i < Plan.Phases.Count; i++)
                {
                    bool allumeeIci = i == allumee;
                    Assert.That(barre.Allumee(i), Is.EqualTo(allumeeIci), "la part " + i + (allumeeIci ? " n'est pas allumée" : " est allumée"));
                    Assert.That(barre.Fonds[i].color, Is.EqualTo(allumeeIci ? r.couleurDuFondDeLaPart : r.couleurDUnePartEteinte), "le fond de la part " + i);
                    Assert.That(barre.Remplissages[i].enabled, Is.EqualTo(allumeeIci), "le remplissage de la part " + i);
                    if (!allumeeIci) Assert.That(barre.Remplissage(i), Is.Zero, "la part " + i + " éteinte a un remplissage");
                }
            }

            [Test]
            public void LaBarreEstCacheeAvantLEntree()
            {
                Preparer();
                Assert.That(boss.Engage, Is.False, "le boss est engagé avant l'entrée du héros : le test ne prouve rien");
                Assert.That(barre.Visible, Is.False, "la barre se voit avant le combat");
                Assert.That(barre.Toile == null || !barre.Toile.enabled, Is.True, "la toile de la barre est allumée avant le combat");
                Assert.That(salle.BarreDuBoss, Is.Null);
            }

            [Test]
            public void LaBarreSeVoitEnCombatEtAllumeLaPartDeLaPhaseEntendue()
            {
                Preparer();
                Entrer();
                barre.Actualiser();
                Assert.That(barre.Visible, Is.True, "la barre ne se voit pas dès l'entrée du héros dans le cercle");
                Assert.That(barre.Toile, Is.Not.Null);
                Assert.That(barre.Toile.enabled, Is.True);
                Assert.That(salle.BarreDuBoss, Is.SameAs(boss.Reglages), "la salle ne laisse pas la place de la barre");
                VerifierLesParts(Combat.Phase);

                AttendreLaPremierePhase();
                barre.Actualiser();
                Assert.That(Combat.Phase, Is.Zero);
                VerifierLesParts(0);
                Assert.That(barre.Remplissage(0), Is.EqualTo(1f).Within(0.0001f), "la première part n'est pas pleine");
                Assert.That(barre.Remplissages[0].rectTransform.anchorMax.x, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(barre.Fonds[0].raycastTarget, Is.False);
                Assert.That(barre.Remplissages[0].raycastTarget, Is.False);
            }

            [Test]
            public void LesPartsOntLaLargeurDeLeurVieEtLaPlaceDuRectangle()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                barre.Actualiser();
                var r = boss.Reglages;
                var vies = Vies();
                Assert.That(vies, Has.Count.EqualTo(4), "le boss n'a pas quatre phases : le test ne prouve rien");
                float total = vies.Sum();
                float utile = r.largeurDeLaBarre - (vies.Count - 1) * r.ecartEntreLesParts;
                const int LARGEUR = 1280, HAUTEUR = 720;
                for (int i = 0; i < vies.Count; i++)
                {
                    var rect = barre.Fonds[i].rectTransform;
                    Assert.That(rect.sizeDelta.x, Is.EqualTo(utile * vies[i] / total).Within(0.5f), "la largeur de la part " + i);
                    Assert.That(rect.sizeDelta.y, Is.EqualTo(r.hauteurDeLaBarre).Within(0.5f), "la hauteur de la part " + i);
                    // La part est ancrée au milieu de la largeur : sa place d'écran est son décalage du milieu.
                    var place = BarreDuBoss.RectangleDUnePart(r, vies, i, LARGEUR, HAUTEUR);
                    Assert.That(rect.anchoredPosition.x + LARGEUR / 2f, Is.EqualTo(place.x).Within(0.5f), "la place de la part " + i);
                    Assert.That(rect.anchoredPosition.y, Is.EqualTo(r.margeDeLaBarre).Within(0.5f), "la part " + i + " n'est pas à la marge du bas");
                }
            }

            [Test]
            public void UnCoupDuHerosVideLaPartEntendueDeCeQuIlLuiEnleve()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                int vie = Plan.Phases[0].Vie;
                boss.Corps.Encaisser(reglages, 10, true);
                barre.Actualiser();
                Assert.That(Combat.VieDeLaPart, Is.EqualTo(vie - 10), "le coup n'a pas mordu sur la part : le test ne prouve rien");
                Assert.That(barre.Remplissage(0), Is.EqualTo((vie - 10) / (float)vie).Within(0.0001f));
                Assert.That(barre.Remplissages[0].rectTransform.anchorMax.x, Is.EqualTo((vie - 10) / (float)vie).Within(0.0001f), "le remplissage n'est pas rogné depuis la droite");
                Assert.That(barre.Remplissages[0].rectTransform.anchorMin.x, Is.Zero, "le remplissage ne part pas de la gauche");
                VerifierLesParts(0);
            }

            [Test]
            public void LaPartSuivanteSAllumeALEntreeDeSaPhase()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                PasserALaPhaseSuivante();
                barre.Actualiser();
                Assert.That(Combat.Phase, Is.EqualTo(1));
                Assert.That(barre.Allumee(0), Is.False, "la part vidée reste allumée");
                Assert.That(barre.Allumee(1), Is.True, "la part suivante ne s'allume pas");
                Assert.That(barre.Remplissage(1), Is.EqualTo(1f).Within(0.0001f), "la part suivante n'est pas pleine");
                VerifierLesParts(1);
            }

            [Test]
            public void LaPartEnCoursSEteintQuandLeBossChancelle()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                ViderLaPart();
                ImageEtBarre();
                Assert.That(Combat.Chancelle, Is.True, "le boss ne chancelle pas : le test ne prouve rien");
                Assert.That(Combat.Phase, Is.Zero, "le boss est déjà passé à la phase suivante : le test ne prouve rien");
                VerifierLesParts(-1);
                Assert.That(barre.Visible, Is.True, "la barre se cache pendant le chancellement");
            }

            [Test]
            public void LeCorpsDuBossEstReperePendantLeCombatEtLaBarreSeCacheApresLaRemise()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                var corps = boss.Corps.transform;
                Assert.That(salle.PointsAReperer.Contains(corps), Is.True, "le corps du boss n'est pas repéré pendant le combat");
                // La toile se fabrique à la première image où la barre se montre : pendant le combat, elle est là et allumée.
                barre.Actualiser();
                Assert.That(barre.Visible, Is.True, "la barre ne se voit pas pendant le combat : le test ne prouve rien");
                Assert.That(barre.Toile, Is.Not.Null, "la toile de la barre n'est pas fabriquée pendant le combat");
                Assert.That(barre.Toile.enabled, Is.True, "la toile de la barre est éteinte pendant le combat : le test ne prouve rien");

                boss.Remettre();
                barre.Actualiser();
                Assert.That(salle.PointsAReperer.Contains(corps), Is.False, "le corps du boss est encore repéré après la remise");
                Assert.That(salle.BarreDuBoss, Is.Null, "la salle garde la place de la barre après la remise");
                Assert.That(barre.Visible, Is.False, "la barre se voit après la remise");
                Assert.That(barre.Toile.enabled, Is.False, "la toile de la barre est allumée après la remise");
            }

            // La barre fabriquée, pleine puis entamée : chaque fond et chaque remplissage montré est relevé, et aucune couleur ne se
            // lit comme le danger. Chaque part donne au moins une couleur.
            [Test]
            public void AucuneCouleurDeLaBarreDuBossFabriqueeNEstDeLaFamilleDuDanger()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                var lues = new List<(string ou, Color couleur)>();
                int remplissages = 0;
                void Relever(string quand)
                {
                    for (int i = 0; i < barre.Fonds.Count; i++)
                    {
                        lues.Add((quand + ", fond de la part " + i, barre.Fonds[i].color));
                        if (!barre.Remplissages[i].enabled) continue;
                        lues.Add((quand + ", remplissage de la part " + i, barre.Remplissages[i].color));
                        remplissages++;
                    }
                }

                barre.Actualiser();
                Assert.That(barre.Remplissage(0), Is.EqualTo(1f).Within(0.0001f), "la barre n'est pas pleine : le test ne prouve rien");
                Relever("barre pleine");
                boss.Corps.Encaisser(reglages, 10, true);
                barre.Actualiser();
                Assert.That(barre.Remplissage(0), Is.LessThan(1f), "la barre n'est pas entamée : le test ne prouve rien");
                Relever("barre entamée");

                Assert.That(barre.Fonds, Has.Count.EqualTo(Plan.Phases.Count));
                for (int i = 0; i < barre.Fonds.Count; i++)
                {
                    int rang = i;
                    Assert.That(lues.Count(l => l.ou.Contains("part " + rang)), Is.GreaterThanOrEqualTo(2), "la part " + rang + " n'a pas de couleur relevée pleine et entamée");
                }
                Assert.That(remplissages, Is.GreaterThanOrEqualTo(2), "aucun remplissage relevé : le test ne prouve rien");
                var fautes = CouleurDuDangerTests.Fautes(lues, CouleurDuDangerTests.CouleurDuDanger());
                Assert.That(fautes, Is.Empty, "des couleurs de la barre du boss se lisent comme le danger :\n" + string.Join("\n", fautes));
            }

            // Le mot « boss » se tient au-dessus du cercle tant qu'il se voit : avant l'entrée, et de nouveau une fois le boss remis ;
            // pendant le combat et la run partie, il n'est pas là. Les mots des portes n'en sont pas touchés.
            [Test]
            public void LeMotDuBossSeTientAuDessusDuCercleTantQuIlSeVoit()
            {
                Preparer();
                Assert.That(boss.CercleOuvert, Is.True, "le cercle du boss ne se voit pas avant l'entrée : le test ne prouve rien");
                Assert.That(mots.MotDuBoss, Is.EqualTo("boss"));
                Assert.That(mots.MotDuBoss, Is.EqualTo(MotsDesPortes.MOT_DU_BOSS));
                Assert.That(mots.PlaceDuMotDuBoss.size, Is.EqualTo(new Vector2(reglagesDeLaRun.largeurDUnMot, reglagesDeLaRun.hauteurDUnMot)), "le mot n'a pas la taille d'un mot de porte");
                Assert.That(mots.Mots, Is.Empty, "un mot de porte se montre avec le mot du boss");
                Assert.That(mots.Places, Is.Empty);
                Assert.That(mots.Toile, Is.Not.Null, "le mot du boss n'a pas de toile");
                Assert.That(mots.Toile.enabled, Is.True, "la toile ne s'allume pas pour le mot du boss seul");
                var textes = mots.Toile.GetComponentsInChildren<UnityEngine.UI.Text>(false);
                Assert.That(textes.Select(t => t.text), Is.EqualTo(new[] { "boss" }), "le mot du boss n'est pas le seul texte montré");
                Assert.That(textes[0].color, Is.EqualTo(reglagesDeLaRun.couleurDesMots));
                Assert.That(textes[0].fontSize, Is.EqualTo(reglagesDeLaRun.tailleDuTexteDesMots));
                Assert.That(mots.Toile.GetComponentsInChildren<UnityEngine.UI.Image>(false).Select(i => i.color), Has.All.EqualTo(reglagesDeLaRun.couleurDuFondDesMots));
                Assert.That(mots.Toile.GetComponentsInChildren<UnityEngine.UI.Graphic>(true), Has.All.Matches<UnityEngine.UI.Graphic>(g => !g.raycastTarget), "le mot du boss reçoit les entrées");
                var toile = mots.Toile;

                Entrer();
                mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
                Assert.That(mots.MotDuBoss, Is.EqualTo(""), "le mot du boss reste pendant le combat");
                Assert.That(mots.PlaceDuMotDuBoss, Is.EqualTo(Rect.zero));
                Assert.That(mots.Toile.enabled, Is.False, "la toile reste allumée sans mot");
                ImageEtMots();
                Assert.That(mots.MotDuBoss, Is.EqualTo(""));

                boss.Remettre();
                salle.Remettre();
                ImageEtMots();
                Assert.That(mots.MotDuBoss, Is.EqualTo("boss"), "le cercle revu, le mot du boss ne revient pas");
                Assert.That(mots.Toile, Is.SameAs(toile), "la toile est refabriquée");
                Assert.That(mots.Toile.enabled, Is.True);
            }

            [Test]
            public void LaRunPartieLeMotDuBossSeCache()
            {
                Preparer();
                Assert.That(mots.MotDuBoss, Is.EqualTo("boss"), "le mot du boss ne se voit pas avant la run : le test ne prouve rien");
                controle.Placer(salle.depart.position + Vector3.up);
                Physics.SyncTransforms();
                ImageEtMots();
                Assert.That(run.Partie, Is.True, "le cercle de départ ne lance pas la run : le test ne prouve rien");
                Assert.That(mots.MotDuBoss, Is.EqualTo(""), "le mot du boss reste une fois la run partie");
                Assert.That(mots.Toile.enabled, Is.False);
            }

            static readonly (int largeur, int hauteur)[] TAILLES_DE_L_ECRAN = { (1280, 720), (1600, 900), (1920, 1080), (1280, 800) };
            // Le pas de la grille où le héros se promène sur le sol de l'arène.
            const float PAS_DE_LA_PROMENADE_M = 0.5f;

            // Pose le cercle du boss là où la première scène le met par rapport à sa salle, et une caméra qui a l'objectif et
            // l'orientation de celle de la scène. Rend l'écart de cette caméra au héros, la hauteur du héros au-dessus de la
            // salle, et l'étendue du sol de la scène en (x, z), relative à sa salle.
            Camera CommeLaScene(out Vector3 ecart, out float hauteurDuHeros, out Rect sol)
            {
                Vector3 e = default, cercle = default;
                float h = 0, champ = 0, pres = 0, loin = 0;
                Rect s = default;
                Quaternion orientation = default;
                CompteurDuComboTests.DansLaScene(scene =>
                {
                    var vue = CompteurDuComboTests.Premier<CameraDuHeros>(scene).GetComponent<Camera>();
                    var herosDeLaScene = CompteurDuComboTests.Premier<ControleDuHeros>(scene);
                    var origine = CompteurDuComboTests.Premier<ControleDeLaSalle>(scene).transform.position;
                    var bossDeLaScene = CompteurDuComboTests.Premier<ControleDuBoss>(scene);
                    Assert.That(bossDeLaScene.cercle, Is.Not.Null, "le boss de la scène n'a pas de cercle");
                    e = vue.transform.position - herosDeLaScene.transform.position;
                    h = herosDeLaScene.transform.position.y - origine.y;
                    cercle = bossDeLaScene.cercle.position - origine;
                    champ = vue.fieldOfView;
                    pres = vue.nearClipPlane;
                    loin = vue.farClipPlane;
                    orientation = vue.transform.rotation;
                    var leSol = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).FirstOrDefault(t => t.name == "Sol");
                    Assert.That(leSol, Is.Not.Null, "la scène n'a pas de sol");
                    var rendu = leSol.GetComponent<Renderer>();
                    Assert.That(rendu, Is.Not.Null, "le sol de la scène n'a pas de rendu : son étendue n'est pas connue");
                    var b = rendu.bounds;
                    s = Rect.MinMaxRect(b.min.x - origine.x, b.min.z - origine.z, b.max.x - origine.x, b.max.z - origine.z);
                });
                boss.cercle.position = salle.transform.position + cercle;
                var camera = Poser(new GameObject("Caméra de la scène")).AddComponent<Camera>();
                camera.enabled = false;
                camera.fieldOfView = champ;
                camera.nearClipPlane = pres;
                camera.farClipPlane = loin;
                camera.transform.rotation = orientation;
                ecart = e;
                hauteurDuHeros = h;
                sol = s;
                return camera;
            }

            // Le héros promené sur tout le sol de l'arène de départ, la caméra à l'écart de la scène, aux quatre tailles
            // d'écran : partout où le mot « boss » se montre, il ne coupe pas le panneau des commandes entier, et il se montre
            // au moins une fois par taille. Rouge d'abord : aux mêmes places, la liste d'avant (le rappel du panneau seul)
            // pose le mot sur le panneau entier au moins une fois.
            [Test]
            public void PromeneSurLeSolLeHerosNeVoitJamaisLeMotDuBossSousLePanneauEntier()
            {
                Preparer();
                var camera = CommeLaScene(out var ecart, out float hauteurDuHeros, out var sol);
                var panneau = Poser(new GameObject("Panneau d'essai")).AddComponent<PanneauDesCommandes>();
                panneau.heros = controle;
                panneau.salle = salle;
                panneau.run = run;
                panneau.boss = boss;
                panneau.NomDeLaTouche = touche => touche;
                panneau.Fabriquer();
                panneau.Actualiser();
                Assert.That(panneau.Visible, Is.True, "le panneau entier ne se voit pas avant la run : le test ne prouve rien");
                Assert.That(boss.CercleOuvert, Is.True, "le cercle du boss ne se voit pas avant la run : le test ne prouve rien");
                mots.vue = camera;
                mots.PanneauDeLaScene = panneau;
                var entier = panneau.RectangleALEcran;
                Assert.That(entier.width > 0 && entier.height > 0, Is.True, "le panneau entier n'a pas de rectangle : le test ne prouve rien");

                float rayon = controle.Corps.radius;
                var point = boss.cercle.position + Vector3.up * reglagesDeLaRun.hauteurDesMots;
                var compte = new List<string>();
                foreach (var (largeur, hauteur) in TAILLES_DE_L_ECRAN)
                {
                    int places = 0, montres = 0, avant = 0;
                    var fautes = new List<string>();
                    for (float x = sol.xMin + rayon; x <= sol.xMax - rayon; x += PAS_DE_LA_PROMENADE_M)
                    {
                        for (float z = sol.yMin + rayon; z <= sol.yMax - rayon; z += PAS_DE_LA_PROMENADE_M)
                        {
                            var place = salle.transform.position + new Vector3(x, hauteurDuHeros, z);
                            controle.Placer(place);
                            camera.transform.position = place + ecart;
                            places++;
                            mots.Actualiser(largeur, hauteur);
                            if (mots.MotDuBoss == MotsDesPortes.MOT_DU_BOSS)
                            {
                                montres++;
                                if (mots.PlaceDuMotDuBoss.Overlaps(entier))
                                    fautes.Add("le héros en (" + x + " ; " + z + ") : le mot " + mots.PlaceDuMotDuBoss + " coupe le panneau " + entier);
                            }
                            // La liste d'avant : les rectangles des repères au bord, que le mot évitait seuls.
                            if (!(camera.worldToCameraMatrix.MultiplyPoint(point).z < -camera.nearClipPlane)) continue;
                            var ecran = PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, point);
                            var listeDAvant = ReperesAuBord.RectanglesDeLInterface(controle.reglages, horloge.couches, salle.ReglagesDuButin, salle.Emplacements,
                                largeur, hauteur, reglagesDeLaRun, salle.BarreDuBoss);
                            if (MotsDesPortes.Placer(ecran, reglagesDeLaRun, listeDAvant, largeur, hauteur, out var ancienne) && ancienne.Overlaps(entier)) avant++;
                        }
                    }
                    compte.Add(largeur + " × " + hauteur + " : " + places + " places, le mot montré à " + montres + ", posé sur le panneau par la liste d'avant à " + avant);
                    Assert.That(places, Is.GreaterThan(0), "aucune place sur le sol : le test ne prouve rien");
                    Assert.That(montres, Is.GreaterThan(0), "à " + largeur + " × " + hauteur + ", le mot du boss ne se montre nulle part : le test ne prouve rien");
                    Assert.That(fautes, Is.Empty, "à " + largeur + " × " + hauteur + " :\n" + string.Join("\n", fautes.Take(20)));
                    Assert.That(avant, Is.GreaterThan(0), "à " + largeur + " × " + hauteur + ", la liste d'avant ne pose jamais le mot sur le panneau entier : la preuve ne sait pas échouer");
                }
                TestContext.WriteLine(string.Join("\n", compte));
            }

            // L'écran de fin en mode boss : fermé pendant le combat, ouvert à la chute du boss avec son titre, sans la ligne des
            // salles, la durée du combat et le meilleur combo ; le combat du héros suspendu tant qu'il est ouvert ; le geste ne
            // relance rien avant le délai, puis relance une fois. L'écran se joue par `Avancer`, sans entrées.
            [Test]
            public void LEcranDeFinDitBossVaincuALaChuteDuBossEtRelanceApresLeDelai()
            {
                Preparer();
                var relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
                relance.heros = controle;
                relance.salle = salle;
                relance.combo = combo;
                relance.equipement = equipement;
                relance.run = run;
                relance.Brancher();
                var fin = Poser(new GameObject("Écran de fin d'essai")).AddComponent<EcranDeFin>();
                fin.horloge = horloge;
                fin.heros = controle;
                fin.combo = combo;
                fin.run = run;
                fin.boss = boss;
                fin.relance = relance;
                const float IMAGE_S = 1f / 60f;

                Entrer();
                AttendreLaPremierePhase();
                fin.Avancer(IMAGE_S, false, false);
                Assert.That(fin.Ouvert, Is.False, "l'écran de fin s'ouvre pendant le combat du boss");
                Assert.That(controle.CombatSuspendu, Is.False, "le combat du héros est suspendu avant la chute : le test ne prouve rien");

                while (!boss.Vaincu) PasserALaPhaseSuivanteOuTomber();
                Image(ProchaineImage);
                Assert.That(boss.DureeDuCombat, Is.GreaterThan(1), "le combat du boss n'a pas de durée : le test ne prouve rien");
                fin.Avancer(0, false, false);
                Assert.That(fin.Ouvert, Is.True, "l'écran de fin ne s'ouvre pas à la chute du boss");
                Assert.That(fin.AuBoss, Is.True);
                Assert.That(fin.Titre.text, Is.EqualTo("Boss vaincu"));
                Assert.That(fin.Titre.text, Is.EqualTo(EcranDeFin.TITRE_DU_BOSS));
                Assert.That(fin.Salles.gameObject.activeSelf, Is.False, "la ligne des salles se voit en mode boss");
                Assert.That(fin.LigneDuBoss.gameObject.activeSelf, Is.False, "la ligne « Boss vaincu » se voit en mode boss, où le titre le dit déjà");
                int secondes = (int)System.Math.Floor(boss.DureeDuCombat);
                Assert.That(fin.SecondesJouees, Is.EqualTo(secondes));
                Assert.That(fin.Duree.text, Is.EqualTo(string.Format(EcranDeFin.PHRASE_DE_LA_DUREE, secondes / 60, secondes % 60)), "la durée n'est pas celle du combat du boss");
                Assert.That(fin.Duree.text, Does.StartWith("Durée : ").And.Contain(" min ").And.EndWith(" s"));
                Assert.That(fin.MeilleurCombo, Is.EqualTo(combo.Meilleur));
                Assert.That(fin.Meilleur.text, Is.EqualTo(string.Format(EcranDeFin.PHRASE_DU_COMBO, combo.Meilleur)), "le combo n'est pas le meilleur");
                Assert.That(fin.Bouton.text, Is.EqualTo(EcranDeFin.BOUTON));
                Assert.That(controle.CombatSuspendu, Is.True, "le combat du héros n'est pas suspendu sous l'écran de fin");

                Assert.That(controle.reglages.delaiAvantLaRelance, Is.GreaterThan(0), "le délai est nul : le test ne prouve rien");
                fin.Avancer(IMAGE_S, true, true);
                Assert.That(relance.Relances, Is.Zero, "le geste relance avant le délai");
                Assert.That(fin.RelancePossible, Is.False);
                fin.Avancer(0, false, false);
                fin.Avancer(controle.reglages.delaiAvantLaRelance, false, false);
                Assert.That(fin.RelancePossible, Is.True, "le délai passé, le geste n'est pas lu");
                fin.Avancer(IMAGE_S, true, true);
                Assert.That(relance.Relances, Is.EqualTo(1), "le geste, après le délai, ne relance pas");
            }

            // Un héros qui a perdu la main (la pause ouverte) ne laisse aucun mot.
            [Test]
            public void SousLaPauseLeMotDuBossSeCache()
            {
                Preparer();
                Assert.That(mots.MotDuBoss, Is.EqualTo("boss"));
                controle.CouperLesEntrees(true);
                mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
                Assert.That(mots.MotDuBoss, Is.EqualTo(""), "le mot du boss reste sous la pause");
                controle.CouperLesEntrees(false);
                mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
                Assert.That(mots.MotDuBoss, Is.EqualTo("boss"), "la pause refermée, le mot du boss ne revient pas");
            }

            [Test]
            public void LaBarreSeCacheQuandLeBossEstTombe()
            {
                Preparer();
                Entrer();
                AttendreLaPremierePhase();
                while (!boss.Vaincu)
                {
                    PasserALaPhaseSuivanteOuTomber();
                    barre.Actualiser();
                }
                Assert.That(barre.Visible, Is.False, "la barre se voit, le boss tombé");
                Assert.That(barre.Toile.enabled, Is.False);
            }

            // Vide la part en cours ; joue jusqu'à la phase suivante, ou jusqu'à la chute si c'était le final.
            void PasserALaPhaseSuivanteOuTomber()
            {
                int phase = Combat.Phase;
                ViderLaPart();
                JouerJusqua(() => boss.Vaincu || Combat.Phase > phase, 10, "la phase " + (phase + 1) + " n'arrive pas, et le boss ne tombe pas");
            }
        }
    }
}
