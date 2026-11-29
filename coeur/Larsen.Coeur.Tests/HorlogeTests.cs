using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// L'horloge du morceau, lue sur un nombre d'échantillons joués : le temps en cours, le prochain
    /// temps, l'écart au temps le plus proche ; et le relevé qui mesure son écart à l'instant attendu.
    /// </summary>
    public class HorlogeTests
    {
        // Le seuil de la preuve : l'écart entre le temps calculé et le temps attendu.
        private const double SeuilMs = 1.0;

        // La durée d'un échantillon à 48 kHz, en millisecondes.
        private const double UnEchantillonA48k = 1000.0 / 48000;

        private static CarteDesTemps CarteDEssai() =>
            CarteDesTemps.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "cartes", "essai-120.txt"));

        [Test]
        public void SurCinqMinutesA120Et48000LEcartNeDepasseJamaisUneMilliseconde()
        {
            ReleveDesTemps releve = ReleveDesTemps.Mesurer(CarteDEssai(), 48000, 300);

            Assert.That(releve.Temps.Select(t => t.Indice), Is.EqualTo(Enumerable.Range(0, 600).Select(k => (long)k)),
                "les 600 temps de cinq minutes, chacun une fois, dans l'ordre");
            Assert.That(releve.Temps[0].InstantAttendu, Is.EqualTo(0.0));
            Assert.That(releve.Temps[599].InstantAttendu, Is.EqualTo(299.5));
            Assert.That(releve.Depassements(SeuilMs), Is.Empty);
            Assert.That(releve.EcartMaxMs, Is.LessThanOrEqualTo(SeuilMs));
        }

        [Test]
        public void SurCinqMinutesA128Et44100UnTempsQuiNeTombePasSurUnEchantillonResteAUneMilliseconde()
        {
            // À 128 battements par minute et 44 100 échantillons par seconde, un temps dure
            // 20 671,875 échantillons : seul un temps sur huit tombe pile sur un échantillon.
            ReleveDesTemps releve = ReleveDesTemps.Mesurer(CarteDesTemps.ATempoConstant(128, 0), 44100, 300);

            Assert.That(releve.Temps.Select(t => t.Indice), Is.EqualTo(Enumerable.Range(0, 640).Select(k => (long)k)));
            Assert.That(releve.Depassements(SeuilMs), Is.Empty);
            Assert.That(releve.EcartMaxMs, Is.LessThanOrEqualTo(SeuilMs));
        }

        [Test]
        public void UnTempoEtUnDecalageQuelconquesRestentAUneMilliseconde()
        {
            // 60/137,3 s n'a pas d'écriture binaire finie : une durée de temps additionnée
            // ou arrondie à l'échantillon dériverait au fil du morceau.
            ReleveDesTemps releve = ReleveDesTemps.Mesurer(CarteDesTemps.ATempoConstant(137.3, 0.0371), 44100, 300);

            Assert.That(releve.Temps.Select(t => t.Indice), Is.EqualTo(Enumerable.Range(0, 687).Select(k => (long)k)));
            Assert.That(releve.Depassements(SeuilMs), Is.Empty);
            Assert.That(releve.EcartMaxMs, Is.LessThanOrEqualTo(SeuilMs));
        }

        [Test]
        public void UnMorceauSansAucunTempsDansSaDureeFaitEchouerLaMesure()
        {
            ReleveDesTemps releve = ReleveDesTemps.Mesurer(CarteDesTemps.ATempoConstant(120, 400), 48000, 300);

            Assert.That(releve.Temps, Is.Empty);
            Assert.Throws<InvalidOperationException>(() => _ = releve.EcartMaxMs, "un relevé vide ne prouve rien");
        }

        [Test]
        public void UnReleveQuiPorteUnEcartDeDeuxMillisecondesEstVuAuDelaDuSeuil()
        {
            var fabrique = new ReleveDesTemps(new[]
            {
                new TempsReleve(0, 0.0, 0.0),
                new TempsReleve(1, 0.502, 0.5),
                new TempsReleve(2, 1.0, 1.0),
            });

            Assert.That(fabrique.EcartMaxMs, Is.EqualTo(2.0).Within(1e-9));
            Assert.That(fabrique.Depassements(SeuilMs).Select(t => t.Indice), Is.EqualTo(new long[] { 1 }));
        }

        [Test]
        public void UnTempsEnAvanceCompteAutantQuUnTempsEnRetard()
        {
            var fabrique = new ReleveDesTemps(new[] { new TempsReleve(0, 0.498, 0.5) });

            Assert.That(fabrique.Temps[0].EcartMs, Is.EqualTo(-2.0).Within(1e-9));
            Assert.That(fabrique.EcartMaxMs, Is.EqualTo(2.0).Within(1e-9));
        }

        [Test]
        public void DesTamponsPlusLongsQuUnTempsSontRefusesPlutotQueDePerdreUnTemps()
        {
            Assert.Throws<InvalidOperationException>(() =>
                ReleveDesTemps.Mesurer(CarteDesTemps.ATempoConstant(120, 0), 48000, 10, new[] { 30000 }));
        }

        [Test]
        public void JusteAvantPileSurEtJusteApresUnTemps()
        {
            // À 120 battements par minute et 48 kHz, le temps 2 tombe à 1 s, l'échantillon 48 000.
            var horloge = new Horloge(CarteDEssai(), 48000);

            Assert.That(horloge.TempsEnCours(47_999), Is.EqualTo(1), "juste avant");
            Assert.That(horloge.ProchainTemps(47_999), Is.EqualTo(new TempsDuMorceau(2, 1.0)));
            Assert.That(horloge.EcartAuTempsLePlusProche(47_999), Is.EqualTo(-UnEchantillonA48k).Within(1e-9));

            Assert.That(horloge.TempsEnCours(48_000), Is.EqualTo(2), "pile sur le temps");
            Assert.That(horloge.ProchainTemps(48_000), Is.EqualTo(new TempsDuMorceau(2, 1.0)), "il tombe dans cet échantillon");
            Assert.That(horloge.EcartAuTempsLePlusProche(48_000), Is.EqualTo(0.0));

            Assert.That(horloge.TempsEnCours(48_001), Is.EqualTo(2), "juste après");
            Assert.That(horloge.ProchainTemps(48_001), Is.EqualTo(new TempsDuMorceau(3, 1.5)));
            Assert.That(horloge.EcartAuTempsLePlusProche(48_001), Is.EqualTo(UnEchantillonA48k).Within(1e-9));
        }

        [Test]
        public void AvantLePremierTempsLePlusProcheEstLePremier()
        {
            var horloge = new Horloge(CarteDesTemps.ATempoConstant(120, 0.5), 48000);

            Assert.That(horloge.TempsEnCours(0), Is.EqualTo(-1));
            Assert.That(horloge.ProchainTemps(0), Is.EqualTo(new TempsDuMorceau(0, 0.5)));
            Assert.That(horloge.TempsLePlusProche(0).Indice, Is.EqualTo(0));
            Assert.That(horloge.EcartAuTempsLePlusProche(0), Is.EqualTo(-500.0).Within(1e-9));
        }

        [Test]
        public void ApresLeDernierTempsDUneListeIlNYAPlusDeProchainTemps()
        {
            var horloge = new Horloge(CarteDesTemps.ATempoVariable(120, 0, new[] { 0.0, 0.5, 1.0 }), 48000);

            Assert.That(horloge.ProchainTemps(48_000), Is.EqualTo(new TempsDuMorceau(2, 1.0)), "pile sur le dernier");
            Assert.That(horloge.ProchainTemps(48_001), Is.EqualTo(TempsDuMorceau.Aucun));
            Assert.That(horloge.ProchainTemps(48_001).Existe, Is.False);
            Assert.That(horloge.TempsEnCours(96_000), Is.EqualTo(2), "le dernier temps reste le temps en cours");
            Assert.That(horloge.EcartAuTempsLePlusProche(96_000), Is.EqualTo(1000.0).Within(1e-9), "le plus proche est le dernier");
        }

        [Test]
        public void AMiCheminEntreDeuxTempsLEcartChangeDeSigne()
        {
            // À 120 battements par minute, 0,25 s sépare le temps 0 du temps 1 : à égale
            // distance, le temps le plus proche est le temps passé.
            var horloge = new Horloge(CarteDEssai(), 48000);

            Assert.That(horloge.EcartAuTempsLePlusProche(11_999), Is.EqualTo(250.0 - UnEchantillonA48k).Within(1e-9));
            Assert.That(horloge.TempsLePlusProche(12_000).Indice, Is.EqualTo(0), "à mi-chemin, le temps passé");
            Assert.That(horloge.EcartAuTempsLePlusProche(12_000), Is.EqualTo(250.0).Within(1e-9));
            Assert.That(horloge.TempsLePlusProche(12_001).Indice, Is.EqualTo(1));
            Assert.That(horloge.EcartAuTempsLePlusProche(12_001), Is.EqualTo(-250.0 + UnEchantillonA48k).Within(1e-9));
        }

        [Test]
        public void ChaqueTempsCommenceAuPremierEchantillonQuiLAtteint()
        {
            // L'échantillon où le temps k commence se calcule en décimal, sans flottant :
            // le premier dont l'instant atteint k·60/128 secondes.
            var horloge = new Horloge(CarteDesTemps.ATempoConstant(128, 0), 44100);

            for (long k = 1; k < 5000; k++)
            {
                long premier = (long)Math.Ceiling(k * 60m / 128m * 44100m);
                Assert.That(horloge.TempsEnCours(premier), Is.EqualTo(k), $"premier échantillon du temps {k}");
                Assert.That(horloge.TempsEnCours(premier - 1), Is.EqualTo(k - 1), $"dernier échantillon avant le temps {k}");
            }
        }

        [Test]
        public void UneHorlogeSansFrequenceOuSansCarteEstRefusee()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new Horloge(CarteDEssai(), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new Horloge(CarteDEssai(), -48000));
            Assert.Throws<ArgumentNullException>(() => new Horloge(null!, 48000));
        }

        [Test]
        public void UnNombreDEchantillonsNegatifEstRefuse()
        {
            var horloge = new Horloge(CarteDEssai(), 48000);

            Assert.Throws<ArgumentOutOfRangeException>(() => horloge.TempsEnCours(-1));
        }

        [Test]
        public void LaPositionSeLitSurLesEchantillonsJoues()
        {
            var horloge = new Horloge(CarteDEssai(), 48000);

            Assert.That(horloge.Instant(14_400_000), Is.EqualTo(300.0), "cinq minutes à 48 kHz");
            Assert.That(horloge.Instant(24_000), Is.EqualTo(0.5));
        }
    }
}
