using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// La bourse et l'étal : le cuivre ne descend jamais sous zéro, l'étal vend chaque objet au prix de sa
    /// rareté lu dans le plan de run, acheter échange comme sur le seuil, et reprendre un achat rend le prix payé
    /// et redonne l'état de départ. Un achat refusé ne change rien. Les chiffres viennent des fichiers d'essai,
    /// jamais du code.
    /// </summary>
    public class BourseTests
    {
        private static string Chemin(string dossier) => Path.Combine(DossierDuCoeur.Racine(), dossier, "essai.txt");

        private static Butin ButinDEssai() => Butin.LireFichier(Chemin("objets"));

        private static PlanDeRun PlanDEssai() => PlanDeRun.LireFichier(Chemin("runs"));

        private static Objet Trouve(Butin butin, string nom) => butin.Trouver(nom) ?? throw new AssertionException($"le fichier d'essai n'a pas l'objet {nom}");

        // Le premier objet du butin pour cet emplacement et cette rareté.
        private static Objet De(Butin butin, string emplacement, Rarete rarete) =>
            butin.Objets.FirstOrDefault(o => o.Emplacement == emplacement && o.Rarete == rarete)
            ?? throw new AssertionException($"le fichier d'essai n'a pas d'objet {Butin.Nom(rarete)} pour {emplacement}");

        private static Bourse Garnie(int cuivre)
        {
            var bourse = new Bourse();
            bourse.Ajouter(cuivre);
            return bourse;
        }

        // L'état complet de la scène : le cuivre, l'objet porté et, pour l'étal, ce qui est à vendre, laissé,
        // acheté, au prix indiqué, par emplacement, puis les réserves.
        private sealed class Etat
        {
            private readonly int _cuivre;
            private readonly List<object?> _champs = new List<object?>();

            public Etat(Bourse bourse, Equipement equipement, Etal etal)
            {
                _cuivre = bourse.Cuivre;
                foreach (string emplacement in etal.Butin.Emplacements)
                {
                    _champs.Add(equipement.Porte(emplacement));
                    _champs.Add(etal.AVendre(emplacement));
                    _champs.Add(etal.Laisse(emplacement));
                    _champs.Add(etal.Achat(emplacement));
                    _champs.Add(etal.Prix(emplacement));
                    _champs.Add(etal.PrixPaye(emplacement));
                    _champs.Add(etal.Achete(emplacement));
                }
                _champs.AddRange(etal.Reserves);
            }

            // Les objets se comparent par identité, les nombres et les booléens par valeur.
            public void DoitEtreComme(Etat attendu, string message)
            {
                Assert.That(_cuivre, Is.EqualTo(attendu._cuivre), message + " : le cuivre");
                Assert.That(_champs, Has.Count.EqualTo(attendu._champs.Count), message + " : les réserves");
                for (int i = 0; i < _champs.Count; i++)
                {
                    object? a = _champs[i];
                    object? b = attendu._champs[i];
                    bool pareil = a is Objet || b is Objet || a == null || b == null ? ReferenceEquals(a, b) : a.Equals(b);
                    Assert.That(pareil, Is.True, $"{message} : le champ {i} vaut {a ?? "rien"} au lieu de {b ?? "rien"}");
                }
            }
        }

        // Une scène : l'étal vend, pour chaque emplacement, l'objet `rarete` ; le héros porte l'objet `porte` de
        // l'emplacement « arme » et rien aux autres.
        private sealed class Scene
        {
            public Butin Butin = ButinDEssai();
            public PlanDeRun Plan = PlanDEssai();
            public Bourse Bourse = new Bourse();
            public Equipement Equipement = null!;
            public Etal Etal = null!;
            public Objet Porte = null!;
            public Objet AVendreAuxArmes = null!;

            public static Scene Armee(Rarete rarete, int cuivre)
            {
                var scene = new Scene();
                scene.Equipement = new Equipement(scene.Butin);
                scene.AVendreAuxArmes = De(scene.Butin, "arme", rarete);
                // Un autre objet que celui de l'étal, même quand l'étal vend un commun.
                scene.Porte = scene.Butin.Objets.First(o => o.Emplacement == "arme" && o.Rarete == Rarete.Commun && o != scene.AVendreAuxArmes);
                scene.Equipement.Equiper(scene.Porte);
                scene.Etal = new Etal(scene.Plan, scene.Butin, new[]
                {
                    scene.AVendreAuxArmes,
                    De(scene.Butin, "armure", rarete),
                    De(scene.Butin, "talisman", rarete),
                });
                scene.Bourse.Ajouter(cuivre);
                return scene;
            }

            public Etat Etat() => new Etat(Bourse, Equipement, Etal);
        }

        // ------------------------------- la bourse

        [Test]
        public void UneBourseNeuveVautZero()
        {
            Assert.That(new Bourse().Cuivre, Is.EqualTo(0));
        }

        [Test]
        public void AjouterCumule()
        {
            var bourse = new Bourse();

            bourse.Ajouter(10);
            bourse.Ajouter(0);
            bourse.Ajouter(25);

            Assert.That(bourse.Cuivre, Is.EqualTo(35));
        }

        [Test]
        public void UnMontantNegatifEstRefuseEtNeChangeRien()
        {
            Bourse bourse = Garnie(40);

            Assert.Throws<ArgumentOutOfRangeException>(() => bourse.Ajouter(-1));
            Assert.That(bourse.Cuivre, Is.EqualTo(40));
            Assert.Throws<ArgumentOutOfRangeException>(() => bourse.Depenser(-1));
            Assert.That(bourse.Cuivre, Is.EqualTo(40));
        }

        [Test]
        public void UnAjoutQuiDebordeEstUneErreurEtNeChangeRien()
        {
            Bourse bourse = Garnie(int.MaxValue - 5);

            Assert.Throws<OverflowException>(() => bourse.Ajouter(6));

            Assert.That(bourse.Cuivre, Is.EqualTo(int.MaxValue - 5));
            bourse.Ajouter(5);
            Assert.That(bourse.Cuivre, Is.EqualTo(int.MaxValue), "le dernier cuivre qui tient est accepté");
        }

        [Test]
        public void DepenserPlusQueLeCuivreEstRefuseEtNeChangeRien()
        {
            Bourse bourse = Garnie(40);

            Assert.That(bourse.Depenser(41), Is.False);

            Assert.That(bourse.Cuivre, Is.EqualTo(40));
        }

        [Test]
        public void DepenserExactementToutLaisseZero()
        {
            Bourse bourse = Garnie(40);

            Assert.That(bourse.Depenser(40), Is.True);

            Assert.That(bourse.Cuivre, Is.EqualTo(0));
            Assert.That(bourse.Depenser(0), Is.True, "dépenser rien est permis");
            Assert.That(bourse.Depenser(1), Is.False, "une bourse vide ne paie rien");
            Assert.That(bourse.Cuivre, Is.EqualTo(0));
        }

        [Test]
        public void DepenserUnePartieRetireCeMontant()
        {
            Bourse bourse = Garnie(40);

            Assert.That(bourse.Depenser(15), Is.True);

            Assert.That(bourse.Cuivre, Is.EqualTo(25));
        }

        [Test]
        public void ViderRemetLaBourseAZero()
        {
            Bourse bourse = Garnie(40);

            bourse.Vider();

            Assert.That(bourse.Cuivre, Is.EqualTo(0));
            bourse.Vider();
            Assert.That(bourse.Cuivre, Is.EqualTo(0), "vider une bourse vide la laisse vide");
        }

        [TestCase(1UL)]
        [TestCase(2UL)]
        [TestCase(77UL)]
        public void LaBourseNeDescendJamaisSousZero(ulong graine)
        {
            var hasard = new GenerateurAGraine(graine);
            var bourse = new Bourse();
            long attendu = 0;
            int acceptees = 0;
            int refusees = 0;

            for (int i = 0; i < 1000; i++)
            {
                int montant = (int)hasard.Entier(60);
                if (hasard.Entier(2) == 0)
                {
                    bourse.Ajouter(montant);
                    attendu += montant;
                }
                else if (bourse.Depenser(montant))
                {
                    attendu -= montant;
                    acceptees++;
                }
                else
                {
                    refusees++;
                }

                Assert.That(bourse.Cuivre, Is.GreaterThanOrEqualTo(0), $"opération {i}");
                Assert.That(bourse.Cuivre, Is.EqualTo(attendu), $"opération {i} : le compte du test");
            }

            Assert.That(acceptees, Is.GreaterThan(0), "aucune dépense acceptée : l'échantillon ne prouve rien");
            Assert.That(refusees, Is.GreaterThan(0), "aucune dépense refusée : l'échantillon ne prouve rien");
        }

        // ------------------------------- l'étal : la dresse

        [Test]
        public void LEtalDonneAChaqueObjetLePrixDeSaRarete()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = PlanDEssai();
            var objets = new[] { De(butin, "arme", Rarete.Commun), De(butin, "armure", Rarete.Rare), De(butin, "talisman", Rarete.Legendaire) };

            var etal = new Etal(plan, butin, objets);

            foreach (Objet objet in objets)
            {
                Assert.That(etal.AVendre(objet.Emplacement), Is.SameAs(objet));
                Assert.That(etal.Prix(objet.Emplacement), Is.EqualTo(plan.Prix(objet.Rarete)), objet.Nom);
            }
            Assert.That(etal.Butin, Is.SameAs(butin));
            Assert.That(etal.Reserves, Is.EqualTo(objets), "les réserves suivent l'ordre des emplacements");
        }

        [Test]
        public void LesPrixDesTroisRaretesDifferent()
        {
            PlanDeRun plan = PlanDEssai();

            Assert.That(plan.Prix(Rarete.Commun), Is.Not.EqualTo(plan.Prix(Rarete.Rare)));
            Assert.That(plan.Prix(Rarete.Rare), Is.Not.EqualTo(plan.Prix(Rarete.Legendaire)));
        }

        [Test]
        public void UnEmplacementSansObjetNALienAVendre()
        {
            Butin butin = ButinDEssai();
            Objet armure = De(butin, "armure", Rarete.Rare);

            var etal = new Etal(PlanDEssai(), butin, new[] { armure });

            Assert.That(etal.AVendre("arme"), Is.Null);
            Assert.That(etal.Prix("arme"), Is.EqualTo(-1));
            Assert.That(etal.Laisse("arme"), Is.Null);
            Assert.That(etal.Achete("arme"), Is.False);
            Assert.That(etal.Reserves, Is.EqualTo(new[] { armure }));
        }

        [Test]
        public void UnEtalPeutEtreVide()
        {
            var etal = new Etal(PlanDEssai(), ButinDEssai(), new Objet[0]);

            Assert.That(etal.Reserves, Is.Empty);
        }

        [Test]
        public void LeConstructeurRefuseDeuxObjetsDUnMemeEmplacement()
        {
            Butin butin = ButinDEssai();
            var deux = new[] { De(butin, "arme", Rarete.Commun), De(butin, "arme", Rarete.Rare) };

            Assert.Throws<ArgumentException>(() => new Etal(PlanDEssai(), butin, deux));
        }

        [Test]
        public void LeConstructeurRefuseLeMemeObjetDeuxFois()
        {
            Butin butin = ButinDEssai();
            Objet arme = De(butin, "arme", Rarete.Commun);

            Assert.Throws<ArgumentException>(() => new Etal(PlanDEssai(), butin, new[] { arme, arme }));
        }

        [Test]
        public void LeConstructeurRefuseUnObjetDUnAutreButin()
        {
            Butin butin = ButinDEssai();
            Butin autre = ButinDEssai();
            Objet etranger = De(autre, "arme", Rarete.Commun);
            Assert.That(etranger.Nom, Is.EqualTo(De(butin, "arme", Rarete.Commun).Nom), "les deux butins sont lus du même fichier");

            Assert.Throws<ArgumentException>(() => new Etal(PlanDEssai(), butin, new[] { etranger }));
        }

        [Test]
        public void LeConstructeurRefuseLesNuls()
        {
            Butin butin = ButinDEssai();
            PlanDeRun plan = PlanDEssai();

            Assert.Throws<ArgumentNullException>(() => new Etal(null!, butin, new Objet[0]));
            Assert.Throws<ArgumentNullException>(() => new Etal(plan, null!, new Objet[0]));
            Assert.Throws<ArgumentNullException>(() => new Etal(plan, butin, null!));
            Assert.Throws<ArgumentNullException>(() => new Etal(plan, butin, new Objet[] { null! }));
        }

        // ------------------------------- l'étal : acheter

        [TestCase(Rarete.Commun)]
        [TestCase(Rarete.Rare)]
        [TestCase(Rarete.Legendaire)]
        public void AcheterAvecAssezDeCuivreEchangeLObjet(Rarete rarete)
        {
            Scene s = Scene.Armee(rarete, 1000);
            int prix = s.Plan.Prix(rarete);
            Objet achete = s.AVendreAuxArmes;

            Assert.That(s.Etal.Acheter("arme", s.Bourse, s.Equipement), Is.True);

            Assert.That(s.Bourse.Cuivre, Is.EqualTo(1000 - prix));
            Assert.That(s.Equipement.Porte("arme"), Is.SameAs(achete));
            Assert.That(s.Etal.Laisse("arme"), Is.SameAs(s.Porte), "l'ancien reste à l'étal");
            Assert.That(s.Etal.AVendre("arme"), Is.Null);
            Assert.That(s.Etal.Prix("arme"), Is.EqualTo(-1));
            Assert.That(s.Etal.Achete("arme"), Is.True);
            Assert.That(s.Etal.Achat("arme"), Is.SameAs(achete));
            Assert.That(s.Etal.PrixPaye("arme"), Is.EqualTo(prix));
            Assert.That(s.Etal.Reserves, Does.Contain(s.Porte));
            Assert.That(s.Etal.Reserves, Does.Not.Contain(achete), "l'objet acheté n'est plus à l'étal");
        }

        [Test]
        public void AcheterSurUnEmplacementVideNeLaisseRien()
        {
            Scene s = Scene.Armee(Rarete.Rare, 1000);
            Objet armure = s.Etal.AVendre("armure")!;

            Assert.That(s.Equipement.Porte("armure"), Is.Null);
            Assert.That(s.Etal.Acheter("armure", s.Bourse, s.Equipement), Is.True);

            Assert.That(s.Equipement.Porte("armure"), Is.SameAs(armure));
            Assert.That(s.Etal.Laisse("armure"), Is.Null);
            Assert.That(s.Etal.AVendre("armure"), Is.Null);
            Assert.That(s.Bourse.Cuivre, Is.EqualTo(1000 - s.Plan.Prix(Rarete.Rare)));
            Assert.That(s.Etal.Reserves, Does.Not.Contain(armure));
            Assert.That(s.Etal.Reserves, Has.Count.EqualTo(2), "l'arme et le talisman restent à vendre");
        }

        [Test]
        public void AcheterNeToucheQueSonEmplacement()
        {
            Scene s = Scene.Armee(Rarete.Rare, 1000);

            s.Etal.Acheter("armure", s.Bourse, s.Equipement);

            Assert.That(s.Equipement.Porte("arme"), Is.SameAs(s.Porte));
            Assert.That(s.Etal.AVendre("arme"), Is.SameAs(s.AVendreAuxArmes));
            Assert.That(s.Etal.Achete("arme"), Is.False);
            Assert.That(s.Etal.Achete("talisman"), Is.False);
        }

        [TestCase(Rarete.Commun)]
        [TestCase(Rarete.Rare)]
        [TestCase(Rarete.Legendaire)]
        public void AvecExactementLePrixLAchatPasseEtLaBourseTombeAZero(Rarete rarete)
        {
            Scene s = Scene.Armee(rarete, 0);
            s.Bourse.Ajouter(s.Plan.Prix(rarete));

            Assert.That(s.Etal.Acheter("arme", s.Bourse, s.Equipement), Is.True);

            Assert.That(s.Bourse.Cuivre, Is.EqualTo(0));
            Assert.That(s.Equipement.Porte("arme"), Is.SameAs(s.AVendreAuxArmes));
        }

        [TestCase(Rarete.Commun)]
        [TestCase(Rarete.Rare)]
        [TestCase(Rarete.Legendaire)]
        public void UnAchatSansAssezDeCuivreEstRefuseEtNeChangeRien(Rarete rarete)
        {
            Scene s = Scene.Armee(rarete, 0);
            int prix = s.Plan.Prix(rarete);
            Assert.That(prix, Is.GreaterThan(0), "le prix d'essai est positif : sans cela le test ne prouve rien");
            s.Bourse.Ajouter(prix - 1);
            Etat avant = s.Etat();

            foreach (string emplacement in s.Butin.Emplacements)
            {
                Assert.That(s.Etal.Acheter(emplacement, s.Bourse, s.Equipement), Is.False, emplacement);
            }

            s.Etat().DoitEtreComme(avant, "après un achat refusé");
            Assert.That(s.Bourse.Cuivre, Is.EqualTo(prix - 1));
            Assert.That(s.Equipement.Porte("arme"), Is.SameAs(s.Porte));
        }

        [Test]
        public void AcheterDeuxFoisLeMemeEmplacementSansReprendreRefuseLaSeconde()
        {
            Scene s = Scene.Armee(Rarete.Commun, 1000);
            Assert.That(s.Etal.Acheter("arme", s.Bourse, s.Equipement), Is.True);
            Etat apres = s.Etat();

            Assert.That(s.Etal.Acheter("arme", s.Bourse, s.Equipement), Is.False);

            s.Etat().DoitEtreComme(apres, "après le second achat");
        }

        [Test]
        public void AcheterLaOuRienNEstAVendreRendFaux()
        {
            Butin butin = ButinDEssai();
            var etal = new Etal(PlanDEssai(), butin, new[] { De(butin, "armure", Rarete.Commun) });
            var equipement = new Equipement(butin);
            Bourse bourse = Garnie(1000);
            var avant = new Etat(bourse, equipement, etal);

            Assert.That(etal.Acheter("arme", bourse, equipement), Is.False);

            new Etat(bourse, equipement, etal).DoitEtreComme(avant, "après un achat sans objet");
        }

        // ------------------------------- l'étal : reprendre

        [TestCase(Rarete.Commun)]
        [TestCase(Rarete.Rare)]
        [TestCase(Rarete.Legendaire)]
        public void ReprendreLAncienRendLePrixPaye(Rarete rarete)
        {
            Scene s = Scene.Armee(rarete, 1000);
            int prix = s.Plan.Prix(rarete);
            s.Etal.Acheter("arme", s.Bourse, s.Equipement);
            Assert.That(s.Bourse.Cuivre, Is.EqualTo(1000 - prix));

            Assert.That(s.Etal.Reprendre("arme", s.Bourse, s.Equipement), Is.True);

            Assert.That(s.Bourse.Cuivre, Is.EqualTo(1000), "la bourse reçoit le prix payé");
            Assert.That(s.Equipement.Porte("arme"), Is.SameAs(s.Porte), "l'ancien est rééquipé");
            Assert.That(s.Etal.AVendre("arme"), Is.SameAs(s.AVendreAuxArmes));
            Assert.That(s.Etal.Prix("arme"), Is.EqualTo(prix), "l'objet redevient à vendre au même prix");
            Assert.That(s.Etal.Laisse("arme"), Is.Null);
            Assert.That(s.Etal.Achete("arme"), Is.False);
        }

        [Test]
        public void AcheterPuisReprendreRedonneLEtatDeDepart()
        {
            Scene s = Scene.Armee(Rarete.Rare, 500);
            Etat depart = s.Etat();

            Assert.That(s.Etal.Acheter("arme", s.Bourse, s.Equipement), Is.True);
            Assert.That(s.Etal.Reprendre("arme", s.Bourse, s.Equipement), Is.True);

            s.Etat().DoitEtreComme(depart, "après achat et reprise sur un ancien porté");
            Assert.That(s.Etal.Acheter("arme", s.Bourse, s.Equipement), Is.True, "on peut racheter");
            Assert.That(s.Equipement.Porte("arme"), Is.SameAs(s.AVendreAuxArmes));
            Assert.That(s.Bourse.Cuivre, Is.EqualTo(500 - s.Plan.Prix(Rarete.Rare)));
        }

        [Test]
        public void AcheterPuisReprendreSurUnEmplacementVideRedonneLEtatDeDepart()
        {
            Scene s = Scene.Armee(Rarete.Legendaire, 500);
            Etat depart = s.Etat();

            Assert.That(s.Etal.Acheter("talisman", s.Bourse, s.Equipement), Is.True);
            Assert.That(s.Equipement.Porte("talisman"), Is.Not.Null);
            Assert.That(s.Etal.Reprendre("talisman", s.Bourse, s.Equipement), Is.True);

            Assert.That(s.Equipement.Porte("talisman"), Is.Null, "l'emplacement est vidé");
            s.Etat().DoitEtreComme(depart, "après achat et reprise sur un emplacement vide");
            Assert.That(s.Etal.Acheter("talisman", s.Bourse, s.Equipement), Is.True, "on peut racheter");
            Assert.That(s.Etal.Reprendre("talisman", s.Bourse, s.Equipement), Is.True, "et reprendre encore");
            s.Etat().DoitEtreComme(depart, "après un second tour");
        }

        [Test]
        public void ReprendreSansAchatRendFauxEtNeChangeRien()
        {
            Scene s = Scene.Armee(Rarete.Commun, 500);
            Etat avant = s.Etat();

            foreach (string emplacement in s.Butin.Emplacements)
            {
                Assert.That(s.Etal.Reprendre(emplacement, s.Bourse, s.Equipement), Is.False, emplacement);
            }

            s.Etat().DoitEtreComme(avant, "après une reprise sans achat");
        }

        [Test]
        public void ReprendreUnAchatDejaReprisRendFaux()
        {
            Scene s = Scene.Armee(Rarete.Commun, 500);
            s.Etal.Acheter("arme", s.Bourse, s.Equipement);
            s.Etal.Reprendre("arme", s.Bourse, s.Equipement);
            Etat apres = s.Etat();

            Assert.That(s.Etal.Reprendre("arme", s.Bourse, s.Equipement), Is.False);

            s.Etat().DoitEtreComme(apres, "après la seconde reprise");
        }

        [Test]
        public void ReprendreQuandLEquipementNePortePlusLObjetAcheteEstUneFauteDuCode()
        {
            Scene s = Scene.Armee(Rarete.Rare, 500);
            s.Etal.Acheter("arme", s.Bourse, s.Equipement);
            s.Equipement.Equiper(De(s.Butin, "arme", Rarete.Legendaire));
            Etat avant = s.Etat();

            Assert.Throws<InvalidOperationException>(() => s.Etal.Reprendre("arme", s.Bourse, s.Equipement));

            s.Etat().DoitEtreComme(avant, "après une reprise fautive");
        }

        [Test]
        public void TroisAchatsSeReprennentUnParUn()
        {
            Scene s = Scene.Armee(Rarete.Commun, 1000);
            Etat depart = s.Etat();
            foreach (string emplacement in s.Butin.Emplacements)
            {
                Assert.That(s.Etal.Acheter(emplacement, s.Bourse, s.Equipement), Is.True, emplacement);
            }

            foreach (string emplacement in s.Butin.Emplacements.Reverse())
            {
                Assert.That(s.Etal.Reprendre(emplacement, s.Bourse, s.Equipement), Is.True, emplacement);
            }

            s.Etat().DoitEtreComme(depart, "après trois achats et trois reprises");
        }

        // ------------------------------- les réserves

        [Test]
        public void LesReservesTiennentLesObjetsAVendreEtApresUnAchatLObjetLaisse()
        {
            Scene s = Scene.Armee(Rarete.Rare, 1000);
            Objet armure = s.Etal.AVendre("armure")!;
            Objet talisman = s.Etal.AVendre("talisman")!;
            Assert.That(s.Etal.Reserves, Is.EqualTo(new[] { s.AVendreAuxArmes, armure, talisman }));

            s.Etal.Acheter("arme", s.Bourse, s.Equipement);

            Assert.That(s.Etal.Reserves, Is.EqualTo(new[] { s.Porte, armure, talisman }), "l'ancienne arme prend la place de la nouvelle");

            s.Etal.Reprendre("arme", s.Bourse, s.Equipement);

            Assert.That(s.Etal.Reserves, Is.EqualTo(new[] { s.AVendreAuxArmes, armure, talisman }));
        }

        // ------------------------------- la mort

        // Le héros nettoie des salles, garde ce qu'elles donnent et amasse du cuivre, puis tombe : la bourse et
        // l'équipement se vident, et la run est close.
        [Test]
        public void LaMortVideLaBourseEtLEquipement()
        {
            var run = new Run(PlanDEssai(), ButinDEssai(), 11);
            for (int salle = 0; salle < 3; salle++)
            {
                run.Nettoyer();
                run.EchangerSurLeSeuil();
                run.Prendre(0);
            }
            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.EnSalle));
            Assert.That(run.Bourse.Cuivre, Is.GreaterThan(0), "sans cuivre, la mort ne prouve rien");
            Assert.That(run.Equipement.Portes, Is.Not.Empty, "sans équipement, la mort ne prouve rien");

            run.Mourir();

            Assert.That(run.Bourse.Cuivre, Is.EqualTo(0));
            Assert.That(run.Equipement.Portes, Is.Empty);
            Assert.That(run.Etat, Is.EqualTo(EtatDeRun.Morte));
            Assert.That(run.Recit.Fin, Is.EqualTo(FinDeRun.Morte));
            Assert.That(run.Recit.BourseFinale, Is.EqualTo(0));
            Assert.Throws<InvalidOperationException>(() => run.Nettoyer(), "une run morte est close");
        }

        // ------------------------------- les erreurs de programmation

        [Test]
        public void UnEmplacementInconnuEstRefuse()
        {
            Scene s = Scene.Armee(Rarete.Commun, 100);

            Assert.Throws<ArgumentException>(() => s.Etal.AVendre("casque"));
            Assert.Throws<ArgumentException>(() => s.Etal.Prix("casque"));
            Assert.Throws<ArgumentException>(() => s.Etal.Laisse("casque"));
            Assert.Throws<ArgumentException>(() => s.Etal.Achete("casque"));
            Assert.Throws<ArgumentException>(() => s.Etal.Acheter("casque", s.Bourse, s.Equipement));
            Assert.Throws<ArgumentException>(() => s.Etal.Reprendre("casque", s.Bourse, s.Equipement));
            Assert.Throws<ArgumentException>(() => s.Etal.Acheter(null!, s.Bourse, s.Equipement));
        }

        [Test]
        public void UnEquipementDUnAutreButinEstRefuse()
        {
            Scene s = Scene.Armee(Rarete.Commun, 100);
            var etranger = new Equipement(ButinDEssai());
            Etat avant = s.Etat();

            Assert.Throws<ArgumentException>(() => s.Etal.Acheter("arme", s.Bourse, etranger));
            Assert.Throws<ArgumentException>(() => s.Etal.Reprendre("arme", s.Bourse, etranger));

            s.Etat().DoitEtreComme(avant, "après un équipement étranger");
            Assert.That(etranger.Portes, Is.Empty);
        }

        [Test]
        public void UneBourseOuUnEquipementNulsSontRefuses()
        {
            Scene s = Scene.Armee(Rarete.Commun, 100);

            Assert.Throws<ArgumentNullException>(() => s.Etal.Acheter("arme", null!, s.Equipement));
            Assert.Throws<ArgumentNullException>(() => s.Etal.Acheter("arme", s.Bourse, null!));
            Assert.Throws<ArgumentNullException>(() => s.Etal.Reprendre("arme", null!, s.Equipement));
            Assert.Throws<ArgumentNullException>(() => s.Etal.Reprendre("arme", s.Bourse, null!));
        }
    }
}
