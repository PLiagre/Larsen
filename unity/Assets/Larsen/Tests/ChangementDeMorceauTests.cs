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
    }
}
