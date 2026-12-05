using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Larsen.Tests
{
    // Les coups du boss se comptent juste, le héros immobile dans l'arène du boss montée loin de l'arène :
    //   - Un coup « touché » retire au héros les dégâts de son attaque (`degatsDuCoup` des réglages du boss), une seule
    //     fois ; le héros compte autant de coups reçus que de coups « touché », et ne perd rien d'autre. La fonction qui
    //     liste les fautes est pure : un relevé vide, un coup compté deux fois, une frappe qui retire trop, un coup reçu en
    //     trop et un carré décalé d'un temps sont vus fautifs.
    //   - Avec sa vie livrée, le héros immobile perd ses carrés aux frappes que le plan donne après le répit, dans la
    //     première phase, jusqu'à tomber : aux fréquences et aux tampons de la sortie, à des images de 7 à 33 ms, et avec
    //     une image de 2 s qui couvre une frappe et sa résolution.
    //   - L'onde touchée retire ses dégâts une fois ; au final, deux zones qui couvrent le héros ensemble comptent chacune
    //     une fois.
    // Les temps attendus se tirent du plan, des réglages de la salle et des réglages du boss, jamais d'un chiffre du test.
    public class CoupsDuBossTests : BossEnSceneEnEssai
    {
        // Une minute de jeu : le répit, la marche jusqu'au héros et toutes les frappes qui le font tomber y tiennent.
        const double BORNE_DE_LA_CHUTE_S = 60;
        // De quoi voir passer plusieurs cycles d'une phase.
        const double BORNE_D_UNE_PHASE_S = 20;
        // L'image longue : plus que l'annonce d'une frappe et son retard de résolution.
        const double IMAGE_LONGUE_S = 2;

        // Un coup du boss résolu : son attaque, son issue, les temps de sa zone (-1 si aucune zone relevée ne lui
        // correspond), et la vie du héros juste avant et juste après sa résolution.
        public sealed class CoupResolu
        {
            public string Attaque;
            public IssueDuCoup Issue;
            public long Debut = -1;
            public long Frappe = -1;
            public int VieAvant;
            public int VieApres;
        }

        // Ce qu'un combat a fait au héros : les coups résolus dans l'ordre, sa vie au début et à la fin, et les coups qu'il
        // a comptés reçus entre les deux.
        public sealed class ReleveDesCoups
        {
            public readonly List<CoupResolu> Coups = new List<CoupResolu>();
            public int VieAuDepart;
            public int VieALaFin;
            public int CoupsRecus;
        }

        // Les fautes d'un relevé : un coup « touché » qui ne retire pas exactement les dégâts de son attaque (au plus la
        // vie qui reste), une zone résolue plus d'une fois, une vie perdue hors des coups touchés, des coups reçus en nombre
        // différent des coups touchés, et, si `frappesAttendues` est donné, des carrés tombés à d'autres frappes que
        // celles-là. Un relevé sans coup touché est une faute : il ne prouve rien.
        public static List<string> Fautes(ReleveDesCoups releve, IReadOnlyDictionary<string, int> degats, IList<long> frappesAttendues)
        {
            var fautes = new List<string>();
            var touches = releve.Coups.Where(c => c.Issue == IssueDuCoup.Touche).ToList();
            if (touches.Count == 0)
            {
                fautes.Add("aucun coup touché : le relevé ne prouve rien");
                return fautes;
            }
            int perte = 0;
            foreach (var c in touches)
            {
                string ou = c.Attaque + " frappant au temps " + c.Frappe;
                if (c.Frappe < 0) fautes.Add(c.Attaque + " : le coup se résout sans zone relevée");
                if (!degats.TryGetValue(c.Attaque, out int d))
                {
                    fautes.Add(ou + " : l'attaque n'a pas de dégâts dans les réglages du boss");
                    continue;
                }
                int retire = Math.Min(d, c.VieAvant);
                perte += retire;
                if (c.VieAvant - c.VieApres != retire)
                    fautes.Add(ou + " : la vie passe de " + c.VieAvant + " à " + c.VieApres + " au lieu de perdre " + retire);
            }
            foreach (var groupe in releve.Coups.Where(c => c.Frappe >= 0).GroupBy(c => (c.Attaque, c.Debut, c.Frappe)).Where(g => g.Count() > 1))
                fautes.Add(groupe.Key.Attaque + " frappant au temps " + groupe.Key.Frappe + " : le coup se résout " + groupe.Count() + " fois");
            if (releve.VieAuDepart - releve.VieALaFin != perte)
                fautes.Add("le héros perd " + (releve.VieAuDepart - releve.VieALaFin) + " points en tout au lieu de " + perte + ", ceux des coups touchés");
            if (releve.CoupsRecus != touches.Count)
                fautes.Add("le héros compte " + releve.CoupsRecus + " coups reçus pour " + touches.Count + " coups touchés");
            if (frappesAttendues != null)
            {
                var relevees = touches.Select(c => c.Frappe).ToList();
                if (!relevees.SequenceEqual(frappesAttendues))
                    fautes.Add("les carrés tombent aux frappes des temps " + string.Join(", ", relevees) + " au lieu de " + string.Join(", ", frappesAttendues));
            }
            return fautes;
        }

        // Les frappes qui font perdre ses `pointsDeVie` à un héros immobile que chaque coup touche, dans l'ordre : la
        // première annonce commence au temps qui suit `finDuRepit` ; un coup de la première phase frappe aux temps de son
        // cycle, compté depuis `debutDuCycle`, son annonce plus tôt ; les frappes s'ajoutent jusqu'à ce que leurs dégâts
        // couvrent la vie.
        public static List<long> FrappesAttendues(PlanDuBoss plan, long finDuRepit, long debutDuCycle, IReadOnlyDictionary<string, int> degats, int pointsDeVie)
        {
            var frappes = new List<long>();
            var phase = plan.Phases[0];
            if (pointsDeVie <= 0 || phase.Coups.Count == 0) return frappes;
            // Chaque cycle porte au moins un coup, qui retire au moins un point : assez de cycles pour toute la vie.
            long horizon = finDuRepit + 1 + (long)phase.Cycle * pointsDeVie;
            var candidats = new List<(long frappe, int degats)>();
            for (long t = finDuRepit + 1; t <= horizon; t++)
            {
                foreach (var coup in phase.Coups)
                {
                    long frappe = t + plan.Attaque(coup.Attaque).Annonce;
                    if (((frappe - debutDuCycle) % phase.Cycle + phase.Cycle) % phase.Cycle == coup.Temps)
                        candidats.Add((frappe, degats[coup.Attaque]));
                }
            }
            int perdus = 0;
            foreach (var c in candidats.OrderBy(c => c.frappe))
            {
                if (perdus >= pointsDeVie) break;
                frappes.Add(c.frappe);
                perdus += c.degats;
            }
            return frappes;
        }

        ReleveDesCoups releve;
        // Les zones vivantes juste avant l'image en cours : le coup qui se résout en est une.
        readonly List<(string nom, long debut, long frappe)> avant = new List<(string nom, long debut, long frappe)>();
        // Les paires de zones qui ont couvert le héros ensemble, à la fin d'une image.
        readonly HashSet<((string, long, long) a, (string, long, long) b)> ensemble = new HashSet<((string, long, long) a, (string, long, long) b)>();
        int vieConnue;
        int coupsRecusAuDepart;

        static (string nom, long debut, long frappe) Cle(ZoneDuBoss zone) => (zone.Nom, zone.Attaque.Debut, zone.Attaque.Frappe);

        static (string, long, long) Cle(CoupResolu coup) => (coup.Attaque, coup.Debut, coup.Frappe);

        IReadOnlyDictionary<string, int> Degats() => boss.Reglages.attaques.ToDictionary(a => a.nom, a => a.degatsDuCoup);

        static int VieLivree()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre.pointsDeVie, Is.GreaterThan(0), "le héros livré n'a pas de vie : la preuve ne prouve rien");
            return livre.pointsDeVie;
        }

        // Le relevé commence : la vie et les coups reçus d'à présent, et chaque coup résolu du boss.
        void Relever()
        {
            releve = new ReleveDesCoups { VieAuDepart = controle.PointsDeVie };
            coupsRecusAuDepart = controle.CoupsRecus;
            ensemble.Clear();
            boss.UnCoupEstResolu += SurCoupResolu;
        }

        void Clore()
        {
            boss.UnCoupEstResolu -= SurCoupResolu;
            releve.VieALaFin = controle.PointsDeVie;
            releve.CoupsRecus = controle.CoupsRecus - coupsRecusAuDepart;
        }

        // Le coup résolu est une zone vivante avant l'image, de son nom, qui ne l'est plus : la première qui n'a pas déjà
        // été relevée, ou, sinon, une déjà relevée (le coup se résout deux fois).
        void SurCoupResolu(string nom, IssueDuCoup issue)
        {
            var vivantes = boss.Zones.Where(z => z != null).Select(Cle).ToList();
            var parties = avant.Where(c => c.nom == nom && !vivantes.Contains(c)).ToList();
            var dejaRelevees = releve.Coups.Select(Cle).ToList();
            var coup = new CoupResolu { Attaque = nom, Issue = issue, VieAvant = vieConnue, VieApres = controle.PointsDeVie };
            var trouvees = parties.Where(c => !dejaRelevees.Contains(c)).Concat(parties).ToList();
            if (trouvees.Count > 0)
            {
                coup.Debut = trouvees[0].debut;
                coup.Frappe = trouvees[0].frappe;
            }
            releve.Coups.Add(coup);
            vieConnue = controle.PointsDeVie;
        }

        // Une image de `dt` secondes relevée : les zones vivantes et la vie avant, puis les zones qui couvrent le héros
        // ensemble après.
        void ImageRelevee(double dt)
        {
            avant.Clear();
            foreach (var zone in boss.Zones)
                if (zone != null) avant.Add(Cle(zone));
            vieConnue = controle.PointsDeVie;
            Image(dt);
            var ou = controle.transform.position;
            var couvrent = boss.Zones.Where(z => z != null && z.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius)).Select(Cle).ToList();
            for (int i = 0; i < couvrent.Count; i++)
                for (int j = i + 1; j < couvrent.Count; j++)
                    ensemble.Add((couvrent[i], couvrent[j]));
        }

        void JouerEnRelevant(Func<bool> fin, double secondes, string pourquoi)
        {
            for (double joue = 0; !fin();)
            {
                if (!(joue < secondes))
                    Assert.Fail(pourquoi + " en " + secondes + " s de jeu (phase " + (Combat != null ? Combat.Phase : -1) + ", " + ensemble.Count
                        + " paires de zones sur le héros, le héros en " + controle.transform.position + ", le boss en "
                        + (boss.Corps != null ? boss.Corps.transform.position.ToString() : "nulle part") + ")\n" + Dire(releve));
                double dt = ProchaineImage;
                ImageRelevee(dt);
                joue += dt;
            }
        }

        // Le boss marche jusqu'au héros immobile pendant le répit, où rien ne s'annonce : au contact des deux corps, à leurs
        // peaux près, chaque zone posée ensuite le couvre. Les phases passées d'un coup ensuite ne lui laissent plus le temps
        // de marcher.
        void AttendreLeContact()
        {
            float contact = boss.Reglages.rayonDuCorps + controle.Corps.radius;
            float peaux = controle.Corps.skinWidth + boss.Corps.CorpsDuControleur.skinWidth + 0.01f;
            float Distance()
            {
                var d = controle.transform.position - boss.Corps.transform.position;
                d.y = 0;
                return d.magnitude;
            }
            JouerJusqua(() => Distance() <= contact + peaux, 10, "le boss n'arrive pas au contact du héros immobile");
            Assert.That(Combat.CoupsAnnonces, Is.Empty, "un coup s'annonce avant que le boss arrive au contact : le répit ne lui suffit pas");
        }

        string Dire(ReleveDesCoups r) => string.Join("\n", r.Coups.Select(c => c.Attaque + " (frappe " + c.Frappe + ") : " + c.Issue + ", vie " + c.VieAvant + " → " + c.VieApres));

        // Le héros livré, immobile, perd ses carrés aux frappes que le plan donne, et tombe à la dernière.
        void VerifierLesCarres(int vie)
        {
            var debuts = DebutsDesPhases();
            Assert.That(debuts.ContainsKey(0), Is.True, "le boss n'est jamais entré dans sa première phase : le test ne prouve rien");
            var attendues = FrappesAttendues(Plan, boss.FinDuRepit, debuts[0], Degats(), vie);
            TestContext.WriteLine("frappes attendues : " + string.Join(", ", attendues) + "\n" + Dire(releve));
            Assert.That(attendues, Is.Not.Empty, "le plan ne donne aucune frappe : le test ne prouve rien");
            var fautes = Fautes(releve, Degats(), attendues);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes) + "\n" + Dire(releve));
            Assert.That(controle.Tombe, Is.True, "le héros n'est pas tombé à la dernière frappe");
        }

        // ------------------------------- le contrôle

        static CoupResolu Coup(string attaque, long debut, long frappe, int vieAvant, int vieApres) =>
            new CoupResolu { Attaque = attaque, Issue = IssueDuCoup.Touche, Debut = debut, Frappe = frappe, VieAvant = vieAvant, VieApres = vieApres };

        // Le contrôle sait échouer : un relevé vide, un coup compté deux fois, une frappe qui retire deux carrés, un coup
        // reçu en trop, un carré tombé un temps trop tard ; un relevé juste passe.
        [Test]
        public void UnReleveVideOuFausseEstVu()
        {
            var degats = new Dictionary<string, int> { { "frappe", 1 }, { "onde", 2 } };
            var attendues = new List<long> { 15, 19 };
            var juste = new ReleveDesCoups { VieAuDepart = 5, VieALaFin = 3, CoupsRecus = 2, Coups = { Coup("frappe", 13, 15, 5, 4), Coup("frappe", 17, 19, 4, 3) } };
            Assert.That(Fautes(juste, degats, attendues), Is.Empty, "un relevé juste est vu fautif");
            var onde = new ReleveDesCoups { VieAuDepart = 9, VieALaFin = 7, CoupsRecus = 1, Coups = { Coup("onde", 3, 7, 9, 7) } };
            Assert.That(Fautes(onde, degats, null), Is.Empty, "une onde qui retire ses deux points est vue fautive");

            var vide = new ReleveDesCoups { VieAuDepart = 5, VieALaFin = 5 };
            Assert.That(Fautes(vide, degats, attendues), Has.Some.Contains("ne prouve rien"), "un relevé vide passe");

            var deuxFois = new ReleveDesCoups { VieAuDepart = 5, VieALaFin = 2, CoupsRecus = 3, Coups = { Coup("frappe", 13, 15, 5, 4), Coup("frappe", 13, 15, 4, 3), Coup("frappe", 17, 19, 3, 2) } };
            Assert.That(Fautes(deuxFois, degats, null), Has.Some.Contains("se résout 2 fois"), "un coup compté deux fois passe");

            var deuxCarres = new ReleveDesCoups { VieAuDepart = 5, VieALaFin = 2, CoupsRecus = 2, Coups = { Coup("frappe", 13, 15, 5, 3), Coup("frappe", 17, 19, 3, 2) } };
            Assert.That(Fautes(deuxCarres, degats, attendues), Has.Some.Contains("la vie passe de 5 à 3"), "une frappe qui retire deux carrés passe");

            var recuEnTrop = new ReleveDesCoups { VieAuDepart = 5, VieALaFin = 2, CoupsRecus = 3, Coups = { Coup("frappe", 13, 15, 5, 4), Coup("frappe", 17, 19, 4, 3) } };
            var fautes = Fautes(recuEnTrop, degats, attendues);
            Assert.That(fautes, Has.Some.Contains("coups reçus"), "un coup reçu en trop passe");
            Assert.That(fautes, Has.Some.Contains("en tout"), "une vie perdue hors des coups touchés passe");

            var decale = new ReleveDesCoups { VieAuDepart = 5, VieALaFin = 3, CoupsRecus = 2, Coups = { Coup("frappe", 14, 16, 5, 4), Coup("frappe", 17, 19, 4, 3) } };
            Assert.That(Fautes(decale, degats, attendues), Has.Some.Contains("les carrés tombent aux frappes"), "un carré décalé d'un temps passe");
            var manque = new ReleveDesCoups { VieAuDepart = 5, VieALaFin = 4, CoupsRecus = 1, Coups = { Coup("frappe", 13, 15, 5, 4) } };
            Assert.That(Fautes(manque, degats, attendues), Has.Some.Contains("les carrés tombent aux frappes"), "un carré qui manque passe");
        }

        // Le calcul des frappes attendues, sur un plan écrit ici : après un répit qui finit au temps 9, la partition
        // `frappe@3 frappe@7` sur un cycle de 8 et une annonce de 2 frappe aux temps 15, 19, 23, 27 et 31 ; une fin de répit
        // plus tardive repousse la première frappe ; une vie nulle n'attend rien.
        [Test]
        public void LesFrappesAttenduesSeTirentDuPlan()
        {
            var plan = PlanDuBoss.Lire("attaque frappe annonce 2\nattaque onde annonce 4\nrenvoi 40\netourdissement 2\nphase couplet vie 250 cycle 8 : frappe@3 frappe@7\nphase final vie 350 cycle 8 : onde@5\n");
            var degats = new Dictionary<string, int> { { "frappe", 1 }, { "onde", 2 } };
            Assert.That(FrappesAttendues(plan, 9, 0, degats, 5), Is.EqualTo(new long[] { 15, 19, 23, 27, 31 }));
            Assert.That(FrappesAttendues(plan, 9, 0, degats, 1), Is.EqualTo(new long[] { 15 }));
            // Une borne plus tardive décale la première frappe au cycle suivant de la partition.
            Assert.That(FrappesAttendues(plan, 13, 0, degats, 2), Is.EqualTo(new long[] { 19, 23 }));
            Assert.That(FrappesAttendues(plan, 9, 0, degats, 0), Is.Empty);
        }

        // ------------------------------- le combat joué

        // Le héros livré entre dans le cercle, revient à sa place et ne bouge plus : le boss marche jusqu'à lui, et chaque
        // frappe lui éteint un carré, une seule fois, aux temps du plan, jusqu'à la chute.
        [TestCase(48000, 256)]
        [TestCase(48000, 512)]
        [TestCase(48000, 1024)]
        [TestCase(44100, 256)]
        [TestCase(44100, 512)]
        [TestCase(44100, 1024)]
        public void ImmobileFaceAuBossLeHerosPerdChaqueCoupUneFoisAuxFrappesDuPlan(int frequence, int tampon)
        {
            Monter(frequence, tampon);
            int vie = VieLivree();
            reglages.pointsDeVie = vie;
            Assert.That(controle.PointsDeVie, Is.EqualTo(vie));
            Entrer();
            Relever();
            JouerEnRelevant(() => controle.Tombe, BORNE_DE_LA_CHUTE_S, "le boss ne fait pas tomber le héros immobile en une minute de jeu");
            Clore();
            VerifierLesCarres(vie);
        }

        // Une image de deux secondes, posée juste après l'apparition de la zone d'une frappe, couvre la frappe et sa
        // résolution : le coup ne compte qu'une fois, et les carrés tombent toujours aux temps du plan.
        [Test]
        public void UneImageDeDeuxSecondesSurUneFrappeNeCompteLeCoupQuUneFois()
        {
            Monter(48000, 512);
            int vie = VieLivree();
            reglages.pointsDeVie = vie;
            Entrer();
            Relever();
            JouerEnRelevant(() => Zone("frappe") != null, BORNE_DE_LA_CHUTE_S, "aucune frappe n'est annoncée");
            long frappe = Zone("frappe").Attaque.Frappe;
            int resolus = releve.Coups.Count;
            ImageRelevee(IMAGE_LONGUE_S);
            Assert.That(releve.Coups.Skip(resolus).Any(c => c.Frappe == frappe && c.Issue == IssueDuCoup.Touche), Is.True,
                "l'image longue ne couvre pas la frappe du temps " + frappe + " et sa résolution : le test ne prouve rien\n" + Dire(releve));
            JouerEnRelevant(() => controle.Tombe, BORNE_DE_LA_CHUTE_S, "le boss ne fait pas tomber le héros immobile en une minute de jeu");
            Clore();
            VerifierLesCarres(vie);
        }

        // Dans la première phase qui joue l'onde, le héros immobile (à grande vie) reçoit l'onde : elle retire ses dégâts une
        // fois, et chaque autre coup touché retire les siens.
        [Test]
        public void LOndeToucheeRetireSesDegatsUneSeuleFois()
        {
            const string ONDE = "onde";
            Monter();
            int phaseDeLOnde = Enumerable.Range(0, Plan.Phases.Count).Where(p => Plan.Phases[p].Coups.Any(c => c.Attaque == ONDE)).DefaultIfEmpty(-1).First();
            Assert.That(phaseDeLOnde, Is.GreaterThanOrEqualTo(0), "aucune phase du plan ne joue l'onde : le test ne prouve rien");
            Entrer();
            AttendreLeContact();
            AttendreLaPremierePhase();
            while (Combat.Phase < phaseDeLOnde) PasserALaPhaseSuivante();
            Relever();
            JouerEnRelevant(() => releve.Coups.Any(c => c.Attaque == ONDE && c.Issue == IssueDuCoup.Touche), BORNE_D_UNE_PHASE_S,
                "aucune onde ne touche le héros immobile");
            Clore();
            TestContext.WriteLine(Dire(releve));
            var fautes = Fautes(releve, Degats(), null);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes) + "\n" + Dire(releve));
            var onde = releve.Coups.First(c => c.Attaque == ONDE && c.Issue == IssueDuCoup.Touche);
            Assert.That(onde.VieAvant - onde.VieApres, Is.EqualTo(Degats()[ONDE]), "l'onde ne retire pas ses dégâts, une fois");
        }

        // Au final, deux zones couvrent le héros immobile (à grande vie) ensemble : chacune se résout une fois, et retire ses
        // dégâts une fois.
        [Test]
        public void AuFinalDeuxZonesQuiCouvrentLeHerosEnsembleCompentChacuneUneFois()
        {
            Monter();
            Entrer();
            AttendreLeContact();
            AttendreLaPremierePhase();
            while (Combat.Phase < Plan.Phases.Count - 1) PasserALaPhaseSuivante();
            Relever();
            JouerEnRelevant(() => PaireTouchee() != null, BORNE_D_UNE_PHASE_S, "deux zones ne couvrent jamais le héros ensemble pour le toucher toutes deux");
            Clore();
            var paire = PaireTouchee().Value;
            TestContext.WriteLine("ensemble : " + paire.a + " et " + paire.b + "\n" + Dire(releve));
            var fautes = Fautes(releve, Degats(), null);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes) + "\n" + Dire(releve));
            foreach (var cle in new[] { paire.a, paire.b })
            {
                var coups = releve.Coups.Where(c => Cle(c) == cle).ToList();
                Assert.That(coups, Has.Count.EqualTo(1), cle + " ne se résout pas une fois");
                Assert.That(coups[0].VieAvant - coups[0].VieApres, Is.EqualTo(Degats()[cle.Item1]), cle + " ne retire pas ses dégâts, une fois");
            }
        }

        // La première paire de zones qui ont couvert le héros ensemble et l'ont toutes deux touché ; nulle sinon.
        ((string, long, long) a, (string, long, long) b)? PaireTouchee()
        {
            var touchees = releve.Coups.Where(c => c.Issue == IssueDuCoup.Touche).Select(Cle).ToList();
            foreach (var paire in ensemble)
                if (touchees.Contains(paire.a) && touchees.Contains(paire.b)) return paire;
            return null;
        }
    }
}
