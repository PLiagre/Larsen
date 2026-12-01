using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le tirage : une rareté selon ses poids, puis un objet de cette rareté qui n'est pas porté, à défaut la
    /// rareté d'en dessous ; le premier tirage d'une tentative est au moins rare. Il sort d'un générateur à
    /// graine écrit dans le cœur : même graine, même suite. Sa mesure compare la part de chaque rareté sur
    /// dix mille tirages à la part de son poids, lue dans la donnée.
    /// </summary>
    public class TirageTests
    {
        private const int DixMille = 10000;

        private static readonly Rarete[] Raretes = { Rarete.Commun, Rarete.Rare, Rarete.Legendaire };

        private static string CheminDuButinDEssai => Path.Combine(DossierDuCoeur.Racine(), "objets", "essai.txt");

        private static Butin ButinDEssai() => Butin.LireFichier(CheminDuButinDEssai);

        // ------------------------------- le générateur

        // La suite de référence de SplitMix64, calculée hors du cœur par une autre implémentation.
        [TestCase(0UL, new[] { 0xe220a8397b1dcdafUL, 0x6e789e6aa1b965f4UL, 0x06c45d188009454fUL, 0xf88bb8a8724c81ecUL, 0x1b39896a51a8749bUL })]
        [TestCase(1234567UL, new[] { 0x599ed017fb08fc85UL, 0x2c73f08458540fa5UL, 0x883ebce5a3f27c77UL, 0x3fbef740e9177b3fUL, 0xe3b8346708cb5ecdUL })]
        public void LeGenerateurSuitLaSuiteDeReferenceDeSplitMix64(ulong graine, ulong[] attendus)
        {
            var generateur = new GenerateurAGraine(graine);

            Assert.That(attendus.Select(_ => generateur.Suivant()).ToArray(), Is.EqualTo(attendus));
        }

        [Test]
        public void MemeGraineMemeSuiteDeNombres()
        {
            var a = new GenerateurAGraine(42);
            var b = new GenerateurAGraine(42);
            var c = new GenerateurAGraine(43);

            ulong[] suiteA = Enumerable.Range(0, 1000).Select(_ => a.Suivant()).ToArray();
            Assert.That(Enumerable.Range(0, 1000).Select(_ => b.Suivant()), Is.EqualTo(suiteA));
            Assert.That(Enumerable.Range(0, 1000).Select(_ => c.Suivant()), Is.Not.EqualTo(suiteA), "une autre graine donne la même suite");
        }

        [TestCase(1L)]
        [TestCase(2L)]
        [TestCase(3L)]
        [TestCase(100L)]
        [TestCase(6000000000L)]
        public void UnEntierTombeDansSonIntervalle(long n)
        {
            var generateur = new GenerateurAGraine(7);
            for (int i = 0; i < 2000; i++)
            {
                Assert.That(generateur.Entier(n), Is.InRange(0L, n - 1));
            }
        }

        [Test]
        public void ChaqueEntierSortAutantQueLesAutres()
        {
            var generateur = new GenerateurAGraine(11);
            var comptes = new int[3];
            for (int i = 0; i < 30000; i++)
            {
                comptes[generateur.Entier(3)]++;
            }
            foreach (int compte in comptes)
            {
                Assert.That(compte, Is.InRange(9700, 10300), string.Join(", ", comptes));
            }
        }

        [TestCase(0L)]
        [TestCase(-1L)]
        public void UnIntervalleVideEstRefuse(long n)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new GenerateurAGraine(1).Entier(n));
        }

        // ------------------------------- le tirage

        [Test]
        public void MemeGraineMemeSuiteDObjets()
        {
            Butin butin = ButinDEssai();
            string[] Suite(ulong graine)
            {
                var tirage = new Tirage(butin, graine);
                var equipement = new Equipement(butin);
                return Enumerable.Range(0, 1000).Select(_ => tirage.Tirer(equipement)!.Nom).ToArray();
            }

            Assert.That(Suite(5), Is.EqualTo(Suite(5)));
            Assert.That(Suite(6), Is.Not.EqualTo(Suite(5)), "une autre graine donne les mêmes objets");
            Assert.That(Suite(5).Distinct().Count(), Is.EqualTo(butin.Objets.Count), "mille tirages ne font pas sortir chaque objet");
        }

        [Test]
        public void LePremierTirageEstAuMoinsRare()
        {
            Butin butin = ButinDEssai();
            int communsEnSecond = 0;
            for (ulong graine = 1; graine <= 100; graine++)
            {
                var tirage = new Tirage(butin, graine);
                var equipement = new Equipement(butin);

                Assert.That(tirage.Tirer(equipement)!.Rarete, Is.Not.EqualTo(Rarete.Commun), $"graine {graine}");
                if (tirage.Tirer(equipement)!.Rarete == Rarete.Commun)
                {
                    communsEnSecond++;
                }
            }
            Assert.That(communsEnSecond, Is.GreaterThan(0), "aucun commun en second tirage : le plancher ne vaut pas que pour le premier");
        }

        // Un tirage qui reprend une tentative commencée suit les poids bruts dès son premier objet : sur cent graines, des
        // communs sortent ; la même graine avec le plancher n'en sort aucun.
        [Test]
        public void UnTirageQuiReprendUneTentativeNAPasDePlancher()
        {
            Butin butin = ButinDEssai();
            int communs = 0;
            for (ulong graine = 1; graine <= 100; graine++)
            {
                var avecPlancher = new Tirage(butin, graine, true);
                var sansPlancher = new Tirage(butin, graine, false);
                Assert.That(avecPlancher.PremierTirage, Is.True);
                Assert.That(sansPlancher.PremierTirage, Is.False, "un tirage qui reprend une tentative se croit le premier");

                Assert.That(avecPlancher.Tirer(new Equipement(butin))!.Rarete, Is.Not.EqualTo(Rarete.Commun), $"graine {graine}");
                if (sansPlancher.Tirer(new Equipement(butin))!.Rarete == Rarete.Commun)
                {
                    communs++;
                }
            }
            Assert.That(communs, Is.GreaterThan(0), "sans plancher, aucun commun ne sort sur cent graines : le premier tirage garde son plancher");
        }

        [Test]
        public void UneNouvelleTentativeRetablitLePremierTirage()
        {
            Butin butin = ButinDEssai();
            var tirage = new Tirage(butin, 3);
            var equipement = new Equipement(butin);
            for (int tentative = 0; tentative < 100; tentative++)
            {
                tirage.NouvelleTentative();
                Assert.That(tirage.Tirer(equipement)!.Rarete, Is.Not.EqualTo(Rarete.Commun), $"tentative {tentative}");
                for (int i = 0; i < 5; i++)
                {
                    tirage.Tirer(equipement);
                }
            }
        }

        [Test]
        public void AucunObjetPorteNeSort()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            foreach (string nom in new[] { "marteau-ampli", "armure-des-choeurs", "os-grave" })
            {
                equipement.Equiper(butin.Trouver(nom)!);
            }
            var tirage = new Tirage(butin, 9);

            var sortis = new HashSet<string>();
            for (int i = 0; i < DixMille; i++)
            {
                Objet objet = tirage.Tirer(equipement)!;
                Assert.That(equipement.Contient(objet), Is.False, $"{objet.Nom} est porté");
                sortis.Add(objet.Nom);
            }
            Assert.That(sortis, Is.EquivalentTo(butin.Objets.Where(o => !equipement.Contient(o)).Select(o => o.Nom)),
                "chaque objet libre sort, et aucun porté");
        }

        // Les trois légendaires portés : la part du légendaire tombe sur le rare, d'après les poids lus.
        [Test]
        public void QuandLaRareteTireeEstEpuiseeLObjetVientDeCelleDEnDessous()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            foreach (Objet legendaire in butin.Objets.Where(o => o.Rarete == Rarete.Legendaire))
            {
                equipement.Equiper(legendaire);
            }
            Assert.That(butin.Objets.Where(o => o.Rarete == Rarete.Legendaire).All(equipement.Contient), "le fichier d'essai a plus d'un légendaire par emplacement");
            var tirage = new Tirage(butin, 21);

            var comptes = new int[3];
            for (int i = 0; i < DixMille; i++)
            {
                comptes[(int)tirage.Tirer(equipement)!.Rarete]++;
            }

            double somme = Raretes.Sum(r => butin.Poids(r));
            double partDuRare = 100.0 * comptes[(int)Rarete.Rare] / DixMille;
            Assert.That(comptes[(int)Rarete.Legendaire], Is.EqualTo(0));
            Assert.That(partDuRare, Is.EqualTo(100.0 * (butin.Poids(Rarete.Rare) + butin.Poids(Rarete.Legendaire)) / somme).Within(2.0));
        }

        // Le premier tirage ne descend pas sous rare : sans rare ni légendaire libre, il ne rend rien, et le suivant,
        // sans plancher, rend le commun.
        [Test]
        public void SansObjetLibreAuPlancherLePremierTirageNeRendRien()
        {
            Butin butin = Butin.Lire(ButinTests.TexteMinimal + "objet c : arme commun couches 0\nobjet r : armure rare couches 1\n");
            var equipement = new Equipement(butin);
            equipement.Equiper(butin.Trouver("r")!);
            var tirage = new Tirage(butin, 1);

            Assert.That(tirage.Tirer(equipement), Is.Null);
            Assert.That(tirage.Tirer(equipement)!.Nom, Is.EqualTo("c"));
        }

        [Test]
        public void UneRareteDePoidsNulNeSortJamaisDuTirage()
        {
            Butin butin = Butin.Lire(File.ReadAllText(CheminDuButinDEssai).Replace("poids legendaire 10", "poids legendaire 0"));
            var tirage = new Tirage(butin, 4);
            var equipement = new Equipement(butin);

            for (int i = 0; i < DixMille; i++)
            {
                Assert.That(tirage.Tirer(equipement)!.Rarete, Is.Not.EqualTo(Rarete.Legendaire));
            }
        }

        [Test]
        public void UnEquipementDUnAutreButinEstRefuse()
        {
            var tirage = new Tirage(ButinDEssai(), 1);

            Assert.Throws<ArgumentException>(() => tirage.Tirer(new Equipement(ButinDEssai())));
            Assert.Throws<ArgumentNullException>(() => tirage.Tirer(null!));
            Assert.Throws<ArgumentNullException>(() => new Tirage(null!, 1));
        }

        // ------------------------------- la mesure

        [TestCase(1UL)]
        [TestCase(2UL)]
        [TestCase(42UL)]
        [TestCase(20261201UL)]
        [TestCase(ulong.MaxValue)]
        public void SurDixMilleTiragesChaquePartEstADeuxPointsDeSonPoids(ulong graine)
        {
            Butin butin = ButinDEssai();

            MesureDuTirage mesure = MesureDuTirage.Mesurer(butin, graine, DixMille);

            Assert.That(mesure.Tirages, Is.EqualTo(DixMille));
            Assert.That(Raretes.Sum(mesure.Compte), Is.EqualTo(DixMille), "un tirage n'a rien rendu");
            double somme = Raretes.Sum(r => butin.Poids(r));
            foreach (Rarete rarete in Raretes)
            {
                Assert.That(mesure.PartAttendue(rarete), Is.EqualTo(100.0 * butin.Poids(rarete) / somme).Within(1e-9), "la part attendue ne vient pas du poids lu");
                Assert.That(mesure.Part(rarete), Is.EqualTo(100.0 * mesure.Compte(rarete) / DixMille).Within(1e-9));
                Assert.That(Math.Abs(mesure.Ecart(rarete)), Is.LessThanOrEqualTo(MesureDuTirage.EcartTolere), $"{rarete} : {mesure.Part(rarete)} % pour un poids de {mesure.PartAttendue(rarete)} %");
            }
            Assert.That(mesure.EcartMax, Is.InRange(0.0, MesureDuTirage.EcartTolere));
            Assert.That(mesure.Accepte, Is.True);
        }

        [Test]
        public void UnReleveVideEchoue()
        {
            MesureDuTirage mesure = MesureDuTirage.Mesurer(ButinDEssai(), 1, 0);

            Assert.That(mesure.Tirages, Is.EqualTo(0));
            Assert.That(mesure.Part(Rarete.Commun), Is.EqualTo(-1), "une part sans tirage n'est pas calculée");
            Assert.That(mesure.EcartMax, Is.EqualTo(-1));
            Assert.That(mesure.Accepte, Is.False, "un relevé vide ne prouve rien");
            Assert.Throws<ArgumentOutOfRangeException>(() => MesureDuTirage.Mesurer(ButinDEssai(), 1, -1));
        }

        [Test]
        public void DesPoidsFaussesDansLaDonneeFontEchouerLaMesure()
        {
            Butin essai = ButinDEssai();
            Butin fausse = Butin.Lire(File.ReadAllText(CheminDuButinDEssai)
                .Replace("poids commun 60", "poids commun 40")
                .Replace("poids rare 30", "poids rare 40")
                .Replace("poids legendaire 10", "poids legendaire 20"));

            MesureDuTirage contreLEssai = MesureDuTirage.Mesurer(fausse, essai, 1, DixMille);
            Assert.That(contreLEssai.Accepte, Is.False, "des tirages à 40 / 40 / 20 passent pour 60 / 30 / 10");
            Assert.That(contreLEssai.EcartMax, Is.GreaterThan(MesureDuTirage.EcartTolere));

            Assert.That(MesureDuTirage.Mesurer(fausse, fausse, 1, DixMille).Accepte, Is.True, "mesurés contre leurs propres poids, ils passent");
        }

        [Test]
        public void UnTirageQuiIgnoreUneRareteEstVu()
        {
            // Aucun légendaire dans les objets, mais un poids de 10 : le légendaire ne sort jamais, sa part est 0.
            string sansLegendaire = string.Join("\n", File.ReadAllLines(CheminDuButinDEssai).Where(l => !l.Contains(" legendaire couches")));
            Butin butin = Butin.Lire(sansLegendaire);

            MesureDuTirage mesure = MesureDuTirage.Mesurer(butin, 1, DixMille);

            Assert.That(mesure.Compte(Rarete.Legendaire), Is.EqualTo(0));
            Assert.That(mesure.Accepte, Is.False);
        }
    }
}
