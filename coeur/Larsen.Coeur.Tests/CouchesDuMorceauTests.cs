using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le plan des couches : une demande ne s'entend qu'au premier échantillon de la mesure qui suit
    /// l'échantillon lu plus la marge, une demande plus récente remplace celle qui n'a pas encore pu
    /// être mixée, et le gain de chaque couche ne change d'état qu'au premier échantillon d'une mesure.
    /// La preuve joue le fil audio par tampons irréguliers et le fil du jeu qui demande au hasard ; les
    /// débuts de mesure s'y calculent en décimal depuis le tempo, sans passer par le plan.
    /// </summary>
    public class CouchesDuMorceauTests
    {
        private const int Couches = 4;
        private const int TempsParMesure = 4;
        // Au moins le plus long tampon mixé : ce que le fil audio a peut-être déjà joué après l'échantillon lu.
        private const long Marge = 1024;
        private const int Demandes = 10_000;
        // La part des tampons où le jeu fait une demande : 10 000 demandes tiennent à peu près cinq minutes.
        private const double ChanceDUneDemande = 0.36;
        private static readonly int[] Tampons = { 512, 441, 1024, 256, 480, 128, 333, 1024, 256 };

        private static Horloge HorlogeA(double tempo, int frequence, double decalage = 0) =>
            new Horloge(CarteDesTemps.ATempoConstant(tempo, decalage), frequence);

        private static CouchesDuMorceau Plan(Horloge horloge, long rampe = 0, long marge = Marge, int depart = 1) =>
            new CouchesDuMorceau(horloge, TempsParMesure, Couches, depart, marge, rampe);

        // Les premiers échantillons des mesures jusqu'à `jusqua`, calculés en décimal : le premier échantillon
        // dont l'instant atteint le premier temps de la mesure.
        private static HashSet<long> DebutsDesMesures(double tempo, double decalage, int frequence, long jusqua)
        {
            decimal parMesure = TempsParMesure * 60m * frequence / (decimal)tempo;
            decimal origine = (decimal)decalage * frequence;
            var debuts = new HashSet<long>();
            for (long m = 0; ; m++)
            {
                long debut = (long)decimal.Ceiling(origine + m * parMesure);
                if (debut > jusqua) return debuts;
                debuts.Add(debut);
            }
        }

        // ------------------------------- les mesures

        [TestCase(120, 48000, 0)]
        [TestCase(128, 44100, 0)]
        [TestCase(120, 48000, 0.25)]
        public void LeDebutDUneMesureEstLePremierEchantillonDeSonPremierTemps(double tempo, int frequence, double decalage)
        {
            var horloge = HorlogeA(tempo, frequence, decalage);
            var plan = Plan(horloge);
            long fin = (long)(200 * TempsParMesure * 60.0 / tempo * frequence);
            var attendus = DebutsDesMesures(tempo, decalage, frequence, fin).OrderBy(d => d).ToList();

            Assert.That(attendus, Has.Count.GreaterThan(150), "trop peu de mesures : le contrôle ne prouve rien");
            for (int m = 0; m < attendus.Count; m++)
            {
                long debut = plan.PremierEchantillonDeLaMesure(m);
                Assert.That(debut, Is.EqualTo(attendus[m]), $"la mesure {m}");
                Assert.That(horloge.TempsEnCours(debut), Is.EqualTo(m * TempsParMesure), $"la mesure {m} commence sur son premier temps");
                if (debut > 0)
                {
                    Assert.That(horloge.TempsEnCours(debut - 1), Is.LessThan(m * TempsParMesure), $"l'échantillon d'avant la mesure {m} est encore dans la précédente");
                }
            }
        }

        [Test]
        public void UneCarteQuiFinitNAPasDeMesureApresSonDernierTemps()
        {
            var carte = CarteDesTemps.ATempoVariable(120, 0, Enumerable.Range(0, 10).Select(k => k * 0.5).ToArray());
            var plan = Plan(new Horloge(carte, 48000));

            Assert.That(plan.PremierEchantillonDeLaMesure(2), Is.EqualTo(8 * 24000));
            Assert.That(plan.PremierEchantillonDeLaMesure(3), Is.EqualTo(-1), "le temps 12 n'existe pas");
            Assert.That(plan.Vouloir(3, 8 * 24000), Is.EqualTo(-1), "aucune mesure ne suit : rien ne se programme");
            Assert.That(plan.CouchesEntendues(10 * 24000), Is.EqualTo(1));
            Assert.That(plan.Changements, Is.Empty);
        }

        // ------------------------------- une demande

        [Test]
        public void UneDemandeSEntendAuDebutDeLaMesureSuivante()
        {
            var plan = Plan(HorlogeA(120, 48000));

            Assert.That(plan.CouchesEntendues(0), Is.EqualTo(1), "les couches de départ");
            Assert.That(plan.Vouloir(3, 1000), Is.EqualTo(96000));
            Assert.That(plan.CouchesVoulues, Is.EqualTo(3));
            Assert.That(plan.CouchesEntendues(95999), Is.EqualTo(1), "le dernier échantillon de la mesure en cours");
            Assert.That(plan.CouchesEntendues(96000), Is.EqualTo(3), "le premier échantillon de la mesure suivante");
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeCouches(96000, 3) }));
        }

        [Test]
        public void UnDebutDeMesureDejaLuNeComptePas()
        {
            var plan = Plan(HorlogeA(120, 48000), marge: 0);

            Assert.That(plan.Vouloir(2, 0), Is.EqualTo(96000), "l'échantillon 0 commence la mesure 0, déjà lue");
            Assert.That(plan.Vouloir(2, 95999), Is.EqualTo(96000));
            Assert.That(plan.Vouloir(3, 96000), Is.EqualTo(192000), "la mesure 1 a commencé à l'échantillon lu");
        }

        [Test]
        public void LaMargeRepousseALaMesureDApres()
        {
            var plan = Plan(HorlogeA(120, 48000));

            Assert.That(plan.Vouloir(2, 96000 - Marge - 1), Is.EqualTo(96000));
            var autre = Plan(HorlogeA(120, 48000));
            Assert.That(autre.Vouloir(2, 96000 - Marge), Is.EqualTo(192000), "la mesure tombe dans ce que le fil audio a peut-être déjà mixé");
        }

        [Test]
        public void UneDemandePlusRecenteRemplaceCelleQuiNEstPasEncoreMixee()
        {
            var plan = Plan(HorlogeA(120, 48000));
            plan.Vouloir(4, 1000);
            plan.Vouloir(2, 50000);

            Assert.That(plan.CouchesEntendues(96000), Is.EqualTo(2));
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeCouches(96000, 2) }));
        }

        [Test]
        public void UneDemandeQuiRevientAuxCouchesEntenduesAnnuleLeChangement()
        {
            var plan = Plan(HorlogeA(120, 48000));
            plan.Vouloir(3, 1000);

            Assert.That(plan.Vouloir(1, 2000), Is.EqualTo(-1), "rien ne change : rien ne se programme");
            Assert.That(plan.CouchesEntendues(96000), Is.EqualTo(1));
            Assert.That(plan.CouchesVoulues, Is.EqualTo(1));
            Assert.That(plan.Changements, Is.Empty);
        }

        [Test]
        public void UnChangementPeutEtreDejaMixeNeSeRemplacePlus()
        {
            var plan = Plan(HorlogeA(120, 48000));
            plan.Vouloir(3, 1000);

            // À 95 600, le fil audio a peut-être déjà mixé 96 000 : le changement est acquis.
            Assert.That(plan.Vouloir(2, 95600), Is.EqualTo(192000));
            Assert.That(plan.CouchesEntendues(96000), Is.EqualTo(3));
            Assert.That(plan.CouchesEntendues(192000), Is.EqualTo(2));
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeCouches(96000, 3), new ChangementDeCouches(192000, 2) }));
        }

        [Test]
        public void UneLectureQuiReculeNeDefaitPasCeQuiAEteMixe()
        {
            var plan = Plan(HorlogeA(120, 48000));
            plan.Vouloir(3, 1000);
            plan.Vouloir(4, 100000);

            // L'horloge se recale en arrière : le changement de 96 000 est acquis, celui de 192 000 pas encore.
            Assert.That(plan.Vouloir(2, 20000), Is.EqualTo(192000));
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeCouches(96000, 3), new ChangementDeCouches(192000, 2) }));
        }

        // ------------------------------- le gain d'une couche

        [Test]
        public void AppliquerMultiplieChaqueCanalParLeGainDeLaCouche()
        {
            var plan = Plan(HorlogeA(120, 48000), depart: 2);
            plan.Vouloir(1, 0);
            var donnees = Enumerable.Repeat(0.5f, 2 * 8).ToArray();

            plan.Appliquer(donnees, 2, 96000 - 4, 1);

            Assert.That(donnees, Is.EqualTo(new[] { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }),
                "la deuxième couche se ferme au premier échantillon de la mesure, sur ses deux canaux");
            var tambours = Enumerable.Repeat(0.5f, 2 * 8).ToArray();
            plan.Appliquer(tambours, 2, 96000 - 4, 0);
            Assert.That(tambours, Is.All.EqualTo(0.5f), "la première couche reste ouverte");
        }

        [Test]
        public void LaRampePartDuPremierEchantillonDeLaMesure()
        {
            var plan = Plan(HorlogeA(120, 48000), rampe: 4);
            plan.Vouloir(3, 0);

            var ouverture = Enumerable.Repeat(1f, 7).ToArray();
            plan.Appliquer(ouverture, 1, 96000 - 1, 2);
            Assert.That(ouverture, Is.EqualTo(new[] { 0f, 0.25f, 0.5f, 0.75f, 1f, 1f, 1f }));

            plan.Vouloir(1, 100000);
            var fermeture = Enumerable.Repeat(1f, 7).ToArray();
            plan.Appliquer(fermeture, 1, 192000 - 1, 2);
            Assert.That(fermeture, Is.EqualTo(new[] { 1f, 0.75f, 0.5f, 0.25f, 0f, 0f, 0f }));
            Assert.That(plan.Gain(2, 192000 - 1), Is.EqualTo(1f));
            Assert.That(plan.Gain(2, 192000), Is.EqualTo(0.75f));
        }

        [Test]
        public void AvantLePremierEchantillonLesCouchesSontCellesDuDepart()
        {
            var plan = Plan(HorlogeA(120, 48000, 0.25));
            var donnees = Enumerable.Repeat(1f, 4).ToArray();
            plan.Appliquer(donnees, 1, -2, 0);

            Assert.That(donnees, Is.All.EqualTo(1f));
            Assert.That(plan.Vouloir(2, 0), Is.EqualTo(12000), "avant le premier temps, la mesure suivante est la mesure 0");
        }

        // ------------------------------- les refus

        [Test]
        public void DesArgumentsHorsDeLeurDomaineSontRefuses()
        {
            var horloge = HorlogeA(120, 48000);
            Assert.Throws<ArgumentNullException>(() => new CouchesDuMorceau(null!, TempsParMesure, Couches, 1, Marge, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CouchesDuMorceau(horloge, 0, Couches, 1, Marge, 0), "une mesure sans temps");
            Assert.Throws<ArgumentOutOfRangeException>(() => new CouchesDuMorceau(horloge, TempsParMesure, 0, 0, Marge, 0), "aucune couche");
            Assert.Throws<ArgumentOutOfRangeException>(() => new CouchesDuMorceau(horloge, TempsParMesure, Couches, 5, Marge, 0), "plus de couches au départ qu'il n'y en a");
            Assert.Throws<ArgumentOutOfRangeException>(() => new CouchesDuMorceau(horloge, TempsParMesure, Couches, -1, Marge, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new CouchesDuMorceau(horloge, TempsParMesure, Couches, 1, -1, 0), "une marge négative");
            Assert.Throws<ArgumentOutOfRangeException>(() => new CouchesDuMorceau(horloge, TempsParMesure, Couches, 1, Marge, -1), "une rampe négative");

            var plan = Plan(horloge);
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Vouloir(5, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Vouloir(-1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Vouloir(2, -1), "un échantillon lu est positif ou nul");
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Appliquer(new float[4], 1, 0, 4), "la couche 4 n'existe pas");
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Appliquer(new float[4], 0, 0, 0), "zéro canal");
            Assert.Throws<ArgumentException>(() => plan.Appliquer(new float[5], 2, 0, 0), "un tampon qui n'est pas fait de trames entières");
        }

        // ------------------------------- la preuve : le fil audio et le fil du jeu

        // Ce que le fil du jeu et le fil audio font au plan : le jeu demande des couches d'après l'échantillon qu'il
        // lit ; le fil audio applique le gain de chaque couche au tampon qu'il mixe.
        private interface IPlanDesCouches
        {
            void Vouloir(int couches, long lu);

            void Appliquer(float[] donnees, int canaux, long premier, int couche);
        }

        private sealed class LePlanDuJeu : IPlanDesCouches
        {
            public readonly CouchesDuMorceau Plan;

            public LePlanDuJeu(CouchesDuMorceau plan)
            {
                Plan = plan;
            }

            public void Vouloir(int couches, long lu) => Plan.Vouloir(couches, lu);

            public void Appliquer(float[] donnees, int canaux, long premier, int couche) => Plan.Appliquer(donnees, canaux, premier, couche);
        }

        // Un plan fautif : il fait entendre la demande tout de suite, au milieu de la mesure.
        private sealed class UnPlanImmediat : IPlanDesCouches
        {
            private int _couches = 1;

            public void Vouloir(int couches, long lu) => _couches = couches;

            public void Appliquer(float[] donnees, int canaux, long premier, int couche)
            {
                float gain = _couches > couche ? 1f : 0f;
                for (int i = 0; i < donnees.Length; i++)
                {
                    donnees[i] *= gain;
                }
            }
        }

        // Ce que le fil audio a entendu : pour chaque couche, l'échantillon où chaque changement de son gain
        // commence ; les gains entre 0 et 1 hors d'une rampe, et les canaux d'une trame qui diffèrent.
        private sealed class Releve
        {
            public readonly List<long>[] Debuts = Enumerable.Range(0, Couches).Select(_ => new List<long>()).ToArray();
            public readonly List<string> Anomalies = new List<string>();
            public long Echantillons;
            public int Demandes;
        }

        // Joue le morceau tampon après tampon : le fil audio applique le plan à un tampon plein de chaque couche ;
        // puis le jeu lit l'horloge audio, qui annonce le début de ce tampon alors qu'il est déjà mixé, et, une fois
        // sur trois environ, demande un nombre de couches. `tirer` donne les couches demandées.
        private static Releve Jouer(IPlanDesCouches plan, int canaux, long rampe, int demandes, Func<Random, int> tirer, int graine = 20261129)
        {
            var aleatoire = new Random(graine);
            var releve = new Releve();
            var precedent = new float[Couches];
            var enMouvement = new bool[Couches];
            var debut = new long[Couches];
            long position = 0;
            for (int t = 0; releve.Demandes < demandes; t++)
            {
                int taille = Tampons[t % Tampons.Length];
                for (int c = 0; c < Couches; c++)
                {
                    var donnees = Enumerable.Repeat(1f, taille * canaux).ToArray();
                    plan.Appliquer(donnees, canaux, position, c);
                    for (int j = 0; j < taille; j++)
                    {
                        long s = position + j;
                        float gain = donnees[j * canaux];
                        for (int k = 1; k < canaux; k++)
                        {
                            if (donnees[j * canaux + k] != gain) releve.Anomalies.Add($"couche {c}, échantillon {s} : les canaux diffèrent");
                        }
                        if (s > 0)
                        {
                            bool change = gain != precedent[c];
                            if (change && !enMouvement[c])
                            {
                                releve.Debuts[c].Add(s);
                                debut[c] = s;
                            }
                            enMouvement[c] = change;
                        }
                        if (gain != 0f && gain != 1f && !(enMouvement[c] && s - debut[c] < rampe))
                        {
                            releve.Anomalies.Add($"couche {c}, échantillon {s} : un gain de {gain} hors d'une rampe");
                        }
                        precedent[c] = gain;
                    }
                }
                if (aleatoire.NextDouble() < ChanceDUneDemande)
                {
                    plan.Vouloir(tirer(aleatoire), position);
                    releve.Demandes++;
                }
                position += taille;
            }
            releve.Echantillons = position;
            return releve;
        }

        // Les changements entendus qui ne commencent pas au premier échantillon d'une mesure. Un relevé sans aucun
        // changement ne prouve rien : il lève.
        private static List<string> HorsDesDebutsDeMesure(Releve releve, HashSet<long> debutsDesMesures)
        {
            if (releve.Debuts.Sum(d => d.Count) == 0)
            {
                throw new InvalidOperationException("le relevé ne porte aucun changement de couche : il ne prouve rien");
            }
            var fautes = new List<string>();
            for (int c = 0; c < Couches; c++)
            {
                foreach (long s in releve.Debuts[c])
                {
                    if (!debutsDesMesures.Contains(s)) fautes.Add($"la couche {c} change à l'échantillon {s}, au milieu d'une mesure");
                }
            }
            return fautes;
        }

        private static int AuHasard(Random aleatoire) => aleatoire.Next(0, Couches + 1);

        [TestCase(120, 48000, 0.0, 1)]
        [TestCase(128, 44100, 0.0, 2)]
        [TestCase(120, 48000, 0.25, 2)]
        public void SurDixMilleDemandesChaqueCoucheNeChangeQuAuDebutDUneMesure(double tempo, int frequence, double decalage, int canaux)
        {
            var horloge = HorlogeA(tempo, frequence, decalage);
            var jeu = new LePlanDuJeu(Plan(horloge));

            Releve releve = Jouer(jeu, canaux, 0, Demandes, AuHasard);
            var debuts = DebutsDesMesures(tempo, decalage, frequence, releve.Echantillons);

            TestContext.WriteLine($"{releve.Demandes} demandes sur {releve.Echantillons / (double)frequence:F1} s ; changements entendus : "
                + string.Join(", ", releve.Debuts.Select((d, c) => $"couche {c} : {d.Count}")));
            Assert.That(releve.Echantillons, Is.GreaterThanOrEqualTo(270L * frequence), "le relevé couvre moins de quatre minutes et demie");
            Assert.That(releve.Anomalies, Is.Empty, string.Join("\n", releve.Anomalies.Take(20)));
            var fautes = HorsDesDebutsDeMesure(releve, debuts);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
            Assert.That(releve.Debuts.Skip(1).Select(d => d.Count), Is.All.GreaterThan(20), "chaque couche qui peut se fermer change souvent");
        }

        // Ce que le fil audio a mixé à chaque tampon est ce que le plan dit à la fin : aucune demande n'a changé un
        // échantillon déjà joué, et chaque changement du plan est entendu là où il est écrit.
        [TestCase(120, 48000, 0.0)]
        [TestCase(128, 44100, 0.0)]
        public void CeQuiAEteMixeEstCeQueLePlanDitALaFin(double tempo, int frequence, double decalage)
        {
            var horloge = HorlogeA(tempo, frequence, decalage);
            var jeu = new LePlanDuJeu(Plan(horloge));
            Releve releve = Jouer(jeu, 1, 0, Demandes, AuHasard);
            var changements = jeu.Plan.Changements;
            var debuts = DebutsDesMesures(tempo, decalage, frequence, releve.Echantillons + 1_000_000);

            Assert.That(changements, Is.Not.Empty);
            int avant = 1;
            long precedent = -1;
            var attendus = Enumerable.Range(0, Couches).Select(_ => new List<long>()).ToArray();
            foreach (var changement in changements)
            {
                Assert.That(changement.Echantillon, Is.GreaterThan(precedent), "les changements vont en avançant");
                Assert.That(debuts.Contains(changement.Echantillon), $"le changement de l'échantillon {changement.Echantillon} n'est pas en début de mesure");
                Assert.That(jeu.Plan.CouchesEntendues(changement.Echantillon - 1), Is.EqualTo(avant));
                Assert.That(jeu.Plan.CouchesEntendues(changement.Echantillon), Is.EqualTo(changement.Couches));
                for (int c = 0; c < Couches; c++)
                {
                    if (avant > c != changement.Couches > c && changement.Echantillon < releve.Echantillons) attendus[c].Add(changement.Echantillon);
                }
                avant = changement.Couches;
                precedent = changement.Echantillon;
            }
            for (int c = 0; c < Couches; c++)
            {
                Assert.That(releve.Debuts[c], Is.EqualTo(attendus[c]), $"la couche {c} mixée ne suit pas le plan");
            }
        }

        [Test]
        public void AvecUneRampeChaqueChangementCommenceAuDebutDUneMesure()
        {
            var horloge = HorlogeA(128, 44100);
            Releve releve = Jouer(new LePlanDuJeu(Plan(horloge, rampe: 441)), 2, 441, Demandes, AuHasard);

            Assert.That(releve.Anomalies, Is.Empty, string.Join("\n", releve.Anomalies.Take(20)));
            var fautes = HorsDesDebutsDeMesure(releve, DebutsDesMesures(128, 0, 44100, releve.Echantillons));
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
        }

        [Test]
        public void UnPlanQuiAppliqueToutDeSuiteEstVu()
        {
            Releve releve = Jouer(new UnPlanImmediat(), 1, 0, Demandes, AuHasard);
            var fautes = HorsDesDebutsDeMesure(releve, DebutsDesMesures(120, 0, 48000, releve.Echantillons));

            TestContext.WriteLine(fautes.Count + " changements au milieu d'une mesure");
            Assert.That(fautes, Is.Not.Empty);
        }

        [Test]
        public void UnPlanQuiOublieLaMargeEstVu()
        {
            // Sans marge, une demande lue juste avant un début de mesure le programme alors que le fil audio l'a
            // peut-être déjà mixé : ce qui a été joué n'est plus ce que le plan dit.
            var horloge = HorlogeA(120, 48000);
            var jeu = new LePlanDuJeu(Plan(horloge, marge: 0));
            Releve releve = Jouer(jeu, 1, 0, Demandes, AuHasard);

            var mixes = releve.Debuts.SelectMany(d => d).Distinct().OrderBy(s => s).ToList();
            var ecrits = jeu.Plan.Changements.Select(c => c.Echantillon).Where(s => s < releve.Echantillons).ToList();
            Assert.That(mixes, Is.Not.EqualTo(ecrits), "sans marge, le plan programme des changements déjà mixés sans eux");
        }

        [Test]
        public void UnReleveSansChangementNeProuveRien()
        {
            Releve releve = Jouer(new LePlanDuJeu(Plan(HorlogeA(120, 48000))), 1, 0, 200, _ => 1);

            Assert.That(releve.Demandes, Is.EqualTo(200));
            Assert.Throws<InvalidOperationException>(() => HorsDesDebutsDeMesure(releve, DebutsDesMesures(120, 0, 48000, releve.Echantillons)));
        }
    }
}
