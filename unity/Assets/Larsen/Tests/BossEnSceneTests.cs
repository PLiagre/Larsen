using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;

namespace Larsen.Tests
{
    // Le boss en scène, sur une horloge audio qui avance par tampons entiers, lue à des images irrégulières de 7 à 33 ms :
    //   - Deux cents attaques dans chaque phase (la phase atteinte en vidant la part d'avant d'un seul coup) : chacune
    //     frappe sur un temps de la partition de sa phase, compté depuis la mesure où sa section a commencé, s'annonce ses
    //     temps entiers, et sa zone apparaît au plus une image et un tampon après le début de l'annonce, jamais avant, et
    //     est pleine à la frappe. Un relevé vide échoue, et des relevés faussés sont vus.
    //   - Le répit : aucun coup ne frappe avant `tempsAvantLePremierCoup` temps du morceau du boss ; la même scène avec un
    //     répit de trois temps dans la donnée est vue fautive.
    //   - La frappe et la salve visent le héros au début de l'annonce, puis ne bougent plus ; l'onde est centrée sur le boss.
    //   - Le cercle du boss se voit tant que la run n'est pas partie, à la matière froide ; y entrer le cache et retire le
    //     cercle de départ de la salle, qui ne s'ouvre plus jusqu'à sa remise. Le morceau du boss suit l'intensité du combat :
    //     le plan veut les couches qu'elle ouvre, ou la première si le héros est tombé.
    //   - Seules les zones portent la matière du danger : ni le corps, ni le cercle.
    //   - Le boss marche sur le héros à sa vitesse, et s'arrête au contact.
    public class BossEnSceneTests : BossEnSceneEnEssai
    {
        const int ATTAQUES_PAR_PHASE = 200;

        // Ce qu'on a vu d'une attaque : son nom, sa phase, ses temps, l'instant de sa première image visible, et sa part
        // remplie à la première image qui suit sa frappe (-1 si aucune image ne l'a vue frappée).
        public sealed class Releve
        {
            public string Nom;
            public int Phase;
            public long Debut;
            public long Frappe;
            public double InstantDuDebut;
            public double PremiereVue = double.NaN;
            public bool VueAvantSonDebut;
            public float PartALaFrappe = -1;
        }

        // Les fautes d'un relevé contre le plan : une frappe hors de la partition de sa phase (comptée depuis le début de la
        // mesure de la phase), une annonce qui n'a pas ses temps entiers, une zone vue avant son début ou plus de `tolerance`
        // secondes après, une zone qui n'est pas pleine à la frappe. Un relevé vide est une faute : il ne prouve rien.
        public static List<string> Fautes(IList<Releve> releves, PlanDuBoss plan, IDictionary<int, long> debutsDesPhases, double tolerance)
        {
            var fautes = new List<string>();
            if (releves.Count == 0)
            {
                fautes.Add("le relevé est vide : il ne prouve rien");
                return fautes;
            }
            foreach (var r in releves)
            {
                string ou = r.Nom + " frappant au temps " + r.Frappe + " (phase " + r.Phase + ")";
                var phase = plan.Phases[r.Phase];
                long temps = ((r.Frappe - debutsDesPhases[r.Phase]) % phase.Cycle + phase.Cycle) % phase.Cycle;
                if (!phase.Coups.Any(c => c.Attaque == r.Nom && c.Temps == temps))
                    fautes.Add(ou + " : le temps " + temps + " du cycle n'est pas dans la partition de " + phase.Section);
                if (r.Frappe - r.Debut != plan.Attaque(r.Nom).Annonce)
                    fautes.Add(ou + " : l'annonce dure " + (r.Frappe - r.Debut) + " temps au lieu de " + plan.Attaque(r.Nom).Annonce);
                if (r.VueAvantSonDebut) fautes.Add(ou + " : la zone se voit avant le début de l'annonce");
                if (double.IsNaN(r.PremiereVue)) fautes.Add(ou + " : la zone ne se voit jamais");
                else if (r.PremiereVue - r.InstantDuDebut > tolerance)
                    fautes.Add(ou + " : la zone apparaît " + (r.PremiereVue - r.InstantDuDebut).ToString("0.000", CultureInfo.InvariantCulture) + " s après le début de l'annonce");
                if (r.PartALaFrappe != 1f) fautes.Add(ou + " : la zone n'est pas pleine à la frappe (" + r.PartALaFrappe + ")");
            }
            return fautes;
        }

        // Relève les zones du boss à l'image qui vient d'être jouée.
        void Relever(Dictionary<(string, long, long), Releve> releves)
        {
            double instant = Instant;
            foreach (var zone in boss.Zones)
            {
                var a = zone.Attaque;
                var cle = (zone.Nom, a.Debut, a.Frappe);
                if (!releves.TryGetValue(cle, out var r))
                {
                    r = new Releve { Nom = zone.Nom, Phase = Combat.Phase, Debut = a.Debut, Frappe = a.Frappe, InstantDuDebut = a.InstantDuDebut };
                    releves.Add(cle, r);
                }
                if (zone.Visible && instant < a.InstantDuDebut) r.VueAvantSonDebut = true;
                if (zone.Visible && double.IsNaN(r.PremiereVue)) r.PremiereVue = instant;
                if (instant >= a.InstantDeLaFrappe && r.PartALaFrappe < 0) r.PartALaFrappe = zone.Visible ? zone.PartRemplie : 0;
            }
        }

        [TestCase(48000, 256)]
        [TestCase(44100, 512)]
        public void DeuxCentsAttaquesDansChaquePhaseFrappentSurLeurPartitionEtSeVoientLeursTempsEntiers(int frequence, int tampon)
        {
            Monter(frequence, tampon);
            Entrer();
            AttendreLaPremierePhase();
            var releves = new Dictionary<(string, long, long), Releve>();
            for (int phase = 0; phase < Plan.Phases.Count; phase++)
            {
                if (phase > 0) PasserALaPhaseSuivante();
                Assert.That(Combat.Phase, Is.EqualTo(phase));
                int p = phase;
                // Assez de temps pour deux cents attaques de la phase la plus lente, et de la marge.
                JouerJusquaEnRelevant(releves, () => releves.Values.Count(r => r.Phase == p && r.PartALaFrappe >= 0) >= ATTAQUES_PAR_PHASE, 600,
                    "la phase " + Plan.Phases[phase].Section + " n'a pas fait frapper " + ATTAQUES_PAR_PHASE + " attaques");
            }
            var frappees = releves.Values.Where(r => r.PartALaFrappe >= 0).ToList();
            double tolerance = PlusGrandeImage + (double)tampon / frequence;
            var fautes = Fautes(frappees, Plan, DebutsDesPhases(), tolerance);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
            for (int phase = 0; phase < Plan.Phases.Count; phase++)
            {
                var noms = Plan.Phases[phase].Coups.Select(c => c.Attaque).Distinct().OrderBy(n => n).ToList();
                Assert.That(frappees.Where(r => r.Phase == phase).Select(r => r.Nom).Distinct().OrderBy(n => n), Is.EqualTo(noms),
                    "la phase " + Plan.Phases[phase].Section + " n'a pas joué chacune de ses attaques");
            }
            Assert.That(EpreuveDuBoss.Verifier(Plan, Combat.Recit), Is.Empty, "l'épreuve du cœur relève des fautes dans le combat joué en scène");
        }

        void JouerJusquaEnRelevant(Dictionary<(string, long, long), Releve> releves, Func<bool> condition, double secondes, string pourquoi)
        {
            for (double joue = 0; !condition();)
            {
                Assert.That(joue, Is.LessThan(secondes), pourquoi);
                double dt = ProchaineImage;
                Image(dt);
                Relever(releves);
                joue += dt;
            }
        }

        // Le contrôle sait échouer : un relevé vide, une frappe décalée d'un temps, une annonce raccourcie, une zone vue trop
        // tôt ou trop tard, une zone vide à la frappe.
        [Test]
        public void UnReleveVideOuFausseEstVu()
        {
            var plan = PlanDuBoss.Lire(UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(CHEMIN_DU_FICHIER_DU_BOSS).text);
            var debuts = new Dictionary<int, long> { { 0, 0 } };
            Releve Juste() => new Releve { Nom = "frappe", Phase = 0, Debut = 1, Frappe = 3, InstantDuDebut = 0.4, PremiereVue = 0.41, PartALaFrappe = 1 };
            Assert.That(Fautes(new List<Releve>(), plan, debuts, 0.05), Has.Count.EqualTo(1), "un relevé vide passe");
            Assert.That(Fautes(new[] { Juste() }, plan, debuts, 0.05), Is.Empty, "un relevé juste est vu fautif");

            var decalee = Juste();
            decalee.Frappe = 4;
            decalee.Debut = 2;
            var courte = Juste();
            courte.Debut = 2;
            var tot = Juste();
            tot.VueAvantSonDebut = true;
            var tard = Juste();
            tard.PremiereVue = 0.5;
            var vide = Juste();
            vide.PartALaFrappe = 0.5f;
            foreach (var faux in new[] { decalee, courte, tot, tard, vide })
                Assert.That(Fautes(new[] { faux }, plan, debuts, 0.05), Is.Not.Empty, "un relevé faussé passe");
        }

        // Les fautes d'un premier coup trop tôt : aucune frappe, ou une frappe avant `plancher`.
        public static List<string> FautesDuRepit(IList<long> frappes, long plancher)
        {
            if (frappes.Count == 0) return new List<string> { "aucune frappe : le relevé ne prouve rien" };
            return frappes.Where(f => f < plancher).Select(f => "un coup frappe au temps " + f + ", avant le temps " + plancher).ToList();
        }

        [Test]
        public void AucunCoupNeFrappeAvantLeRepit()
        {
            Monter();
            Entrer();
            JouerJusqua(() => Frappes().Count >= 6, 60, "le boss ne frappe pas");
            long plancher = reglagesDeLaSalle.tempsAvantLePremierCoup;
            TestContext.WriteLine("frappes : " + string.Join(", ", Frappes()) + " ; plancher " + plancher);
            Assert.That(FautesDuRepit(Frappes(), plancher), Is.Empty);
            Assert.That(Frappes().Min(), Is.LessThan(plancher + Plan.Phases[0].Cycle), "le premier coup tarde plus d'un cycle après le répit");
        }

        // La même scène avec un répit de trois temps dans la donnée : le boss frappe avant le temps 12, et le contrôle le voit.
        [Test]
        public void SansRepitLePremierCoupTombeTropTotEtLeControleLeVoit()
        {
            Monter();
            long plancher = reglagesDeLaSalle.tempsAvantLePremierCoup;
            reglagesDeLaSalle.tempsAvantLePremierCoup = Plan.Attaques.Min(a => a.Annonce) + 1;
            Entrer();
            JouerJusqua(() => Frappes().Count >= 2, 30, "le boss ne frappe pas");
            Assert.That(FautesDuRepit(Frappes(), plancher), Is.Not.Empty, "un boss sans répit passe le plancher : la preuve ne sait pas échouer");
            Assert.That(FautesDuRepit(new List<long>(), plancher), Is.Not.Empty, "un relevé sans frappe passe");
        }

        // La frappe et la salve visent le héros au moment où leur zone est posée, et ne bougent plus quand le héros bouge.
        [TestCase("frappe", 0)]
        [TestCase("salve", 1)]
        public void LaFrappeEtLaSalveVisentLeHerosAuDebutPuisNeBougentPlus(string nom, int phase)
        {
            Monter();
            Entrer();
            AttendreLaPremierePhase();
            while (Combat.Phase < phase) PasserALaPhaseSuivante();
            JouerJusqua(() => Zone(nom) != null, 20, "aucune " + nom + " n'est annoncée");
            var zone = Zone(nom);
            var ici = boss.Corps.transform.position;
            var heros = controle.transform.position;
            var vers = new Vector2(heros.x - ici.x, heros.z - ici.z).normalized;
            Assert.That(Vector2.Angle(zone.Attaque.Direction, vers), Is.LessThan(1f), "la " + nom + " ne vise pas le héros au début de son annonce");
            var centre = zone.Attaque.Centre;
            var position = zone.transform.position;
            int sons = boss.SonsJoues;

            controle.Placer(controle.transform.position + Vector3.right * 4);
            Physics.SyncTransforms();
            long frappe = zone.Attaque.Frappe;
            int resolus = boss.CoupsResolus;
            while (boss.Zones.Contains(zone) && Temps <= frappe + 1)
            {
                Image(ProchaineImage);
                if (!boss.Zones.Contains(zone)) break;
                Assert.That(zone.Attaque.Centre, Is.EqualTo(centre), "la zone suit le héros");
                Assert.That(zone.transform.position, Is.EqualTo(position), "la zone bouge");
            }
            Assert.That(boss.CoupsResolus, Is.GreaterThan(resolus), "le coup ne s'est pas résolu");
            if (nom == "salve") Assert.That(boss.SonsJoues, Is.GreaterThanOrEqualTo(sons + 1), "le départ de la salve ne sonne pas");
        }

        // L'onde est centrée sur le boss, et sonne à son apparition.
        [Test]
        public void LOndeEstCentreeSurLeBoss()
        {
            Monter();
            Entrer();
            AttendreLaPremierePhase();
            PasserALaPhaseSuivante();
            int sons = boss.SonsJoues;
            JouerJusqua(() => Zone("onde") != null && Zone("onde").Visible, 20, "aucune onde n'est annoncée");
            var ici = boss.Corps.transform.position;
            Assert.That(Vector2.Distance(Zone("onde").Attaque.Centre, new Vector2(ici.x, ici.z)), Is.LessThan(1e-3f), "l'onde n'est pas centrée sur le boss");
            Assert.That(boss.SonsJoues, Is.GreaterThan(sons), "l'onde ne sonne pas");
        }

        [Test]
        public void LeCercleDuBossSeVoitPuisSEffaceEtRetireLeCercleDeDepart()
        {
            Monter();
            Assert.That(boss.RenduDuCercle, Is.Not.Null, "le cercle du boss n'est pas posé");
            Assert.That(boss.RenduDuCercle.enabled, Is.True, "le cercle du boss ne se voit pas avant la run");
            Assert.That(boss.RenduDuCercle.sharedMaterial, Is.SameAs(salle.matiereDuCercle), "le cercle du boss n'a pas la matière froide du cercle de départ");
            Assert.That(salle.Cercle.enabled, Is.True);
            var etendue = boss.RenduDuCercle.bounds.extents;
            Assert.That(Mathf.Max(etendue.x, etendue.z), Is.EqualTo(reglagesDeLaSalle.rayonDuDepart).Within(0.01f), "le cercle du boss n'a pas le rayon du cercle de départ");

            Entrer();
            Image(ProchaineImage);
            Assert.That(boss.RenduDuCercle.enabled, Is.False, "le cercle du boss se voit pendant le combat");
            Assert.That(salle.CercleRetire, Is.True);
            Assert.That(salle.Cercle.enabled, Is.False, "le cercle de départ se voit pendant le combat");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(morceauDuBoss), "le morceau du boss ne remplace pas celui des salles");

            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            JouerPendant(1);
            Assert.That(salle.Etat, Is.EqualTo(EtatDeLaSalle.Attente), "le cercle de départ retiré ouvre encore la salle");
            Assert.That(run.Partie, Is.False, "la run part pendant le combat du boss");

            salle.Remettre();
            Assert.That(salle.CercleRetire, Is.False, "la remise de la salle ne rend pas son cercle");
        }

        [Test]
        public void LaRunPartieCacheLeCercleDuBossQuiNeLanceRien()
        {
            Monter();
            controle.Placer(salle.depart.position + Vector3.up);
            Physics.SyncTransforms();
            Image(ProchaineImage);
            Assert.That(run.Partie, Is.True, "le cercle de départ ne lance pas la run");
            Image(ProchaineImage);
            Assert.That(boss.RenduDuCercle.enabled, Is.False, "le cercle du boss se voit pendant la run");
            controle.Placer(boss.cercle.position + Vector3.up);
            Physics.SyncTransforms();
            JouerPendant(0.5);
            Assert.That(boss.Engage, Is.False, "le cercle du boss lance le combat pendant la run");
            Assert.That(boss.Entrees, Is.EqualTo(0));
        }

        // Les couches que le plan du morceau doit vouloir, tirées des seuils des réglages livrés sans passer par le code du jeu :
        // autant que de seuils que l'intensité atteint, au plus les couches du morceau ; la première seule si le héros est tombé.
        int CouchesVoulues() => controle.Tombe ? 1 : Math.Min(couches.seuils.Count(s => s <= combo.Intensite.Valeur), horloge.PlanDesCouches.NombreDeCouches);

        // Le morceau du boss suit l'intensité du combat : à son entrée, puis à sa première phase, le plan ne veut que les
        // couches que l'intensité ouvre, et rien d'autre ne change ce nombre. L'intensité montée avant l'entrée en ouvre plus
        // que la première : le contrôle sait échouer.
        [Test]
        public void LeMorceauDuBossSuitLIntensiteDuCombat()
        {
            Monter();
            MonterLIntensiteJusquALaCouche(1);
            Assert.That(CouchesVoulues(), Is.GreaterThan(1), "l'intensité n'atteint que le premier seuil : le test ne prouve rien");
            Entrer();
            JouerJusqua(() => horloge.Commence && horloge.PlanDesCouches != null, 5, "le morceau du boss ne commence pas");
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(CouchesVoulues()), "à l'entrée du boss, le plan ne veut pas les couches de l'intensité");
            AttendreLaPremierePhase();
            Assert.That(horloge.PlanDesCouches.CouchesVoulues, Is.EqualTo(CouchesVoulues()), "à la première phase du boss, le plan ne veut pas les couches de l'intensité");
        }

        // Seules les zones portent la matière du danger : le corps et le cercle sont froids.
        [Test]
        public void SeulesLesZonesDuBossPortentLaMatiereDuDanger()
        {
            Monter();
            var danger = boss.catalogue.matiereDuDanger;
            Assert.That(boss.RenduDuCercle.sharedMaterial, Is.Not.SameAs(danger), "le cercle du boss porte la matière du danger");
            Entrer();
            AttendreLaPremierePhase();
            JouerJusqua(() => boss.Zones.Count > 0, 20, "aucune zone n'est posée");
            foreach (var rendu in boss.Corps.GetComponentsInChildren<Renderer>(true))
            {
                Assert.That(rendu.sharedMaterials, Has.No.Member(danger), "le corps du boss porte la matière du danger : " + rendu.name);
                Assert.That(CouleurDuDangerTests.EstUneZoneDAttaque(rendu), Is.False, "le corps du boss passe pour une attaque");
            }
            Assert.That(CouleurDuDangerTests.EstUneZoneDAttaque(boss.RenduDuCercle), Is.False, "le cercle du boss passe pour une attaque");
            foreach (var zone in boss.Zones)
                foreach (var rendu in zone.GetComponentsInChildren<Renderer>(true))
                {
                    Assert.That(rendu.sharedMaterial, Is.SameAs(danger), "la zone " + zone.Nom + " n'a pas la matière du danger");
                    Assert.That(CouleurDuDangerTests.EstUneZoneDAttaque(rendu), Is.True, "la règle de la couleur du danger refuse la zone du boss");
                }
        }

        // Le boss marche sur le héros à sa vitesse pendant le répit, où rien n'est annoncé, et s'arrête au contact des corps.
        [Test]
        public void LeBossMarcheSurLeHerosASaVitesseEtSArreteAuContact()
        {
            Monter();
            Entrer();
            float vitesse = boss.Reglages.vitesseDeMarche;
            Vector3 Ici() => boss.Corps.transform.position;
            float Distance()
            {
                var d = controle.transform.position - Ici();
                d.y = 0;
                return d.magnitude;
            }
            float avant = Distance();
            double joue = 0;
            for (int i = 0; i < 30; i++)
            {
                double dt = ProchaineImage;
                Image(dt);
                joue += dt;
            }
            Assert.That(Combat.CoupsAnnonces, Is.Empty, "une attaque est annoncée pendant le répit : la marche n'est pas mesurable");
            Assert.That(avant - Distance(), Is.EqualTo(vitesse * joue).Within(0.05f), "le boss ne marche pas à sa vitesse");

            // Deux corps qui se touchent s'arrêtent à leurs peaux près.
            float contact = boss.Reglages.rayonDuCorps + controle.Corps.radius;
            float peaux = controle.Corps.skinWidth + boss.Corps.CorpsDuControleur.skinWidth + 0.01f;
            JouerPendant(5);
            Assert.That(Distance(), Is.EqualTo(contact).Within(peaux), "le boss ne s'arrête pas au contact du héros");
        }
    }
}
