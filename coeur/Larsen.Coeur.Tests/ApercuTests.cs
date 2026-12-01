using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// L'aperçu des couches : quand l'équipement change, le morceau joue toutes les couches du nouveau plafond
    /// à partir du premier début de mesure après l'échantillon lu plus la marge, pendant les mesures d'aperçu du
    /// fichier d'objets, puis revient à ce que le combo ouvre ; le héros tombé garde la première couche. Le jeu
    /// lit l'horloge par tampons irréguliers ; les débuts de mesure attendus se calculent en décimal depuis le
    /// tempo, sans passer par le plan.
    /// </summary>
    public class ApercuTests
    {
        private const int Couches = 4;
        private const int TempsParMesure = 4;
        // Au moins le plus long tampon mixé : ce que le fil audio a peut-être déjà joué après l'échantillon lu.
        private const long Marge = 1024;
        private const int Mesures = 8;
        private static readonly int[] Tampons = { 512, 441, 1024, 256, 480, 128, 333, 1024, 256 };

        private static int MesuresDApercuDuFichier() =>
            Butin.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt")).MesuresDApercu;

        private static CarteDesTemps Carte(string nom) => nom == "essai-120"
            ? CarteDesTemps.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "cartes", "essai-120.txt"))
            : CarteDesTemps.ATempoConstant(128, 0.1);

        private static CouchesDuMorceau Plan(CarteDesTemps carte, int frequence) =>
            new CouchesDuMorceau(new Horloge(carte, frequence), TempsParMesure, Couches, 1, Marge, 0);

        // Les premiers échantillons des mesures 0 à `nombre` − 1, calculés en décimal : le premier échantillon dont
        // l'instant atteint le premier temps de la mesure.
        private static long[] DebutsDesMesures(CarteDesTemps carte, int frequence, int nombre)
        {
            Assert.That(carte.EstConstante, "le calcul décimal des mesures suppose un tempo constant");
            decimal parMesure = TempsParMesure * 60m * frequence / (decimal)carte.Tempo;
            decimal origine = (decimal)carte.Decalage * frequence;
            return Enumerable.Range(0, nombre).Select(m => (long)decimal.Ceiling(origine + m * parMesure)).ToArray();
        }

        // Ce que le jeu fait à chaque lecture : un changement d'équipement, puis le suivi des couches.
        private interface IPilote
        {
            void Equiper(int plafond, long lu);

            void Suivre(int couchesDuCombo, bool tombe, long lu);
        }

        private sealed class AvecApercu : IPilote
        {
            private readonly ApercuDesCouches _apercu;

            public AvecApercu(ApercuDesCouches apercu) => _apercu = apercu;

            public void Equiper(int plafond, long lu) => _apercu.Equiper(plafond, lu);

            public void Suivre(int couchesDuCombo, bool tombe, long lu) => _apercu.Suivre(couchesDuCombo, tombe, lu);
        }

        // Un pilote qui ne suit que le combo : un changement d'équipement ne s'entend pas.
        private sealed class SansApercu : IPilote
        {
            private readonly CouchesDuMorceau _plan;

            public SansApercu(CouchesDuMorceau plan) => _plan = plan;

            public void Equiper(int plafond, long lu)
            {
            }

            public void Suivre(int couchesDuCombo, bool tombe, long lu)
            {
                int voulues = tombe ? 1 : couchesDuCombo;
                if (voulues != _plan.CouchesVoulues)
                {
                    _plan.Vouloir(voulues, lu);
                }
            }
        }

        // Joue `Mesures` mesures par tampons irréguliers ; le jeu lit au début de chaque tampon, et une fois de plus à
        // l'échantillon `equipeA`, où l'équipement change pour `plafond`. Le combo ouvre `couchesDuCombo` ; le héros
        // tombe à l'échantillon `tombeA` (-1 : jamais).
        private static void Jouer(IPilote pilote, long fin, long equipeA, int plafond, int couchesDuCombo, long tombeA = -1)
        {
            bool equipe = false;
            long lu = 0;
            for (int t = 0; lu < fin; t++)
            {
                long suivant = lu + Tampons[t % Tampons.Length];
                if (!equipe && equipeA < suivant)
                {
                    long lecture = Math.Max(lu, equipeA);
                    pilote.Suivre(couchesDuCombo, tombeA >= 0 && lecture >= tombeA, lecture);
                    pilote.Equiper(plafond, lecture);
                    pilote.Suivre(couchesDuCombo, tombeA >= 0 && lecture >= tombeA, lecture);
                    equipe = true;
                }
                pilote.Suivre(couchesDuCombo, tombeA >= 0 && lu >= tombeA, lu);
                lu = suivant;
            }
        }

        // Les fautes du plan après un changement d'équipement lu à `equipeA` : il attend le plafond au premier début de
        // mesure m strictement après l'échantillon lu plus la marge, puis les couches du combo au début de la mesure
        // m + `mesuresDApercu`, et rien d'autre.
        private static List<string> Fautes(CouchesDuMorceau plan, long[] debuts, long equipeA, int plafond, int couchesDuCombo, int mesuresDApercu)
        {
            int m = Array.FindIndex(debuts, d => d > equipeA + Marge);
            var attendus = new[] { new ChangementDeCouches(debuts[m], plafond), new ChangementDeCouches(debuts[m + mesuresDApercu], couchesDuCombo) };
            var fautes = new List<string>();
            if (!plan.Changements.SequenceEqual(attendus))
            {
                fautes.Add($"le plan dit [{string.Join(" ; ", plan.Changements)}], attendu [{string.Join(" ; ", attendus)}]");
            }
            foreach (ChangementDeCouches changement in plan.Changements)
            {
                if (Array.IndexOf(debuts, changement.Echantillon) < 0)
                {
                    fautes.Add($"{changement} : pas au premier échantillon d'une mesure");
                }
            }
            return fautes;
        }

        private static IEnumerable<TestCaseData> Morceaux()
        {
            foreach ((string carte, int frequence) in new[] { ("essai-120", 48000), ("constante-128", 44100) })
            {
                // Au milieu d'une mesure, juste avant la marge du début suivant, et dedans : la mesure d'après.
                foreach (double place in new[] { 1.37, 2.0 - 1100.0 / 96000, 2.0 - 900.0 / 96000, 0.0 })
                {
                    yield return new TestCaseData(carte, frequence, place).SetName($"Apercu_{carte}_{frequence}_a_{place:0.####}_mesure");
                }
            }
        }

        // ------------------------------- l'aperçu

        [Test]
        public void LeFichierDEssaiDonneDeuxMesuresDApercu()
        {
            Assert.That(MesuresDApercuDuFichier(), Is.EqualTo(2));
        }

        [TestCaseSource(nameof(Morceaux))]
        public void UnChangementDEquipementAComboNulJoueLePlafondPendantLApercuPuisRevientAuCombo(string nom, int frequence, double place)
        {
            CarteDesTemps carte = Carte(nom);
            long[] debuts = DebutsDesMesures(carte, frequence, Mesures + 2);
            long equipeA = debuts[(int)Math.Floor(place)] + (long)((place - Math.Floor(place)) * (debuts[1] - debuts[0]));
            int mesures = MesuresDApercuDuFichier();
            var plan = Plan(carte, frequence);

            Jouer(new AvecApercu(new ApercuDesCouches(plan, mesures)), debuts[Mesures], equipeA, 3, 1);

            List<string> fautes = Fautes(plan, debuts, equipeA, 3, 1, mesures);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Horloge horloge = plan.Horloge;
            Assert.That(horloge.TempsEnCours(plan.Changements[1].Echantillon) - horloge.TempsEnCours(plan.Changements[0].Echantillon),
                Is.EqualTo(mesures * TempsParMesure), "l'aperçu ne dure pas ses mesures, en temps du morceau");
        }

        [TestCase("essai-120", 48000)]
        [TestCase("constante-128", 44100)]
        public void SansApercuLaVerificationEchoue(string nom, int frequence)
        {
            CarteDesTemps carte = Carte(nom);
            long[] debuts = DebutsDesMesures(carte, frequence, Mesures + 2);
            long equipeA = debuts[1] + 5000;
            var plan = Plan(carte, frequence);

            Jouer(new SansApercu(plan), debuts[Mesures], equipeA, 3, 1);

            Assert.That(Fautes(plan, debuts, equipeA, 3, 1, MesuresDApercuDuFichier()), Is.Not.Empty, "un pilote qui ne suit que le combo passe pour un aperçu");
        }

        [TestCase(1)]
        [TestCase(3)]
        public void UnApercuDUneAutreDureeEstVu(int mesures)
        {
            CarteDesTemps carte = Carte("essai-120");
            long[] debuts = DebutsDesMesures(carte, 48000, Mesures + 2);
            long equipeA = debuts[1] + 5000;
            var plan = Plan(carte, 48000);

            Jouer(new AvecApercu(new ApercuDesCouches(plan, mesures)), debuts[Mesures], equipeA, 3, 1);

            Assert.That(Fautes(plan, debuts, equipeA, 3, 1, MesuresDApercuDuFichier()), Is.Not.Empty);
        }

        [Test]
        public void ApresLApercuLeMorceauRevientAuxCouchesDuCombo()
        {
            CarteDesTemps carte = Carte("essai-120");
            long[] debuts = DebutsDesMesures(carte, 48000, Mesures + 2);
            long equipeA = debuts[1] + 5000;
            var plan = Plan(carte, 48000);
            plan.Vouloir(2, 0);

            Jouer(new AvecApercu(new ApercuDesCouches(plan, 2)), debuts[Mesures], equipeA, 4, 2);

            Assert.That(plan.Changements, Is.EqualTo(new[]
            {
                new ChangementDeCouches(debuts[1], 2),
                new ChangementDeCouches(debuts[2], 4),
                new ChangementDeCouches(debuts[4], 2),
            }));
        }

        [Test]
        public void TombePendantLApercuLeMorceauRevientALaPremiereCouche()
        {
            CarteDesTemps carte = Carte("essai-120");
            long[] debuts = DebutsDesMesures(carte, 48000, Mesures + 2);
            long equipeA = debuts[1] + 5000;
            long tombeA = debuts[2] + 5000;
            var plan = Plan(carte, 48000);

            Jouer(new AvecApercu(new ApercuDesCouches(plan, 2)), debuts[Mesures], equipeA, 3, 2, tombeA);

            Assert.That(plan.Changements, Is.EqualTo(new[]
            {
                new ChangementDeCouches(debuts[1], 2),
                new ChangementDeCouches(debuts[2], 3),
                new ChangementDeCouches(debuts[3], 1),
            }), "le héros tombé pendant l'aperçu garde la première couche, jusqu'au bout");
        }

        [Test]
        public void UnNouveauChangementPendantLApercuLeRelance()
        {
            CarteDesTemps carte = Carte("essai-120");
            long[] debuts = DebutsDesMesures(carte, 48000, Mesures + 2);
            var plan = Plan(carte, 48000);
            var apercu = new ApercuDesCouches(plan, 2);

            apercu.Equiper(3, debuts[1] + 5000);
            apercu.Suivre(1, false, debuts[2] + 5000);
            apercu.Equiper(4, debuts[2] + 5000);
            for (long lu = debuts[2] + 5000; lu < debuts[Mesures]; lu += 1000)
            {
                apercu.Suivre(1, false, lu);
            }

            Assert.That(plan.Changements, Is.EqualTo(new[]
            {
                new ChangementDeCouches(debuts[2], 3),
                new ChangementDeCouches(debuts[3], 4),
                new ChangementDeCouches(debuts[5], 1),
            }));
        }

        [Test]
        public void SuivreRendLesCouchesVoulues()
        {
            CarteDesTemps carte = Carte("essai-120");
            long[] debuts = DebutsDesMesures(carte, 48000, Mesures + 2);
            var apercu = new ApercuDesCouches(Plan(carte, 48000), 2);

            Assert.That(apercu.Suivre(2, false, 1000), Is.EqualTo(2));
            apercu.Equiper(4, 1000);
            Assert.That(apercu.Suivre(2, false, 1000), Is.EqualTo(4));
            Assert.That(apercu.Suivre(2, true, 2000), Is.EqualTo(1));
            Assert.That(apercu.Suivre(2, false, debuts[2] + 5000), Is.EqualTo(2), "la mesure qui suit est la fin de l'aperçu");
        }

        [Test]
        public void DesArgumentsHorsDeLeurDomaineSontRefuses()
        {
            var plan = Plan(Carte("essai-120"), 48000);

            Assert.Throws<ArgumentNullException>(() => new ApercuDesCouches(null!, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => new ApercuDesCouches(plan, 0));
            var apercu = new ApercuDesCouches(plan, 2);
            Assert.Throws<ArgumentOutOfRangeException>(() => apercu.Equiper(0, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => apercu.Equiper(Couches + 1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => apercu.Suivre(Couches + 1, false, 0));
        }

        // ------------------------------- la prochaine mesure du plan

        [TestCase(0L)]
        [TestCase(1000L)]
        [TestCase(96000L - Marge - 1)]
        [TestCase(96000L - Marge)]
        [TestCase(150000L)]
        public void LaProchaineMesureEstCelleOuUneDemandeSEntendrait(long lu)
        {
            var plan = Plan(Carte("essai-120"), 48000);
            long mesure = plan.ProchaineMesure(lu);

            Assert.That(plan.Changements, Is.Empty, "lire la prochaine mesure ne programme rien");
            Assert.That(plan.PremierEchantillonDeLaMesure(mesure), Is.EqualTo(plan.Vouloir(2, lu)));
        }

        [Test]
        public void LaProchaineMesureTientCompteDeCeQuiAPuEtreMixe()
        {
            var plan = Plan(Carte("essai-120"), 48000);
            plan.Vouloir(1, 150000);

            Assert.That(plan.ProchaineMesure(1000), Is.EqualTo(2), "une lecture qui recule ne ramène pas avant ce qui a pu être mixé");
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.ProchaineMesure(-1));
        }

        [Test]
        public void UneCarteQuiFinitNAPasDeProchaineMesure()
        {
            var carte = CarteDesTemps.ATempoVariable(120, 0, Enumerable.Range(0, 10).Select(k => k * 0.5).ToArray());
            var plan = new CouchesDuMorceau(new Horloge(carte, 48000), TempsParMesure, Couches, 1, Marge, 0);

            Assert.That(plan.ProchaineMesure(8 * 24000), Is.EqualTo(-1));
            var apercu = new ApercuDesCouches(plan, 2);
            apercu.Equiper(3, 8 * 24000);
            Assert.That(plan.Changements, Is.Empty, "aucune mesure ne suit : l'aperçu ne programme rien");
        }
    }
}
