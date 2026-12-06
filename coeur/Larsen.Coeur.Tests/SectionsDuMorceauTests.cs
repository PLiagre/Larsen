using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le plan des sections : une section demandée en lisant l'échantillon s s'entend au premier début de mesure
    /// strictement après s plus la marge, une demande plus récente remplace celle qui n'a pas encore pu être mixée, ce
    /// qui a pu être mixé n'est jamais réécrit, et une seule section s'entend à la fois. La preuve joue le fil audio par
    /// tampons de 128 à 1 024 échantillons et le fil du jeu qui demande au hasard, à 150 battements par minute ; les
    /// débuts de mesure s'y calculent en décimal depuis le tempo, sans passer par le plan.
    /// </summary>
    public class SectionsDuMorceauTests
    {
        private const int Sections = 4;
        private const int TempsParMesure = 4;
        private const double Tempo = 150;
        // Au moins le plus long tampon mixé : ce que le fil audio a peut-être déjà joué après l'échantillon lu.
        private const long Marge = 1024;
        private const int Demandes = 5_000;
        private const double ChanceDUneDemande = 0.3;

        private static Horloge HorlogeA(int frequence, double tempo = Tempo) => new Horloge(CarteDesTemps.ATempoConstant(tempo, 0), frequence);

        private static SectionsDuMorceau Plan(Horloge horloge, long rampe = 0, long marge = Marge, int depart = 0) =>
            new SectionsDuMorceau(horloge, TempsParMesure, Sections, depart, marge, rampe);

        // Une mesure en échantillons, en décimal depuis le tempo : 76 800 à 48 000 par seconde, 70 560 à 44 100.
        private static decimal ParMesure(int frequence) => TempsParMesure * 60m * frequence / (decimal)Tempo;

        // Le premier début de mesure strictement après l'échantillon `x`, calculé en décimal : le premier échantillon dont
        // l'instant atteint le premier temps de la mesure suivante.
        private static long PremierDebutApres(long x, int frequence)
        {
            decimal parMesure = ParMesure(frequence);
            decimal mesure = decimal.Floor(x / parMesure) + 1;
            long debut = (long)decimal.Ceiling(mesure * parMesure);
            while (debut <= x)
            {
                mesure++;
                debut = (long)decimal.Ceiling(mesure * parMesure);
            }
            return debut;
        }

        private static bool EstUnDebutDeMesure(long s, int frequence)
        {
            decimal parMesure = ParMesure(frequence);
            decimal mesure = decimal.Ceiling(s / parMesure);
            return (long)decimal.Ceiling(mesure * parMesure) == s || (mesure > 0 && (long)decimal.Ceiling((mesure - 1) * parMesure) == s);
        }

        // ------------------------------- les mesures

        [TestCase(48000, 76800)]
        [TestCase(44100, 70560)]
        public void UneMesureDeQuatreTempsDureUneSecondeEtSixDixiemes(int frequence, long parMesure)
        {
            var plan = Plan(HorlogeA(frequence));
            Assert.That(ParMesure(frequence), Is.EqualTo((decimal)parMesure), "1,6 s par mesure");
            for (long m = 0; m < 300; m++)
            {
                Assert.That(plan.PremierEchantillonDeLaMesure(m), Is.EqualTo(m * parMesure), $"la mesure {m}");
            }
        }

        // ------------------------------- une demande

        [Test]
        public void UneSectionDemandeeSEntendAuDebutDeLaMesureSuivante()
        {
            var plan = Plan(HorlogeA(48000));

            Assert.That(plan.SectionEntendue(0), Is.EqualTo(0), "la section de départ");
            Assert.That(plan.Vouloir(2, 1000), Is.EqualTo(76800));
            Assert.That(plan.SectionVoulue, Is.EqualTo(2));
            Assert.That(plan.SectionEntendue(76799), Is.EqualTo(0), "le dernier échantillon de la mesure en cours");
            Assert.That(plan.SectionEntendue(76800), Is.EqualTo(2), "le premier échantillon de la mesure suivante");
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeSection(76800, 2) }));
        }

        [Test]
        public void LaMargeRepousseALaMesureDApres()
        {
            Assert.That(Plan(HorlogeA(48000)).Vouloir(1, 76800 - Marge - 1), Is.EqualTo(76800));
            Assert.That(Plan(HorlogeA(48000)).Vouloir(1, 76800 - Marge), Is.EqualTo(2 * 76800),
                "la mesure tombe dans ce que le fil audio a peut-être déjà mixé : la section attend la suivante");
        }

        [Test]
        public void LAttenteNeDepasseJamaisUneMesurePlusLaMarge()
        {
            // Le pire cas : la lecture plus la marge tombe pile sur un début de mesure, qui ne compte pas.
            var plan = Plan(HorlogeA(48000));
            long lu = 76800 - Marge;
            long rendu = plan.Vouloir(3, lu);

            Assert.That(rendu - lu, Is.EqualTo(76800 + Marge), "1,6 s plus la marge");
        }

        [Test]
        public void UneDemandePlusRecenteRemplaceCelleQuiNEstPasEncoreMixee()
        {
            var plan = Plan(HorlogeA(48000));
            plan.Vouloir(3, 1000);
            plan.Vouloir(1, 50000);

            Assert.That(plan.SectionEntendue(76800), Is.EqualTo(1));
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeSection(76800, 1) }));
        }

        [Test]
        public void UneDemandeQuiRevientALaSectionEntendueAnnuleLeChangement()
        {
            var plan = Plan(HorlogeA(48000));
            plan.Vouloir(3, 1000);

            Assert.That(plan.Vouloir(0, 2000), Is.EqualTo(-1), "rien ne change : rien ne se programme");
            Assert.That(plan.SectionEntendue(76800), Is.EqualTo(0));
            Assert.That(plan.SectionVoulue, Is.EqualTo(0));
            Assert.That(plan.Changements, Is.Empty);
        }

        [Test]
        public void UnChangementPeutEtreDejaMixeNeSeRemplacePlus()
        {
            var plan = Plan(HorlogeA(48000));
            plan.Vouloir(3, 1000);

            // À 76 000, le fil audio a peut-être déjà mixé 76 800 : le changement est acquis.
            Assert.That(plan.Vouloir(2, 76000), Is.EqualTo(2 * 76800));
            Assert.That(plan.SectionEntendue(76800), Is.EqualTo(3));
            Assert.That(plan.SectionEntendue(2 * 76800), Is.EqualTo(2));
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeSection(76800, 3), new ChangementDeSection(2 * 76800, 2) }));
        }

        [Test]
        public void UneLectureQuiReculeNeDefaitPasCeQuiAEteMixe()
        {
            var plan = Plan(HorlogeA(48000));
            plan.Vouloir(3, 1000);
            plan.Vouloir(1, 80000);

            // L'horloge se recale en arrière : le changement de 76 800 est acquis, celui de 153 600 pas encore.
            Assert.That(plan.Vouloir(2, 20000), Is.EqualTo(2 * 76800));
            Assert.That(plan.Changements, Is.EqualTo(new[] { new ChangementDeSection(76800, 3), new ChangementDeSection(2 * 76800, 2) }));
        }

        // ------------------------------- le gain d'une section

        [Test]
        public void SeuleLaSectionEntendueAUnGainDeUn()
        {
            var plan = Plan(HorlogeA(48000), depart: 1);
            plan.Vouloir(3, 0);

            for (int s = 0; s < Sections; s++)
            {
                Assert.That(plan.Gain(s, 76799), Is.EqualTo(s == 1 ? 1f : 0f), $"la section {s} avant le changement");
                Assert.That(plan.Gain(s, 76800), Is.EqualTo(s == 3 ? 1f : 0f), $"la section {s} après le changement");
            }
        }

        [Test]
        public void AppliquerMultiplieChaqueCanalParLeGainDeLaSection()
        {
            var plan = Plan(HorlogeA(48000), depart: 1);
            plan.Vouloir(2, 0);

            var quittee = Enumerable.Repeat(0.5f, 2 * 8).ToArray();
            plan.Appliquer(quittee, 2, 76800 - 4, 1);
            Assert.That(quittee, Is.EqualTo(new[] { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f }),
                "la section quittée se tait au premier échantillon de la mesure, sur ses deux canaux");
            var entree = Enumerable.Repeat(0.5f, 2 * 8).ToArray();
            plan.Appliquer(entree, 2, 76800 - 4, 2);
            Assert.That(entree, Is.EqualTo(new[] { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f }),
                "la section demandée s'entend au même échantillon");
            var autre = Enumerable.Repeat(0.5f, 2 * 8).ToArray();
            plan.Appliquer(autre, 2, 76800 - 4, 0);
            Assert.That(autre, Is.All.EqualTo(0f), "une autre section reste muette");
        }

        [Test]
        public void LaRampePartDuPremierEchantillonDeLaMesure()
        {
            var plan = Plan(HorlogeA(48000), rampe: 4);
            plan.Vouloir(2, 0);

            var entree = Enumerable.Repeat(1f, 7).ToArray();
            plan.Appliquer(entree, 1, 76800 - 1, 2);
            Assert.That(entree, Is.EqualTo(new[] { 0f, 0.25f, 0.5f, 0.75f, 1f, 1f, 1f }));
            var quittee = Enumerable.Repeat(1f, 7).ToArray();
            plan.Appliquer(quittee, 1, 76800 - 1, 0);
            Assert.That(quittee, Is.EqualTo(new[] { 1f, 0.75f, 0.5f, 0.25f, 0f, 0f, 0f }));
            Assert.That(plan.Gain(0, 76800 - 1) + plan.Gain(2, 76800 - 1), Is.EqualTo(1f));
            Assert.That(plan.Gain(0, 76801) + plan.Gain(2, 76801), Is.EqualTo(1f), "pendant la rampe, les deux gains font 1 ensemble");
        }

        [Test]
        public void AvantLePremierEchantillonLaSectionEstCelleDuDepart()
        {
            var plan = Plan(HorlogeA(48000), depart: 2);
            var donnees = Enumerable.Repeat(1f, 4).ToArray();
            plan.Appliquer(donnees, 1, -2, 2);

            Assert.That(donnees, Is.All.EqualTo(1f));
        }

        // ------------------------------- les refus

        [Test]
        public void DesArgumentsHorsDeLeurDomaineSontRefuses()
        {
            var horloge = HorlogeA(48000);
            Assert.Throws<ArgumentNullException>(() => new SectionsDuMorceau(null!, TempsParMesure, Sections, 0, Marge, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SectionsDuMorceau(horloge, 0, Sections, 0, Marge, 0), "une mesure sans temps");
            Assert.Throws<ArgumentOutOfRangeException>(() => new SectionsDuMorceau(horloge, TempsParMesure, 0, 0, Marge, 0), "aucune section");
            Assert.Throws<ArgumentOutOfRangeException>(() => new SectionsDuMorceau(horloge, TempsParMesure, Sections, Sections, Marge, 0), "une section de départ qui n'existe pas");
            Assert.Throws<ArgumentOutOfRangeException>(() => new SectionsDuMorceau(horloge, TempsParMesure, Sections, -1, Marge, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => new SectionsDuMorceau(horloge, TempsParMesure, Sections, 0, -1, 0), "une marge négative");
            Assert.Throws<ArgumentOutOfRangeException>(() => new SectionsDuMorceau(horloge, TempsParMesure, Sections, 0, Marge, -1), "une rampe négative");

            var plan = Plan(horloge);
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Vouloir(Sections, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Vouloir(-1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Vouloir(1, -1), "un échantillon lu est positif ou nul");
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Gain(Sections, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Appliquer(new float[4], 1, 0, Sections), "la section 4 n'existe pas");
            Assert.Throws<ArgumentOutOfRangeException>(() => plan.Appliquer(new float[4], 0, 0, 0), "zéro canal");
            Assert.Throws<ArgumentException>(() => plan.Appliquer(new float[5], 2, 0, 0), "un tampon qui n'est pas fait de trames entières");
            Assert.Throws<ArgumentNullException>(() => plan.Appliquer(null!, 1, 0, 0));
        }

        // ------------------------------- la preuve : le fil audio et le fil du jeu

        // Ce que le fil du jeu et le fil audio font au plan.
        private interface IPlanDesSections
        {
            long Vouloir(int section, long lu);

            int Entendue(long echantillon);

            IReadOnlyList<ChangementDeSection> Changements { get; }

            void Appliquer(float[] donnees, int canaux, long premier, int section);
        }

        private sealed class LePlanDuJeu : IPlanDesSections
        {
            private readonly SectionsDuMorceau _plan;

            public LePlanDuJeu(SectionsDuMorceau plan)
            {
                _plan = plan;
            }

            public long Vouloir(int section, long lu) => _plan.Vouloir(section, lu);

            public int Entendue(long echantillon) => _plan.SectionEntendue(echantillon);

            public IReadOnlyList<ChangementDeSection> Changements => _plan.Changements;

            public void Appliquer(float[] donnees, int canaux, long premier, int section) => _plan.Appliquer(donnees, canaux, premier, section);
        }

        // Un plan fautif : il fait entendre la section demandée tout de suite, au milieu de la mesure.
        private sealed class UnPlanImmediat : IPlanDesSections
        {
            private readonly List<ChangementDeSection> _changements = new List<ChangementDeSection>();
            private int _section;

            public long Vouloir(int section, long lu)
            {
                if (section == _section) return -1;
                _section = section;
                _changements.Add(new ChangementDeSection(lu, section));
                return lu;
            }

            public int Entendue(long echantillon)
            {
                int section = 0;
                foreach (var c in _changements)
                {
                    if (c.Echantillon <= echantillon) section = c.Section;
                }
                return section;
            }

            public IReadOnlyList<ChangementDeSection> Changements => _changements;

            public void Appliquer(float[] donnees, int canaux, long premier, int section)
            {
                float gain = _section == section ? 1f : 0f;
                for (int i = 0; i < donnees.Length; i++)
                {
                    donnees[i] *= gain;
                }
            }
        }

        // Une demande du jeu : l'échantillon lu, la section demandée, l'échantillon que le plan a rendu, et la section
        // qu'il fait entendre, juste après la demande, au premier début de mesure strictement après la lecture plus la
        // marge, calculé en décimal.
        private readonly struct Demande
        {
            public readonly long Lu;
            public readonly int Section;
            public readonly long Rendu;
            public readonly long Attendu;
            public readonly int EntendueALAttendu;

            public Demande(long lu, int section, long rendu, long attendu, int entendue)
            {
                Lu = lu;
                Section = section;
                Rendu = rendu;
                Attendu = attendu;
                EntendueALAttendu = entendue;
            }
        }

        // Ce que le fil audio a entendu : pour chaque section, l'échantillon où chaque changement de son gain commence ;
        // les échantillons où les gains ne font pas exactement 1 ensemble, et les canaux d'une trame qui diffèrent.
        private sealed class Releve
        {
            public readonly List<long>[] Debuts = Enumerable.Range(0, Sections).Select(_ => new List<long>()).ToArray();
            public readonly List<string> Anomalies = new List<string>();
            public readonly List<Demande> Demandes = new List<Demande>();
            public long Echantillons;
        }

        // Joue le morceau tampon après tampon, chaque tampon de 128 à 1 024 échantillons : le fil audio applique le plan
        // à un tampon plein de chaque section ; puis le jeu lit l'horloge audio, qui annonce le début de ce tampon alors
        // qu'il est déjà mixé, et, de temps en temps, demande une section que `tirer` donne. Rampe nulle : à chaque
        // échantillon, une seule section a un gain de 1.
        private static Releve Jouer(IPlanDesSections plan, int frequence, int canaux, int demandes, Func<Random, int> tirer, int graine = 20261202)
        {
            var aleatoire = new Random(graine);
            var releve = new Releve();
            var precedent = new float[Sections];
            precedent[0] = 1f;
            long position = 0;
            while (releve.Demandes.Count < demandes)
            {
                int taille = aleatoire.Next(128, 1025);
                var gains = new float[Sections][];
                for (int s = 0; s < Sections; s++)
                {
                    var donnees = Enumerable.Repeat(1f, taille * canaux).ToArray();
                    plan.Appliquer(donnees, canaux, position, s);
                    gains[s] = donnees;
                }
                for (int j = 0; j < taille; j++)
                {
                    long e = position + j;
                    float somme = 0;
                    for (int s = 0; s < Sections; s++)
                    {
                        float gain = gains[s][j * canaux];
                        for (int k = 1; k < canaux; k++)
                        {
                            if (gains[s][j * canaux + k] != gain) releve.Anomalies.Add($"section {s}, échantillon {e} : les canaux diffèrent");
                        }
                        if (gain != 0f && gain != 1f) releve.Anomalies.Add($"section {s}, échantillon {e} : un gain de {gain}");
                        if (gain != precedent[s]) releve.Debuts[s].Add(e);
                        precedent[s] = gain;
                        somme += gain;
                    }
                    if (somme != 1f) releve.Anomalies.Add($"échantillon {e} : les gains des sections font {somme}, pas 1");
                }
                if (aleatoire.NextDouble() < ChanceDUneDemande)
                {
                    int section = tirer(aleatoire);
                    long rendu = plan.Vouloir(section, position);
                    long attendu = PremierDebutApres(position + Marge, frequence);
                    releve.Demandes.Add(new Demande(position, section, rendu, attendu, plan.Entendue(attendu)));
                }
                position += taille;
            }
            releve.Echantillons = position;
            return releve;
        }

        // Tout ce qui contredit la règle dans le relevé. Un relevé sans aucun changement entendu ne prouve rien : il lève.
        private static List<string> Fautes(Releve releve, IPlanDesSections plan, int frequence)
        {
            if (releve.Debuts.Sum(d => d.Count) == 0)
            {
                throw new InvalidOperationException("le relevé ne porte aucun changement de section : il ne prouve rien");
            }
            var fautes = new List<string>(releve.Anomalies);
            long uneMesure = (long)decimal.Ceiling(ParMesure(frequence));
            foreach (Demande d in releve.Demandes)
            {
                if (d.Rendu >= 0 && d.Rendu != d.Attendu)
                {
                    fautes.Add($"la section {d.Section} demandée à l'échantillon {d.Lu} est programmée à {d.Rendu}, pas à {d.Attendu} ({d.Rendu - d.Attendu} d'écart)");
                }
                if (d.EntendueALAttendu != d.Section)
                {
                    fautes.Add($"la section {d.Section} demandée à l'échantillon {d.Lu} ne s'entend pas à {d.Attendu}");
                }
                if (d.Attendu - d.Lu > uneMesure + Marge)
                {
                    fautes.Add($"la section {d.Section} demandée à l'échantillon {d.Lu} attend plus d'une mesure plus la marge");
                }
            }
            for (int s = 0; s < Sections; s++)
            {
                foreach (long e in releve.Debuts[s])
                {
                    if (!EstUnDebutDeMesure(e, frequence)) fautes.Add($"la section {s} change à l'échantillon {e}, au milieu d'une mesure");
                }
            }
            // Ce qui a été mixé est ce que le plan dit à la fin : aucune demande n'a changé un échantillon déjà joué.
            var mixes = releve.Debuts.SelectMany(d => d).Distinct().OrderBy(e => e).ToList();
            var ecrits = plan.Changements.Select(c => c.Echantillon).Where(e => e < releve.Echantillons).ToList();
            if (!mixes.SequenceEqual(ecrits))
            {
                int premier = Enumerable.Range(0, Math.Min(mixes.Count, ecrits.Count)).FirstOrDefault(i => mixes[i] != ecrits[i]);
                fautes.Add($"ce qui a été mixé n'est pas ce que le plan dit à la fin : {mixes.Count} changements entendus, {ecrits.Count} écrits ; " +
                    $"premier écart au rang {premier}");
            }
            return fautes;
        }

        private static int AuHasard(Random aleatoire) => aleatoire.Next(0, Sections);

        [TestCase(48000, 1)]
        [TestCase(44100, 2)]
        public void SurDesMilliersDeDemandesChaqueSectionSEntendAuPremierDebutDeMesureApresLaLecturePlusLaMarge(int frequence, int canaux)
        {
            var jeu = new LePlanDuJeu(Plan(HorlogeA(frequence)));
            Releve releve = Jouer(jeu, frequence, canaux, Demandes, AuHasard);

            int programmees = releve.Demandes.Count(d => d.Rendu >= 0);
            TestContext.WriteLine($"{releve.Demandes.Count} demandes sur {releve.Echantillons / (double)frequence:F1} s ; {programmees} programmées ; "
                + "changements entendus : " + string.Join(", ", releve.Debuts.Select((d, s) => $"section {s} : {d.Count}")));
            var fautes = Fautes(releve, jeu, frequence);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
            Assert.That(programmees, Is.GreaterThan(1000), "assez de demandes programmées pour juger l'écart");
            Assert.That(releve.Debuts.Select(d => d.Count), Is.All.GreaterThan(20), "chaque section entre et sort souvent");
            Assert.That(releve.Demandes.Count(d => d.Rendu >= 0 && d.Attendu - d.Lu > ParMesure(frequence)), Is.GreaterThan(0),
                "des lectures dont la marge passe un début de mesure : le cas qui attend la mesure d'après est joué");
        }

        [Test]
        public void UnPlanQuiAppliqueToutDeSuiteEstVu()
        {
            var plan = new UnPlanImmediat();
            Releve releve = Jouer(plan, 48000, 1, Demandes, AuHasard);
            var fautes = Fautes(releve, plan, 48000);

            TestContext.WriteLine(fautes.Count + " fautes");
            Assert.That(fautes, Is.Not.Empty);
            Assert.That(fautes.Any(f => f.Contains("au milieu d'une mesure")), "le changement au milieu d'une mesure est vu");
        }

        [Test]
        public void UnPlanQuiOublieLaMargeEstVu()
        {
            var jeu = new LePlanDuJeu(Plan(HorlogeA(48000), marge: 0));
            Releve releve = Jouer(jeu, 48000, 1, Demandes, AuHasard);
            var fautes = Fautes(releve, jeu, 48000);

            TestContext.WriteLine(fautes.Count + " fautes");
            Assert.That(fautes.Any(f => f.Contains("programmée à")), "une section programmée dans ce que le fil audio a peut-être déjà mixé est vue");
            Assert.That(fautes.Any(f => f.Contains("ce qui a été mixé")), "sans marge, le plan écrit des changements que le fil audio a déjà mixés sans eux");
        }

        [Test]
        public void UnReleveSansChangementNeProuveRien()
        {
            var jeu = new LePlanDuJeu(Plan(HorlogeA(48000)));
            Releve releve = Jouer(jeu, 48000, 1, 200, _ => 0);

            Assert.That(releve.Demandes, Has.Count.EqualTo(200));
            Assert.Throws<InvalidOperationException>(() => Fautes(releve, jeu, 48000));
        }
    }
}
