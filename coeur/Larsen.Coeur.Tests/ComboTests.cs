using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le combo : il monte d'un par geste sur le temps, retombe de la chute sur un coup reçu, sans
    /// descendre sous zéro, et s'érode temps par temps après un délai sans geste juste. Les seuils
    /// ouvrent les couches dans l'ordre, et le plafond les borne. Les temps sont des indices de la
    /// carte : le combo ne lit ni les images ni l'horloge du système.
    /// </summary>
    public class ComboTests
    {
        private static readonly int[] Seuils = { 0, 4, 10, 18 };
        private const int Chute = 8;
        private const int Delai = 4;
        private const int Pas = 1;
        // Assez haut pour ouvrir les quatre couches, assez bas pour qu'un coup reçu en referme une : 24 − 8 < 18.
        private const int Maximum = 24;

        private static ReglesDuCombo Regles(int plafond = 4, int chute = Chute, int delai = Delai, int pas = Pas, int maximum = Maximum) =>
            new ReglesDuCombo(Seuils, chute, delai, pas, plafond, maximum);

        // Un combo monté de `n` gestes justes, sur les temps 0 à n − 1.
        private static Combo Monte(int n, ReglesDuCombo? regles = null)
        {
            var combo = new Combo(regles ?? Regles());
            for (int k = 0; k < n; k++)
            {
                combo.GesteJuste(k, k);
            }
            return combo;
        }

        private static GesteJuge Geste(long temps, bool surLeTemps) => new GesteJuge(temps, surLeTemps ? 0 : 200, surLeTemps ? 0 : 200, surLeTemps);

        // ------------------------------- la montée et la chute

        [Test]
        public void LeComboPartDeZero()
        {
            var combo = new Combo(Regles());

            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(1), "le premier seuil est 0 : la première couche joue toujours");
        }

        [Test]
        public void ChaqueGesteJusteFaitMonterLeComboDUn()
        {
            var combo = new Combo(Regles());
            for (int k = 0; k < Maximum; k++)
            {
                combo.GesteJuste(k, k);
                Assert.That(combo.Valeur, Is.EqualTo(k + 1), $"après le geste juste du temps {k}");
            }
        }

        [Test]
        public void UnGesteHorsDuTempsNeChangeRien()
        {
            var combo = Monte(6);
            combo.Noter(Geste(6, surLeTemps: false), 6);
            Assert.That(combo.Valeur, Is.EqualTo(6), "un geste hors du temps ne retire rien ni n'ajoute rien");

            // Il ne repousse pas non plus l'érosion : seul un geste juste le fait.
            var temoin = Monte(6);
            for (long t = 6; t <= 20; t++)
            {
                if (t == 9) combo.Noter(Geste(t, surLeTemps: false), t);
                combo.Avancer(t);
                temoin.Avancer(t);
                Assert.That(combo.Valeur, Is.EqualTo(temoin.Valeur), $"au temps {t}");
            }

            combo.Noter(Geste(21, surLeTemps: true), 21);
            Assert.That(combo.Valeur, Is.EqualTo(temoin.Valeur + 1), "un geste noté sur le temps compte comme un geste juste");
        }

        [Test]
        public void UnCoupRecuRetireLaChute()
        {
            var combo = Monte(11);
            combo.CoupRecu();

            Assert.That(combo.Valeur, Is.EqualTo(11 - Chute));
        }

        [Test]
        public void UnCoupRecuNeFaitPasDescendreSousZero()
        {
            var combo = Monte(3);
            combo.CoupRecu();
            Assert.That(combo.Valeur, Is.EqualTo(0));
            combo.CoupRecu();
            Assert.That(combo.Valeur, Is.EqualTo(0));
            combo.GesteJuste(10, 10);
            Assert.That(combo.Valeur, Is.EqualTo(1), "le combo remonte de zéro");
        }

        // ------------------------------- l'érosion

        [Test]
        public void LErosionNePartQuApresLeDelai()
        {
            var combo = Monte(9);
            long dernier = 8;

            for (long t = dernier; t <= dernier + Delai; t++)
            {
                combo.Avancer(t);
                Assert.That(combo.Valeur, Is.EqualTo(9), $"au temps {t}, {t - dernier} temps après le dernier geste juste : encore dans le délai");
            }
            combo.Avancer(dernier + Delai + 1);
            Assert.That(combo.Valeur, Is.EqualTo(9 - Pas), "le premier temps après le délai érode");
            combo.Avancer(dernier + Delai + 3);
            Assert.That(combo.Valeur, Is.EqualTo(9 - 3 * Pas), "chaque temps de plus érode");
        }

        [Test]
        public void LErosionNeDescendPasSousZero()
        {
            var combo = Monte(5);
            combo.Avancer(10_000);

            Assert.That(combo.Valeur, Is.EqualTo(0));
            combo.Avancer(20_000);
            Assert.That(combo.Valeur, Is.EqualTo(0));
        }

        [Test]
        public void UnGesteJusteRepousseLErosion()
        {
            var combo = Monte(9);
            combo.Avancer(8 + Delai);
            combo.GesteJuste(8 + Delai, 8 + Delai);
            combo.Avancer(8 + 2 * Delai);

            Assert.That(combo.Valeur, Is.EqualTo(10), "le délai repart du dernier geste juste");
        }

        [Test]
        public void LePasDeLErosionVientDesRegles()
        {
            var combo = Monte(18, Regles(pas: 3));
            combo.Avancer(17 + Delai + 2);

            Assert.That(combo.Valeur, Is.EqualTo(18 - 2 * 3));
        }

        // Le même morceau lu à trois cadences : à chaque temps, temps par temps avec des répétitions (des
        // images plus courtes qu'un temps), et par sauts (des images plus longues). Le combo est le même
        // partout où les trois lectures se rejoignent.
        [Test]
        public void LErosionNeDependPasDeLaCadenceDesLectures()
        {
            var gestes = new HashSet<long> { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 30, 31, 32, 60 };
            var coups = new HashSet<long> { 12, 45 };
            var lectures = new List<long[]>
            {
                Enumerable.Range(0, 120).Select(t => (long)t).ToArray(),
                Enumerable.Range(0, 120).SelectMany(t => new long[] { t, t, t }).ToArray(),
                Enumerable.Range(0, 120).Where(t => t % 7 == 0 || gestes.Contains(t) || coups.Contains(t)).Select(t => (long)t).ToArray(),
            };
            var releves = new List<Dictionary<long, int>>();
            foreach (long[] lecture in lectures)
            {
                var combo = new Combo(Regles());
                var releve = new Dictionary<long, int>();
                long precedent = -1;
                foreach (long t in lecture)
                {
                    combo.Avancer(t);
                    if (t != precedent && gestes.Contains(t)) combo.GesteJuste(t, t);
                    if (t != precedent && coups.Contains(t)) combo.CoupRecu();
                    precedent = t;
                    releve[t] = combo.Valeur;
                }
                releves.Add(releve);
            }

            Assert.That(releves.Select(r => r.Count), Is.All.GreaterThan(0), "une lecture sans relevé ne prouve rien");
            foreach (long t in releves[2].Keys)
            {
                Assert.That(releves[1][t], Is.EqualTo(releves[0][t]), $"temps {t} : des lectures répétées changent le combo");
                Assert.That(releves[2][t], Is.EqualTo(releves[0][t]), $"temps {t} : des lectures espacées changent le combo");
            }
            Assert.That(releves[0][119], Is.EqualTo(0), "l'érosion a tout repris à la fin");
            Assert.That(releves[0].Values.Max(), Is.GreaterThanOrEqualTo(12), "le relevé ne monte jamais : il ne prouve rien");
        }

        // Après le délai, un geste juste vaut ce que vaut le temps où il est jugé : qu'une lecture de ce temps l'ait
        // précédé ou non (une image tombée entre le début du temps et la pression), le combo est le même.
        [TestCase(1)]
        [TestCase(3)]
        public void ApresLeDelaiUnGesteJusteNeDependPasDesLecturesQuiLePrecedent(int tempsErodes)
        {
            long dernier = 8;
            long t = dernier + Delai + tempsErodes;
            var lu = Monte(9);
            lu.Avancer(t);
            lu.GesteJuste(t, t);
            var nonLu = Monte(9);
            nonLu.GesteJuste(t, t);

            Assert.That(nonLu.Valeur, Is.EqualTo(lu.Valeur), "le combo dépend de ce qu'une image a lu avant le geste");
            Assert.That(lu.Valeur, Is.EqualTo(9 - tempsErodes * Pas + 1), "l'érosion due au temps atteint, puis le geste");
        }

        // Un geste juste se compte au temps que le morceau a atteint quand il est jugé : pressé juste avant le premier
        // temps érodé (rapporté à ce temps, qui n'est pas encore atteint), il ne doit pas l'érosion de ce temps ;
        // pressé juste après, il la doit, puis compte.
        [Test]
        public void UnGesteJusteSeCompteAuTempsAtteintOuIlEstJuge()
        {
            long premierErode = 8 + Delai + 1;
            var avant = Monte(9);
            avant.GesteJuste(premierErode, premierErode - 1);
            var apres = Monte(9);
            apres.GesteJuste(premierErode, premierErode);

            Assert.That(avant.Valeur, Is.EqualTo(10));
            Assert.That(apres.Valeur, Is.EqualTo(9 - Pas + 1));
        }

        [Test]
        public void UneLectureQuiReculeNeRendPasCeQueLErosionAPris()
        {
            var combo = Monte(9);
            combo.Avancer(8 + Delai + 3);
            int erode = combo.Valeur;
            combo.Avancer(8 + Delai);

            Assert.That(combo.Valeur, Is.EqualTo(erode));
            combo.Avancer(8 + Delai + 3);
            Assert.That(combo.Valeur, Is.EqualTo(erode), "les temps déjà érodés ne le sont pas deux fois");
        }

        // ------------------------------- les temps avant l'érosion

        [Test]
        public void AvantToutGesteIlNeResteAucunTemps()
        {
            var combo = new Combo(Regles());

            Assert.That(combo.TempsAvantLErosionRestants(0), Is.EqualTo(0));
            Assert.That(combo.TempsAvantLErosionRestants(50), Is.EqualTo(0));
        }

        [Test]
        public void LesTempsRestantsDecomptentDepuisLeDernierGesteJusteJusquAZeroPuisRestentAZero()
        {
            var combo = Monte(9);
            long dernier = 8;

            for (long k = 0; k <= Delai; k++)
            {
                long t = dernier + k;
                combo.Avancer(t);
                Assert.That(combo.TempsAvantLErosionRestants(t), Is.EqualTo(Delai - k), $"au temps {t}, {k} temps après le dernier geste juste");
                Assert.That(combo.Valeur, Is.EqualTo(9), $"au temps {t} : le délai n'est pas fini, rien n'est érodé");
            }

            for (long k = 1; k <= 3; k++)
            {
                long t = dernier + Delai + k;
                combo.Avancer(t);
                Assert.That(combo.TempsAvantLErosionRestants(t), Is.EqualTo(0), $"au temps {t}, l'érosion a commencé");
                Assert.That(combo.Valeur, Is.EqualTo(9 - (int)k * Pas), $"au temps {t} : l'érosion retire son pas à chaque temps");
            }
        }

        [Test]
        public void LesTempsRestantsSeLisentAvantQueLErosionNeSoitPriseParAvancer()
        {
            var combo = Monte(9);
            long dernier = 8;

            Assert.That(combo.TempsAvantLErosionRestants(dernier + Delai), Is.EqualTo(0));
            Assert.That(combo.TempsAvantLErosionRestants(dernier + Delai + 2), Is.EqualTo(0), "lu avant Avancer : le délai est passé");
            Assert.That(combo.Valeur, Is.EqualTo(9), "la lecture n'érode rien");
            combo.Avancer(dernier + Delai + 2);
            Assert.That(combo.Valeur, Is.EqualTo(9 - 2 * Pas), "l'érosion due reste entière après les lectures");
        }

        [Test]
        public void UnGesteRapporteAuTempsSuivantNeDepasseJamaisLeDelai()
        {
            var combo = new Combo(Regles());
            combo.GesteJuste(11, 10);

            Assert.That(combo.TempsAvantLErosionRestants(10), Is.EqualTo(Delai), "la référence est plus loin que le temps lu : borné au délai");
            Assert.That(combo.TempsAvantLErosionRestants(11), Is.EqualTo(Delai));
            Assert.That(combo.TempsAvantLErosionRestants(12), Is.EqualTo(Delai - 1));
        }

        [Test]
        public void AuMaximumUnGesteJusteRendEncoreToutLeDelai()
        {
            var combo = Monte(Maximum + 5);
            long dernier = Maximum + 4;

            Assert.That(combo.Valeur, Is.EqualTo(Maximum));
            Assert.That(combo.TempsAvantLErosionRestants(dernier), Is.EqualTo(Delai));
            Assert.That(combo.TempsAvantLErosionRestants(dernier + 1), Is.EqualTo(Delai - 1));
        }

        [Test]
        public void UnCoupRecuQuiLaisseUnComboNeChangePasLesTempsRestants()
        {
            var combo = Monte(11);
            long t = 10 + 2;
            int avant = combo.TempsAvantLErosionRestants(t);
            Assert.That(avant, Is.EqualTo(Delai - 2), "le témoin doit être non nul pour que la comparaison prouve quelque chose");

            combo.CoupRecu();

            Assert.That(combo.Valeur, Is.EqualTo(11 - Chute));
            Assert.That(combo.TempsAvantLErosionRestants(t), Is.EqualTo(avant));
        }

        [Test]
        public void UnCoupRecuQuiRameneAZeroNeLaisseAucunTemps()
        {
            var combo = Monte(3);
            Assert.That(combo.TempsAvantLErosionRestants(2), Is.EqualTo(Delai));

            combo.CoupRecu();

            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(combo.TempsAvantLErosionRestants(2), Is.EqualTo(0), "rien à éroder");
        }

        [Test]
        public void UnGesteHorsDuTempsNeDonneAucunTemps()
        {
            var jamaisJuste = new Combo(Regles());
            jamaisJuste.Noter(Geste(5, surLeTemps: false), 5);
            Assert.That(jamaisJuste.TempsAvantLErosionRestants(5), Is.EqualTo(0), "aucun geste juste : aucun délai");

            var combo = Monte(6);
            var temoin = Monte(6);
            long t = 5 + 3;
            Assert.That(temoin.TempsAvantLErosionRestants(t), Is.EqualTo(Delai - 3), "le témoin doit être non nul");

            combo.Noter(Geste(t, surLeTemps: false), t);

            Assert.That(combo.TempsAvantLErosionRestants(t), Is.EqualTo(temoin.TempsAvantLErosionRestants(t)), "le délai reste celui du dernier geste juste");
        }

        [Test]
        public void LireLesTempsRestantsNeChangeRien()
        {
            var combo = Monte(9);
            var temoin = Monte(9);
            long dernier = 8;

            combo.TempsAvantLErosionRestants(dernier + 2);
            combo.TempsAvantLErosionRestants(dernier + 2);
            combo.TempsAvantLErosionRestants(dernier + Delai + 5);
            combo.TempsAvantLErosionRestants(dernier - 3);

            Assert.That(combo.Valeur, Is.EqualTo(temoin.Valeur));
            for (long k = 0; k <= Delai + 3; k++)
            {
                long t = dernier + k;
                Assert.That(combo.TempsAvantLErosionRestants(t), Is.EqualTo(temoin.TempsAvantLErosionRestants(t)), $"au temps {t}, après des lectures répétées et reculées");
                combo.Avancer(t);
                temoin.Avancer(t);
                Assert.That(combo.Valeur, Is.EqualTo(temoin.Valeur), $"au temps {t} : la lecture n'a pas changé l'érosion");
            }
            Assert.That(temoin.Valeur, Is.LessThan(9), "l'érosion a bien eu lieu : le témoin prouve quelque chose");
        }

        [Test]
        public void LeDelaiDesTempsRestantsVientDesRegles()
        {
            var regles = Regles(delai: Delai + 3);
            var combo = Monte(5, regles);

            Assert.That(regles.TempsAvantLErosion, Is.Not.EqualTo(Delai));
            Assert.That(combo.TempsAvantLErosionRestants(4), Is.EqualTo(regles.TempsAvantLErosion));
            Assert.That(combo.TempsAvantLErosionRestants(4 + regles.TempsAvantLErosion), Is.EqualTo(0));
            Assert.That(combo.TempsAvantLErosionRestants(4 + 1), Is.EqualTo(regles.TempsAvantLErosion - 1));
        }

        // ------------------------------- les couches

        [TestCase(0, 1)]
        [TestCase(3, 1)]
        [TestCase(4, 2)]
        [TestCase(9, 2)]
        [TestCase(10, 3)]
        [TestCase(17, 3)]
        [TestCase(18, 4)]
        [TestCase(1000, 4)]
        public void LesSeuilsOuvrentLesCouchesDansLOrdre(int valeur, int couches)
        {
            Assert.That(Monte(valeur).CouchesOuvertes, Is.EqualTo(couches));
        }

        [Test]
        public void LesCouchesSuiventLeComboQuiMonteEtRetombe()
        {
            var combo = new Combo(Regles());
            int avant = combo.CouchesOuvertes;
            var ouvertures = new List<int>();
            for (int k = 0; k < 30; k++)
            {
                combo.GesteJuste(k, k);
                if (combo.CouchesOuvertes != avant) ouvertures.Add(combo.CouchesOuvertes);
                Assert.That(combo.CouchesOuvertes - avant, Is.InRange(0, 1), "une couche s'ouvre à la fois, dans l'ordre");
                avant = combo.CouchesOuvertes;
            }
            Assert.That(ouvertures, Is.EqualTo(new[] { 2, 3, 4 }));

            // Le maximum, puis 16, 8 et 0 : chaque coup referme une couche, dans l'ordre inverse.
            Assert.That(combo.Valeur, Is.EqualTo(Maximum));
            var fermetures = new List<int>();
            for (int i = 0; i < 3; i++)
            {
                combo.CoupRecu();
                fermetures.Add(combo.CouchesOuvertes);
            }
            Assert.That(fermetures, Is.EqualTo(new[] { 3, 2, 1 }));
        }

        [Test]
        public void LePlafondBorneLesCouches()
        {
            var combo = Monte(1000, Regles(plafond: 2));

            Assert.That(combo.Valeur, Is.EqualTo(Maximum), "mille gestes justes montent le combo jusqu'à son maximum");
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(2));
        }

        // ------------------------------- le plafond qui change

        [Test]
        public void LePlafondDuComboPartDeCeluiDesRegles()
        {
            Assert.That(new Combo(Regles(plafond: 2)).Plafond, Is.EqualTo(2));
        }

        [Test]
        public void UnPlafondQuiMonteOuvreUneCoucheSansToucherLeComboNiLErosion()
        {
            var combo = Monte(12, Regles(plafond: 2));
            var jumeau = Monte(12, Regles(plafond: 2));
            int valeur = combo.Valeur;
            int restants = combo.TempsAvantLErosionRestants(13);
            Assert.That(valeur, Is.EqualTo(12));
            Assert.That(restants, Is.GreaterThan(0), "le délai n'est pas écoulé : l'érosion reste à venir");
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(2), "le seuil de la couche 3 est atteint mais le plafond la retient");

            combo.ChangerLePlafond(3);

            Assert.That(combo.Plafond, Is.EqualTo(3));
            Assert.That(combo.Valeur, Is.EqualTo(valeur));
            Assert.That(combo.TempsAvantLErosionRestants(13), Is.EqualTo(restants));
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(3));

            combo.Avancer(18);
            jumeau.Avancer(18);
            Assert.That(combo.Valeur, Is.LessThan(valeur), "l'érosion a bien retiré quelque chose");
            Assert.That(combo.Valeur, Is.EqualTo(jumeau.Valeur), "l'érosion est la même qu'avec le plafond d'avant");
        }

        [Test]
        public void UnPlafondQuiRedescendRefermeLaCouche()
        {
            var combo = Monte(12, Regles(plafond: 2));

            combo.ChangerLePlafond(3);
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(3));
            combo.ChangerLePlafond(2);

            Assert.That(combo.Plafond, Is.EqualTo(2));
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(2));
            Assert.That(combo.Valeur, Is.EqualTo(12));
        }

        [TestCase(0)]
        [TestCase(5)]
        public void UnPlafondHorsDesSeuilsEstRefuseEnCoursDeCombo(int plafond)
        {
            var combo = Monte(12, Regles(plafond: 2));

            Assert.Throws<ArgumentOutOfRangeException>(() => combo.ChangerLePlafond(plafond));

            Assert.That(combo.Plafond, Is.EqualTo(2));
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(2));
        }

        [Test]
        public void UnPlafondDontLaDerniereCoucheDepasseLeMaximumEstRefuse()
        {
            // Le seuil de la couche 3 vaut 10, au-dessus du maximum : elle ne s'ouvrirait jamais.
            var combo = new Combo(Regles(plafond: 2, maximum: 9));

            Assert.Throws<ArgumentOutOfRangeException>(() => combo.ChangerLePlafond(3));
            Assert.That(combo.Plafond, Is.EqualTo(2));

            combo.ChangerLePlafond(1);
            Assert.That(combo.Plafond, Is.EqualTo(1));
        }

        // ------------------------------- le maximum

        [Test]
        public void LeComboNeDepassePasSonMaximum()
        {
            var combo = new Combo(Regles());
            for (int k = 0; k < Maximum + 50; k++)
            {
                combo.GesteJuste(k, k);
                Assert.That(combo.Valeur, Is.EqualTo(Math.Min(k + 1, Maximum)), $"après le geste juste du temps {k}");
            }
        }

        [Test]
        public void AuMaximumUnGesteJusteRepousseQuandMemeLErosion()
        {
            var combo = Monte(Maximum + 10);
            long dernier = Maximum + 9;
            combo.Avancer(dernier + Delai);
            combo.GesteJuste(dernier + Delai, dernier + Delai);
            combo.Avancer(dernier + 2 * Delai);

            Assert.That(combo.Valeur, Is.EqualTo(Maximum), "le geste juste au maximum ne fait pas repartir le délai");
        }

        [Test]
        public void DepuisLeMaximumUnCoupRecuFermeUneCouche()
        {
            var combo = Monte(Maximum + 100);
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(4), "le maximum n'ouvre pas les quatre couches");

            combo.CoupRecu();
            Assert.That(combo.Valeur, Is.EqualTo(Maximum - Chute));
            Assert.That(combo.CouchesOuvertes, Is.EqualTo(3), "un coup reçu au maximum ne fait retomber aucune couche");
        }

        [TestCase(4, 18)]
        [TestCase(2, 4)]
        [TestCase(1, 0)]
        public void UnMaximumEgalAuSeuilDeLaDerniereCoucheDisponibleEstAccepte(int plafond, int maximum)
        {
            Assert.That(Regles(plafond: plafond, maximum: maximum).Maximum, Is.EqualTo(maximum));
        }

        [Test]
        public void UnPlafondDUneCoucheNOuvreQueLaPremiere()
        {
            Assert.That(Monte(50, Regles(plafond: 1)).CouchesOuvertes, Is.EqualTo(1));
        }

        // ------------------------------- les règles refusées

        [Test]
        public void DesReglesJustesSontAcceptees()
        {
            var regles = Regles();

            Assert.That(regles.Seuils, Is.EqualTo(Seuils));
            Assert.That(regles.Chute, Is.EqualTo(Chute));
            Assert.That(regles.TempsAvantLErosion, Is.EqualTo(Delai));
            Assert.That(regles.ErosionParTemps, Is.EqualTo(Pas));
            Assert.That(regles.Plafond, Is.EqualTo(4));
            Assert.That(regles.Maximum, Is.EqualTo(Maximum));
        }

        [Test]
        public void LesSeuilsSontCopies()
        {
            var seuils = new[] { 0, 4, 10, 18 };
            var regles = new ReglesDuCombo(seuils, Chute, Delai, Pas, 4, Maximum);
            seuils[1] = 50;

            Assert.That(regles.Seuils[1], Is.EqualTo(4), "changer le tableau donné après coup change les règles");
        }

        private static IEnumerable<TestCaseData> ReglesFausses()
        {
            yield return new TestCaseData(null, Chute, Delai, Pas, 1, Maximum).SetName("DesSeuilsAbsentsSontRefuses");
            yield return new TestCaseData(new int[0], Chute, Delai, Pas, 1, Maximum).SetName("DesSeuilsVidesSontRefuses");
            yield return new TestCaseData(new[] { 1, 4, 10 }, Chute, Delai, Pas, 3, Maximum).SetName("UnPremierSeuilQuiNEstPasZeroEstRefuse");
            yield return new TestCaseData(new[] { 0, 4, 4, 18 }, Chute, Delai, Pas, 4, Maximum).SetName("DeuxSeuilsEgauxSontRefuses");
            yield return new TestCaseData(new[] { 0, 10, 4, 18 }, Chute, Delai, Pas, 4, Maximum).SetName("DesSeuilsQuiDescendentSontRefuses");
            yield return new TestCaseData(Seuils, 0, Delai, Pas, 4, Maximum).SetName("UneChuteNulleEstRefusee");
            yield return new TestCaseData(Seuils, -3, Delai, Pas, 4, Maximum).SetName("UneChuteNegativeEstRefusee");
            yield return new TestCaseData(Seuils, Chute, 0, Pas, 4, Maximum).SetName("UnDelaiNulEstRefuse");
            yield return new TestCaseData(Seuils, Chute, Delai, 0, 4, Maximum).SetName("UnPasNulEstRefuse");
            yield return new TestCaseData(Seuils, Chute, Delai, -1, 4, Maximum).SetName("UnPasNegatifEstRefuse");
            yield return new TestCaseData(Seuils, Chute, Delai, Pas, 0, Maximum).SetName("UnPlafondNulEstRefuse");
            yield return new TestCaseData(Seuils, Chute, Delai, Pas, 5, Maximum).SetName("UnPlafondAuDelaDesSeuilsEstRefuse");
            yield return new TestCaseData(Seuils, Chute, Delai, Pas, 4, 17).SetName("UnMaximumSousLeSeuilDeLaDerniereCoucheEstRefuse");
            yield return new TestCaseData(Seuils, Chute, Delai, Pas, 2, 3).SetName("UnMaximumSousLeSeuilDeLaDerniereCoucheDisponibleEstRefuse");
            yield return new TestCaseData(Seuils, Chute, Delai, Pas, 4, -1).SetName("UnMaximumNegatifEstRefuse");
        }

        [TestCaseSource(nameof(ReglesFausses))]
        public void DesReglesHorsDeLeurDomaineSontRefusees(int[]? seuils, int chute, int delai, int pas, int plafond, int maximum)
        {
            Assert.Throws(Is.InstanceOf<ArgumentException>(), () => new ReglesDuCombo(seuils!, chute, delai, pas, plafond, maximum));
        }

        [Test]
        public void UnComboSansReglesEstRefuse()
        {
            Assert.Throws<ArgumentNullException>(() => new Combo(null!));
        }

        // ------------------------------- un morceau neuf

        // Le combo monté sur un morceau, au temps 4000 de sa carte : le morceau change, et le nouveau repart du temps 0.
        // La valeur et le plafond restent ; le délai de l'érosion repart entier, et les temps lus sur le nouveau morceau,
        // tous plus petits que l'ancienne référence, n'érodent que ce que le délai doit depuis le temps 0.
        [Test]
        public void RepartirDUnMorceauNeufGardeLaValeurEtRendLeDelaiEntier()
        {
            var combo = new Combo(Regles(plafond: 2));
            for (int k = 0; k < 12; k++)
            {
                combo.GesteJuste(3990 + k, 3990 + k);
            }
            combo.Avancer(4003);
            Assert.That(combo.TempsAvantLErosionRestants(4003), Is.EqualTo(Delai - 2), "deux temps sont déjà passés sur l'ancien morceau");

            combo.RepartirDe(0);

            Assert.That(combo.Valeur, Is.EqualTo(12), "le combo vaut ce qu'il valait");
            Assert.That(combo.Plafond, Is.EqualTo(2));
            Assert.That(combo.TempsAvantLErosionRestants(0), Is.EqualTo(Delai), "le délai repart entier");
            for (long t = 0; t <= Delai; t++)
            {
                combo.Avancer(t);
                Assert.That(combo.Valeur, Is.EqualTo(12), $"au temps {t} du nouveau morceau, le délai n'est pas fini");
                Assert.That(combo.TempsAvantLErosionRestants(t), Is.EqualTo(Delai - t));
            }
            combo.Avancer(Delai + 1);
            Assert.That(combo.Valeur, Is.EqualTo(12 - Pas), "le premier temps érodé du nouveau morceau retire un pas, pas des milliers");
        }

        // Sans repartir, les temps du nouveau morceau, plus petits que l'ancienne référence, n'éroderaient rien avant de
        // la repasser : des milliers de temps sans geste juste ne coûteraient rien. La preuve d'au-dessus peut échouer.
        [Test]
        public void SansRepartirLesTempsDuNouveauMorceauNErodentRien()
        {
            var combo = new Combo(Regles(plafond: 2));
            for (int k = 0; k < 12; k++)
            {
                combo.GesteJuste(3990 + k, 3990 + k);
            }

            combo.Avancer(Delai + 1);
            combo.Avancer(1000);

            Assert.That(combo.Valeur, Is.EqualTo(12), "sans RepartirDe, le combo ne s'érode pas sur le nouveau morceau");
        }

        [Test]
        public void RepartirSansGesteJusteNeChangeRien()
        {
            var combo = new Combo(Regles());
            combo.RepartirDe(0);
            combo.Avancer(1000);

            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(combo.TempsAvantLErosionRestants(1000), Is.EqualTo(0), "rien ne s'érode avant le premier geste juste");
        }

        // Un geste juste sur le nouveau morceau après le changement se compte normalement, depuis son temps.
        [Test]
        public void UnGesteJusteApresLeChangementSeCompteDepuisSonTemps()
        {
            var combo = Monte(6);
            combo.RepartirDe(0);
            combo.GesteJuste(3, 3);

            Assert.That(combo.Valeur, Is.EqualTo(7));
            Assert.That(combo.TempsAvantLErosionRestants(3), Is.EqualTo(Delai));
            combo.Avancer(3 + Delai + 2);
            Assert.That(combo.Valeur, Is.EqualTo(7 - 2 * Pas));
        }
    }
}
