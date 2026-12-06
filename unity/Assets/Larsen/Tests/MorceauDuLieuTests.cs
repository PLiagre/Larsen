using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // Le morceau du lieu : le morceau des Orgues, en sections, que le lieu choisi fait jouer hors du boss. La sortie audio
    // est simulée, par tampons entiers, et chaque source compte ses programmations et ses arrêts.
    //   - Choisi avant le départ, il part dès la première note : c'est le premier morceau programmé, et aucun autre ne l'a
    //     été. Choisi après le départ mais avant le premier échantillon, le morceau repart dessus, sans changement de
    //     morceau, rien d'entendu. Choisi ensuite, le morceau change : aucun geste n'est jugé avant son premier échantillon,
    //     et ses temps tombent tous les 0,6 s, à 100 battements par minute. Le lieu des salles choisi, le morceau des salles
    //     revient, à 120.
    //   - Après le boss, `RevenirAuMorceauDuLieu` revient à celui du lieu, et non au morceau des salles.
    //   - Sans les réglages des couches, le morceau du lieu ne part pas au départ : c'est dit, et le morceau des salles
    //     part à sa place.
    public class MorceauDuLieuTests
    {
        const int FREQUENCE = 48000;
        const int TAMPON = 256;
        const double PAS_S = 1.0 / 60;

        GameObject objet;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuMorceauEnSections boss;
        ReglagesDuMorceauEnSections orgues;
        SourceAudioSimulee source;
        readonly List<SortieDuMorceauSimulee> simulees = new List<SortieDuMorceauSimulee>();

        // Le morceau en scène sur la sortie simulée, pas encore parti.
        HorlogeDuMorceau PoserLeMorceau()
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            boss = SectionsEnSceneTests.BossLivre();
            orgues = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(MorceauDesOrguesTests.CHEMIN));
            orgues.name = "MorceauDesOrgues";
            objet = new GameObject("Morceau d'essai", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioSimulee(FREQUENCE, TAMPON);
            simulees.Clear();
            horloge.FabriqueDesSorties = (rang, audio) =>
            {
                var sortie = new SortieDuMorceauSimulee(source, rang);
                simulees.Add(sortie);
                return sortie;
            };
            return horloge;
        }

        [TearDown]
        public void Ranger()
        {
            if (objet != null) Object.DestroyImmediate(objet);
            if (temps != null) Object.DestroyImmediate(temps);
            if (couches != null) Object.DestroyImmediate(couches);
            if (boss != null) Object.DestroyImmediate(boss);
            if (orgues != null) Object.DestroyImmediate(orgues);
        }

        // Fait passer l'horloge audio jusqu'au premier échantillon du morceau qui joue, plus `secondes`.
        void JouerJusquApres(HorlogeDuMorceau horloge, double secondes)
        {
            for (int i = 0; i < 100000 && source.TempsDsp < horloge.Depart + secondes; i++)
            {
                source.Avancer(PAS_S);
                horloge.Actualiser();
            }
            Assert.That(horloge.Commence, Is.True, "le morceau ne commence pas");
        }

        // Les temps du morceau qui joue tombent tous les `60 ÷ tempo` secondes : juste après le temps k, l'horloge dit k ; au
        // milieu d'un temps de 120 battements par minute qui ne serait pas un temps de ce morceau, elle ne le dit pas.
        static void LesTempsTombentA(HorlogeDuMorceau horloge, double tempo)
        {
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(tempo), "l'horloge ne lit pas le tempo du morceau");
            int frequence = horloge.Horloge.Frequence;
            for (int k = 1; k <= 8; k++)
            {
                long juste = (long)System.Math.Ceiling(k * 60.0 / tempo * frequence) + 1;
                Assert.That(horloge.Horloge.TempsEnCours(juste), Is.EqualTo(k), "le temps " + k + " ne tombe pas à " + (k * 60.0 / tempo) + " s");
            }
        }

        // Rouge d'abord : le morceau des Orgues choisi avant le départ est le premier morceau programmé, dès la première
        // note ; aucune source du morceau des salles n'a été programmée ni arrêtée. Sans choix, le même départ programme le
        // morceau des salles.
        [Test]
        public void ChoisiAvantLeDepartLeMorceauDuLieuPartDesLaPremiereNote()
        {
            var sans = PoserLeMorceau();
            Assert.That(sans.Demarrer(source), Is.True);
            Assert.That(sans.ReglagesEnSections, Is.Null, "sans choix, le morceau des salles ne part pas : le test ne prouve rien");
            Ranger();

            var horloge = PoserLeMorceau();
            Assert.That(horloge.ChoisirLeMorceauDuLieu(orgues), Is.True);
            Assert.That(horloge.Joue, Is.False, "choisir le morceau du lieu fait partir le morceau");
            Assert.That(simulees, Is.Empty, "une source est programmée avant le départ");
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(orgues), "le morceau du lieu ne part pas au départ");
            Assert.That(horloge.Morceau, Is.Null, "le morceau des salles est fabriqué au départ");
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(0), "le départ compte un changement de morceau");
            Assert.That(simulees, Is.Not.Empty);
            Assert.That(simulees.Select(s => s.Programmations), Is.All.EqualTo(1), "une source est programmée plus d'une fois");
            Assert.That(simulees.Select(s => s.Arrets), Is.All.EqualTo(0), "une source a été arrêtée : un autre morceau a été programmé avant");
            Assert.That(horloge.Clip.name, Does.StartWith(orgues.sections[0].nom), "le premier clip programmé n'est pas celui des Orgues");
            JouerJusquApres(horloge, 0.1);
            LesTempsTombentA(horloge, orgues.tempo);
        }

        // Le morceau des salles parti, le morceau des Orgues choisi avant son premier échantillon : le morceau repart sur lui,
        // sans compter de changement, et rien du morceau des salles ne s'est fait entendre.
        [Test]
        public void ChoisiAvantLePremierEchantillonLeMorceauRepartSurLeLieu()
        {
            var horloge = PoserLeMorceau();
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.Commence, Is.False, "le morceau des salles a déjà commencé : le test ne prouve rien");
            int sourcesDesSalles = simulees.Count;
            Assert.That(horloge.ChoisirLeMorceauDuLieu(orgues), Is.True);
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(orgues), "le morceau ne repart pas sur celui du lieu");
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(0), "repartir avant le premier échantillon compte un changement de morceau");
            Assert.That(horloge.EchantillonsDeTousLesMorceaux, Is.EqualTo(0), "des échantillons du morceau des salles se sont fait entendre");
            Assert.That(simulees.Take(sourcesDesSalles).Select(s => s.Arrets), Is.All.EqualTo(1), "les sources du morceau des salles ne sont pas arrêtées");
            JouerJusquApres(horloge, 0.1);
            LesTempsTombentA(horloge, orgues.tempo);
        }

        // Le morceau des salles entendu, le morceau des Orgues choisi : le morceau change, et aucun geste n'est jugé avant son
        // premier échantillon ; ses temps tombent à 100 battements par minute. Le lieu des salles choisi, le morceau des
        // salles revient, à 120 ; le choisir de nouveau ne change rien.
        [Test]
        public void ChoisiEnCoursLeMorceauChangeEtSesTempsSontLesSiens()
        {
            var horloge = PoserLeMorceau();
            Assert.That(horloge.Demarrer(source), Is.True);
            JouerJusquApres(horloge, 2);
            LesTempsTombentA(horloge, temps.tempo);

            Assert.That(horloge.ChoisirLeMorceauDuLieu(orgues), Is.True);
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(1), "le morceau ne change pas");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(orgues));
            Assert.That(horloge.Juger(out _), Is.False, "un geste est jugé avant le premier échantillon du morceau des Orgues");
            JouerJusquApres(horloge, 1);
            Assert.That(orgues.tempo, Is.EqualTo(100f), "le morceau des Orgues n'est pas à 100 battements par minute");
            LesTempsTombentA(horloge, orgues.tempo);

            Assert.That(horloge.ChoisirLeMorceauDuLieu(orgues), Is.True);
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(1), "choisir le lieu qui joue déjà change de morceau");

            Assert.That(horloge.ChoisirLeMorceauDuLieu(null), Is.True);
            Assert.That(horloge.NumeroDuMorceau, Is.EqualTo(2));
            Assert.That(horloge.ReglagesEnSections, Is.Null, "le morceau des salles ne revient pas");
            JouerJusquApres(horloge, 1);
            LesTempsTombentA(horloge, temps.tempo);
        }

        // Après le boss, le morceau revient à celui du lieu : aux Orgues, le morceau des Orgues ; sans morceau du lieu, celui
        // des salles. Le morceau du lieu qui joue déjà ne change pas.
        [Test]
        public void ApresLeBossLeMorceauRevientACeluiDuLieu()
        {
            var horloge = PoserLeMorceau();
            Assert.That(horloge.ChoisirLeMorceauDuLieu(orgues), Is.True);
            Assert.That(horloge.Demarrer(source), Is.True);
            JouerJusquApres(horloge, 1);
            Assert.That(horloge.RevenirAuMorceauDuLieu(), Is.False, "revenir au morceau du lieu qui joue change de morceau");

            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            JouerJusquApres(horloge, 1);
            Assert.That(horloge.RevenirAuMorceauDuLieu(), Is.True);
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(orgues), "après le boss, le morceau ne revient pas à celui des Orgues");
            JouerJusquApres(horloge, 1);
            LesTempsTombentA(horloge, orgues.tempo);

            Assert.That(horloge.ChoisirLeMorceauDuLieu(null), Is.True);
            Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
            JouerJusquApres(horloge, 1);
            Assert.That(horloge.RevenirAuMorceauDuLieu(), Is.True);
            Assert.That(horloge.ReglagesEnSections, Is.Null, "sans morceau du lieu, le morceau des salles ne revient pas après le boss");
        }

        // Sans les réglages des couches, le morceau des Orgues ne part pas au départ : c'est dit au journal, et le morceau des
        // salles part à sa place.
        [Test]
        public void SansLesCouchesLeMorceauDesSallesPartALaPlaceDuLieu()
        {
            var horloge = PoserLeMorceau();
            horloge.couches = null;
            Assert.That(horloge.ChoisirLeMorceauDuLieu(orgues), Is.True);
            LogAssert.Expect(LogType.Error, new Regex("^MORCEAU : .*le morceau des salles part à sa place"));
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.ReglagesEnSections, Is.Null);
            Assert.That(horloge.Morceau, Is.Not.Null, "le morceau des salles ne part pas à la place du morceau du lieu");
        }
    }
}
