using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les réglages de l'ambiance livrés sont entièrement réglés, leurs teintes de section couvrent toutes les sections du
    // morceau du boss, l'amplitude accentuée du battement reste sous son plafond, et aucune de leurs couleurs ne se lit
    // comme le danger. Chaque refus de `Fautes()` est prouvé sur une copie de l'asset, qui nomme le champ fautif ; la
    // famille du danger est prouvée capable de voir une teinte de la couleur du danger.
    public class ReglagesDeLAmbianceTests
    {
        public const string CHEMIN_DES_REGLAGES = "Assets/Larsen/Ambiance/ReglagesDeLAmbiance.asset";

        public static ReglagesDeLAmbiance ReglagesLivres()
        {
            var reglages = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(CHEMIN_DES_REGLAGES);
            Assert.That(reglages, Is.Not.Null, "les réglages de l'ambiance ne sont pas à " + CHEMIN_DES_REGLAGES);
            return reglages;
        }

        // Toutes les couleurs que l'asset peut montrer : les quatre de chaque ambiance, puis chaque teinte de section.
        static List<(string ou, Color couleur)> CouleursDe(ReglagesDeLAmbiance reglages)
        {
            var lues = new List<(string ou, Color couleur)>();
            foreach (var (nom, ambiance) in new[] { ("salle", reglages.salle), ("halte", reglages.halte), ("boss", reglages.boss) })
            {
                lues.Add((nom + " couleurDeLaLumiere", ambiance.couleurDeLaLumiere));
                lues.Add((nom + " couleurAmbiante", ambiance.couleurAmbiante));
                lues.Add((nom + " lueurDuDecor", ambiance.lueurDuDecor));
            }
            for (int i = 0; i < reglages.teintesDesSections.Length; i++)
                lues.Add(("teintesDesSections[" + i + "]", reglages.teintesDesSections[i]));
            return lues;
        }

        static List<string> DansLaFamilleDuDanger(IEnumerable<(string ou, Color couleur)> couleurs, Color danger) =>
            couleurs.Where(c => CouleurDuDangerTests.DansLaFamilleDuDanger(c.couleur, danger)).Select(c => c.ou).ToList();

        // Une copie de l'asset, que le test abîme puis détruit.
        static void SurUneCopie(Action<ReglagesDeLAmbiance> abimer, Action<ReglagesDeLAmbiance> verifier)
        {
            var copie = Object.Instantiate(ReglagesLivres());
            try
            {
                abimer(copie);
                verifier(copie);
            }
            finally
            {
                Object.DestroyImmediate(copie);
            }
        }

        [Test]
        public void LesReglagesLivresSeChargentEtSontEntierementRegles()
        {
            var reglages = ReglagesLivres();
            var fautes = reglages.Fautes();
            Assert.That(fautes, Is.Empty, "les réglages de l'ambiance livrés ont des fautes :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void IlYAUneTeinteParSectionDuMorceauDuBoss()
        {
            var morceau = AssetDatabase.LoadAssetAtPath<ReglagesDuMorceauEnSections>(SectionsEnSceneTests.CHEMIN_DU_BOSS);
            Assert.That(morceau, Is.Not.Null, "le morceau du boss n'est pas à " + SectionsEnSceneTests.CHEMIN_DU_BOSS);
            Assert.That(morceau.sections, Is.Not.Null.And.Not.Empty, "le morceau du boss n'a aucune section : le contrôle ne prouve rien");
            var reglages = ReglagesLivres();
            Assert.That(reglages.teintesDesSections, Has.Length.EqualTo(morceau.sections.Length),
                "il faut une teinte par section du morceau du boss (" + morceau.sections.Length + ")");
        }

        [Test]
        public void LAmplitudeAccentueeResteSousLePlafond()
        {
            var reglages = ReglagesLivres();
            float accentuee = reglages.amplitudeDuBattement * (1 + reglages.accentDeLaMesure);
            Assert.That(reglages.amplitudeDuBattement, Is.GreaterThan(0), "le battement n'a pas d'amplitude : le contrôle ne prouve rien");
            Assert.That(accentuee, Is.LessThanOrEqualTo(reglages.amplitudeMaximale),
                "l'amplitude accentuée " + accentuee + " dépasse amplitudeMaximale " + reglages.amplitudeMaximale);
        }

        // Un refus : ce que le test abîme dans la copie, et le champ que la phrase de la faute doit nommer.
        static IEnumerable<TestCaseData> Refus()
        {
            var sansAlpha = new Color(1, 1, 1, 0);
            Action<ReglagesDeLAmbiance> a;

            a = r => r.salle = null;
            yield return new TestCaseData(a, "salle").SetName("Refus_ambiance_salle_absente");
            a = r => r.halte = null;
            yield return new TestCaseData(a, "halte").SetName("Refus_ambiance_halte_absente");
            a = r => r.boss = null;
            yield return new TestCaseData(a, "boss").SetName("Refus_ambiance_boss_absente");

            a = r => r.salle.couleurDeLaLumiere = sansAlpha;
            yield return new TestCaseData(a, "couleurDeLaLumiere").SetName("Refus_couleur_de_la_lumiere_non_reglee");
            a = r => r.halte.couleurAmbiante = sansAlpha;
            yield return new TestCaseData(a, "couleurAmbiante").SetName("Refus_couleur_ambiante_non_reglee");
            a = r => r.boss.lueurDuDecor = sansAlpha;
            yield return new TestCaseData(a, "lueurDuDecor").SetName("Refus_lueur_du_decor_non_reglee");
            a = r => r.salle.intensiteDeLaLumiere = 0;
            yield return new TestCaseData(a, "intensiteDeLaLumiere").SetName("Refus_intensite_a_zero");
            a = r => r.boss.intensiteDeLaLumiere = -1;
            yield return new TestCaseData(a, "intensiteDeLaLumiere").SetName("Refus_intensite_negative");

            a = r => r.teintesDesSections = null;
            yield return new TestCaseData(a, "teintesDesSections").SetName("Refus_teintes_nulles");
            a = r => r.teintesDesSections = new Color[0];
            yield return new TestCaseData(a, "teintesDesSections").SetName("Refus_teintes_vides");
            a = r => r.teintesDesSections[r.teintesDesSections.Length - 1] = sansAlpha;
            yield return new TestCaseData(a, "teintesDesSections").SetName("Refus_teinte_non_reglee");

            a = r => r.dureeDuFondu = 0;
            yield return new TestCaseData(a, "dureeDuFondu").SetName("Refus_fondu_a_zero");
            a = r => r.amplitudeDuBattement = 0;
            yield return new TestCaseData(a, "amplitudeDuBattement").SetName("Refus_amplitude_a_zero");
            a = r => r.dureeDuBattement = 0;
            yield return new TestCaseData(a, "dureeDuBattement").SetName("Refus_duree_du_battement_a_zero");
            a = r => r.dureeDuBattement = 1 + r.dureeDuBattement;
            yield return new TestCaseData(a, "dureeDuBattement").SetName("Refus_duree_du_battement_au_dela_de_un");
            a = r => r.accentDeLaMesure = -r.amplitudeDuBattement;
            yield return new TestCaseData(a, "accentDeLaMesure").SetName("Refus_accent_negatif");
            a = r => r.amplitudeMaximale = 0;
            yield return new TestCaseData(a, "amplitudeMaximale").SetName("Refus_plafond_a_zero");
            a = r => r.accentDeLaMesure = r.amplitudeMaximale / r.amplitudeDuBattement;
            yield return new TestCaseData(a, "amplitudeMaximale").SetName("Refus_amplitude_accentuee_au_dela_du_plafond");
            a = r => r.contrasteMinimalDuDanger = 1;
            yield return new TestCaseData(a, "contrasteMinimalDuDanger").SetName("Refus_contraste_de_un");
            a = r => r.contrasteMinimalDuDanger = 0;
            yield return new TestCaseData(a, "contrasteMinimalDuDanger").SetName("Refus_contraste_a_zero");
            a = r => r.contrasteMinimalDesCorps = 1;
            yield return new TestCaseData(a, "contrasteMinimalDesCorps").SetName("Refus_contraste_des_corps_de_un");
            a = r => r.contrasteMinimalDesCorps = 0;
            yield return new TestCaseData(a, "contrasteMinimalDesCorps").SetName("Refus_contraste_des_corps_a_zero");

            a = r => r.salle.intensiteDeLaLumiere = float.NaN;
            yield return new TestCaseData(a, "intensiteDeLaLumiere").SetName("Refus_NaN_intensite");
            a = r => r.dureeDuFondu = float.NaN;
            yield return new TestCaseData(a, "dureeDuFondu").SetName("Refus_NaN_fondu");
            a = r => r.amplitudeDuBattement = float.NaN;
            yield return new TestCaseData(a, "amplitudeDuBattement").SetName("Refus_NaN_amplitude");
            a = r => r.dureeDuBattement = float.NaN;
            yield return new TestCaseData(a, "dureeDuBattement").SetName("Refus_NaN_duree_du_battement");
            a = r => r.accentDeLaMesure = float.NaN;
            yield return new TestCaseData(a, "accentDeLaMesure").SetName("Refus_NaN_accent");
            a = r => r.amplitudeMaximale = float.NaN;
            yield return new TestCaseData(a, "amplitudeMaximale").SetName("Refus_NaN_plafond");
            a = r => r.contrasteMinimalDuDanger = float.NaN;
            yield return new TestCaseData(a, "contrasteMinimalDuDanger").SetName("Refus_NaN_contraste");
            a = r => r.contrasteMinimalDesCorps = float.NaN;
            yield return new TestCaseData(a, "contrasteMinimalDesCorps").SetName("Refus_NaN_contraste_des_corps");
        }

        [TestCaseSource(nameof(Refus))]
        public void UneFauteEstRefuseeEtNommeSonChamp(Action<ReglagesDeLAmbiance> abimer, string champ)
        {
            SurUneCopie(abimer, copie =>
            {
                var fautes = copie.Fautes();
                Assert.That(fautes, Is.Not.Empty, "la copie abîmée (" + champ + ") n'est pas refusée");
                Assert.That(fautes.Any(f => f.Contains(champ)), Is.True,
                    "aucune faute ne nomme « " + champ + " » :\n" + string.Join("\n", fautes));
            });
        }

        // Un zéro d'accent est une valeur permise : aucun accent, donc aucune faute.
        [Test]
        public void UnAccentDeZeroEstPermis()
        {
            SurUneCopie(r => r.accentDeLaMesure = 0, copie =>
                Assert.That(copie.Fautes(), Is.Empty, "un accent de 0 doit être permis"));
        }

        [Test]
        public void AucuneCouleurDeLAmbianceNEstDeLaFamilleDuDanger()
        {
            var reglages = ReglagesLivres();
            var lues = CouleursDe(reglages);
            Assert.That(lues, Has.Count.EqualTo(3 * 3 + reglages.teintesDesSections.Length),
                "le parcours ne lit pas toutes les couleurs de l'asset : il ne prouve rien");
            Assert.That(lues.Select(c => c.couleur.a), Is.All.GreaterThan(0f), "une couleur de l'ambiance est transparente : le contrôle ne prouve rien");
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            var dedans = DansLaFamilleDuDanger(lues, danger);
            Assert.That(dedans, Is.Empty, "des couleurs de l'ambiance se lisent comme le danger :\n" + string.Join("\n", dedans));
        }

        // Le contrôle sait échouer : une teinte rendue de la couleur du danger est vue, quelle que soit celle qu'on abîme.
        [Test]
        public void UneTeinteDuDangerSeraitVue()
        {
            var duDanger = CouleurDuDangerTests.UneCouleurDeLaFamille();
            var danger = CouleurDuDangerTests.CouleurDuDanger();
            SurUneCopie(r =>
            {
                for (int i = 0; i < r.teintesDesSections.Length; i++) r.teintesDesSections[i] = duDanger;
                r.salle.couleurDeLaLumiere = duDanger;
                r.halte.couleurAmbiante = duDanger;
                r.boss.lueurDuDecor = duDanger;
            }, copie =>
            {
                var lues = CouleursDe(copie);
                var dedans = DansLaFamilleDuDanger(lues, danger);
                Assert.That(dedans, Has.Count.EqualTo(copie.teintesDesSections.Length + 3), "une teinte de la couleur du danger n'est pas vue comme le danger");
                Assert.That(dedans, Has.Member("salle couleurDeLaLumiere").And.Member("teintesDesSections[0]"));
            });
        }
    }
}
