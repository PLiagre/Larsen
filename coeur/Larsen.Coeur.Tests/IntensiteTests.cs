using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// L'intensité du combat : chaque coup porté, bloqué, renvoyé ou reçu, chaque ennemi tombé la fait monter du
    /// gain de sa règle, sans dépasser le maximum ; après un délai sans événement, elle retombe d'un pas par temps,
    /// sans descendre sous zéro. Ses seuils ouvrent les couches du morceau dans l'ordre et les referment dans
    /// l'ordre inverse. Les temps sont des indices de la carte : elle ne lit ni les images ni l'horloge du système.
    /// </summary>
    public class IntensiteTests
    {
        private static readonly int[] Seuils = { 0, 4, 10, 18 };
        private const int Maximum = 24;
        private const int Delai = 4;
        private const int Pas = 2;

        private static ReglesDeLIntensite Regles(
            int[]? seuils = null, int maximum = Maximum,
            int cible = 1, int bloque = 1, int renvoye = 2, int tombe = 2, int recu = 1,
            int delai = Delai, int pas = Pas) =>
            new ReglesDeLIntensite(seuils ?? Seuils, maximum, cible, bloque, renvoye, tombe, recu, delai, pas);

        private const int Couches = 4;
        private const int TempsParMesure = 4;
        // Au moins le plus long tampon mixé : ce que le fil audio a peut-être déjà joué après l'échantillon lu.
        private const long MargeDuPlan = 1024;

        private static Horloge HorlogeA(double tempo, int frequence) =>
            new Horloge(CarteDesTemps.ATempoConstant(tempo, 0), frequence);

        private static CouchesDuMorceau Plan(Horloge horloge, int couchesDeDepart) =>
            new CouchesDuMorceau(horloge, TempsParMesure, Couches, couchesDeDepart, MargeDuPlan, 0);

        private static readonly EvenementDuCombat[] Evenements = (EvenementDuCombat[])Enum.GetValues(typeof(EvenementDuCombat));

        // Une intensité montée de `n` cibles touchées, toutes au temps `temps`.
        private static Intensite Montee(int n, long temps = 0)
        {
            var intensite = new Intensite(Regles());
            for (int k = 0; k < n; k++)
            {
                intensite.Noter(EvenementDuCombat.CibleTouchee, temps);
            }
            return intensite;
        }

        // ------------------------------- la montée

        [Test]
        public void LIntensitePartDeZero()
        {
            var intensite = new Intensite(Regles());

            Assert.That(intensite.Valeur, Is.EqualTo(0));
            Assert.That(intensite.CouchesOuvertes(4), Is.EqualTo(1), "le premier seuil est 0 : la première couche joue toujours");
        }

        // Des gains tous différents : un événement qui prendrait le gain d'un autre se voit.
        [Test]
        public void ChaqueEvenementMonteDuGainDeSaRegle()
        {
            var regles = Regles(cible: 1, bloque: 2, renvoye: 3, tombe: 4, recu: 5);
            var attendus = new Dictionary<EvenementDuCombat, int>
            {
                [EvenementDuCombat.CibleTouchee] = 1,
                [EvenementDuCombat.CoupBloque] = 2,
                [EvenementDuCombat.CoupRenvoye] = 3,
                [EvenementDuCombat.EnnemiTombe] = 4,
                [EvenementDuCombat.CoupRecu] = 5,
            };
            Assert.That(attendus.Keys, Is.EquivalentTo(Evenements), "un événement du combat n'a pas son cas");

            foreach (EvenementDuCombat evenement in Evenements)
            {
                Assert.That(regles.Gain(evenement), Is.EqualTo(attendus[evenement]), $"la règle de {evenement}");
                var intensite = new Intensite(regles);
                intensite.Noter(evenement, 0);
                Assert.That(intensite.Valeur, Is.EqualTo(attendus[evenement]), $"après un {evenement}");
                intensite.Noter(evenement, 1);
                Assert.That(intensite.Valeur, Is.EqualTo(2 * attendus[evenement]), $"après deux {evenement}");
            }
        }

        [Test]
        public void UnGainNulNeFaitPasMonter()
        {
            var intensite = new Intensite(Regles(recu: 0));
            intensite.Noter(EvenementDuCombat.CoupRecu, 0);

            Assert.That(intensite.Valeur, Is.EqualTo(0));
        }

        [Test]
        public void LIntensiteNeDepassePasSonMaximum()
        {
            foreach (EvenementDuCombat evenement in Evenements)
            {
                var intensite = new Intensite(Regles());
                for (int k = 0; k < 10 * Maximum; k++)
                {
                    intensite.Noter(evenement, k / 3);
                    Assert.That(intensite.Valeur, Is.LessThanOrEqualTo(Maximum), $"{evenement} numéro {k}");
                }
                Assert.That(intensite.Valeur, Is.EqualTo(Maximum), $"des {evenement} sans fin n'atteignent pas le maximum");
            }
        }

        // ------------------------------- la retombée

        [Test]
        public void LaRetombeeNePartQuApresLeDelai()
        {
            var intensite = Montee(20, temps: 10);

            for (long t = 10; t <= 10 + Delai; t++)
            {
                intensite.Avancer(t);
                Assert.That(intensite.Valeur, Is.EqualTo(20), $"au temps {t}, {t - 10} temps après le dernier événement : encore dans le délai");
            }
            intensite.Avancer(10 + Delai + 1);
            Assert.That(intensite.Valeur, Is.EqualTo(20 - Pas), "le premier temps après le délai retire un pas");
            intensite.Avancer(10 + Delai + 3);
            Assert.That(intensite.Valeur, Is.EqualTo(20 - 3 * Pas), "chaque temps de plus retire un pas");
        }

        [Test]
        public void LaRetombeeNeDescendPasSousZero()
        {
            var intensite = Montee(5);
            intensite.Avancer(10_000);
            Assert.That(intensite.Valeur, Is.EqualTo(0));
            intensite.Avancer(20_000);
            Assert.That(intensite.Valeur, Is.EqualTo(0));

            intensite.Noter(EvenementDuCombat.CibleTouchee, 20_000);
            Assert.That(intensite.Valeur, Is.EqualTo(1), "l'intensité remonte de zéro");
        }

        [Test]
        public void UneLectureRepeteeOuQuiReculeNeRetireRien()
        {
            var intensite = Montee(20, temps: 10);

            intensite.Avancer(10 + Delai + 2);
            Assert.That(intensite.Valeur, Is.EqualTo(20 - 2 * Pas));
            intensite.Avancer(10 + Delai + 2);
            Assert.That(intensite.Valeur, Is.EqualTo(20 - 2 * Pas), "le même temps lu deux fois retire deux fois");
            intensite.Avancer(12);
            Assert.That(intensite.Valeur, Is.EqualTo(20 - 2 * Pas), "un temps plus ancien retire encore");
            intensite.Avancer(10 + Delai + 3);
            Assert.That(intensite.Valeur, Is.EqualTo(20 - 3 * Pas), "le recul a fait perdre le compte des temps déjà retombés");
        }

        [Test]
        public void UnEvenementRepousseLaRetombee()
        {
            var intensite = Montee(9, temps: 8);
            intensite.Avancer(8 + Delai);
            intensite.Noter(EvenementDuCombat.CoupBloque, 8 + Delai);
            intensite.Avancer(8 + 2 * Delai);

            Assert.That(intensite.Valeur, Is.EqualTo(10), "le délai repart du dernier événement");
        }

        // Après le délai, un événement vaut ce que vaut le temps où il tombe : qu'une lecture de ce temps l'ait précédé
        // ou non, la retombée due à ce temps passe d'abord, puis le gain s'ajoute.
        [TestCase(1)]
        [TestCase(3)]
        public void UnEvenementApresLeDelaiPaieDAbordLaRetombee(int tempsRetombes)
        {
            long temps = 10 + Delai + tempsRetombes;
            var lue = Montee(20, temps: 10);
            lue.Avancer(temps);
            lue.Noter(EvenementDuCombat.CoupRenvoye, temps);

            var sansLecture = Montee(20, temps: 10);
            sansLecture.Noter(EvenementDuCombat.CoupRenvoye, temps);

            int attendue = 20 - tempsRetombes * Pas + 2;
            Assert.That(lue.Valeur, Is.EqualTo(attendue), "lu avant l'événement");
            Assert.That(sansLecture.Valeur, Is.EqualTo(attendue), "sans lecture avant l'événement");
        }

        // Un événement noté à un temps plus ancien que le dernier ne recule pas le délai : les temps se comptent
        // toujours depuis le plus récent.
        [Test]
        public void UnEvenementPlusAncienNeReculePasLeDelai()
        {
            var intensite = Montee(10, temps: 10);
            intensite.Noter(EvenementDuCombat.CibleTouchee, 8);
            Assert.That(intensite.Valeur, Is.EqualTo(11));

            intensite.Avancer(10 + Delai);
            Assert.That(intensite.Valeur, Is.EqualTo(11), "le délai part du temps 10, pas du temps 8");
            intensite.Avancer(10 + Delai + 1);
            Assert.That(intensite.Valeur, Is.EqualTo(11 - Pas));
        }

        [Test]
        public void SansEvenementRienNeRetombe()
        {
            var intensite = new Intensite(Regles());
            intensite.Avancer(1_000);
            intensite.RepartirDe(0);
            intensite.Avancer(2_000);

            Assert.That(intensite.Valeur, Is.EqualTo(0));
        }

        // Le morceau change, ses temps repartent de zéro : le délai repart entier depuis le temps donné, la valeur
        // reste, et une lecture du nouveau morceau plus petite que l'ancien dernier temps ne retire que ce que le délai
        // doit depuis lui.
        [Test]
        public void LeMorceauQuiChangeFaitRepartirLeDelai()
        {
            var intensite = Montee(10, temps: 100);
            intensite.RepartirDe(0);
            Assert.That(intensite.Valeur, Is.EqualTo(10), "la valeur ne change pas avec le morceau");

            intensite.Avancer(Delai);
            Assert.That(intensite.Valeur, Is.EqualTo(10), "le délai repart entier");
            intensite.Avancer(Delai + 1);
            Assert.That(intensite.Valeur, Is.EqualTo(10 - Pas));
        }

        // Le même combat lu à quatre cadences : à chaque temps, chaque temps trois fois (des images plus courtes qu'un
        // temps), par sauts (des images plus longues), et au hasard, avec des retours en arrière. L'intensité est la même
        // partout où les lectures se rejoignent, et c'est celle d'un modèle qui avance temps par temps.
        [Test]
        public void LaRetombeeNeDependPasDuDecoupageDesLectures()
        {
            var combat = CombatDEssai();
            const long fin = 100;
            var hasard = new Random(249);
            var auHasard = new List<long>();
            for (long t = 0; t < fin; t++)
            {
                if (combat.ContainsKey(t) || hasard.NextDouble() < 0.3)
                {
                    int repetitions = 1 + hasard.Next(3);
                    for (int r = 0; r < repetitions; r++) auHasard.Add(t);
                }
                if (t > 5 && hasard.NextDouble() < 0.1) auHasard.Add(t - 1 - hasard.Next(5));
            }
            var lectures = new List<long[]>
            {
                Temps(0, fin).ToArray(),
                Temps(0, fin).SelectMany(t => new[] { t, t, t }).ToArray(),
                Temps(0, fin).Where(t => t % 7 == 0 || combat.ContainsKey(t)).ToArray(),
                auHasard.ToArray(),
            };

            var releves = lectures.Select(lecture => Rejouer(lecture, combat)).ToList();

            Assert.That(Ecarts(Modele(combat, fin), releves[0]), Is.Empty, "à chaque temps, l'intensité n'est pas celle du modèle");
            for (int i = 1; i < releves.Count; i++)
            {
                Assert.That(Ecarts(releves[0], releves[i]), Is.Empty, $"la lecture {i} donne une autre intensité");
            }
            Assert.That(releves[0].Values.Max(), Is.EqualTo(Maximum), "le combat d'essai n'atteint pas le maximum : il ne prouve pas la borne");
            Assert.That(releves[0][fin - 1], Is.EqualTo(0), "la retombée n'a pas tout repris à la fin");
        }

        // Le contrôle des relevés ne juge rien sur un combat sans événement : il échoue, au lieu de passer sur deux
        // relevés nuls qui se ressemblent.
        [Test]
        public void UnReleveSansEvenementNeProuveRien()
        {
            var vide = new Dictionary<long, EvenementDuCombat[]>();
            var releve = Rejouer(Temps(0, 50).ToArray(), vide);

            Assert.Throws<InvalidOperationException>(() => Ecarts(Modele(vide, 50), releve));
            Assert.Throws<InvalidOperationException>(() => Ecarts(releve, releve));
        }

        // ------------------------------- la retombée de la salle nettoyée

        [Test]
        public void RetomberRameneLIntensiteAZeroEtNeLaisseQueLaPremiereCouche()
        {
            var intensite = Montee(Maximum, temps: 10);
            Assert.That(intensite.Valeur, Is.EqualTo(Maximum), "l'intensité n'était pas au maximum : le test ne prouve rien");
            Assert.That(intensite.CouchesOuvertes(4), Is.EqualTo(4), "aucune couche à refermer : le test ne prouve rien");

            intensite.Retomber();

            Assert.That(intensite.Valeur, Is.EqualTo(0));
            Assert.That(intensite.CouchesOuvertes(4), Is.EqualTo(1), "il ne reste que la première couche");
        }

        [Test]
        public void ApresRetomberLIntensiteNeDescendPasSousZeroQuelleQueSoitLaLecture()
        {
            var intensite = Montee(Maximum, temps: 10);
            intensite.Retomber();

            foreach (long t in new long[] { 10, 10 + Delai + 1, 10 + Delai + 100, 10_000, 20_000 })
            {
                Assert.That(() => intensite.Avancer(t), Throws.Nothing, $"lecture du temps {t}");
                Assert.That(intensite.Valeur, Is.EqualTo(0), $"après la lecture du temps {t}");
            }
            intensite.Avancer(5);
            Assert.That(intensite.Valeur, Is.EqualTo(0), "une lecture qui recule ne change rien");
        }

        [Test]
        public void ApresRetomberUnEvenementRemonteDeSonGainEtLeDelaiRepartDeSonTemps()
        {
            const int gain = 5;
            var regles = Regles(cible: gain);
            var intensite = new Intensite(regles);
            for (int k = 0; k < 4; k++) intensite.Noter(EvenementDuCombat.CibleTouchee, 10);
            Assert.That(intensite.Valeur, Is.EqualTo(4 * gain), "l'intensité n'est pas montée : le test ne prouve rien");
            intensite.Retomber();

            intensite.Noter(EvenementDuCombat.CibleTouchee, 50);
            Assert.That(intensite.Valeur, Is.EqualTo(regles.Gain(EvenementDuCombat.CibleTouchee)), "remonte exactement du gain de la règle");
            intensite.Noter(EvenementDuCombat.CibleTouchee, 50);
            Assert.That(intensite.Valeur, Is.EqualTo(2 * gain));

            intensite.Avancer(50 + Delai);
            Assert.That(intensite.Valeur, Is.EqualTo(2 * gain), "le délai repart du temps de l'événement : rien n'est retiré");
            intensite.Avancer(50 + Delai + 1);
            Assert.That(intensite.Valeur, Is.EqualTo(2 * gain - Pas), "un pas est retiré le temps suivant");
            intensite.Avancer(50 + Delai + 100);
            Assert.That(intensite.Valeur, Is.EqualTo(0), "sans descendre sous zéro");
        }

        // Le plan des couches reçoit le nombre de couches ouvertes : la demande de la salle nettoyée n'est entendue qu'au
        // premier échantillon de la mesure suivante, qui est le premier échantillon d'un temps de la carte. Le cas à 128
        // temps par minute donne des mesures qui ne tombent pas sur un échantillon entier.
        [TestCase(120, 48000, false)]
        [TestCase(128, 44100, false)]
        [TestCase(128, 44100, true)]
        public void LIntensiteQuiRetombeFaitRetomberLaMusiqueAuDebutDeLaMesureSuivante(double tempo, int frequence, bool justeAvantLaMarge)
        {
            var horloge = HorlogeA(tempo, frequence);
            var plan = Plan(horloge, couchesDeDepart: Couches);
            long troisieme = plan.PremierEchantillonDeLaMesure(3);
            // Au milieu de la mesure 2, ou à l'échantillon d'où la marge atteint tout juste le début de la mesure 3.
            long lu = justeAvantLaMarge ? troisieme - plan.Marge : plan.PremierEchantillonDeLaMesure(2) + (troisieme - plan.PremierEchantillonDeLaMesure(2)) / 2;
            var intensite = Montee(Maximum);
            Assert.That(intensite.CouchesOuvertes(plan.NombreDeCouches), Is.EqualTo(Couches), "le plan n'a pas toutes ses couches : le test ne prouve rien");
            Assert.That(plan.CouchesEntendues(lu), Is.EqualTo(Couches));
            Assert.That(plan.Marge, Is.GreaterThan(0), "sans marge, le cas limite ne prouve rien");

            intensite.Retomber();
            long e = plan.Vouloir(intensite.CouchesOuvertes(plan.NombreDeCouches), lu);

            long m = 0;
            while (plan.PremierEchantillonDeLaMesure(m) <= lu + plan.Marge) m++;
            Assert.That(e, Is.EqualTo(plan.PremierEchantillonDeLaMesure(m)), "la mesure suivante, marge comprise");
            Assert.That(m, Is.EqualTo(justeAvantLaMarge ? 4 : 3), "la mesure attendue n'est pas celle du cas d'essai");
            Assert.That(plan.CouchesEntendues(e - 1), Is.EqualTo(Couches), "pas avant le début de la mesure");
            Assert.That(plan.CouchesEntendues(e), Is.EqualTo(1), "bien à son premier échantillon");
            Assert.That(horloge.TempsEnCours(e), Is.EqualTo(m * TempsParMesure), "le premier échantillon du temps de la mesure");
            Assert.That(horloge.TempsEnCours(e - 1), Is.EqualTo(m * TempsParMesure - 1), "l'échantillon d'avant est encore dans le temps précédent");
        }

        // Un `lu` d'où `lu + Marge` n'atteint pas encore le début de la mesure 3 s'y rend ; d'un échantillon de plus, il
        // est renvoyé à la mesure d'après : le contrôle de la marge sait échouer.
        [Test]
        public void AvecLIntensiteQuiRetombeUnLuJusteAvantLaMargeRenvoieALaMesureDApres()
        {
            var plan = Plan(HorlogeA(120, 48000), couchesDeDepart: Couches);
            long debut = plan.PremierEchantillonDeLaMesure(3);

            Assert.That(plan.Vouloir(1, debut - plan.Marge - 1), Is.EqualTo(debut), "la marge n'atteint pas encore la mesure 3");
            var autre = Plan(HorlogeA(120, 48000), couchesDeDepart: Couches);
            Assert.That(autre.Vouloir(1, debut - plan.Marge), Is.EqualTo(plan.PremierEchantillonDeLaMesure(4)), "la marge atteint la mesure 3 : elle est peut-être déjà mixée");
        }

        // ------------------------------- les couches

        // L'intensité monte d'un par événement jusqu'au maximum, puis retombe : les couches s'ouvrent une à une, à leur
        // seuil, et se referment une à une, dans l'ordre inverse.
        [Test]
        public void LesCouchesSOuvrentDansLOrdreDesSeuilsEtSeRefermentALEnvers()
        {
            var intensite = new Intensite(Regles());
            var montee = new List<(int Valeur, int Couches)>();
            long t = 0;
            for (; intensite.Valeur < Maximum && t < 10 * Maximum; t++)
            {
                intensite.Noter(EvenementDuCombat.CibleTouchee, t);
                montee.Add((intensite.Valeur, intensite.CouchesOuvertes(4)));
            }
            long dernier = t - 1;
            var descente = new List<(int Valeur, int Couches)>();
            for (; intensite.Valeur > 0; t++)
            {
                intensite.Avancer(t);
                descente.Add((intensite.Valeur, intensite.CouchesOuvertes(4)));
            }

            foreach (var (valeur, couches) in montee.Concat(descente))
            {
                Assert.That(couches, Is.EqualTo(Seuils.Count(s => s <= valeur)), $"à l'intensité {valeur}");
            }
            Assert.That(Changements(montee), Is.EqualTo(new[] { 2, 3, 4 }), "les couches ne s'ouvrent pas une à une, dans l'ordre");
            Assert.That(Changements(descente), Is.EqualTo(new[] { 3, 2, 1 }), "les couches ne se referment pas une à une, dans l'ordre inverse");
        }

        // Depuis le maximum, sans rien de plus, il ne reste que la première couche après le délai, plus les temps
        // qu'il faut pour passer sous le deuxième seuil : 15 temps avec ces règles.
        [Test]
        public void DepuisLeMaximumLaPremiereCoucheRevientAuTempsQueLesReglesDisent()
        {
            var intensite = Montee(Maximum, temps: 0);
            long attendu = Delai + (Maximum - Seuils[1] + 1 + Pas - 1) / Pas;
            Assert.That(attendu, Is.EqualTo(15));

            long premier = -1;
            for (long t = 0; t <= 100 && premier < 0; t++)
            {
                intensite.Avancer(t);
                if (intensite.CouchesOuvertes(4) == 1) premier = t;
            }
            Assert.That(premier, Is.EqualTo(attendu));
        }

        [Test]
        public void LesCouchesSontBorneesAuxCouchesDuMorceau()
        {
            var intensite = Montee(Maximum);

            Assert.That(intensite.CouchesOuvertes(4), Is.EqualTo(4));
            Assert.That(intensite.CouchesOuvertes(6), Is.EqualTo(4), "les seuils ne donnent que quatre couches");
            Assert.That(intensite.CouchesOuvertes(2), Is.EqualTo(2));
            Assert.That(intensite.CouchesOuvertes(1), Is.EqualTo(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => intensite.CouchesOuvertes(0));
        }

        // ------------------------------- les règles refusées

        private static IEnumerable<TestCaseData> ReglesRefusees()
        {
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(seuils: new int[0]))).SetName("des seuils vides");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(seuils: new[] { 1, 4, 10, 18 }))).SetName("un premier seuil qui ne vaut pas 0");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(seuils: new[] { 0, 4, 4, 18 }))).SetName("deux seuils égaux");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(seuils: new[] { 0, 10, 4, 18 }))).SetName("des seuils qui redescendent");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(maximum: 17))).SetName("un maximum sous le dernier seuil");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(cible: -1))).SetName("un gain négatif sur une cible touchée");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(bloque: -1))).SetName("un gain négatif sur un coup bloqué");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(renvoye: -1))).SetName("un gain négatif sur un coup renvoyé");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(tombe: -1))).SetName("un gain négatif sur un ennemi tombé");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(recu: -1))).SetName("un gain négatif sur un coup reçu");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(delai: 0))).SetName("un délai sous 1");
            yield return new TestCaseData((Func<ReglesDeLIntensite>)(() => Regles(pas: 0))).SetName("une retombée sous 1");
        }

        [TestCaseSource(nameof(ReglesRefusees))]
        public void DesReglesHorsDeLeurDomaineSontRefusees(Func<ReglesDeLIntensite> construire)
        {
            Assert.Throws(Is.InstanceOf<ArgumentException>(), () => construire());
        }

        [Test]
        public void DesSeuilsAbsentsSontRefuses()
        {
            Assert.Throws<ArgumentNullException>(() => new ReglesDeLIntensite(null!, Maximum, 1, 1, 2, 2, 1, Delai, Pas));
        }

        [Test]
        public void LesReglesGardentLeursChiffres()
        {
            var regles = Regles();

            Assert.That(regles.Seuils, Is.EqualTo(Seuils));
            Assert.That(regles.Maximum, Is.EqualTo(Maximum));
            Assert.That(regles.TempsAvantLaRetombee, Is.EqualTo(Delai));
            Assert.That(regles.RetombeeParTemps, Is.EqualTo(Pas));
        }

        // ------------------------------- les outils du relevé

        private static IEnumerable<long> Temps(long debut, long fin)
        {
            for (long t = debut; t < fin; t++) yield return t;
        }

        // Un combat d'essai : une montée par tous les événements, un calme, une montée au maximum, une reprise en pleine
        // retombée, puis le calme jusqu'à zéro.
        private static Dictionary<long, EvenementDuCombat[]> CombatDEssai()
        {
            var combat = new Dictionary<long, EvenementDuCombat[]>();
            for (long t = 0; t < 10; t++) combat[t] = new[] { EvenementDuCombat.CibleTouchee };
            combat[3] = new[] { EvenementDuCombat.CibleTouchee, EvenementDuCombat.CoupBloque };
            combat[5] = new[] { EvenementDuCombat.CoupRenvoye };
            combat[7] = new[] { EvenementDuCombat.CibleTouchee, EvenementDuCombat.EnnemiTombe };
            combat[8] = new[] { EvenementDuCombat.CoupRecu };
            for (long t = 20; t < 30; t++) combat[t] = new[] { EvenementDuCombat.CibleTouchee, EvenementDuCombat.CibleTouchee, EvenementDuCombat.CibleTouchee };
            combat[40] = new[] { EvenementDuCombat.EnnemiTombe };
            return combat;
        }

        // Rejoue `combat` en lisant les temps de `lectures` dans leur ordre : à chaque lecture, l'intensité avance, puis,
        // la première fois qu'un temps est lu, ses événements se notent. Le relevé garde la valeur de chaque temps à sa
        // lecture la plus avancée : un retour en arrière lit, mais ne réécrit pas le relevé.
        private static Dictionary<long, int> Rejouer(IEnumerable<long> lectures, IReadOnlyDictionary<long, EvenementDuCombat[]> combat)
        {
            var intensite = new Intensite(Regles());
            var releve = new Dictionary<long, int>();
            var notes = new HashSet<long>();
            long plusLoin = -1;
            foreach (long t in lectures)
            {
                intensite.Avancer(t);
                if (combat.TryGetValue(t, out EvenementDuCombat[]? evenements) && notes.Add(t))
                {
                    foreach (EvenementDuCombat evenement in evenements) intensite.Noter(evenement, t);
                }
                if (t >= plusLoin)
                {
                    plusLoin = t;
                    releve[t] = intensite.Valeur;
                }
            }
            return releve;
        }

        // Le modèle : l'intensité avancée temps par temps, d'un pas à chaque temps qui passe au-delà du délai depuis le
        // dernier événement, puis les événements du temps, chacun de son gain, sous le maximum.
        private static Dictionary<long, int> Modele(IReadOnlyDictionary<long, EvenementDuCombat[]> combat, long fin)
        {
            var regles = Regles();
            var modele = new Dictionary<long, int>();
            int valeur = 0;
            long dernier = -1;
            for (long t = 0; t < fin; t++)
            {
                if (dernier >= 0 && t - dernier > Delai) valeur = Math.Max(0, valeur - Pas);
                if (combat.TryGetValue(t, out EvenementDuCombat[]? evenements))
                {
                    foreach (EvenementDuCombat evenement in evenements) valeur = Math.Min(Maximum, valeur + regles.Gain(evenement));
                    dernier = t;
                }
                modele[t] = valeur;
            }
            return modele;
        }

        // Les temps où `autre` ne dit pas ce que dit `reference`, sur les temps que `autre` a lus. Une référence où
        // l'intensité ne monte jamais ne prouve rien : le contrôle lève.
        private static List<string> Ecarts(IReadOnlyDictionary<long, int> reference, IReadOnlyDictionary<long, int> autre)
        {
            if (reference.Count == 0 || reference.Values.Max() == 0)
            {
                throw new InvalidOperationException("le relevé de référence ne porte aucun événement : il ne prouve rien");
            }
            var ecarts = new List<string>();
            foreach (var (t, valeur) in autre.OrderBy(p => p.Key))
            {
                if (!reference.TryGetValue(t, out int attendue))
                {
                    ecarts.Add($"temps {t} : absent de la référence");
                }
                else if (valeur != attendue)
                {
                    ecarts.Add($"temps {t} : {valeur} au lieu de {attendue}");
                }
            }
            return ecarts;
        }

        // Les couches atteintes à chaque changement, dans l'ordre.
        private static List<int> Changements(List<(int Valeur, int Couches)> releve)
        {
            var changements = new List<int>();
            int avant = releve.Count > 0 ? releve[0].Couches : 0;
            foreach (var (_, couches) in releve.Skip(1))
            {
                if (couches != avant) changements.Add(couches);
                avant = couches;
            }
            return changements;
        }
    }
}
