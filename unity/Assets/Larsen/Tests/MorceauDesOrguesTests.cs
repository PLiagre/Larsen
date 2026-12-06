using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le morceau du second lieu, les Orgues, en données : une recette (`MorceauDesOrgues.asset`) que le cœur fabrique
    // comme celle du boss, à 44 100 et à 48 000 par seconde. Elle est plus lente que celle des salles et que celle du
    // boss, et ses tambours ne sont ni ceux du morceau des salles (lus dans le cœur, jamais recopiés) ni ceux d'une
    // section du boss. À 101 battements par minute la même recette est refusée, et le tableau de docs/REGLES.md dit
    // l'asset ligne par ligne. Chaque contrôle sait échouer : un tempo qui ne tombe pas juste, des tambours repris des
    // salles ou du boss, un tableau lu face à l'asset d'un autre morceau, une liste d'attaques construite à la main.
    public class MorceauDesOrguesTests
    {
        public const string CHEMIN = "Assets/Larsen/Musique/MorceauDesOrgues.asset";

        const string TITRE_DE_LA_SECTION = "## Le morceau du boss";
        const string TITRE_DU_TABLEAU = "### Le morceau des Orgues";

        // Le tempo que dit la règle des Orgues : la seule valeur de l'asset que ce test redit, pour la garder.
        const float TEMPO_DES_ORGUES = 100f;

        static ReglagesDuMorceauEnSections Livre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN);
            Assert.That(livre, Is.Not.Null, "le morceau des Orgues n'est pas à " + CHEMIN);
            return livre;
        }

        // Une copie des Orgues : un test qui la change ne touche pas à l'asset.
        static ReglagesDuMorceauEnSections CopieDesOrgues() => Object.Instantiate(Livre());

        // Ce que dit d'une section son jeu de tambours seul : les trois motifs, dans l'ordre.
        static string Empreinte(string grosseCaisse, string caisseClaire, string charleston) =>
            grosseCaisse + "|" + caisseClaire + "|" + charleston;

        static string Empreinte(ReglagesDuMorceauEnSections.Section section) =>
            Empreinte(section.grosseCaisse, section.caisseClaire, section.charleston);

        [TestCase(44100, 26460L)]
        [TestCase(48000, 28800L)]
        public void LaRecetteEstFabriqueeParLeCoeur(int frequence, long echantillonsParTemps)
        {
            var asset = Livre();
            Assert.That(asset.tempo, Is.EqualTo(TEMPO_DES_ORGUES), "le tempo des Orgues n'est plus celui que la règle dit");

            MorceauEnSections morceau = null;
            Assert.DoesNotThrow(() => morceau = MorceauEnSections.Fabriquer(asset.Recette(), frequence),
                "le cœur refuse la recette des Orgues à " + frequence + " échantillons par seconde");
            Assert.That(morceau.EchantillonsParTemps, Is.EqualTo(echantillonsParTemps));
            Assert.That(morceau.EchantillonsParTemps % 2, Is.EqualTo(0L), "un temps de nombre impair d'échantillons : la croche ne tomberait pas juste");
            Assert.That(morceau.Sections, Has.Count.EqualTo(1));
            Assert.That(morceau.Sections[0].Nom, Is.EqualTo("orgues"));
            Assert.That(morceau.TempsParMesure, Is.EqualTo(4));
            Assert.That(morceau.MesuresParSection, Is.EqualTo(4));
        }

        [Test]
        public void A101BattementsParMinuteLaMemeRecetteEstRefusee()
        {
            var copie = CopieDesOrgues();
            try
            {
                Assert.DoesNotThrow(() => MorceauEnSections.Fabriquer(copie.Recette(), 48000), "la copie intacte doit se fabriquer : sans cela le refus ne prouve rien");
                copie.tempo = 101f;
                Assert.That(() => MorceauEnSections.Fabriquer(copie.Recette(), 48000), Throws.ArgumentException,
                    "101 battements par minute ne font pas un nombre entier d'échantillons par temps à 48 000 : le cœur doit refuser");
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        [Test]
        public void SesTamboursDifferentDeCeuxDeChaqueSectionDuBoss()
        {
            var orgues = Livre();
            Assert.That(orgues.sections, Is.Not.Null.And.Not.Empty, "les Orgues n'ont aucune section : le contrôle ne prouve rien");
            var boss = SectionsEnSceneTests.BossLivre();
            try
            {
                Assert.That(boss.sections, Is.Not.Null.And.Not.Empty, "le morceau du boss n'a aucune section : le contrôle ne prouve rien");
                foreach (var section in orgues.sections)
                    foreach (var duBoss in boss.sections)
                        Assert.That(Empreinte(section), Is.Not.EqualTo(Empreinte(duBoss)),
                            "la section « " + section.nom + " » a les tambours de la section « " + duBoss.nom + " » du boss");
            }
            finally
            {
                Object.DestroyImmediate(boss);
            }
        }

        // Le contrôle sait échouer : des Orgues dont les tambours sont ceux d'une section du boss ont la même empreinte.
        [Test]
        public void DesOrguesAuxTamboursDUneSectionDuBossSontVues()
        {
            var copie = CopieDesOrgues();
            var boss = SectionsEnSceneTests.BossLivre();
            try
            {
                Assert.That(boss.sections, Is.Not.Null.And.Not.Empty);
                var reprise = boss.sections[0];
                copie.sections = new[]
                {
                    new ReglagesDuMorceauEnSections.Section
                    {
                        nom = "orgues", grosseCaisse = reprise.grosseCaisse, caisseClaire = reprise.caisseClaire,
                        charleston = reprise.charleston, fondamentales = copie.sections[0].fondamentales,
                    },
                };
                Assert.That(Empreinte(copie.sections[0]), Is.EqualTo(Empreinte(reprise)), "l'empreinte ne voit pas deux jeux de tambours égaux");
            }
            finally
            {
                Object.DestroyImmediate(copie);
                Object.DestroyImmediate(boss);
            }
        }

        // Les motifs d'une mesure de croches (une chaîne par tambour : `x` une frappe, `.` un silence) que dit une liste
        // d'attaques : la croche vaut la moitié d'un temps, le rang d'une frappe est sa croche dans la mesure, et le motif
        // d'un instrument est l'union de ses frappes sur toute la boucle.
        public static (string grosseCaisse, string caisseClaire, string charleston) MotifsDesAttaques(
            IEnumerable<Attaque> attaques, long echantillonsParTemps, int tempsParMesure)
        {
            long croche = echantillonsParTemps / 2;
            int croches = 2 * tempsParMesure;
            var grosseCaisse = Enumerable.Repeat(MorceauEnSections.Silence, croches).ToArray();
            var caisseClaire = Enumerable.Repeat(MorceauEnSections.Silence, croches).ToArray();
            var charleston = Enumerable.Repeat(MorceauEnSections.Silence, croches).ToArray();
            foreach (var attaque in attaques)
            {
                int rang = (int)((attaque.Echantillon / croche) % croches);
                switch (attaque.Instrument)
                {
                    case Instrument.GrosseCaisse: grosseCaisse[rang] = MorceauEnSections.Frappe; break;
                    case Instrument.CaisseClaire: caisseClaire[rang] = MorceauEnSections.Frappe; break;
                    case Instrument.Charleston: charleston[rang] = MorceauEnSections.Frappe; break;
                    default: throw new ArgumentException("instrument inconnu : " + attaque.Instrument);
                }
            }
            return (new string(grosseCaisse), new string(caisseClaire), new string(charleston));
        }

        // Une petite liste à la main, à 100 échantillons par temps (une croche de 50), sur des mesures de 4 temps : la
        // frappe de 800 est à la croche 16, donc au rang 0 de la mesure suivante ; celle de 1 000, à la croche 20, au rang 4.
        static readonly Attaque[] ATTAQUES_A_LA_MAIN =
        {
            new Attaque(Instrument.GrosseCaisse, 0), new Attaque(Instrument.GrosseCaisse, 300), new Attaque(Instrument.GrosseCaisse, 800),
            new Attaque(Instrument.CaisseClaire, 200), new Attaque(Instrument.CaisseClaire, 1000),
            new Attaque(Instrument.Charleston, 0), new Attaque(Instrument.Charleston, 100),
            new Attaque(Instrument.Charleston, 250), new Attaque(Instrument.Charleston, 350),
        };

        [Test]
        public void UneListeDAttaquesSeRameneAuxMotifsDUneMesure()
        {
            var (grosseCaisse, caisseClaire, charleston) = MotifsDesAttaques(ATTAQUES_A_LA_MAIN, 100, 4);
            Assert.That(grosseCaisse, Is.EqualTo("x.....x."));
            Assert.That(caisseClaire, Is.EqualTo("....x..."));
            Assert.That(charleston, Is.EqualTo("x.x..x.x"));
        }

        [Test]
        public void UnInstrumentSansAttaqueDonneUnMotifSansFrappe()
        {
            var (grosseCaisse, caisseClaire, charleston) = MotifsDesAttaques(
                new[] { new Attaque(Instrument.GrosseCaisse, 50) }, 100, 4);
            Assert.That(grosseCaisse, Is.EqualTo(".x......"));
            Assert.That(caisseClaire, Is.EqualTo("........"));
            Assert.That(charleston, Is.EqualTo("........"));
        }

        // Les motifs du morceau des salles, lus dans le cœur depuis les réglages livrés : rien n'en est recopié ici.
        static (string grosseCaisse, string caisseClaire, string charleston) MotifsDesSalles()
        {
            var temps = HorlogeDuMorceauTests.ReglagesLivres();
            var couches = CouchesEnSceneTests.CouchesLivrees();
            try
            {
                var salles = MorceauDeSynthese.Fabriquer(temps.Recette(), 48000);
                return MotifsDesAttaques(salles.Attaques, salles.EchantillonsParTemps, couches.tempsParMesure);
            }
            finally
            {
                Object.DestroyImmediate(temps);
                Object.DestroyImmediate(couches);
            }
        }

        [Test]
        public void LesTroisMotifsDuMorceauDesSallesOntChacunUneFrappe()
        {
            var (grosseCaisse, caisseClaire, charleston) = MotifsDesSalles();
            Assert.That(grosseCaisse, Does.Contain(MorceauEnSections.Frappe.ToString()), "la grosse caisse des salles n'a aucune frappe lue : l'échantillon est vide");
            Assert.That(caisseClaire, Does.Contain(MorceauEnSections.Frappe.ToString()), "la caisse claire des salles n'a aucune frappe lue : l'échantillon est vide");
            Assert.That(charleston, Does.Contain(MorceauEnSections.Frappe.ToString()), "le charleston des salles n'a aucune frappe lue : l'échantillon est vide");
        }

        [Test]
        public void SesTamboursDifferentDeCeuxDuMorceauDesSalles()
        {
            var (grosseCaisse, caisseClaire, charleston) = MotifsDesSalles();
            Assert.That(grosseCaisse + caisseClaire + charleston, Does.Contain(MorceauEnSections.Frappe.ToString()), "motifs des salles vides : le contrôle ne prouve rien");
            var orgues = Livre();
            Assert.That(orgues.sections, Is.Not.Null.And.Not.Empty, "les Orgues n'ont aucune section : le contrôle ne prouve rien");
            foreach (var section in orgues.sections)
                Assert.That(Empreinte(section), Is.Not.EqualTo(Empreinte(grosseCaisse, caisseClaire, charleston)),
                    "la section « " + section.nom + " » a les tambours du morceau des salles");
        }

        // Le contrôle sait échouer : des Orgues dont les trois motifs sont ceux des salles ont la même empreinte.
        [Test]
        public void DesOrguesAuxTamboursDesSallesSontVues()
        {
            var (grosseCaisse, caisseClaire, charleston) = MotifsDesSalles();
            var copie = CopieDesOrgues();
            try
            {
                var section = copie.sections[0];
                section.grosseCaisse = grosseCaisse;
                section.caisseClaire = caisseClaire;
                section.charleston = charleston;
                Assert.That(Empreinte(copie.sections[0]), Is.EqualTo(Empreinte(grosseCaisse, caisseClaire, charleston)),
                    "l'empreinte ne voit pas deux jeux de tambours égaux");
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // La sous-section « Le morceau des Orgues » de « Le morceau du boss », lue dans docs/REGLES.md.
        static string SousSectionDuTableau()
        {
            string chemin = ReglesDuHerosTests.CheminDesRegles;
            Assert.That(File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(File.ReadAllText(chemin), TITRE_DE_LA_SECTION);
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « " + TITRE_DE_LA_SECTION + " »");
            string sousSection = ReglesDuHerosTests.SousSection(section, TITRE_DU_TABLEAU);
            Assert.That(sousSection, Is.Not.Null, "la section « Le morceau du boss » n'a pas de sous-section « " + TITRE_DU_TABLEAU + " »");
            return sousSection;
        }

        [Test]
        public void LeTableauDesOrguesEstEgalALAsset()
        {
            var fautes = ReglesDuHerosTests.FautesDuTableauDUnMorceauEnSections(SousSectionDuTableau(), Livre());
            Assert.That(fautes, Is.Empty, "le tableau des Orgues de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        // Le contrôle sait échouer : le tableau des Orgues lu face à l'asset du boss donne des fautes.
        [Test]
        public void LeTableauDesOrguesFaceAuMorceauDuBossDonneDesFautes()
        {
            var boss = SectionsEnSceneTests.BossLivre();
            try
            {
                var fautes = ReglesDuHerosTests.FautesDuTableauDUnMorceauEnSections(SousSectionDuTableau(), boss);
                Assert.That(fautes, Is.Not.Empty, "le tableau des Orgues passe aussi pour le morceau du boss : le contrôle ne distingue pas les morceaux");
            }
            finally
            {
                Object.DestroyImmediate(boss);
            }
        }

        [Test]
        public void UnTableauSansLigneDonneUneFaute()
        {
            Assert.That(ReglesDuHerosTests.FautesDuTableauDUnMorceauEnSections("### Le morceau des Orgues\n", Livre()), Is.Not.Empty,
                "un tableau vide passe : le contrôle ne prouve rien");
        }
    }
}
