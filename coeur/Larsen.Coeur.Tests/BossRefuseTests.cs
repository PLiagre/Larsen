using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Le fichier de boss se lit : ses attaques et leur annonce, ses phases dans l'ordre avec leur vie, leur cycle et
    /// leurs coups, le renvoi et l'étourdissement. Un fichier faux est refusé à la lecture, avec sa raison et sa ligne
    /// (-1 quand aucune ligne n'est en cause) ; il n'est jamais corrigé en silence.
    /// </summary>
    public class BossRefuseTests
    {
        // Un fichier valide : deux attaques, le renvoi et l'étourdissement, puis deux phases, une ligne chacun.
        internal const string Valide =
            "attaque frappe annonce 2\n" +
            "attaque onde annonce 4\n" +
            "renvoi 40\n" +
            "etourdissement 2\n" +
            "phase couplet vie 250 cycle 8 : frappe@3 frappe@7\n" +
            "phase final vie 350 cycle 4 : onde@1 frappe@3\n";

        private static string CheminDuBossDEssai => Path.Combine(DossierDuCoeur.Racine(), "boss", "essai.txt");

        // Le fichier valide, sa ligne `numero` (à partir de 1) remplacée par `texte`.
        private static string Avec(int numero, string texte)
        {
            List<string> lignes = Valide.Split('\n').ToList();
            lignes[numero - 1] = texte;
            return string.Join("\n", lignes);
        }

        private static BossRefuse Refus(
            string texte, IReadOnlyCollection<string>? sectionsConnues = null, IReadOnlyCollection<string>? attaquesConnues = null) =>
            Assert.Throws<BossRefuse>(() => PlanDuBoss.Lire(texte, sectionsConnues, attaquesConnues))!;

        // ------------------------------- la lecture

        private static void LeFichierValideEstLu(PlanDuBoss plan)
        {
            Assert.That(plan.Attaques.Select(a => a.Nom), Is.EqualTo(new[] { "frappe", "onde" }));
            Assert.That(plan.Attaques.Select(a => a.Annonce), Is.EqualTo(new[] { 2, 4 }));
            Assert.That(plan.Attaques.Select(a => a.Ligne), Is.EqualTo(new[] { 1, 2 }));
            Assert.That(plan.Attaque("onde").Annonce, Is.EqualTo(4));
            Assert.That(plan.Renvoi, Is.EqualTo(40));
            Assert.That(plan.Etourdissement, Is.EqualTo(2));

            Assert.That(plan.Phases, Has.Count.EqualTo(2));
            Assert.That(plan.Phases[0].Section, Is.EqualTo("couplet"));
            Assert.That(plan.Phases[0].Vie, Is.EqualTo(250));
            Assert.That(plan.Phases[0].Cycle, Is.EqualTo(8));
            Assert.That(plan.Phases[0].Ligne, Is.EqualTo(5));
            Assert.That(plan.Phases[0].Coups, Is.EqualTo(new[] { new CoupDuBoss("frappe", 3), new CoupDuBoss("frappe", 7) }));
            Assert.That(plan.Phases[1].Section, Is.EqualTo("final"));
            Assert.That(plan.Phases[1].Vie, Is.EqualTo(350));
            Assert.That(plan.Phases[1].Cycle, Is.EqualTo(4));
            Assert.That(plan.Phases[1].Ligne, Is.EqualTo(6));
            Assert.That(plan.Phases[1].Coups, Is.EqualTo(new[] { new CoupDuBoss("onde", 1), new CoupDuBoss("frappe", 3) }));
            Assert.That(plan.VieTotale, Is.EqualTo(600));
        }

        [Test]
        public void LeFichierValideSeLit()
        {
            LeFichierValideEstLu(PlanDuBoss.Lire(Valide));
        }

        [Test]
        public void LeFichierValideSeLitAvecLesListesDuJeu()
        {
            LeFichierValideEstLu(PlanDuBoss.Lire(
                Valide, new[] { "couplet", "refrain", "pont", "final" }, new[] { "frappe", "salve", "onde" }));
        }

        [Test]
        public void LeFichierDEssaiJoueQuatrePhasesEtTroisAttaques()
        {
            PlanDuBoss plan = PlanDuBoss.LireFichier(
                CheminDuBossDEssai, new[] { "couplet", "refrain", "pont", "final" }, new[] { "frappe", "salve", "onde" });

            Assert.That(plan.Phases.Select(p => p.Section), Is.EqualTo(new[] { "couplet", "refrain", "pont", "final" }));
            Assert.That(plan.Attaques.Select(a => a.Nom), Is.EqualTo(new[] { "frappe", "salve", "onde" }));
            Assert.That(plan.Renvoi, Is.EqualTo(40));
            Assert.That(plan.Etourdissement, Is.EqualTo(2));
            foreach (PhaseDuBoss phase in plan.Phases)
            {
                Assert.That(phase.Coups, Is.Not.Empty, $"la phase de la ligne {phase.Ligne}");
                Assert.That(phase.Coups.All(c => c.Temps >= 0 && c.Temps < phase.Cycle), Is.True, $"la phase de la ligne {phase.Ligne}");
            }
            Assert.That(plan.VieTotale, Is.EqualTo(plan.Phases.Sum(p => p.Vie)));
        }

        [Test]
        public void LeFormatAccepteLaMarqueDOrdreLesFinsDeLigneWindowsLesCommentairesEtNImporteQuelOrdre()
        {
            string texte = "﻿# en tête\r\n" +
                           "phase couplet vie 100 cycle 4 : onde@1   # un commentaire\r\n" +
                           "etourdissement 2\r\n\r\n" +
                           "attaque onde annonce 3\r\n" +
                           "renvoi 40\r\n";

            PlanDuBoss plan = PlanDuBoss.Lire(texte);

            Assert.That(plan.Phases, Has.Count.EqualTo(1));
            Assert.That(plan.Phases[0].Ligne, Is.EqualTo(2));
            Assert.That(plan.Phases[0].Coups, Is.EqualTo(new[] { new CoupDuBoss("onde", 1) }));
            Assert.That(plan.Attaque("onde").Annonce, Is.EqualTo(3), "une attaque peut être déclarée après la phase qui la joue");
            Assert.That(plan.Attaque("onde").Ligne, Is.EqualTo(5));
            Assert.That(plan.Renvoi, Is.EqualTo(40));
            Assert.That(plan.Etourdissement, Is.EqualTo(2));
        }

        [Test]
        public void LeFormatAccepteLaMarqueDOrdreEtLesFinsDeLigneWindowsDuFichierValide()
        {
            PlanDuBoss plan = PlanDuBoss.Lire("﻿" + Valide.Replace("\n", "\r\n"));

            LeFichierValideEstLu(plan);
        }

        [Test]
        public void UnRenvoiEtUnEtourdissementNulsSontPermis()
        {
            PlanDuBoss plan = PlanDuBoss.Lire(Avec(3, "renvoi 0").Replace("etourdissement 2", "etourdissement 0"));

            Assert.That(plan.Renvoi, Is.EqualTo(0));
            Assert.That(plan.Etourdissement, Is.EqualTo(0));
        }

        [Test]
        public void UnCoupAuPremierTempsEtAuDernierTempsDuCycleEstLu()
        {
            PlanDuBoss plan = PlanDuBoss.Lire(Avec(6, "phase final vie 350 cycle 4 : onde@0 onde@3"));

            Assert.That(plan.Phases[1].Coups, Is.EqualTo(new[] { new CoupDuBoss("onde", 0), new CoupDuBoss("onde", 3) }));
        }

        [Test]
        public void UneSectionEtUneAttaqueInconnuesSontLuesQuandLeJeuNeDonnePasSaListe()
        {
            string texte = Avec(2, "attaque dessin annonce 1").Replace("onde@1", "dessin@1").Replace("phase final", "phase inconnue");

            PlanDuBoss plan = PlanDuBoss.Lire(texte, null, null);

            Assert.That(plan.Phases[1].Section, Is.EqualTo("inconnue"));
            Assert.That(plan.Attaque("dessin").Annonce, Is.EqualTo(1));
        }

        [Test]
        public void LaListeDesSectionsNeJugePasLesAttaquesNiLInverse()
        {
            Assert.DoesNotThrow(() => PlanDuBoss.Lire(Valide, new[] { "couplet", "final" }, null));
            Assert.DoesNotThrow(() => PlanDuBoss.Lire(Valide, null, new[] { "frappe", "onde" }));
        }

        // ------------------------------- les refus

        [Test]
        public void UnFichierAbsentEstRefuse()
        {
            string chemin = Path.Combine(DossierDuCoeur.Racine(), "boss", "ce-fichier-n-existe-pas.txt");

            BossRefuse refus = Assert.Throws<BossRefuse>(() => PlanDuBoss.LireFichier(chemin))!;

            Assert.That(refus.Raison, Does.Contain("introuvable"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [TestCase("")]
        [TestCase("   \n\n")]
        [TestCase("# rien que des commentaires\n# et encore\n")]
        public void UnFichierVideEstRefuse(string texte)
        {
            BossRefuse refus = Refus(texte);

            Assert.That(refus.Raison, Does.Contain("vide"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [Test]
        public void UnFichierSansPhaseEstRefuse()
        {
            BossRefuse refus = Refus(Avec(5, "").Replace("phase final vie 350 cycle 4 : onde@1 frappe@3", ""));

            Assert.That(refus.Raison, Does.Contain("aucune phase"));
            Assert.That(refus.Ligne, Is.EqualTo(-1));
        }

        [Test]
        public void UneSectionQueLeMorceauNAPasEstRefusee()
        {
            BossRefuse refus = Refus(Valide, new[] { "couplet", "refrain" });

            Assert.That(refus.Raison, Does.Contain("« final »").And.Contain("pas dans le morceau").And.Contain("couplet, refrain"));
            Assert.That(refus.Ligne, Is.EqualTo(6));
        }

        [Test]
        public void UneAttaqueQueLeJeuNeSaitPasDessinerEstRefusee()
        {
            BossRefuse refus = Refus(Valide, null, new[] { "frappe", "salve" });

            Assert.That(refus.Raison, Does.Contain("« onde »").And.Contain("inconnue du jeu").And.Contain("frappe, salve"));
            Assert.That(refus.Ligne, Is.EqualTo(2));
        }

        [Test]
        public void LeMessageDitLaLigneEtLaRaison()
        {
            BossRefuse refus = Refus(Avec(5, "phase couplet vie 0 cycle 8 : frappe@3"));

            Assert.That(refus.Message, Does.Contain("ligne 5").And.Contain(refus.Raison));
        }

        [Test]
        public void UneAttaqueDeclareeApresLaPhaseQuiLaJoueEstLue()
        {
            string texte = "phase couplet vie 100 cycle 4 : onde@1\n" +
                           "renvoi 0\n" +
                           "etourdissement 0\n" +
                           "attaque onde annonce 1\n";

            Assert.DoesNotThrow(() => PlanDuBoss.Lire(texte));
        }

        private static IEnumerable<TestCaseData> FichiersFaux()
        {
            // la phase, sa place dans le fichier
            yield return Cas(Avec(6, "phase couplet vie 350 cycle 4 : onde@1"), 6, "couplet", "deux fois", "ligne 5").SetName("UnePhaseNommeeDeuxFoisEstRefusee");

            // la clé
            yield return Cas(Valide + "boss 1\n", 7, "« boss »", "inconnue").SetName("UneCleInconnueEstRefusee");
            yield return Cas(Avec(5, "Phase couplet vie 250 cycle 8 : frappe@3 frappe@7"), 5, "« Phase »", "inconnue").SetName("UneCleEnMajusculeEstRefusee");
            yield return Cas(Avec(5, ": frappe@3"), 5, "clé").SetName("UneLigneSansCleEstRefusee");

            // la vie d'une phase
            yield return Cas(Avec(5, "phase couplet vie 0 cycle 8 : frappe@3"), 5, "couplet", "au moins 1").SetName("UneVieNulleEstRefusee");
            yield return Cas(Avec(5, "phase couplet vie -250 cycle 8 : frappe@3"), 5, "couplet", "-250", "au moins 1").SetName("UneVieNegativeEstRefusee");
            yield return Cas(Avec(5, "phase couplet vie 2.5 cycle 8 : frappe@3"), 5, "« 2.5 »", "entier").SetName("UneVieDecimaleEstRefusee");
            yield return Cas(Avec(5, "phase couplet vie beaucoup cycle 8 : frappe@3"), 5, "« beaucoup »", "entier").SetName("UneVieEnLettresEstRefusee");
            yield return Cas(Avec(5, "phase couplet vie 250 vie 100 cycle 8 : frappe@3"), 5, "couplet", "vie", "deux fois").SetName("UneVieDonneeDeuxFoisEstRefusee");
            yield return Cas(Avec(5, "phase couplet cycle 8 vie : frappe@3"), 5, "couplet", "valeur", "vie").SetName("UneVieSansValeurEstRefusee");
            yield return Cas(Avec(5, "phase couplet cycle 8 : frappe@3"), 5, "couplet", "ne donne pas sa vie").SetName("UnePhaseSansVieEstRefusee");

            // le cycle d'une phase
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 0 : frappe@0"), 5, "couplet", "cycle", "au moins 1").SetName("UnCycleANulEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle -8 : frappe@3"), 5, "couplet", "-8", "au moins 1").SetName("UnCycleNegatifEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle huit : frappe@3"), 5, "« huit »", "entier").SetName("UnCycleEnLettresEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 cycle 4 : frappe@3"), 5, "couplet", "cycle", "deux fois").SetName("UnCycleDonneDeuxFoisEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle : frappe@3"), 5, "couplet", "valeur", "cycle").SetName("UnCycleSansValeurEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 : frappe@3"), 5, "couplet", "ne donne pas son cycle").SetName("UnePhaseSansCycleEstRefusee");

            // la forme de la phase
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 frappe@3"), 5, "phase 1", "« : »").SetName("UnePhaseSansDeuxPointsEstRefusee");
            yield return Cas(Avec(5, "phase : frappe@3"), 5, "section").SetName("UnePhaseSansSectionEstRefusee");
            yield return Cas(Avec(5, "phase cou+plet vie 250 cycle 8 : frappe@3"), 5, "« cou+plet »", "mal écrite").SetName("UneSectionMalEcriteEstRefusee");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 durée 3 : frappe@3"), 5, "couplet", "« durée »", "mot inconnu").SetName("UnMotInconnuAvantLesDeuxPointsEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 :"), 5, "couplet", "aucun coup").SetName("UnePhaseSansAucunCoupEstRefusee");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 :   # frappe@3"), 5, "couplet", "aucun coup").SetName("UnePhaseDontLesCoupsSontEnCommentaireEstRefusee");

            // les coups
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@8"), 5, "« frappe@8 »", "hors du cycle", "0 à 7").SetName("UnTempsDeCoupEgalAuCycleEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@3 frappe@20"), 5, "« frappe@20 »", "hors du cycle").SetName("UnTempsDeCoupAuDelaDuCycleEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@-1"), 5, "« frappe@-1 »", "hors du cycle").SetName("UnTempsDeCoupNegatifEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe"), 5, "« frappe »", "mal écrit").SetName("UnCoupSansArobaseEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : @3"), 5, "« @3 »", "mal écrit").SetName("UnCoupSansAttaqueEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@"), 5, "« frappe@ »", "mal écrit").SetName("UnCoupSansTempsEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@3@4"), 5, "« frappe@3@4 »", "mal écrit").SetName("UnCoupAvecDeuxArobasesEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : fra+ppe@3"), 5, "« fra+ppe@3 »", "mal écrit").SetName("UnCoupAuNomMalEcritEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@x"), 5, "« x »", "entier").SetName("UnTempsDeCoupEnLettreEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@2.5"), 5, "« 2.5 »", "entier").SetName("UnTempsDeCoupDecimalEstRefuse");
            yield return Cas(Avec(5, "phase couplet vie 250 cycle 8 : frappe@3 frappe@3"), 5, "« frappe@3 »", "deux fois").SetName("LeMemeCoupEcritDeuxFoisEstRefuse");
            yield return Cas(Avec(6, "phase final vie 350 cycle 4 : onde@1 salve@3"), 6, "« salve »", "final", "déclare").SetName("UnCoupDontLAttaqueNEstDeclareeParAucuneLigneEstRefuse");
            yield return Cas(Avec(2, ""), 6, "« onde »", "final", "déclare").SetName("UneAttaqueRetireeLaissantUnCoupSansDeclarationEstRefusee");

            // les attaques
            yield return Cas(Avec(1, "attaque frappe annonce 0"), 1, "frappe", "au moins 1").SetName("UneAnnonceANulEstRefusee");
            yield return Cas(Avec(1, "attaque frappe annonce -2"), 1, "frappe", "-2", "au moins 1").SetName("UneAnnonceNegativeEstRefusee");
            yield return Cas(Avec(1, "attaque frappe annonce deux"), 1, "« deux »", "entier").SetName("UneAnnonceEnLettresEstRefusee");
            yield return Cas(Avec(1, "attaque frappe annonce 1.5"), 1, "« 1.5 »", "entier").SetName("UneAnnonceDecimaleEstRefusee");
            yield return Cas(Avec(2, "attaque frappe annonce 4"), 2, "« frappe »", "deux fois", "ligne 1").SetName("UneAttaqueDeclareeDeuxFoisEstRefusee");
            yield return Cas(Avec(1, "attaque frappe 2"), 1, "s'écrit", "annonce").SetName("UneAttaqueSansLeMotAnnonceEstRefusee");
            yield return Cas(Avec(1, "attaque frappe delai 2"), 1, "s'écrit", "annonce").SetName("UneAttaqueAvecUnAutreMotQueAnnonceEstRefusee");
            yield return Cas(Avec(1, "attaque frappe annonce 2 3"), 1, "s'écrit", "annonce").SetName("UneAttaqueAvecDesMotsEnTropEstRefusee");
            yield return Cas(Avec(1, "attaque frappe annonce"), 1, "s'écrit", "annonce").SetName("UneAttaqueSansTempsEstRefusee");
            yield return Cas(Avec(1, "attaque"), 1, "s'écrit", "annonce").SetName("UneAttaqueSansRienEstRefusee");
            yield return Cas(Avec(1, "attaque fra+ppe annonce 2"), 1, "« fra+ppe »", "mal écrite").SetName("UneAttaqueAuNomMalEcritEstRefusee");

            // le renvoi
            yield return Cas(Avec(3, ""), -1, "renvoi", "manque").SetName("SansRenvoiLeFichierEstRefuse");
            yield return Cas(Valide + "renvoi 5\n", 7, "renvoi", "deux fois", "ligne 3").SetName("UnRenvoiDonneDeuxFoisEstRefuse");
            yield return Cas(Avec(3, "renvoi -40"), 3, "renvoi", "négatif").SetName("UnRenvoiNegatifEstRefuse");
            yield return Cas(Avec(3, "renvoi 4.5"), 3, "renvoi", "« 4.5 »", "entier").SetName("UnRenvoiDecimalEstRefuse");
            yield return Cas(Avec(3, "renvoi deux"), 3, "renvoi", "« deux »", "entier").SetName("UnRenvoiEnLettresEstRefuse");
            yield return Cas(Avec(3, "renvoi"), 3, "renvoi", "un seul nombre").SetName("UnRenvoiSansValeurEstRefuse");
            yield return Cas(Avec(3, "renvoi 40 50"), 3, "renvoi", "un seul nombre").SetName("UnRenvoiAvecUneValeurDeTropEstRefuse");

            // l'étourdissement
            yield return Cas(Avec(4, ""), -1, "etourdissement", "manque").SetName("SansEtourdissementLeFichierEstRefuse");
            yield return Cas(Valide + "etourdissement 5\n", 7, "etourdissement", "deux fois", "ligne 4").SetName("UnEtourdissementDonneDeuxFoisEstRefuse");
            yield return Cas(Avec(4, "etourdissement -2"), 4, "etourdissement", "négatif").SetName("UnEtourdissementNegatifEstRefuse");
            yield return Cas(Avec(4, "etourdissement 4.5"), 4, "etourdissement", "« 4.5 »", "entier").SetName("UnEtourdissementDecimalEstRefuse");
            yield return Cas(Avec(4, "etourdissement deux"), 4, "etourdissement", "« deux »", "entier").SetName("UnEtourdissementEnLettresEstRefuse");
            yield return Cas(Avec(4, "etourdissement"), 4, "etourdissement", "un seul nombre").SetName("UnEtourdissementSansValeurEstRefuse");
            yield return Cas(Avec(4, "etourdissement 2 3"), 4, "etourdissement", "un seul nombre").SetName("UnEtourdissementAvecUneValeurDeTropEstRefuse");
        }

        private static TestCaseData Cas(string texte, int ligne, params string[] mots) => new TestCaseData(texte, ligne, mots);

        [TestCaseSource(nameof(FichiersFaux))]
        public void UnFichierFauxEstRefuseAvecSaRaisonEtSaLigne(string texte, int ligne, string[] mots)
        {
            BossRefuse refus = Refus(texte);

            foreach (string mot in mots)
            {
                Assert.That(refus.Raison, Does.Contain(mot), $"la raison « {refus.Raison} » ne dit pas « {mot} »");
            }
            Assert.That(refus.Ligne, Is.EqualTo(ligne), refus.Raison);
        }
    }
}
