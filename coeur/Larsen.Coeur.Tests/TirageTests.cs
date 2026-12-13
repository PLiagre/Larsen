using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le tirage : une rareté selon ses poids, puis un objet de cette rareté qui n'est pas porté, à défaut la
    /// rareté d'en dessous ; le premier tirage d'une tentative est au moins rare. Le tirage d'un emplacement ne
    /// prend que ses objets ni portés ni réservés, selon les poids des seules raretés qui en ont encore un, et ne
    /// rend rien quand il n'en reste aucun. Il sort d'un générateur à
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
            Butin butin = Butin.Lire(ButinTests.TexteMinimal + "objet c : arme commun\nobjet r : armure rare\n");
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

        // ------------------------------- le tirage d'un emplacement

        private static Objet[] DeLEmplacement(Butin butin, string emplacement, Rarete rarete) =>
            butin.Objets.Where(o => o.Emplacement == emplacement && o.Rarete == rarete).ToArray();

        // La part attendue de chaque rareté dans un emplacement : son poids sur la somme des poids des raretés qui y ont
        // encore un objet ni porté ni réservé, lue dans la donnée ; 0 pour une rareté sans objet libre.
        private static double[] PartsAttenduesDansLEmplacement(Butin butin, Equipement equipement, string emplacement, IReadOnlyCollection<Objet> reserves)
        {
            bool[] libre = Raretes.Select(r => DeLEmplacement(butin, emplacement, r).Any(o => !equipement.Contient(o) && !reserves.Contains(o))).ToArray();
            double somme = Raretes.Where(r => libre[(int)r]).Sum(r => butin.Poids(r));
            return Raretes.Select(r => libre[(int)r] ? 100.0 * butin.Poids(r) / somme : 0).ToArray();
        }

        // Dix mille tirages dans l'emplacement : la part de chaque rareté, en points ; un tirage vide échoue.
        private static double[] PartsTirees(Tirage tirage, Equipement equipement, string emplacement, IReadOnlyCollection<Objet> reserves)
        {
            var comptes = new int[Raretes.Length];
            for (int i = 0; i < DixMille; i++)
            {
                Objet? objet = tirage.TirerDansLEmplacement(equipement, emplacement, reserves);
                Assert.That(objet, Is.Not.Null, $"le tirage {i} de l'emplacement {emplacement} n'a rien rendu : la promesse d'une porte ne serait pas tenue");
                comptes[(int)objet!.Rarete]++;
            }
            return comptes.Select(c => 100.0 * c / DixMille).ToArray();
        }

        [Test]
        public void LeTirageDUnEmplacementNeRendQueSesObjetsNiPortesNiReserves()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            equipement.Equiper(butin.Trouver("marteau-ampli")!);
            equipement.Equiper(butin.Trouver("cotte-de-fil")!);
            var reserves = new[] { butin.Trouver("hache-rouillee")!, butin.Trouver("os-grave")! };
            var tirage = new Tirage(butin, 13);

            var sortis = new HashSet<string>();
            for (int i = 0; i < DixMille; i++)
            {
                Objet objet = tirage.TirerDansLEmplacement(equipement, "arme", reserves)!;
                Assert.That(objet.Emplacement, Is.EqualTo("arme"), objet.Nom);
                Assert.That(equipement.Contient(objet), Is.False, $"{objet.Nom} est porté");
                Assert.That(reserves, Does.Not.Contain(objet), $"{objet.Nom} est réservé");
                sortis.Add(objet.Nom);
            }
            Assert.That(sortis, Is.EquivalentTo(new[] { "tambour-de-poing", "lame-de-cable", "fendoir-hurlant" }), "chaque objet libre de l'emplacement sort");
        }

        // Le légendaire de l'arme porté : ses dix points se partagent entre le commun et le rare selon leurs poids, et
        // non sur le rare seul comme le ferait un repli vers la rareté d'en dessous.
        [TestCase(1UL)]
        [TestCase(77UL)]
        public void UneRareteEpuiseeDansLEmplacementLaisseLesAutresSelonLeursPoids(ulong graine)
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            equipement.Equiper(DeLEmplacement(butin, "arme", Rarete.Legendaire).Single());
            var reserves = new Objet[0];

            double[] attendues = PartsAttenduesDansLEmplacement(butin, equipement, "arme", reserves);
            double[] tirees = PartsTirees(new Tirage(butin, graine), equipement, "arme", reserves);

            Assert.That(attendues[(int)Rarete.Legendaire], Is.EqualTo(0));
            foreach (Rarete rarete in Raretes)
            {
                Assert.That(tirees[(int)rarete], Is.EqualTo(attendues[(int)rarete]).Within(MesureDuTirage.EcartTolere), $"{rarete} : {tirees[(int)rarete]} % pour {attendues[(int)rarete]} % attendus");
            }
        }

        // Les deux communs de l'arme réservés : le tirage reste entre le rare et le légendaire, selon leurs poids, et
        // rend toujours un objet, même quand la rareté que les poids bruts auraient tirée est le commun.
        [Test]
        public void SansCommunLibreLeTirageDeLEmplacementRendToujoursUnObjet()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            Objet[] reserves = DeLEmplacement(butin, "arme", Rarete.Commun);
            Assert.That(reserves, Has.Length.GreaterThan(0));

            double[] attendues = PartsAttenduesDansLEmplacement(butin, equipement, "arme", reserves);
            double[] tirees = PartsTirees(new Tirage(butin, 5), equipement, "arme", reserves);

            Assert.That(tirees[(int)Rarete.Commun], Is.EqualTo(0));
            Assert.That(tirees[(int)Rarete.Rare], Is.EqualTo(attendues[(int)Rarete.Rare]).Within(MesureDuTirage.EcartTolere));
            Assert.That(tirees[(int)Rarete.Legendaire], Is.EqualTo(attendues[(int)Rarete.Legendaire]).Within(MesureDuTirage.EcartTolere));
        }

        [Test]
        public void UnEmplacementSansObjetLibreNEstPasTirable()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            Objet[] talismans = butin.Objets.Where(o => o.Emplacement == "talisman").ToArray();
            equipement.Equiper(talismans[0]);
            var tirage = new Tirage(butin, 2);

            Assert.That(tirage.PeutTirerDansLEmplacement(equipement, "talisman", talismans.Skip(2).ToArray()), Is.True, "un talisman reste libre");
            Assert.That(tirage.TirerDansLEmplacement(equipement, "talisman", talismans.Skip(2).ToArray()), Is.SameAs(talismans[1]));

            Objet[] reserves = talismans.Skip(1).ToArray();
            Assert.That(tirage.PeutTirerDansLEmplacement(equipement, "talisman", reserves), Is.False);
            Assert.That(tirage.TirerDansLEmplacement(equipement, "talisman", reserves), Is.Null, "une absence se déclare, jamais un autre objet");
            Assert.That(tirage.PeutTirerDansLEmplacement(equipement, "arme", reserves), Is.True, "les autres emplacements restent tirables");
        }

        [Test]
        public void UneRareteDePoidsNulNEstJamaisTireeDansUnEmplacement()
        {
            Butin butin = Butin.Lire(File.ReadAllText(CheminDuButinDEssai).Replace("poids legendaire 10", "poids legendaire 0"));
            var equipement = new Equipement(butin);
            var tirage = new Tirage(butin, 8);

            for (int i = 0; i < DixMille; i++)
            {
                Assert.That(tirage.TirerDansLEmplacement(equipement, "armure")!.Rarete, Is.Not.EqualTo(Rarete.Legendaire));
            }

            Objet[] autres = butin.Objets.Where(o => o.Emplacement == "armure" && o.Rarete != Rarete.Legendaire).ToArray();
            Assert.That(tirage.PeutTirerDansLEmplacement(equipement, "armure", autres), Is.False, "seul le légendaire, de poids nul, reste libre");
            Assert.That(tirage.TirerDansLEmplacement(equipement, "armure", autres), Is.Null);
        }

        [Test]
        public void MemeGraineMemeSuiteDansUnEmplacement()
        {
            Butin butin = ButinDEssai();
            string[] Suite(ulong graine)
            {
                var tirage = new Tirage(butin, graine);
                var equipement = new Equipement(butin);
                return Enumerable.Range(0, 200).Select(i => tirage.TirerDansLEmplacement(equipement, butin.Emplacements[i % 3])!.Nom).ToArray();
            }

            Assert.That(Suite(31), Is.EqualTo(Suite(31)));
            Assert.That(Suite(32), Is.Not.EqualTo(Suite(31)), "une autre graine donne les mêmes objets");
        }

        [Test]
        public void SavoirSiUnEmplacementEstTirableNeConsommePasLeHasard()
        {
            Butin butin = ButinDEssai();
            var equipement = new Equipement(butin);
            var seul = new Tirage(butin, 17);
            var questionne = new Tirage(butin, 17);

            for (int i = 0; i < 100; i++)
            {
                Assert.That(questionne.PeutTirerDansLEmplacement(equipement, "arme"), Is.True);
                Assert.That(questionne.TirerDansLEmplacement(equipement, "arme"), Is.SameAs(seul.TirerDansLEmplacement(equipement, "arme")));
            }
        }

        // Le tirage d'un emplacement suit les poids bruts dès le premier : sur cent graines, des communs sortent. Il
        // compte comme un tirage de la tentative : le plancher « au moins rare » ne revient pas après lui.
        [Test]
        public void LeTirageDUnEmplacementNAPasDePlancherEtCompteDansLaTentative()
        {
            Butin butin = ButinDEssai();
            int communs = 0;
            for (ulong graine = 1; graine <= 100; graine++)
            {
                var tirage = new Tirage(butin, graine);
                if (tirage.TirerDansLEmplacement(new Equipement(butin), "arme")!.Rarete == Rarete.Commun)
                {
                    communs++;
                }
                Assert.That(tirage.PremierTirage, Is.False, $"graine {graine}");
            }
            Assert.That(communs, Is.GreaterThan(0));
        }

        [Test]
        public void UnEmplacementInconnuOuUnEquipementDUnAutreButinEstRefuse()
        {
            Butin butin = ButinDEssai();
            var tirage = new Tirage(butin, 1);
            var equipement = new Equipement(butin);

            Assert.Throws<ArgumentException>(() => tirage.TirerDansLEmplacement(equipement, "bouclier"));
            Assert.Throws<ArgumentException>(() => tirage.PeutTirerDansLEmplacement(equipement, "bouclier"));
            Assert.Throws<ArgumentException>(() => tirage.TirerDansLEmplacement(new Equipement(ButinDEssai()), "arme"));
            Assert.Throws<ArgumentException>(() => tirage.PeutTirerDansLEmplacement(new Equipement(ButinDEssai()), "arme"));
            Assert.Throws<ArgumentNullException>(() => tirage.TirerDansLEmplacement(null!, "arme"));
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

        // Les poids d'une run sous trois contraintes, 15 / 60 / 25 : la mesure tire avec eux et les prend pour référence.
        [Test]
        public void LaMesureAvecLesPoidsDUneRunSuitCesPoids()
        {
            Butin butin = ButinDEssai();
            var poids = new[] { 15, 60, 25 };

            MesureDuTirage sous = MesureDuTirage.Mesurer(butin, poids, 1, 10000);
            MesureDuTirage sans = MesureDuTirage.Mesurer(butin, 1, 10000);

            Assert.That(sous.PartAttendue(Rarete.Commun), Is.EqualTo(15).Within(1e-9));
            Assert.That(sous.PartAttendue(Rarete.Legendaire), Is.EqualTo(25).Within(1e-9));
            Assert.That(sous.Accepte, Is.True, $"écart maximal {sous.EcartMax:0.00} points");
            Assert.That(sous.Part(Rarete.Legendaire), Is.GreaterThan(sans.Part(Rarete.Legendaire) + 10), "les poids de la run ne servent pas au tirage");
            // Les poids du fichier redonnent la mesure d'aujourd'hui, tirage pour tirage.
            MesureDuTirage memes = MesureDuTirage.Mesurer(butin, new[] { butin.Poids(Rarete.Commun), butin.Poids(Rarete.Rare), butin.Poids(Rarete.Legendaire) }, 1, 10000);
            foreach (Rarete rarete in new[] { Rarete.Commun, Rarete.Rare, Rarete.Legendaire })
            {
                Assert.That(memes.Compte(rarete), Is.EqualTo(sans.Compte(rarete)), Butin.Nom(rarete));
            }
            Assert.That(MesureDuTirage.Mesurer(butin, poids, 1, 0).Accepte, Is.False, "un relevé vide ne prouve rien");
            Assert.Throws<ArgumentException>(() => MesureDuTirage.Mesurer(butin, new[] { 0, 0, 0 }, 1, 10));
            Assert.Throws<ArgumentException>(() => MesureDuTirage.Mesurer(butin, new[] { 50, 50 }, 1, 10));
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
            // Aucun légendaire dans les objets, mais un poids de 10 : le légendaire ne sort jamais, sa part est 0. La ligne
            // `depart`, qui nomme des légendaires, part avec eux : tout le butin restant est connu.
            string sansLegendaire = string.Join("\n", File.ReadAllLines(CheminDuButinDEssai)
                .Where(l => !(l.TrimStart().StartsWith(Butin.CleObjet + " ") && l.Contains(" legendaire")) && !l.TrimStart().StartsWith(Butin.CleDepart + " ")));
            Butin butin = Butin.Lire(sansLegendaire);

            MesureDuTirage mesure = MesureDuTirage.Mesurer(butin, 1, DixMille);

            Assert.That(mesure.Compte(Rarete.Legendaire), Is.EqualTo(0));
            Assert.That(mesure.Accepte, Is.False);
        }
    }
}
