using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // Le changement de morceau : le morceau des salles se tait, celui du boss part à 150 battements par minute sur une
    // horloge neuve, et le jeu y revient. L'horloge suit la musique entendue de part et d'autre du changement, pause
    // comprise ; une section demandée s'entend pile au début de la mesure qui suit la lecture plus la marge ; les
    // échantillons joués par les deux morceaux se comptent sans perte ni ajout. La sortie audio est simulée : une horloge
    // audio par tampons entiers, lue à des images irrégulières, et des sources que la pause fige.
    public class ChangementDeMorceauTests
    {
        // Les durées des images, en millisecondes, jouées en boucle : de 7 à 33 ms, irrégulières.
        static readonly double[] IMAGES_MS = { 16.7, 7, 33, 11, 25, 16.7, 9, 31, 14, 20, 8.3 };

        GameObject objet;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuMorceauEnSections boss;
        SourceAudioSimulee source;
        readonly List<SortieDuMorceauSimulee> simulees = new List<SortieDuMorceauSimulee>();

        HorlogeDuMorceau PoserLeMorceau(int frequence = 48000, int tampon = 256)
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            boss = SectionsEnSceneTests.BossLivre();
            objet = new GameObject("Morceau d'essai", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioSimulee(frequence, tampon);
            simulees.Clear();
            horloge.FabriqueDesSorties = (rang, audio) =>
            {
                var sortie = new SortieDuMorceauSimulee(source, rang);
                simulees.Add(sortie);
                return sortie;
            };
            Assert.That(horloge.Demarrer(source), Is.True);
            return horloge;
        }

        [TearDown]
        public void Ranger()
        {
            if (objet != null) Object.DestroyImmediate(objet);
            if (temps != null) Object.DestroyImmediate(temps);
            if (couches != null) Object.DestroyImmediate(couches);
            if (boss != null) Object.DestroyImmediate(boss);
        }

        static long Modulo(long a, long n) => (a % n + n) % n;

        // L'écart entre l'échantillon que joue la source des tambours et celui que l'horloge annonce, dans la boucle : la
        // distance la plus courte, d'un côté ou de l'autre.
        static long Ecart(HorlogeDuMorceau horloge)
        {
            long longueur = horloge.Clip.samples;
            long d = Modulo(horloge.EchantillonsJoues - horloge.Sorties[0].Position, longueur);
            return Math.Min(d, longueur - d);
        }

        // Joue `duree` secondes d'horloge audio, image après image ; au milieu, une pause fige les sources pendant
        // `pause` secondes. Après chaque image recalée, l'écart entre la musique entendue et l'horloge est relevé. Rend le
        // plus grand écart et le nombre de recalages ; sans lecture, il lève.
        (long ecart, int recalages, int lectures) Jouer(HorlogeDuMorceau horloge, double duree, double pause)
        {
            double fin = source.TempsDsp + duree;
            double debutDeLaPause = source.TempsDsp + duree / 2;
            bool pauseFaite = false;
            long pire = 0;
            int recalages = 0;
            int lectures = 0;
            for (int i = 0; source.TempsDsp < fin; i++)
            {
                source.Avancer(IMAGES_MS[i % IMAGES_MS.Length] / 1000);
                if (!pauseFaite && pause > 0 && source.TempsDsp >= debutDeLaPause)
                {
                    pauseFaite = true;
                    var figees = horloge.Sorties.Cast<SortieDuMorceauSimulee>().ToList();
                    foreach (var sortie in figees) sortie.Suspendre();
                    source.Avancer(pause);
                    foreach (var sortie in figees) sortie.Reprendre();
                }
                if (horloge.Actualiser() != 0) recalages++;
                if (!horloge.Commence) continue;
                pire = Math.Max(pire, Ecart(horloge));
                lectures++;
            }
            if (lectures == 0) throw new InvalidOperationException("aucune lecture de l'horloge : le relevé ne prouve rien");
            return (pire, recalages, lectures);
        }

        // ------------------------------- le changement

        [Test]
        public void AuChangementLeMorceauDesSallesSeTait()
        {
            var horloge = PoserLeMorceau();
            source.Avancer(temps.delaiDuDepart + 3);
            var salles = simulees.ToList();
            Assert.That(salles, Has.Count.EqualTo(PistesDuMorceau.Noms.Count));
            Assert.That(salles.Select(s => s.Joue), Is.All.True);

            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);

            Assert.That(salles.Select(s => s.Joue), Is.All.False, "une couche du morceau des salles joue encore");
            Assert.That(salles.Select(s => s.Arrets), Is.All.EqualTo(1));
            Assert.That(simulees.Except(salles).Select(s => s.Joue), Is.All.True, "le morceau du boss ne joue pas");
        }

        [TestCase(48000)]
        [TestCase(44100)]
        public void LeMorceauDuBossPartACentCinquanteBattementsSurUneHorlogeNeuve(int frequence)
        {
            var horloge = PoserLeMorceau(frequence);
            source.Avancer(temps.delaiDuDepart + 3.37);
            Assert.That(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), Is.GreaterThan(5), "le morceau des salles a avancé");
            int numero = horloge.NumeroDuMorceau;
            double changement = source.TempsDsp;

            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);

            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1), "le changement ne se voit pas");
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(150.0));
            Assert.That(horloge.Horloge.Frequence, Is.EqualTo(frequence));
            Assert.That(horloge.Depart, Is.EqualTo(changement + temps.delaiDuDepart), "le boss ne part pas délai du départ plus loin");
            Assert.That(horloge.Commence, Is.False, "avant son premier échantillon, le boss n'a pas commencé");
            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(0), "les temps du boss repartent de zéro");
            Assert.That(horloge.Juger(out _), Is.False, "aucun geste n'est jugé avant le premier échantillon du boss");
            Assert.That(horloge.PlanDesSections, Is.Not.Null);
            Assert.That(horloge.PlanDesSections.SectionEntendue(0), Is.EqualTo(0), "le boss part sur sa première section");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(boss));

            // Chaque temps du boss tombe tous les 0,4 s depuis son départ.
            double unTemps = 60.0 / 150;
            for (int k = 0; k < 40; k++)
            {
                double t = horloge.Depart + k * unTemps;
                while (source.TempsDsp < t) source.Avancer(0.001);
                Assert.That(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), Is.EqualTo(k), "le temps " + k + " du boss");
                while (source.TempsDsp < t + unTemps / 2) source.Avancer(0.001);
                Assert.That(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), Is.EqualTo(k), "au milieu du temps " + k);
            }
        }

        [Test]
        public void UnDepartNeComptePasCommeUnChangement()
        {
            var horloge = PoserLeMorceau();
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(0));
            Assert.That(horloge.RevenirAuMorceauDesSalles(), Is.False, "c'est déjà le morceau des salles");
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(0));
        }

        [Test]
        public void LeNouveauPlanDesCouchesPartSurLesCouchesVouluesDeLAncien()
        {
            var horloge = PoserLeMorceau();
            source.Avancer(temps.delaiDuDepart + 1);
            horloge.PlanDesCouches.Vouloir(3, horloge.EchantillonsJoues);

            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(3));
            Assert.That(horloge.PlanDesCouches.CouchesEntendues(0), Is.EqualTo(3), "le boss part sur les couches que le combo voulait");

            source.Avancer(temps.delaiDuDepart + 3);
            horloge.PlanDesCouches.Vouloir(2, horloge.EchantillonsJoues);
            Assert.That(horloge.RevenirAuMorceauDesSalles(), Is.True);
            Assert.That(horloge.PlanDesCouches.CouchesEntendues(0), Is.EqualTo(2), "le morceau des salles repart sur les couches voulues du boss");
        }

        [Test]
        public void LeRetourAuMorceauDesSallesLeRefaitSurSesSources()
        {
            var horloge = PoserLeMorceau();
            int enfantsDesSalles = objet.transform.childCount;
            source.Avancer(temps.delaiDuDepart + 2);
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            var duBoss = horloge.Sorties.Cast<SortieDuMorceauSimulee>().ToList();
            source.Avancer(temps.delaiDuDepart + 2);
            int numero = horloge.NumeroDuMorceau;
            double retour = source.TempsDsp;

            Assert.That(horloge.RevenirAuMorceauDesSalles(), Is.True);

            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero + 1));
            Assert.That(duBoss.Select(s => s.Joue), Is.All.False, "une source du boss joue encore");
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(temps.tempo));
            Assert.That(horloge.Depart, Is.EqualTo(retour + temps.delaiDuDepart));
            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(0));
            Assert.That(horloge.PlanDesSections, Is.Null);
            Assert.That(horloge.ReglagesEnSections, Is.Null);
            Assert.That(horloge.Sorties, Has.Count.EqualTo(PistesDuMorceau.Noms.Count));
            for (int c = 1; c < PistesDuMorceau.Noms.Count; c++)
                Assert.That(objet.transform.Find("Couche " + PistesDuMorceau.Noms[c]), Is.Not.Null, "la source de la couche " + PistesDuMorceau.Noms[c] + " n'est pas reprise");
            Assert.That(objet.transform.childCount, Is.EqualTo(enfantsDesSalles + 4 * PistesDuMorceau.Noms.Count - 1), "les sources des salles et du boss sont refaites au lieu d'être reprises");
            Assert.That(horloge.Gains.Select(g => g.Section), Is.All.EqualTo(-1), "un gain des salles lit encore une section");
        }

        // ------------------------------- l'horloge suit la musique

        // De part et d'autre du changement, et après le retour, l'horloge suit la musique entendue à moins de
        // `ecartDeRecalage` : une pause qui fige les sources pendant que l'horloge audio avance est rattrapée sur le
        // morceau en cours, quel qu'il soit.
        [TestCase(48000, 256)]
        [TestCase(44100, 512)]
        public void LEcartEntreLaMusiqueEtLHorlogeResteSousLeSeuilDePartEtDAutreDuChangement(int frequence, int tampon)
        {
            var horloge = PoserLeMorceau(frequence, tampon);
            long seuil = (long)Math.Round(temps.ecartDeRecalage * frequence);

            var salles = Jouer(horloge, 20, 1.3);
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            var duBoss = Jouer(horloge, 30, 1.3);
            Assert.That(horloge.RevenirAuMorceauDesSalles(), Is.True);
            var retour = Jouer(horloge, 20, 0.7);

            TestContext.WriteLine($"écarts : salles {salles.ecart}, boss {duBoss.ecart}, retour {retour.ecart} échantillons (seuil {seuil}) ; recalages {salles.recalages}, {duBoss.recalages}, {retour.recalages}");
            Assert.That(duBoss.recalages, Is.GreaterThanOrEqualTo(1), "la pause sur le boss n'a pas été rattrapée : le test ne prouve rien");
            Assert.That(retour.recalages, Is.GreaterThanOrEqualTo(1), "la pause après le retour n'a pas été rattrapée : le test ne prouve rien");
            Assert.That(salles.ecart, Is.LessThanOrEqualTo(seuil));
            Assert.That(duBoss.ecart, Is.LessThanOrEqualTo(seuil), "sur le boss, l'horloge ne suit pas la musique entendue");
            Assert.That(retour.ecart, Is.LessThanOrEqualTo(seuil), "après le retour, l'horloge ne suit pas la musique entendue");
        }

        // Sans recalage, la pause laisse l'horloge loin de la musique : le relevé sait échouer.
        [Test]
        public void UneHorlogeQuiNeSeRecalePasEstVue()
        {
            var horloge = PoserLeMorceau();
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            source.Avancer(temps.delaiDuDepart + 2);
            var figees = horloge.Sorties.Cast<SortieDuMorceauSimulee>().ToList();
            foreach (var sortie in figees) sortie.Suspendre();
            source.Avancer(1.3);
            foreach (var sortie in figees) sortie.Reprendre();

            Assert.That(Ecart(horloge), Is.GreaterThan((long)Math.Round(temps.ecartDeRecalage * 48000)), "sans recalage, la pause se voit");
            horloge.Actualiser();
            Assert.That(Ecart(horloge), Is.LessThanOrEqualTo(1), "le recalage la rattrape, à l'arrondi près");
        }

        // ------------------------------- une section demandée

        [TestCase(48000, 256)]
        [TestCase(44100, 512)]
        public void UneSectionDemandeeSEntendPileAuDebutDeLaMesureSuivante(int frequence, int tampon)
        {
            var horloge = PoserLeMorceau(frequence, tampon);
            source.Avancer(temps.delaiDuDepart + 1);
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            long marge = (long)couches.tamponsDAvance * tampon;
            decimal parMesure = boss.tempsParMesure * 60m * frequence / (decimal)boss.tempo;
            Assert.That(parMesure, Is.EqualTo(1.6m * frequence), "une mesure du boss dure 1,6 s");

            int relevees = 0;
            for (int i = 0; i < 40; i++)
            {
                source.Avancer(0.37 + 0.011 * i);
                horloge.Actualiser();
                if (!horloge.Commence) continue;
                long lu = horloge.EchantillonsJoues;
                // Une section qui n'est ni celle déjà demandée, ni celle que le fil audio a peut-être déjà mixée : la demande
                // programme toujours un changement, et remplace parfois une demande pas encore mixée.
                int voulue = horloge.PlanDesSections.SectionVoulue;
                int mixee = horloge.PlanDesSections.SectionEntendue(lu + marge);
                var possibles = Enumerable.Range(0, 4).Where(s => s != voulue && s != mixee).ToList();
                int section = possibles[i % possibles.Count];
                long attendu = (long)decimal.Ceiling((decimal.Floor((lu + marge) / parMesure) + 1) * parMesure);
                long rendu = horloge.DemanderLaSection(section);

                Assert.That(rendu, Is.EqualTo(attendu), "la section " + section + " demandée à l'échantillon " + lu);
                Assert.That(horloge.PlanDesSections.SectionEntendue(attendu), Is.EqualTo(section));
                Assert.That(horloge.PlanDesSections.SectionEntendue(attendu - 1), Is.Not.EqualTo(section), "la section s'entend avant le début de la mesure");
                Assert.That(attendu - lu, Is.LessThanOrEqualTo((long)parMesure + marge), "l'attente dépasse une mesure plus la marge");
                relevees++;
            }
            Assert.That(relevees, Is.GreaterThan(20), "trop peu de demandes : le test ne prouve rien");
        }

        // ------------------------------- les échantillons de tous les morceaux

        [Test]
        public void LesEchantillonsDeTousLesMorceauxSeComptentSansPerteNiAjout()
        {
            var horloge = PoserLeMorceau();
            source.Avancer(temps.delaiDuDepart + 7.3);
            long salles = horloge.EchantillonsJoues;
            Assert.That(salles, Is.GreaterThan(0));
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.EqualTo(salles));

            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.EqualTo(salles), "le changement fait perdre ou gagner des échantillons");
            source.Avancer(temps.delaiDuDepart / 2);
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.EqualTo(salles), "avant son premier échantillon, le boss n'a rien joué");
            source.Avancer(temps.delaiDuDepart / 2 + 11.1);
            long duBoss = horloge.EchantillonsJoues;
            Assert.That(duBoss, Is.GreaterThan(0));
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.EqualTo(salles + duBoss));

            Assert.That(horloge.RevenirAuMorceauDesSalles(), Is.True);
            source.Avancer(temps.delaiDuDepart + 2);
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.EqualTo(salles + duBoss + horloge.EchantillonsJoues));

            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.EqualTo(0), "un nouveau départ repart de zéro");
        }

        // Le changement de morceau dans la scène de la run : un vrai héros, son combo, la salle et la run, sur une horloge
        // audio posée par le test. Ce qui retenait un temps du morceau des salles l'oublie au changement : le jugement suit
        // le tempo du boss, le combo garde sa valeur sans devoir d'érosion, une parade d'avant ne renvoie rien, une salle
        // lancée s'ouvre sur un temps du boss, et la durée de la run traverse le changement sans perte ni ajout.
        public class DansLaRun : RunEnSceneEnEssai
        {
            ReglagesDuMorceauEnSections boss;
            readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();

            double TempsDuBoss => 60.0 / boss.tempo;

            public override void Setup()
            {
                base.Setup();
                boss = SectionsEnSceneTests.BossLivre();
                aDetruire.Add(boss);
                controle.UnGesteEstJuge += gestes.Add;
            }

            // Le morceau des salles est à son temps `t` : le boss le remplace là, à cet instant de l'horloge audio, sans
            // qu'aucun objet ne lise l'horloge avant le changement.
            void ChangerAuTemps(double t)
            {
                source.TempsDsp = horloge.Depart + t * DureeDUnTemps;
                Assert.That(horloge.ChangerDeMorceau(boss), Is.True, "le morceau du boss ne part pas");
                Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(150.0));
            }

            // Pose l'horloge audio au temps `t` du boss, puis joue une image, comme `Image` le fait sur le morceau des salles.
            void ImageDuBoss(double t)
            {
                source.TempsDsp = horloge.Depart + t * TempsDuBoss;
                combo.Actualiser();
                salle.Actualiser();
                run.Actualiser();
                marchand.Actualiser();
                cases.Actualiser();
                bourse.Actualiser();
                mots.Actualiser(LARGEUR_DE_L_ECRAN, HAUTEUR_DE_L_ECRAN);
                fin.Avancer(0, false, false);
            }

            // Presse `action` à l'instant de l'horloge, puis mène le héros jusqu'à ce qu'il soit libre. Rend le geste jugé.
            GesteDuHeros Presser(ActionDuHeros action)
            {
                gestes.Clear();
                Assert.That(controle.Commander(action), Is.True, action + " ne part pas");
                Assert.That(gestes, Has.Count.EqualTo(1));
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);
                return gestes[0];
            }

            [Test]
            public void UnGesteSurUnTempsDuBossEstSurLeTempsEtUnTempsDeLAncienTempoNeLEstPas()
            {
                ChangerAuTemps(12);

                // Avant le premier échantillon du boss : rien n'est jugé, et l'attaque garde ses dégâts entiers.
                source.TempsDsp = horloge.Depart - temps.delaiDuDepart / 2;
                gestes.Clear();
                Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.True, "l'attaque ne part pas avant le boss");
                Assert.That(gestes[0].Juge, Is.False, "un geste est jugé avant le premier échantillon du boss");
                Assert.That(controle.DegatsDuCoup, Is.EqualTo(controle.DegatsDe(ActionDuHeros.Attaque)), "le geste d'avant le boss perd ou gagne des dégâts");
                for (int pas = 0; pas < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; pas++) controle.Avancer(0.01f);

                // 1,0 s après le départ du boss : le morceau des salles, à 120 battements par minute, aurait un temps ici ;
                // le boss n'en a pas, ses temps tombent à 0,8 s et 1,2 s.
                source.TempsDsp = horloge.Depart + 1.0;
                Assert.That(1.0 / DureeDUnTemps, Is.EqualTo(Math.Round(1.0 / DureeDUnTemps)), "l'ancien tempo a bien un temps à 1,0 s");
                var horsDuTemps = Presser(ActionDuHeros.Dash);
                Assert.That(horsDuTemps.Juge, Is.True);
                Assert.That(horsDuTemps.SurLeTemps, Is.False, "un geste sur un temps de l'ancien tempo est jugé sur le temps du boss");

                // Sur le temps 5 du boss, à 2,0 s de son départ.
                ImageDuBoss(5);
                var surLeTemps = Presser(ActionDuHeros.Dash);
                Assert.That(surLeTemps.SurLeTemps, Is.True, "un geste sur un temps du boss n'est pas sur le temps");
                Assert.That(surLeTemps.Jugement.Indice, Is.EqualTo(5));
            }

            [Test]
            public void LeComboGardeSaValeurNeDoitAucuneErosionEtLUltimeGardeSaCharge()
            {
                GestesJustes(6, 8);
                Image(13.5);
                int valeur = combo.Valeur;
                int charge = controle.Automate.ChargeDeLUltime;
                Assert.That(valeur, Is.EqualTo(6), "six parades sur le temps du morceau des salles");
                Assert.That(charge, Is.GreaterThan(0));

                ChangerAuTemps(13.6);
                // Pendant le délai du départ, le combo n'est pas lu.
                ImageDuBoss(-0.25);
                Assert.That(combo.Valeur, Is.EqualTo(valeur));

                for (int t = 0; t <= couches.tempsAvantLErosion; t++)
                {
                    ImageDuBoss(t);
                    Assert.That(combo.Valeur, Is.EqualTo(valeur), "le combo doit une érosion au temps " + t + " du boss");
                    Assert.That(combo.TempsAvantLErosion, Is.EqualTo(couches.tempsAvantLErosion - t), "le délai de l'érosion ne repart pas entier");
                }
                ImageDuBoss(couches.tempsAvantLErosion + 1);
                Assert.That(combo.Valeur, Is.EqualTo(valeur - couches.erosionParTemps), "le délai fini, le premier pas d'érosion ne tombe pas sur le boss");
                Assert.That(combo.Meilleur, Is.EqualTo(valeur), "le meilleur du combo est perdu");
                Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(charge), "l'ultime perd sa charge au changement");

                // Un geste juste sur le boss se compte normalement, et l'ultime se charge.
                ImageDuBoss(couches.tempsAvantLErosion + 2);
                Presser(ActionDuHeros.Parade);
                Assert.That(combo.Valeur, Is.EqualTo(valeur - 2 * couches.erosionParTemps + 1));
                Assert.That(controle.Automate.ChargeDeLUltime, Is.EqualTo(charge + reglages.chargeParGesteJuste));
            }

            [Test]
            public void UneParadeMemoriseeAvantLeChangementNeRenvoieAucunCoupApres()
            {
                GestesJustes(1, 8);
                Image(10);
                Assert.That(controle.TempsDeLaDerniereParade, Is.EqualTo(8));
                Assert.That(Defense.Juger(8, controle.TempsDeLaDerniereParade, controle.TempsDuDernierDash, controle.Automate.Bloque, true), Is.EqualTo(IssueDuCoup.Renvoye),
                    "avant le changement, un coup frappant sur le temps de la parade est renvoyé : la preuve peut échouer");

                ChangerAuTemps(10.2);
                ImageDuBoss(8);
                Assert.That(controle.TempsDeLaDerniereParade, Is.EqualTo(-1), "la parade du morceau des salles est encore retenue");
                Assert.That(controle.TempsDuDernierDash, Is.EqualTo(-1));
                Assert.That(Defense.Juger(8, controle.TempsDeLaDerniereParade, controle.TempsDuDernierDash, controle.Automate.Bloque, true), Is.EqualTo(IssueDuCoup.Touche),
                    "un coup du boss sur le temps 8 est renvoyé par une parade pressée sur le temps 8 de l'ancien morceau");

                ImageDuBoss(9);
                Presser(ActionDuHeros.Parade);
                Assert.That(controle.TempsDeLaDerniereParade, Is.EqualTo(9), "une parade sur le temps du boss n'est pas retenue");
            }

            // La run passe une porte au temps 30 du morceau des salles, le boss part à cette image, et la salle suivante est
            // lancée avant qu'aucun objet ne lise l'horloge : elle s'ouvre sur le temps du boss qui suit sa première lecture,
            // pas des dizaines de temps plus tard.
            [Test]
            public void UneSalleLanceeApresLeChangementSOuvreSurLeTempsSuivantDuBoss()
            {
                Jouer(8, 30);
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente));

                ChangerAuTemps(30);
                salle.Lancer();
                ImageDuBoss(-0.25);
                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "la salle s'ouvre avant le premier échantillon du boss");
                ImageDuBoss(3.5);

                Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Combat));
                Assert.That(salle.TempsDOuverture, Is.EqualTo(4), "la salle ne s'ouvre pas sur le temps du boss qui suit sa lecture");
            }

            // La run part au milieu du temps 8 du morceau des salles ; le boss part au temps 20,6, entre deux images ; la run
            // est comptée jusqu'au temps 30 du boss. Sa durée égale les échantillons joués par les deux morceaux, à
            // l'échantillon près, quelle que soit l'image où le changement tombe.
            [Test]
            public void LaDureeDeLaRunEgaleLesEchantillonsJouesParLesDeuxMorceaux()
            {
                EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
                for (double t = TEMPS_DE_L_ENTREE + 0.75; t <= 20; t += PAS)
                {
                    foreach (var ennemi in salle.Ennemis.ToList()) Abattre(ennemi);
                    Image(t);
                }
                Assert.That(run.Partie, Is.True);

                ChangerAuTemps(20.6);
                for (double t = -0.5; t < 0; t += PAS) ImageDuBoss(t);
                for (double t = 0; t <= 30; t += PAS)
                {
                    foreach (var ennemi in salle.Ennemis.ToList()) Abattre(ennemi);
                    ImageDuBoss(t);
                }

                Assert.That(controle.CombatSuspendu, Is.False, "le héros est tombé : la durée ne se compte plus");
                long salles = (long)Math.Round((20.6 - (TEMPS_DE_L_ENTREE + 0.5)) * DureeDUnTemps * FREQUENCE);
                long duBoss = (long)Math.Round(30 * TempsDuBoss * FREQUENCE);
                TestContext.WriteLine("durée de la run " + run.EchantillonsDeLaRun + " échantillons ; attendus " + salles + " + " + duBoss);
                Assert.That(run.EchantillonsDeLaRun, Is.EqualTo(salles + duBoss).Within(1), "la durée de la run perd ou gagne des échantillons au changement");
            }
        }
    }
}
