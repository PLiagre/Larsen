using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // Le morceau du boss en scène : seize sources, une par section et par couche, parties ensemble par le même départ et
    // jamais arrêtées. Le gain d'une source vaut 1 seulement quand sa couche est ouverte et que sa section est celle du
    // plan des sections ; un changement de section ne touche aucune source, seulement leurs gains. La sortie audio est
    // simulée : une horloge audio par tampons entiers, et des sources qui comptent leurs programmations et leurs arrêts.
    public class SectionsEnSceneTests
    {
        public const string CHEMIN_DU_BOSS = "Assets/Larsen/Musique/MorceauDuBoss.asset";
        static readonly string[] NOMS_DES_SECTIONS = { "couplet", "refrain", "pont", "final" };

        // Une copie du morceau du boss livré : un test qui la change ne touche pas à l'asset.
        public static ReglagesDuMorceauEnSections BossLivre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_BOSS);
            Assert.That(livre, Is.Not.Null, "le morceau du boss n'est pas à " + CHEMIN_DU_BOSS);
            return Object.Instantiate(livre);
        }

        GameObject objet;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuMorceauEnSections boss;
        SourceAudioSimulee source;
        readonly List<SortieDuMorceauSimulee> simulees = new List<SortieDuMorceauSimulee>();

        // Le morceau des salles part, puis, une seconde plus tard, le morceau du boss le remplace.
        HorlogeDuMorceau PoserLeBoss(int frequence = 48000, int tampon = 256)
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            boss = BossLivre();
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
            source.Avancer(temps.delaiDuDepart + 1);
            simulees.Clear();
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True, "le morceau du boss ne part pas");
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

        // La marge du plan, en échantillons, tirée des réglages livrés et du tampon simulé.
        long Marge => (long)couches.tamponsDAvance * source.Tampon;

        // Le premier début de mesure strictement après l'échantillon `x`, calculé en décimal depuis le tempo du boss.
        long PremierDebutApres(long x)
        {
            decimal parMesure = boss.tempsParMesure * 60m * source.Frequence / (decimal)boss.tempo;
            decimal mesure = decimal.Floor(x / parMesure) + 1;
            long debut = (long)decimal.Ceiling(mesure * parMesure);
            while (debut <= x) debut = (long)decimal.Ceiling(++mesure * parMesure);
            return debut;
        }

        // Le gain que la source de cette couche et de cette section applique vraiment à un tampon d'un échantillon, à
        // l'échantillon `e` du morceau : le fil audio le filtre comme il filtre un tampon mixé.
        static float GainFiltre(GainDeLaCouche gain, HorlogeDuMorceau horloge, long e)
        {
            var donnees = new[] { 1f };
            gain.Filtrer(donnees, 1, horloge.Depart + (double)e / horloge.Horloge.Frequence);
            return donnees[0];
        }

        // ------------------------------- les seize sources

        [TestCase(48000)]
        [TestCase(44100)]
        public void LesSeizeSourcesOntLaMemeLongueurEtPartentEnsemble(int frequence)
        {
            var horloge = PoserLeBoss(frequence);
            int couchesParSection = PistesDuMorceau.Noms.Count;
            int nombre = NOMS_DES_SECTIONS.Length * couchesParSection;

            Assert.That(horloge.Sorties, Has.Count.EqualTo(nombre), "une source par section et par couche");
            Assert.That(simulees, Has.Count.EqualTo(nombre));
            Assert.That(horloge.Clips.Select(c => c.samples), Is.All.EqualTo(horloge.MorceauEnSections.LongueurDUneSection), "les clips n'ont pas la longueur d'une section");
            Assert.That(horloge.Clips.Select(c => c.frequency), Is.All.EqualTo(frequence));
            Assert.That(simulees.Select(s => s.DepartProgramme), Is.All.EqualTo(horloge.Depart), "les sources ne partent pas au même instant");
            Assert.That(simulees.Select(s => s.Programmations), Is.All.EqualTo(1));
            Assert.That(horloge.Clip, Is.SameAs(horloge.Clips[0]), "l'horloge ne se recale pas sur les percussions de la première section");

            for (int i = 0; i < nombre; i++)
            {
                int s = i / couchesParSection;
                int c = i % couchesParSection;
                var donnees = new float[horloge.Clips[i].samples];
                horloge.Clips[i].GetData(donnees, 0);
                Assert.That(donnees, Is.EqualTo(horloge.MorceauEnSections.Sections[s].Pistes.Couches[c]),
                    "la source " + i + " ne joue pas la piste " + PistesDuMorceau.Noms[c] + " de « " + NOMS_DES_SECTIONS[s] + " »");
                Assert.That(horloge.Gains[i].Couche, Is.EqualTo(c));
                Assert.That(horloge.Gains[i].Section, Is.EqualTo(s));
                Assert.That(horloge.Gains[i].Plan, Is.SameAs(horloge.PlanDesCouches));
                Assert.That(horloge.Gains[i].Sections, Is.SameAs(horloge.PlanDesSections));
                Assert.That(horloge.Gains[i].Depart, Is.EqualTo(horloge.Depart));
            }
            Assert.That(objet.transform.Find("couplet percussions"), Is.Null, "les percussions de la première section jouent sur la source du morceau");
            foreach (string section in NOMS_DES_SECTIONS)
                foreach (string piste in PistesDuMorceau.Noms)
                    if (section != NOMS_DES_SECTIONS[0] || piste != PistesDuMorceau.Noms[0])
                        Assert.That(objet.transform.Find(section + " " + piste), Is.Not.Null, "il manque la source « " + section + " " + piste + " »");
        }

        [Test]
        public void UnRetourAuBossReprendLesMemesSources()
        {
            var horloge = PoserLeBoss();
            int enfants = objet.transform.childCount;
            Assert.That(horloge.RevenirAuMorceauDesSalles(), Is.True);
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);

            Assert.That(objet.transform.childCount, Is.EqualTo(enfants), "un deuxième passage au boss fabrique d'autres sources");
            Assert.That(objet.GetComponents<GainDeLaCouche>(), Has.Length.EqualTo(1));
        }

        // ------------------------------- les gains

        // Le gain de chaque source, avant et après un changement de section et de couches, à l'échantillon d'avant la
        // mesure et à la fin de la rampe : 1 seulement quand sa couche est ouverte et que sa section est celle demandée.
        // La mesure se calcule en décimal depuis le tempo du boss, sans passer par le plan.
        [TestCase(48000)]
        [TestCase(44100)]
        public void LeGainDUneSourceVautUnSeulementQuandSaCoucheEstOuverteEtSaSectionEntendue(int frequence)
        {
            var horloge = PoserLeBoss(frequence);
            int couchesAvant = horloge.PlanDesCouches.CouchesVoulues;
            source.Avancer(temps.delaiDuDepart + 2.3);
            horloge.Actualiser();
            Assert.That(horloge.Commence, Is.True);

            long lu = horloge.EchantillonsJoues;
            long attendu = PremierDebutApres(lu + Marge);
            Assert.That(horloge.PlanDesCouches.Vouloir(3, lu), Is.EqualTo(attendu));
            Assert.That(horloge.DemanderLaSection(2), Is.EqualTo(attendu), "la section ne s'entend pas au premier début de mesure après la lecture plus la marge");

            long rampe = horloge.PlanDesCouches.Rampe;
            int couchesParSection = PistesDuMorceau.Noms.Count;
            int verifies = 0;
            foreach (var (e, ouvertes, section) in new[] { (attendu - 1, couchesAvant, 0), (attendu + rampe, 3, 2), (attendu + 5 * rampe, 3, 2) })
            {
                for (int i = 0; i < horloge.Gains.Count; i++)
                {
                    int s = i / couchesParSection;
                    int c = i % couchesParSection;
                    float voulu = c < ouvertes && s == section ? 1f : 0f;
                    Assert.That(horloge.Gains[i].Gain(e), Is.EqualTo(voulu), "la source « " + NOMS_DES_SECTIONS[s] + " " + PistesDuMorceau.Noms[c] + " » à l'échantillon " + e);
                    Assert.That(GainFiltre(horloge.Gains[i], horloge, e), Is.EqualTo(voulu), "le filtre de « " + NOMS_DES_SECTIONS[s] + " " + PistesDuMorceau.Noms[c] + " » à l'échantillon " + e);
                    verifies++;
                }
            }
            Assert.That(verifies, Is.EqualTo(3 * 16));
            Assert.That(horloge.Gains.Count(g => g.Gain(attendu + rampe) == 1f), Is.EqualTo(3), "trois couches ouvertes d'une seule section s'entendent");
        }

        // Pendant la rampe d'un changement de section, la source quittée descend pendant que la source demandée monte : à
        // chaque échantillon, leurs gains font 1 ensemble, sans trou.
        [Test]
        public void UnChangementDeSectionPasseSansTrou()
        {
            var horloge = PoserLeBoss();
            source.Avancer(temps.delaiDuDepart + 1);
            long attendu = horloge.DemanderLaSection(3);
            Assert.That(attendu, Is.GreaterThan(0));
            int couchesParSection = PistesDuMorceau.Noms.Count;
            var quittee = horloge.Gains[0];
            var demandee = horloge.Gains[3 * couchesParSection];
            long rampe = horloge.PlanDesCouches.Rampe;
            Assert.That(rampe, Is.GreaterThan(1), "une rampe d'un échantillon ne prouve rien");

            for (long e = attendu - 2; e <= attendu + rampe + 2; e++)
                Assert.That(quittee.Gain(e) + demandee.Gain(e), Is.EqualTo(1f).Within(1e-6f), "un trou ou une bosse à l'échantillon " + e);
            Assert.That(quittee.Gain(attendu - 1), Is.EqualTo(1f));
            Assert.That(demandee.Gain(attendu + rampe), Is.EqualTo(1f));
        }

        // Le joueur demande les sections tour à tour, pendant une minute d'horloge audio, image après image : aucune
        // source n'est arrêtée ni reprogrammée, toutes jouent encore, et le même échantillon.
        [Test]
        public void AucuneSourceNEstArreteeAUnChangementDeSection()
        {
            var horloge = PoserLeBoss();
            int demandes = 0;
            int programmees = 0;
            for (int image = 0; image < 3600; image++)
            {
                source.Avancer(1.0 / 60);
                horloge.Actualiser();
                if (image % 97 == 0 && horloge.Commence)
                {
                    demandes++;
                    if (horloge.DemanderLaSection(demandes % NOMS_DES_SECTIONS.Length) >= 0) programmees++;
                }
            }

            Assert.That(programmees, Is.GreaterThan(10), "trop peu de changements de section : le test ne prouve rien");
            Assert.That(horloge.PlanDesSections.Changements.Select(c => c.Section).Distinct().Count(), Is.EqualTo(NOMS_DES_SECTIONS.Length), "chaque section s'est fait entendre");
            Assert.That(simulees.Select(s => s.Programmations), Is.All.EqualTo(1), "une source a été reprogrammée");
            Assert.That(simulees.Select(s => s.Arrets), Is.All.EqualTo(0), "une source a été arrêtée");
            Assert.That(simulees.Select(s => s.Joue), Is.All.True);
            Assert.That(simulees.Select(s => s.Position).Distinct().Count(), Is.EqualTo(1), "les seize sources ne jouent pas le même échantillon");
        }

        // ------------------------------- les refus

        [Test]
        public void SansReglagesDesCouchesLeBossNePartPasEtLeMorceauDesSallesContinue()
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            boss = BossLivre();
            objet = new GameObject("Morceau d'essai", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            source = new SourceAudioSimulee(48000, 256);
            horloge.FabriqueDesSorties = (rang, audio) => new SortieDuMorceauSimulee(source, rang);
            Assert.That(horloge.Demarrer(source), Is.True);
            LogAssert.Expect(LogType.Error, new Regex("MORCEAU.*couches"));

            Assert.That(horloge.ChangerDeMorceau(boss), Is.False);
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(temps.tempo), "le morceau des salles ne joue plus");
            Assert.That(horloge.Sorties.Select(s => s.Joue), Is.All.True);
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(0));
        }

        [Test]
        public void UnMorceauRefuseLaisseJouerLeMorceauEnCours()
        {
            var horloge = PoserLeBoss();
            Assert.That(horloge.RevenirAuMorceauDesSalles(), Is.True);
            int numero = horloge.NumeroDuMorceau;
            boss.sections[1].grosseCaisse = boss.sections[0].grosseCaisse;
            boss.sections[1].caisseClaire = boss.sections[0].caisseClaire;
            boss.sections[1].charleston = boss.sections[0].charleston;
            LogAssert.Expect(LogType.Error, new Regex("MORCEAU.*refusé"));

            Assert.That(horloge.ChangerDeMorceau(boss), Is.False);
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(numero));
            Assert.That(horloge.PlanDesSections, Is.Null);
            Assert.That(horloge.Sorties.Select(s => s.Joue), Is.All.True, "le morceau des salles s'est tu");
        }

        // ------------------------------- l'asset livré

        [Test]
        public void LAssetDuBossEstEntierementRegle()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_BOSS);
            Assert.That(asset, Is.Not.Null, "le morceau du boss n'est pas à " + CHEMIN_DU_BOSS);
            var champs = typeof(ReglagesDuMorceauEnSections).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));

            Assert.That(asset.tempo, Is.EqualTo(150f), "le boss joue à 150 battements par minute");
            Assert.That(asset.tempsParMesure, Is.EqualTo(4));
            Assert.That(asset.mesuresParSection, Is.EqualTo(4));
            Assert.That(asset.sections.Select(s => s.nom), Is.EqualTo(NOMS_DES_SECTIONS));
        }

        // Les quatre sections se fabriquent aux deux fréquences courantes, aucune couche muette, et se reconnaissent aux
        // tambours seuls : leurs percussions, le chant ôté, diffèrent deux à deux, comme leurs motifs.
        [TestCase(48000)]
        [TestCase(44100)]
        public void LeMorceauDuBossSeFabriqueEtSesSectionsSeReconnaissentAuxTamboursSeuls(int frequence)
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_BOSS);
            Assert.That(asset, Is.Not.Null);
            var morceau = MorceauEnSections.Fabriquer(asset.Recette(), frequence);
            Assert.That(morceau.Carte.Tempo, Is.EqualTo(150.0));
            Assert.That(morceau.EchantillonsParTemps * 150, Is.EqualTo(60L * frequence), "un temps fait un nombre entier d'échantillons");
            Assert.That(morceau.EchantillonsParTemps % 2, Is.EqualTo(0), "et un nombre pair");
            foreach (var section in morceau.Sections)
                Assert.That(section.Pistes.Couches.Select(p => p.Max(x => Math.Abs(x))), Is.All.GreaterThan(0f), "une couche de « " + section.Nom + " » est muette");

            var recette = asset.Recette();
            recette.VolumeDuChant = 0;
            var tambours = MorceauEnSections.Fabriquer(recette, frequence);
            for (int a = 0; a < tambours.Sections.Count; a++)
                for (int b = a + 1; b < tambours.Sections.Count; b++)
                {
                    var sa = asset.sections[a];
                    var sb = asset.sections[b];
                    Assert.That(sa.grosseCaisse + sa.caisseClaire + sa.charleston, Is.Not.EqualTo(sb.grosseCaisse + sb.caisseClaire + sb.charleston));
                    Assert.That(tambours.Sections[a].Pistes.Couches[0], Is.Not.EqualTo(tambours.Sections[b].Pistes.Couches[0]),
                        "« " + tambours.Sections[a].Nom + " » et « " + tambours.Sections[b].Nom + " » se confondent aux tambours seuls");
                }
        }
    }
}
