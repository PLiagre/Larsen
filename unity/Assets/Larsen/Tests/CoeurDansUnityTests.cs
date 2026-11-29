using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Unity lit le cœur tel quel, depuis le paquet local `com.larsen.coeur` : l'assembly qu'il en compile
    // porte la carte des temps et l'horloge, ne référence pas le moteur, et répond comme dans les tests du
    // cœur joués par dotnet.
    public class CoeurDansUnityTests
    {
        static string CarteDEssai => Path.Combine(Application.dataPath, "..", "..", "coeur", "cartes", "essai-120.txt");

        [Test]
        public void LAssemblyDuCoeurVientDuPaquetEtNeReferencePasLeMoteur()
        {
            var assembly = typeof(Horloge).Assembly;
            Assert.That(assembly.GetName().Name, Is.EqualTo("Larsen.Coeur"));
            var moteur = assembly.GetReferencedAssemblies().Select(a => a.Name).Where(n => n.StartsWith("Unity")).ToArray();
            Assert.That(moteur, Is.Empty, "le cœur compilé par Unity référence le moteur : " + string.Join(", ", moteur));
        }

        [Test]
        public void UnityLitLaCarteDEssaiEtSonHorloge()
        {
            Assert.That(File.Exists(CarteDEssai), Is.True, "la carte d'essai est introuvable à " + CarteDEssai);
            var carte = CarteDesTemps.LireFichier(CarteDEssai);
            Assert.That(carte.EstConstante, Is.True);
            Assert.That(carte.Tempo, Is.EqualTo(120));

            // À 120 battements par minute et 48 kHz, le temps 2 tombe à l'échantillon 48 000.
            var horloge = new Horloge(carte, 48000);
            Assert.That(horloge.TempsEnCours(47999), Is.EqualTo(1));
            Assert.That(horloge.TempsEnCours(48000), Is.EqualTo(2));
            Assert.That(horloge.EcartAuTempsLePlusProche(48000), Is.EqualTo(0.0));
            Assert.That(horloge.EcartAuTempsLePlusProche(48480), Is.EqualTo(10.0).Within(1e-9));
        }

        [Test]
        public void UneCarteATempoConstantSeFabriqueDansUnity()
        {
            var horloge = new Horloge(CarteDesTemps.ATempoConstant(100, 0.25), 44100);
            Assert.That(horloge.TempsEnCours(0), Is.EqualTo(-1), "avant le premier temps");
            Assert.That(horloge.ProchainTemps(0).Instant, Is.EqualTo(0.25));
            Assert.Throws<CarteRefusee>(() => CarteDesTemps.ATempoConstant(0, 0));
        }
    }
}
