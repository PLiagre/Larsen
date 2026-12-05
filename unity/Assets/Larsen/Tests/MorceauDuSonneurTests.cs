using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le morceau du boss des Orgues, le sonneur : sa recette est acceptée par le cœur aux deux fréquences courantes,
    // ses quatre sections se reconnaissent aux tambours seuls, entre elles et face à celles du premier boss, et ses
    // volumes tiennent dans la pleine échelle. L'asset livré est lu sans jamais être changé : un contrôle qui doit
    // échouer travaille sur une recette ou sur une copie.
    public class MorceauDuSonneurTests
    {
        public const string CHEMIN_DU_MORCEAU = "Assets/Larsen/Musique/MorceauDuSonneur.asset";
        public static readonly string[] NOMS_DES_SECTIONS = { "couplet", "refrain", "pont", "final" };

        // Le morceau du sonneur livré, lu tel quel : un test qui veut le changer en prend une copie.
        static ReglagesDuMorceauEnSections Livre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(CHEMIN_DU_MORCEAU);
            Assert.That(livre, Is.Not.Null, "le morceau du sonneur n'est pas à " + CHEMIN_DU_MORCEAU);
            return livre;
        }

        // Une copie du morceau du sonneur livré : une scène d'essai qui la joue ne touche pas à l'asset.
        public static ReglagesDuMorceauEnSections SonneurLivre() => Object.Instantiate(Livre());

        // Le morceau du premier boss livré, lu tel quel.
        static ReglagesDuMorceauEnSections PremierBossLivre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(SectionsEnSceneTests.CHEMIN_DU_BOSS);
            Assert.That(livre, Is.Not.Null, "le morceau du premier boss n'est pas à " + SectionsEnSceneTests.CHEMIN_DU_BOSS);
            return livre;
        }

        // Une faute par section du sonneur dont les tambours (grosse caisse, caisse claire, charleston) sont ceux d'une
        // section du premier boss : à l'oreille, on y entendrait la section d'un autre morceau.
        public static List<string> SectionsAuxTamboursDuPremierBoss(ReglagesDuMorceauEnSections sonneur, ReglagesDuMorceauEnSections premier)
        {
            var fautes = new List<string>();
            foreach (var s in sonneur.sections)
                foreach (var p in premier.sections)
                    if (s.grosseCaisse == p.grosseCaisse && s.caisseClaire == p.caisseClaire && s.charleston == p.charleston)
                        fautes.Add("la section « " + s.nom + " » du sonneur a les tambours de la section « " + p.nom + " » du premier boss");
            return fautes;
        }

        // ------------------------------- l'asset livré

        [Test]
        public void LeMorceauDuSonneurEstEntierementRegle()
        {
            var asset = Livre();
            var champs = typeof(ReglagesDuMorceauEnSections).GetFields(BindingFlags.Public | BindingFlags.Instance)
                .Where(f => f.FieldType == typeof(float) || f.FieldType == typeof(int)).ToList();
            Assert.That(champs, Is.Not.Empty, "aucun champ lu : le contrôle ne prouve rien");
            var nonRegles = champs.Where(f => !(Convert.ToDouble(f.GetValue(asset)) > 0)).Select(f => f.Name).ToList();
            Assert.That(nonRegles, Is.Empty, "champs à 0 ou négatifs, donc non réglés : " + string.Join(", ", nonRegles));

            Assert.That(asset.tempo, Is.EqualTo(125f), "le sonneur joue à 125 battements par minute");
            Assert.That(asset.tempsParMesure, Is.EqualTo(4));
            Assert.That(asset.mesuresParSection, Is.EqualTo(4));
            Assert.That(asset.sections.Select(s => s.nom), Is.EqualTo(NOMS_DES_SECTIONS));
            foreach (var section in asset.sections)
            {
                Assert.That(section.grosseCaisse, Is.Not.Null.And.Not.Empty, "la grosse caisse de « " + section.nom + " » n'a pas de motif");
                Assert.That(section.caisseClaire, Is.Not.Null.And.Not.Empty, "la caisse claire de « " + section.nom + " » n'a pas de motif");
                Assert.That(section.charleston, Is.Not.Null.And.Not.Empty, "le charleston de « " + section.nom + " » n'a pas de motif");
                Assert.That(section.fondamentales, Is.Not.Null.And.Not.Empty, "« " + section.nom + " » n'a aucune fondamentale");
                Assert.That(asset.mesuresParSection % section.fondamentales.Length, Is.EqualTo(0),
                    "les fondamentales de « " + section.nom + " » ne divisent pas les mesures de la section");
            }
        }

        // Les quatre sections se fabriquent aux deux fréquences courantes, aucune couche muette, et se reconnaissent aux
        // tambours seuls : leurs percussions, le chant ôté, diffèrent deux à deux, comme leurs motifs.
        [TestCase(48000)]
        [TestCase(44100)]
        public void LeMorceauDuSonneurSeFabriqueEtSesSectionsSeReconnaissentAuxTamboursSeuls(int frequence)
        {
            var asset = Livre();
            var morceau = MorceauEnSections.Fabriquer(asset.Recette(), frequence);
            Assert.That(morceau.Carte.Tempo, Is.EqualTo(125.0));
            Assert.That(morceau.EchantillonsParTemps * 125, Is.EqualTo(60L * frequence), "un temps fait un nombre entier d'échantillons");
            Assert.That(morceau.EchantillonsParTemps % 2, Is.EqualTo(0), "et un nombre pair");
            Assert.That(morceau.Sections, Has.Count.EqualTo(NOMS_DES_SECTIONS.Length));
            foreach (var section in morceau.Sections)
                Assert.That(section.Pistes.Couches.Select(p => p.Max(x => Math.Abs(x))), Is.All.GreaterThan(0f), "une couche de « " + section.Nom + " » est muette");

            var recette = asset.Recette();
            recette.VolumeDuChant = 0;
            var tambours = MorceauEnSections.Fabriquer(recette, frequence);
            for (int a = 0; a < tambours.Sections.Count; a++)
                for (int b = a + 1; b < tambours.Sections.Count; b++)
                {
                    var sa = asset.sections[a];
                    var sb = asset.sections[b];
                    Assert.That(sa.grosseCaisse + sa.caisseClaire + sa.charleston, Is.Not.EqualTo(sb.grosseCaisse + sb.caisseClaire + sb.charleston));
                    Assert.That(tambours.Sections[a].Pistes.Couches[0], Is.Not.EqualTo(tambours.Sections[b].Pistes.Couches[0]),
                        "« " + tambours.Sections[a].Nom + " » et « " + tambours.Sections[b].Nom + " » se confondent aux tambours seuls");
                }
        }

        // Le rouge : une section qui reprend les tambours d'une autre est refusée par le cœur, alors que la recette
        // livrée, elle, se fabrique. Sans ce premier contrôle, le refus ne prouverait rien.
        [Test]
        public void UneSectionAuxTamboursDUneAutreEstRefuseeParLeCoeur()
        {
            var recette = Livre().Recette();
            Assert.That(() => { MorceauEnSections.Fabriquer(recette, 48000); }, Throws.Nothing, "la recette livrée est refusée");

            var sections = recette.Sections.ToArray();
            var premiere = sections[0];
            sections[1] = new RecetteDUneSection
            {
                Nom = sections[1].Nom,
                GrosseCaisse = premiere.GrosseCaisse,
                CaisseClaire = premiere.CaisseClaire,
                Charleston = premiere.Charleston,
                Fondamentales = sections[1].Fondamentales,
            };
            recette.Sections = sections;

            Assert.That(() => { MorceauEnSections.Fabriquer(recette, 48000); },
                Throws.InstanceOf<ArgumentException>().And.Message.Contains("mêmes tambours"),
                "le cœur accepte deux sections aux mêmes tambours");
        }

        // ------------------------------- face au premier boss

        [Test]
        public void AucuneSectionNALesTamboursDUneSectionDuPremierBoss()
        {
            var premier = PremierBossLivre();
            Assert.That(premier.sections, Has.Length.EqualTo(4), "le premier boss n'a pas ses quatre sections : le contrôle ne prouve rien");
            Assert.That(premier.sections.Select(s => s.grosseCaisse + s.caisseClaire + s.charleston), Is.All.Not.Empty);

            var fautes = SectionsAuxTamboursDuPremierBoss(Livre(), premier);
            Assert.That(fautes, Is.Empty, string.Join(" ; ", fautes));
        }

        // Le rouge du contrôle précédent : une copie du sonneur dont la section « pont » prend les tambours de la
        // première section du premier boss est vue, une seule fois. L'asset livré n'est pas touché.
        [Test]
        public void UneSectionAuxTamboursDuPremierBossEstVue()
        {
            var premier = PremierBossLivre();
            var copie = Object.Instantiate(Livre());
            try
            {
                Assert.That(SectionsAuxTamboursDuPremierBoss(copie, premier), Is.Empty, "la copie du sonneur n'est pas propre au départ");

                var sections = (ReglagesDuMorceauEnSections.Section[])copie.sections.Clone();
                var remplacee = sections[2];
                var reprise = premier.sections[0];
                sections[2] = new ReglagesDuMorceauEnSections.Section
                {
                    nom = remplacee.nom,
                    grosseCaisse = reprise.grosseCaisse,
                    caisseClaire = reprise.caisseClaire,
                    charleston = reprise.charleston,
                    fondamentales = remplacee.fondamentales,
                };
                copie.sections = sections;

                var fautes = SectionsAuxTamboursDuPremierBoss(copie, premier);
                Assert.That(fautes, Has.Count.EqualTo(1), "la section reprise n'est pas vue exactement une fois : " + string.Join(" ; ", fautes));
                Assert.That(fautes[0], Does.Contain("« " + remplacee.nom + " » du sonneur"));
                Assert.That(fautes[0], Does.Contain("« " + reprise.nom + " » du premier boss"));
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        // ------------------------------- les volumes

        [Test]
        public void LaSommeDesVolumesNeDepassePasUn()
        {
            var a = Livre();
            float somme = a.volumeDeLaGrosseCaisse + a.volumeDeLaCaisseClaire + a.volumeDuCharleston
                + a.volumeDuChant + a.volumeDeLaBasse + a.volumeDesGuitares + a.volumeDesChoeurs;
            Assert.That(somme, Is.GreaterThan(0f));
            Assert.That(somme, Is.LessThanOrEqualTo(1f), "les volumes font " + somme + " ensemble : au-delà de 1, le son sature");
        }
    }
}
