using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le sonneur, boss des Orgues, joué en scène sur l'arène du boss montée loin de l'arène : chaque test choisit les Orgues
    // (un fichier du joueur dans un dossier temporaire neuf, puis `ChangerDeLieu`), joue des images jusqu'à ce que leur
    // morceau ait commencé, et vérifie que le boss choisi est bien celui du fichier `BossDesOrgues`.
    //   - Le plan est accepté avec les sections du morceau du sonneur et les attaques de ses réglages.
    //   - Le répit : un héros immobile à grande vie ne reçoit aucun coup avant la première frappe que le plan permet après
    //     le répit, tirée de la fin du répit, de la partition du couplet et des annonces du plan.
    //   - La forme de chaque zone (battant, volée, glas) est celle des réglages du sonneur.
    //   - Les quatre phases passent dans l'ordre, chaque section est demandée une fois, le sonneur chancelle entre deux
    //     phases et ne tombe qu'après la quatrième part.
    //   - Engagé par la porte de la run sous « ennemis endurcis », chaque part a sa vie du plan fois le facteur de la run,
    //     et la barre en suit la mesure.
    //   - Le héros tombé sous un coup du sonneur retient « le sonneur » ; l'écran de mort dit « Au boss » et le nomme.
    //   - L'ambiance prend celle des Orgues, et sa teinte suit la section entendue.
    // Chaque contrôle qui peut passer à vide a son garde, et chaque contrôle écrit en fonction pure a son cas rouge.
    // Les Orgues et le sonneur sont gelés hors du build : ces tests jugent leur code sur le fichier de run complet gardé
    // (`RunDesDeuxLieux.txt`).
    public class SonneurEnSceneTests : BossEnSceneEnEssai
    {
        protected override string CheminDuFichierDeRun => RunEnSceneEnEssai.CHEMIN_DE_LA_RUN_COMPLETE;

        const string BATTANT = "battant";
        const string VOLEE = "volee";
        const string GLAS = "glas";
        // Une minute de jeu : le répit, la marche jusqu'au héros et le premier coup y tiennent.
        const double BORNE_S = 60;
        // L'écart toléré entre deux positions ou deux longueurs relevées, en mètres.
        const float TOLERANCE = 1e-3f;

        string dossierDuJoueur;
        Color ambianteDeLaScene;
        bool ambianteSauvee;

        // Monte l'arène du boss, puis choisit les Orgues : un fichier du joueur dans un dossier temporaire neuf, que le
        // test supprime, et le changement de lieu. Le morceau des Orgues remplace celui des salles ; on joue des images
        // jusqu'à ce qu'il ait commencé, puis on vérifie que le boss choisi est le sonneur.
        void MonterAuxOrgues()
        {
            ambianteDeLaScene = RenderSettings.ambientLight;
            ambianteSauvee = true;
            Monter();
            dossierDuJoueur = Path.Combine(Path.GetTempPath(), "larsen-sonneur-" + Guid.NewGuid().ToString("N"));
            run.UtiliserLeFichierDuJoueur(Path.Combine(dossierDuJoueur, FichierDuJoueur.NOM_DU_FICHIER));
            Assert.That(run.ChangerDeLieu(), Is.True, "le lieu ne change pas : le test ne prouve rien");
            Assert.That(run.Lieu, Is.EqualTo(RunEnSceneEnEssai.ORGUES), "la run n'est pas aux Orgues");
            var morceauDesOrgues = run.PlaceDuLieu.morceau;
            Assert.That(morceauDesOrgues, Is.Not.Null, "le lieu des Orgues n'a pas de morceau : le test ne prouve rien");
            JouerJusqua(() => horloge.Commence && horloge.ReglagesEnSections == morceauDesOrgues, 10, "le morceau des Orgues ne commence pas");
            Assert.That(boss.Fichier, Is.Not.Null, "aucun boss n'est choisi aux Orgues");
            Assert.That(boss.Fichier.name, Is.EqualTo(SonneurTests.NOM_DU_FICHIER), "le boss choisi aux Orgues n'est pas le sonneur : le test ne prouve rien");
        }

        public override void Ranger()
        {
            base.Ranger();
            if (ambianteSauvee) RenderSettings.ambientLight = ambianteDeLaScene;
            ambianteSauvee = false;
            if (dossierDuJoueur != null && Directory.Exists(dossierDuJoueur)) Directory.Delete(dossierDuJoueur, true);
            dossierDuJoueur = null;
        }

        IReadOnlyDictionary<string, int> Degats() => boss.Reglages.attaques.ToDictionary(a => a.nom, a => a.degatsDuCoup);

        int Demandes => Combat.Recit.Evenements.Count(e => e.Sorte == SorteDEvenementDuBoss.SectionDemandee);

        // ------------------------------- le plan

        // Les fautes d'un plan lu pour un morceau de `sections` et des réglages d'`attaques` : des phases qui ne portent pas
        // les sections du morceau, dans l'ordre, une attaque du plan ou d'une partition que les réglages ne dessinent pas.
        // Un morceau sans section ou des réglages sans attaque sont une faute : le contrôle ne prouve rien.
        public static List<string> FautesDuPlan(PlanDuBoss plan, IList<string> sections, IList<string> attaques)
        {
            var fautes = new List<string>();
            if (plan == null)
            {
                fautes.Add("aucun plan");
                return fautes;
            }
            if (sections.Count == 0) fautes.Add("le morceau n'a aucune section : le contrôle ne prouve rien");
            if (attaques.Count == 0) fautes.Add("les réglages ne dessinent aucune attaque : le contrôle ne prouve rien");
            var noms = plan.Phases.Select(p => p.Section).ToList();
            if (!noms.SequenceEqual(sections))
                fautes.Add("les phases « " + string.Join(", ", noms) + " » ne sont pas les sections du morceau « " + string.Join(", ", sections) + " », dans l'ordre");
            foreach (var attaque in plan.Attaques)
                if (!attaques.Contains(attaque.Nom)) fautes.Add("l'attaque « " + attaque.Nom + " » du plan n'est pas dessinée par les réglages");
            foreach (var phase in plan.Phases)
                foreach (var coup in phase.Coups)
                    if (!attaques.Contains(coup.Attaque))
                        fautes.Add("la partition de « " + phase.Section + " » joue « " + coup.Attaque + " », que les réglages ne dessinent pas");
            return fautes;
        }

        // Le plan du sonneur, lu une fois par le boss en scène, a ses phases nommées comme les sections du morceau du sonneur,
        // dans l'ordre, et ne joue que les attaques que les réglages du sonneur dessinent.
        [Test]
        public void LePlanDuSonneurEstAccepteAvecLesSectionsDeSonMorceauEtLesAttaquesDeSesReglages()
        {
            MonterAuxOrgues();
            var livres = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(livres, Is.Not.Null, "les réglages du sonneur ne sont pas à " + SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(boss.Reglages.type, Is.EqualTo(livres.type), "les réglages du boss choisi ne sont pas ceux du sonneur");
            Assert.That(boss.Plan, Is.Not.Null, "le plan du sonneur n'est pas accepté : " + boss.PourquoiIlNeSeJouePas(SonneurTests.NOM_DU_FICHIER));
            Assert.That(boss.Morceau, Is.Not.Null, "le boss choisi n'a pas de morceau");
            var sections = boss.Morceau.sections.Select(s => s.nom).ToList();
            var attaques = boss.Reglages.NomsDesAttaques();
            var fautes = FautesDuPlan(boss.Plan, sections, attaques);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(boss.Plan.Phases.Select(p => p.Section), Is.EqualTo(MorceauDuSonneurTests.NOMS_DES_SECTIONS), "les phases ne sont pas couplet, refrain, pont, final");
        }

        // Le contrôle sait échouer : un plan sans plan, des phases dans un autre ordre ou une section de moins, une
        // attaque que les réglages ne dessinent plus, un morceau sans section, des réglages sans attaque.
        [Test]
        public void UnPlanQuiNeSuitPasLeMorceauOuLesReglagesEstVu()
        {
            MonterAuxOrgues();
            var sections = boss.Morceau.sections.Select(s => s.nom).ToList();
            var attaques = boss.Reglages.NomsDesAttaques();
            Assert.That(sections, Has.Count.GreaterThan(1), "le morceau n'a pas deux sections : le contrôle ne prouve rien");
            Assert.That(FautesDuPlan(boss.Plan, sections, attaques), Is.Empty, "le plan du sonneur est vu fautif");

            Assert.That(FautesDuPlan(null, sections, attaques), Is.Not.Empty, "l'absence de plan passe");
            var renverses = sections.AsEnumerable().Reverse().ToList();
            Assert.That(FautesDuPlan(boss.Plan, renverses, attaques), Has.Some.Contains("dans l'ordre"), "des sections renversées passent");
            var sansPont = sections.Where(s => s != "pont").ToList();
            Assert.That(sansPont, Has.Count.EqualTo(sections.Count - 1), "le morceau n'a pas de pont : le contrôle ne prouve rien");
            Assert.That(FautesDuPlan(boss.Plan, sansPont, attaques), Is.Not.Empty, "un morceau sans pont passe");
            var sansGlas = attaques.Where(a => a != GLAS).ToList();
            Assert.That(sansGlas, Has.Count.EqualTo(attaques.Count - 1), "les réglages n'ont pas de glas : le contrôle ne prouve rien");
            Assert.That(FautesDuPlan(boss.Plan, sections, sansGlas), Has.Some.Contains(GLAS), "des réglages sans glas passent");
            Assert.That(FautesDuPlan(boss.Plan, new List<string>(), attaques), Has.Some.Contains("ne prouve rien"), "un morceau sans section passe");
            Assert.That(FautesDuPlan(boss.Plan, sections, new List<string>()), Has.Some.Contains("ne prouve rien"), "des réglages sans attaque passent");
        }

        // ------------------------------- le répit

        // Les fautes du premier coup d'un héros immobile : le répit livré donne un plancher et le plan, après ce répit, la
        // frappe `attendue` (au moins le plancher) ; aucun coup ne frappe avant elle, le premier frappe à elle, et le
        // premier coup touché tombe sur une frappe de la partition de la première phase (son cycle compté depuis
        // `debutDuCycle`), jamais avant elle. Aucune frappe, ou aucun coup touché, est une faute : le relevé ne prouve rien.
        public static List<string> FautesDuRepit(IList<long> frappes, IList<(string attaque, long frappe)> touches, long attendue, long plancher,
            PlanDuBoss plan, long debutDuCycle)
        {
            var fautes = new List<string>();
            if (attendue < plancher) fautes.Add("la première frappe attendue, au temps " + attendue + ", est sous le plancher " + plancher + " : le contrôle ne prouve rien");
            if (frappes.Count == 0)
            {
                fautes.Add("aucune frappe : le relevé ne prouve rien");
                return fautes;
            }
            foreach (long frappe in frappes)
                if (frappe < attendue) fautes.Add("un coup frappe au temps " + frappe + ", avant le temps " + attendue);
            if (frappes[0] != attendue) fautes.Add("la première frappe tombe au temps " + frappes[0] + " au lieu du temps " + attendue);
            if (touches.Count == 0)
            {
                fautes.Add("aucun coup touché : le relevé ne prouve rien");
                return fautes;
            }
            var phase = plan.Phases[0];
            foreach (var (attaque, frappe) in touches)
            {
                if (frappe < 0)
                {
                    fautes.Add("le coup touché « " + attaque + " » ne correspond à aucune zone relevée");
                    continue;
                }
                if (frappe < attendue) fautes.Add("« " + attaque + " » touche au temps " + frappe + ", avant le temps " + attendue);
                long temps = ((frappe - debutDuCycle) % phase.Cycle + phase.Cycle) % phase.Cycle;
                if (!phase.Coups.Any(c => c.Attaque == attaque && c.Temps == temps))
                    fautes.Add("« " + attaque + " » touche au temps " + frappe + ", qui n'est pas sur la partition de " + phase.Section + " (temps " + temps + " du cycle)");
            }
            return fautes;
        }

        // Le héros immobile, à sa place devant le cercle (comme dans CoupsDuBossTests : le sonneur marche jusqu'à lui, aucune
        // zone ne le couvre par construction), entre dans le cercle et revient ; on joue jusqu'au premier coup touché.
        // `repitDeLaDonnee` (nul : celui livré) devient `tempsAvantLePremierCoup` des réglages de la salle du banc avant
        // l'entrée. La frappe attendue se tire du répit livré (`FinDuRepit` d'avant le changement), de la partition de la
        // première phase et des annonces du plan, par le calcul de CoupsDuBossTests. Rend les fautes du contrôle.
        List<string> FautesApresLeRepit(int? repitDeLaDonnee)
        {
            int plancher = reglagesDeLaSalle.tempsAvantLePremierCoup;
            long finDuRepit = boss.FinDuRepit;
            if (repitDeLaDonnee.HasValue) reglagesDeLaSalle.tempsAvantLePremierCoup = repitDeLaDonnee.Value;
            Entrer();
            AttendreLaPremierePhase();
            var debuts = DebutsDesPhases();
            Assert.That(debuts.ContainsKey(0), Is.True, "le sonneur n'est jamais entré dans sa première phase : le test ne prouve rien");
            var attendues = CoupsDuBossTests.FrappesAttendues(Plan, finDuRepit, debuts[0], Degats(), 1);
            Assert.That(attendues, Is.Not.Empty, "le plan ne donne aucune frappe : le test ne prouve rien");
            long attendue = attendues[0];

            var touches = new List<(string attaque, long frappe)>();
            var avant = new List<(string nom, long debut, long frappe)>();
            var resolus = new HashSet<(string nom, long debut, long frappe)>();
            // Un coup résolu est une zone vivante avant l'image qui ne l'est plus, de son nom, et pas encore relevée.
            void Resolu(string nom, IssueDuCoup issue)
            {
                var vivantes = boss.Zones.Where(z => z != null).Select(z => (z.Nom, z.Attaque.Debut, z.Attaque.Frappe)).ToList();
                var partie = avant.FirstOrDefault(c => c.nom == nom && !vivantes.Contains(c) && !resolus.Contains(c));
                resolus.Add(partie);
                if (issue == IssueDuCoup.Touche) touches.Add((nom, partie.nom == null ? -1 : partie.frappe));
            }

            boss.UnCoupEstResolu += Resolu;
            try
            {
                for (double joue = 0; touches.Count == 0 && joue < BORNE_S;)
                {
                    avant.Clear();
                    foreach (var zone in boss.Zones)
                        if (zone != null) avant.Add((zone.Nom, zone.Attaque.Debut, zone.Attaque.Frappe));
                    double dt = ProchaineImage;
                    Image(dt);
                    joue += dt;
                }
            }
            finally
            {
                boss.UnCoupEstResolu -= Resolu;
            }
            TestContext.WriteLine("répit livré " + plancher + ", donnée " + reglagesDeLaSalle.tempsAvantLePremierCoup + " ; frappes " + string.Join(", ", Frappes())
                + " ; première frappe attendue " + attendue + " ; touches " + string.Join(", ", touches.Select(t => t.attaque + "@" + t.frappe)));
            return FautesDuRepit(Frappes(), touches, attendue, plancher, Plan, debuts[0]);
        }

        [Test]
        public void UnHerosImmobileNEstTouchePasAvantLaPremiereFrappeQueLePlanPermetApresLeRepit()
        {
            MonterAuxOrgues();
            var fautes = FautesApresLeRepit(null);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Rouge : la même scène avec un répit de trois temps dans la donnée (la plus courte annonce du plan plus un) fait
        // frapper le sonneur avant le temps attendu du répit livré, et le même contrôle le voit.
        [Test]
        public void AvecUnRepitDeTroisTempsDansLaDonneeLeSonneurFrappeTropTotEtLeControleLeVoit()
        {
            MonterAuxOrgues();
            int livre = reglagesDeLaSalle.tempsAvantLePremierCoup;
            int court = Plan.Attaques.Min(a => a.Annonce) + 1;
            Assert.That(court, Is.LessThan(livre), "le répit de la donnée n'est pas plus court que le livré : le test ne prouve rien");
            var fautes = FautesApresLeRepit(court);
            Assert.That(fautes, Has.Some.Contains("avant le temps"), "un sonneur sans répit passe le contrôle : la preuve ne sait pas échouer\n" + string.Join("\n", fautes));
        }

        // Le contrôle sait échouer : un relevé sans frappe, une frappe avant le temps attendu, une première frappe à un
        // autre temps, aucun coup touché, un coup touché avant le temps attendu ou hors de la partition, un temps attendu
        // sous le plancher ; un relevé juste passe. Sur un plan écrit ici : `frappe@3 frappe@7`, cycle de 8.
        [Test]
        public void UnRepitFauxOuVideEstVu()
        {
            var plan = PlanDuBoss.Lire("attaque frappe annonce 2\nattaque onde annonce 4\nrenvoi 40\netourdissement 2\nphase couplet vie 250 cycle 8 : frappe@3 frappe@7\nphase final vie 350 cycle 8 : onde@5\n");
            var touches = new List<(string attaque, long frappe)> { ("frappe", 19) };
            Assert.That(FautesDuRepit(new List<long> { 15, 19 }, touches, 15, 12, plan, 0), Is.Empty, "un relevé juste est vu fautif");

            Assert.That(FautesDuRepit(new List<long>(), touches, 15, 12, plan, 0), Has.Some.Contains("aucune frappe"), "un relevé sans frappe passe");
            Assert.That(FautesDuRepit(new List<long> { 11, 15 }, touches, 15, 12, plan, 0), Has.Some.Contains("avant le temps 15"), "une frappe trop tôt passe");
            Assert.That(FautesDuRepit(new List<long> { 19 }, touches, 15, 12, plan, 0), Has.Some.Contains("au lieu du temps 15"), "une première frappe tardive passe");
            Assert.That(FautesDuRepit(new List<long> { 15 }, new List<(string attaque, long frappe)>(), 15, 12, plan, 0), Has.Some.Contains("aucun coup touché"), "un relevé sans coup touché passe");
            Assert.That(FautesDuRepit(new List<long> { 15 }, new List<(string attaque, long frappe)> { ("frappe", 11) }, 15, 12, plan, 0), Has.Some.Contains("touche au temps 11, avant le temps 15"), "un coup touché trop tôt passe");
            Assert.That(FautesDuRepit(new List<long> { 15 }, new List<(string attaque, long frappe)> { ("frappe", 16) }, 15, 12, plan, 0), Has.Some.Contains("n'est pas sur la partition"), "un coup touché hors de la partition passe");
            Assert.That(FautesDuRepit(new List<long> { 15 }, new List<(string attaque, long frappe)> { ("frappe", -1) }, 15, 12, plan, 0), Has.Some.Contains("aucune zone relevée"), "un coup touché sans zone passe");
            Assert.That(FautesDuRepit(new List<long> { 7 }, touches, 7, 12, plan, 0), Has.Some.Contains("sous le plancher"), "un temps attendu sous le plancher passe");
        }

        // ------------------------------- la forme des zones

        // Une zone du sonneur à la première image qui la voit : sa forme dessinée, l'attaque posée sur la carte, la place du
        // sonneur et celle du héros à cet instant (le sonneur ne bouge pas tant qu'une zone est posée), et la durée du temps
        // de sa frappe.
        public sealed class VueDeZone
        {
            public string Nom;
            public int Phase;
            public FormeDeLaZone Dessinee;
            public AttaqueDeLEnnemi Attaque;
            public Vector2 Boss;
            public Vector2 Heros;
            public double DureeDuTemps;
        }

        static bool Egal(float a, float b) => Mathf.Abs(a - b) < TOLERANCE;

        // Les fautes des zones vues contre les réglages `r` : pour chacune, la forme dessinée et celle de l'attaque, le
        // rayon d'un disque, la longueur et la largeur d'un couloir, le centre à l'avancée devant le sonneur vers le héros,
        // la direction, et le départ du trait (la part `avanceDuDepart` du temps qui précède la frappe). Une attaque des
        // réglages jamais vue est une faute : elle n'est pas prouvée. Aucune zone vue est une faute.
        public static List<string> FautesDeForme(IList<VueDeZone> vues, ReglagesDuBoss r)
        {
            var fautes = new List<string>();
            if (vues.Count == 0)
            {
                fautes.Add("aucune zone relevée : le contrôle ne prouve rien");
                return fautes;
            }
            foreach (string nom in r.NomsDesAttaques())
                if (!vues.Any(v => v.Nom == nom)) fautes.Add("l'attaque « " + nom + " » n'est jamais vue : le contrôle ne prouve rien pour elle");
            foreach (var v in vues)
            {
                string ou = v.Nom + " frappant au temps " + v.Attaque.Frappe + " (phase " + v.Phase + ")";
                if (!r.Attaque(v.Nom, out var forme))
                {
                    fautes.Add(ou + " : les réglages ne dessinent pas cette attaque");
                    continue;
                }
                var vers = v.Heros - v.Boss;
                if (!(vers.sqrMagnitude > 0))
                {
                    fautes.Add(ou + " : le héros est sur le sonneur, la direction ne se lit pas");
                    continue;
                }
                var direction = vers.normalized;
                if (v.Dessinee != forme.formeDeLaZone) fautes.Add(ou + " : dessinée en " + v.Dessinee + " au lieu de " + forme.formeDeLaZone);
                if (v.Attaque.Forme != forme.formeDeLaZone) fautes.Add(ou + " : posée en " + v.Attaque.Forme + " au lieu de " + forme.formeDeLaZone);
                if (forme.formeDeLaZone == FormeDeLaZone.Disque)
                {
                    if (!Egal(v.Attaque.Rayon, forme.rayonDeLaZone)) fautes.Add(ou + " : le rayon est " + v.Attaque.Rayon + " au lieu de " + forme.rayonDeLaZone);
                }
                else
                {
                    if (!Egal(v.Attaque.Longueur, forme.longueurDeLaZone)) fautes.Add(ou + " : la longueur est " + v.Attaque.Longueur + " au lieu de " + forme.longueurDeLaZone);
                    if (!Egal(v.Attaque.DemiLargeur * 2, forme.largeurDeLaZone)) fautes.Add(ou + " : la largeur est " + v.Attaque.DemiLargeur * 2 + " au lieu de " + forme.largeurDeLaZone);
                }
                var centre = v.Boss + direction * forme.avanceeDeLaZone;
                if (Vector2.Distance(v.Attaque.Centre, centre) > TOLERANCE)
                    fautes.Add(ou + " : le centre est en " + v.Attaque.Centre + " au lieu de " + centre + ", à " + forme.avanceeDeLaZone + " m devant le sonneur vers le héros");
                if (Vector2.Distance(v.Attaque.Direction, direction) > TOLERANCE)
                    fautes.Add(ou + " : la direction est " + v.Attaque.Direction + " au lieu de " + direction + ", vers le héros");
                double avance = Mathf.Clamp01(forme.avanceDuDepart) * v.DureeDuTemps;
                double lue = v.Attaque.InstantDeLaFrappe - v.Attaque.InstantDuDepart;
                if (Math.Abs(lue - avance) > 1e-6) fautes.Add(ou + " : le coup part " + lue + " s avant la frappe au lieu de " + avance + " s");
                if (v.Attaque.EstUnTir != (forme.avanceDuDepart > 0)) fautes.Add(ou + (v.Attaque.EstUnTir ? " : le coup est un tir, il ne devrait pas l'être" : " : le coup n'est pas un tir, il devrait l'être"));
            }
            return fautes;
        }

        // Joue le combat du héros immobile, phase après phase (chaque part vidée d'un coup quand les attaques de la phase ont
        // toutes été vues), et rend chaque zone du sonneur à la première image qui la voit. Chaque attaque de chaque phase
        // se voit au plus 60 s de jeu après l'entrée de sa phase.
        List<VueDeZone> ReleverLesZones()
        {
            Entrer();
            AttendreLaPremierePhase();
            var vues = new List<VueDeZone>();
            var cles = new HashSet<(string, long, long)>();
            var carte = horloge.Horloge.Carte;
            void Relever()
            {
                foreach (var zone in boss.Zones)
                {
                    if (zone == null || !cles.Add((zone.Nom, zone.Attaque.Debut, zone.Attaque.Frappe))) continue;
                    var ici = boss.Corps.transform.position;
                    var cible = controle.transform.position;
                    long frappe = zone.Attaque.Frappe;
                    vues.Add(new VueDeZone
                    {
                        Nom = zone.Nom,
                        Phase = Combat.Phase,
                        Dessinee = zone.Forme.formeDeLaZone,
                        Attaque = zone.Attaque,
                        Boss = new Vector2(ici.x, ici.z),
                        Heros = new Vector2(cible.x, cible.z),
                        DureeDuTemps = carte.InstantDuTemps(frappe) - carte.InstantDuTemps(frappe - 1),
                    });
                }
            }

            for (int phase = 0; phase < Plan.Phases.Count; phase++)
            {
                if (phase > 0) PasserALaPhaseSuivante();
                int p = phase;
                var attendues = Plan.Phases[phase].Coups.Select(c => c.Attaque).Distinct().ToList();
                // La zone posée à l'image même où la phase entre n'a pas été relevée par l'image qui l'a posée.
                Relever();
                for (double joue = 0; !attendues.All(n => vues.Any(v => v.Phase == p && v.Nom == n));)
                {
                    Assert.That(joue, Is.LessThan(BORNE_S), "la phase " + Plan.Phases[phase].Section + " ne montre pas toutes ses attaques (" + string.Join(", ", attendues) + ")");
                    double dt = ProchaineImage;
                    Image(dt);
                    Relever();
                    joue += dt;
                }
            }
            return vues;
        }

        // Pour chaque attaque du sonneur (battant, volée, glas), à sa première apparition comme à chaque autre, la zone a la
        // forme, le rayon, l'avancée, la longueur et la largeur des réglages du sonneur ; le trait de la volée part au
        // contretemps des réglages. Le glas est un disque centré sur le sonneur.
        [Test]
        public void LaFormeDeChaqueZoneDuSonneurVientDeSesReglages()
        {
            MonterAuxOrgues();
            Assert.That(boss.Reglages.NomsDesAttaques(), Is.EquivalentTo(SonneurTests.ATTAQUES), "les réglages du sonneur ne dessinent pas battant, volée et glas");
            var vues = ReleverLesZones();
            TestContext.WriteLine(string.Join("\n", vues.Select(v => v.Nom + " phase " + v.Phase + " frappe " + v.Attaque.Frappe + " " + v.Attaque.Forme + " centre " + v.Attaque.Centre)));
            foreach (string nom in SonneurTests.ATTAQUES)
                Assert.That(vues.Any(v => v.Nom == nom), Is.True, "l'attaque « " + nom + " » n'est jamais vue : le test ne prouve rien pour elle");
            var fautes = FautesDeForme(vues, boss.Reglages);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));

            foreach (var glas in vues.Where(v => v.Nom == GLAS))
            {
                Assert.That(glas.Attaque.Forme, Is.EqualTo(FormeDeLaZone.Disque), "le glas n'est pas un disque");
                Assert.That(Vector2.Distance(glas.Attaque.Centre, glas.Boss), Is.LessThan(TOLERANCE), "le glas n'est pas centré sur le sonneur");
            }
            foreach (var volee in vues.Where(v => v.Nom == VOLEE))
            {
                Assert.That(volee.Attaque.Forme, Is.EqualTo(FormeDeLaZone.Couloir), "la volée n'est pas un couloir");
                Assert.That(volee.Attaque.EstUnTir, Is.True, "le trait de la volée ne part pas avant la frappe");
            }
        }

        // Rouge : les mêmes zones jugées contre une copie des réglages où le battant a un autre rayon, et la volée une autre
        // largeur et un trait qui part en frappant, sont vues fautives, pour ces deux attaques et pour elles seules ; une
        // liste vide, ou où le battant et la volée ne se voient jamais, échoue.
        [Test]
        public void DesReglagesQuiChangentLaFormeDuBattantEtDeLaVoleeLesFontVoirFautives()
        {
            MonterAuxOrgues();
            var vues = ReleverLesZones();
            Assert.That(FautesDeForme(vues, boss.Reglages), Is.Empty, "les zones du sonneur sont vues fautives contre ses propres réglages");

            var copie = Object.Instantiate(boss.Reglages);
            aDetruire.Add(copie);
            var attaques = (AttaqueDuBossEnScene[])copie.attaques.Clone();
            int battant = Array.FindIndex(attaques, a => a.nom == BATTANT);
            int volee = Array.FindIndex(attaques, a => a.nom == VOLEE);
            Assert.That(battant, Is.GreaterThanOrEqualTo(0), "les réglages n'ont pas de battant : le test ne prouve rien");
            Assert.That(volee, Is.GreaterThanOrEqualTo(0), "les réglages n'ont pas de volée : le test ne prouve rien");
            Assert.That(attaques[volee].avanceDuDepart, Is.GreaterThan(0), "le trait de la volée ne part pas avant la frappe : le test ne prouve rien");
            attaques[battant].rayonDeLaZone += 1;
            attaques[volee].largeurDeLaZone += 1;
            attaques[volee].avanceDuDepart = 0;
            copie.attaques = attaques;
            var fautes = FautesDeForme(vues, copie);
            Assert.That(fautes, Has.Some.Matches<string>(f => f.StartsWith(BATTANT, StringComparison.Ordinal) && f.Contains("rayon")), "un autre rayon du battant n'est pas vu :\n" + string.Join("\n", fautes.Take(10)));
            Assert.That(fautes, Has.Some.Matches<string>(f => f.StartsWith(VOLEE, StringComparison.Ordinal) && f.Contains("largeur")), "une autre largeur de la volée n'est pas vue :\n" + string.Join("\n", fautes.Take(10)));
            Assert.That(fautes, Has.Some.Matches<string>(f => f.StartsWith(VOLEE, StringComparison.Ordinal) && f.Contains("tir")), "un trait de la volée qui part en frappant n'est pas vu :\n" + string.Join("\n", fautes.Take(10)));
            Assert.That(fautes, Has.None.Matches<string>(f => f.StartsWith(GLAS, StringComparison.Ordinal)), "le glas, que rien n'a changé, est vu fautif");

            Assert.That(FautesDeForme(new List<VueDeZone>(), boss.Reglages), Is.Not.Empty, "une liste de zones vide passe");
            var seulementLeGlas = vues.Where(v => v.Nom == GLAS).ToList();
            Assert.That(seulementLeGlas, Is.Not.Empty, "le glas n'est jamais vu : le test ne prouve rien");
            var vide = FautesDeForme(seulementLeGlas, boss.Reglages);
            Assert.That(vide, Has.Some.Matches<string>(f => f.Contains(BATTANT) && f.Contains("jamais vue")), "un battant jamais vu passe");
            Assert.That(vide, Has.Some.Matches<string>(f => f.Contains(VOLEE) && f.Contains("jamais vue")), "une volée jamais vue passe");
        }

        // ------------------------------- les phases

        // Les quatre phases passent dans l'ordre, une part vidée d'un coup à chaque phase : le sonneur chancelle jusqu'à ce
        // que la section suivante s'entende, qui n'est demandée au morceau qu'une fois ; il ne tombe qu'à la quatrième part.
        [Test]
        public void LesQuatrePhasesPassentDansLOrdreChaqueSectionEstDemandeeUneFoisEtLeSonneurNeTombeQuApresLaQuatriemePart()
        {
            MonterAuxOrgues();
            Entrer();
            AttendreLaPremierePhase();
            int phases = Plan.Phases.Count;
            Assert.That(phases, Is.GreaterThan(1), "le plan n'a qu'une phase : le test ne prouve rien");
            int vaincu = 0;
            boss.EstVaincu += () => vaincu++;
            float incline = boss.Reglages.inclinaisonDuChancellement;
            Assert.That(incline, Is.GreaterThan(0), "le sonneur ne penche pas en chancelant : le test ne prouve rien");
            // Juste après un début de mesure : la section suivante ne s'entendra pas avant deux temps au moins.
            int mesure = horloge.ReglagesEnSections.tempsParMesure;
            for (int phase = 0; phase < phases; phase++)
            {
                Assert.That(Combat.Phase, Is.EqualTo(phase), "le sonneur n'est pas dans la phase " + phase);
                Assert.That(Combat.Chancelle, Is.False, "le sonneur chancelle avant sa part " + phase);
                Assert.That(boss.Vaincu, Is.False, "le sonneur est tombé avant sa part " + phase);
                Assert.That(Demandes, Is.EqualTo(phase), "des sections ont été demandées avant que la part " + phase + " soit vidée");
                JouerJusqua(() => Temps % mesure == 1, 5, "aucune mesure ne commence");
                ViderLaPart();
                if (phase + 1 == phases)
                {
                    Assert.That(boss.Vaincu, Is.True, "la quatrième part vidée ne fait pas tomber le sonneur");
                    break;
                }
                Assert.That(Combat.Chancelle, Is.True, "la part " + phase + " vidée ne fait pas chanceler le sonneur");
                Assert.That(boss.Vaincu, Is.False, "le sonneur tombe à la part " + phase + ", avant la dernière");
                Assert.That(Combat.SectionDemandee, Is.EqualTo(Plan.Phases[phase + 1].Section), "la section demandée n'est pas celle de la phase suivante");
                Assert.That(horloge.PlanDesSections.SectionVoulue, Is.EqualTo(phase + 1), "la part vidée ne demande pas la section suivante au morceau");
                for (int i = 0; i < 3; i++)
                {
                    ViderLaPart();
                    Image(ProchaineImage);
                }
                Assert.That(Demandes, Is.EqualTo(phase + 1), "la section suivante est demandée plus d'une fois");
                Assert.That(horloge.PlanDesSections.Changements, Has.Count.EqualTo(phase + 1), "le morceau reçoit plus d'une demande");
                float plusHaut = 0;
                JouerJusqua(() =>
                {
                    plusHaut = Mathf.Max(plusHaut, boss.Inclinaison);
                    return Combat.Phase == phase + 1;
                }, 10, "la phase " + (phase + 1) + " n'arrive pas");
                Assert.That(plusHaut, Is.GreaterThan(0).And.LessThanOrEqualTo(incline + 1e-3f), "le sonneur ne penche pas, ou penche plus que ses réglages, entre deux phases");
                Assert.That(boss.Inclinaison, Is.EqualTo(0f), "le sonneur penche encore dans la phase suivante");
            }
            Assert.That(vaincu, Is.EqualTo(1), "la chute n'est pas annoncée une seule fois");
            Assert.That(boss.Zones, Is.Empty, "le sonneur tombé garde ses zones");
            var entrees = Combat.Recit.Evenements.Where(e => e.Sorte == SorteDEvenementDuBoss.PhaseEntree).ToList();
            Assert.That(entrees.Select(e => e.Phase), Is.EqualTo(Enumerable.Range(0, phases)), "une phase est sautée ou rejouée");
            Assert.That(entrees.Select(e => e.Section), Is.EqualTo(Plan.Phases.Select(p => p.Section)), "les phases n'entrent pas dans l'ordre du plan");
            Assert.That(Demandes, Is.EqualTo(phases - 1), "une part vidée ne demande pas sa section, ou la demande deux fois");
        }

        // ------------------------------- le coup reçu

        // Pose l'écran de mort relié à l'horloge, au héros, au combo, à la run, au boss et à une relance, comme celui de l'arène.
        EcranDeMort PoserLEcranDeMort()
        {
            var relance = Poser(new GameObject("Relance d'essai")).AddComponent<Relance>();
            relance.heros = controle;
            relance.salle = salle;
            relance.combo = combo;
            relance.equipement = equipement;
            relance.run = run;
            relance.boss = boss;
            relance.Brancher();
            var ecran = Poser(new GameObject("Écran de mort d'essai")).AddComponent<EcranDeMort>();
            ecran.horloge = horloge;
            ecran.heros = controle;
            ecran.combo = combo;
            ecran.run = run;
            ecran.boss = boss;
            ecran.relance = relance;
            return ecran;
        }

        // Un vrai coup du sonneur fait tomber le héros, à une seule vie, immobile devant lui : il retient « le sonneur »,
        // le nom à l'écran des réglages du sonneur, et l'écran de mort dit « Au boss » et le nomme.
        [Test]
        public void UnHerosTombeDUnCoupDuSonneurLEcranDitAuBossEtNommeLeSonneur()
        {
            MonterAuxOrgues();
            var sonneur = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(SonneurTests.CHEMIN_DES_REGLAGES);
            var premier = AssetDatabase.LoadAssetAtPath<ReglagesDuBoss>(TroisEnnemisTests.CHEMIN_DU_BOSS);
            Assert.That(sonneur, Is.Not.Null, "les réglages du sonneur ne sont pas à " + SonneurTests.CHEMIN_DES_REGLAGES);
            Assert.That(premier, Is.Not.Null, "les réglages du premier boss ne sont pas à " + TroisEnnemisTests.CHEMIN_DU_BOSS);
            Assert.That(sonneur.nomALEcran, Is.Not.Empty.And.Not.EqualTo(premier.nomALEcran), "le sonneur porte le nom du premier boss : le test ne prouve rien");
            reglages.pointsDeVie = 1;
            Assert.That(controle.Tombe, Is.False, "le héros est tombé avant le combat : le test ne prouve rien");
            var ecran = PoserLEcranDeMort();
            Entrer();
            JouerJusqua(() => controle.Tombe, BORNE_S, "le sonneur ne fait pas tomber le héros en une minute de jeu");
            Assert.That(boss.Engage, Is.True, "le sonneur n'est plus engagé à la chute : le test ne prouve rien");
            Assert.That(boss.Fichier.name, Is.EqualTo(SonneurTests.NOM_DU_FICHIER), "le boss engagé n'est pas le sonneur");
            Assert.That(run.Partie, Is.False, "une run est partie : l'arène du boss n'est plus celle du cercle, le test ne prouve rien");
            Assert.That(boss.CoupsResolus, Is.GreaterThan(0), "aucun coup du sonneur ne s'est résolu : le héros n'est pas tombé de son fait");
            Assert.That(boss.DerniereIssue, Is.EqualTo(IssueDuCoup.Touche), "le dernier coup du sonneur n'a pas touché le héros");

            Assert.That(boss.Reglages.nomALEcran, Is.EqualTo(sonneur.nomALEcran), "les réglages du boss engagé ne sont pas ceux du sonneur");
            Assert.That(controle.DernierCoupRecu, Is.EqualTo(sonneur.nomALEcran), "le héros ne retient pas le sonneur pour dernier coup");
            ecran.Avancer(0, false, false);
            Assert.That(ecran.Ouvert, Is.True, "l'écran de mort ne s'ouvre pas à la chute");
            Assert.That(ecran.TombeAuBoss, Is.True, "l'écran ne voit pas la chute au boss");
            Assert.That(ecran.Salle.text, Is.EqualTo("Au boss"));
            Assert.That(ecran.Salle.text, Is.EqualTo(EcranDeMort.PHRASE_DU_BOSS));
            Assert.That(ecran.Salle.gameObject.activeSelf, Is.True, "la ligne « Au boss » est cachée");
            Assert.That(ecran.Auteur, Is.EqualTo(sonneur.nomALEcran), "l'écran ne nomme pas le sonneur");
            Assert.That(ecran.Coup.text, Is.EqualTo(string.Format(EcranDeMort.PHRASE_DU_COUP, sonneur.nomALEcran)), "l'écran ne dit pas le sonneur pour dernier coup");
        }

        // ------------------------------- l'ambiance

        // Face au sonneur, aux Orgues, l'ambiance prend celle des Orgues, lieu « Boss » ; à chaque section entendue, la
        // lumière visée a la teinte de cette section dans l'ambiance des Orgues, et ces teintes diffèrent entre elles.
        [Test]
        public void FaceAuSonneurLAmbianceEstCelleDesOrguesEtSaTeinteSuitLaSectionEntendue()
        {
            MonterAuxOrgues();
            var orgues = run.lieux.First(l => l.nom == RunEnSceneEnEssai.ORGUES).ambiance;
            var arene = AssetDatabase.LoadAssetAtPath<ReglagesDeLAmbiance>(RunEnSceneEnEssai.CHEMIN_DE_L_AMBIANCE);
            Assert.That(orgues, Is.Not.Null, "le lieu des Orgues n'a pas d'ambiance");
            Assert.That(arene, Is.Not.Null, "l'ambiance de l'arène n'est pas à " + RunEnSceneEnEssai.CHEMIN_DE_L_AMBIANCE);
            Assert.That(orgues, Is.Not.SameAs(arene), "les Orgues ont l'ambiance de l'arène : le test ne prouve rien");
            var teintes = orgues.teintesDesSections;
            Assert.That(teintes, Has.Length.EqualTo(Plan.Phases.Count), "l'ambiance des Orgues n'a pas une teinte par section du sonneur");
            for (int i = 0; i < teintes.Length; i++)
                for (int j = i + 1; j < teintes.Length; j++)
                    Assert.That(AmbianceDeLAreneTests.Proche(teintes[i], teintes[j]), Is.False, "les teintes " + i + " et " + j + " des Orgues sont égales : le test ne prouve rien");

            var ambiance = AmbianceDeLAreneTests.PoserLAmbiance(aDetruire, AILLEURS, horloge, run, boss, null);
            void ImageEtAmbiance()
            {
                Image(ProchaineImage);
                ambiance.Actualiser();
            }
            // Joue jusqu'à la fin du fondu en cours ; au-delà de sa durée sur l'horloge audio, plus une marge, le test échoue.
            void FinirLeFondu()
            {
                double fin = source.TempsDsp + ambiance.reglages.dureeDuFondu + 0.5;
                while (ambiance.PartDuFondu < 1)
                {
                    Assert.That(source.TempsDsp, Is.LessThan(fin), "le fondu ne finit pas en sa durée");
                    ImageEtAmbiance();
                }
            }

            ambiance.Actualiser();
            Assert.That(ambiance.reglages, Is.SameAs(orgues), "l'ambiance ne prend pas celle des Orgues");
            Entrer();
            AttendreLaPremierePhase();
            ambiance.Actualiser();
            FinirLeFondu();
            AmbianceDeLAreneTests.EstLAmbianceDe(ambiance, AmbianceDeLArene.Lieu.Boss, 0, "au couplet des Orgues");

            for (int section = 1; section < teintes.Length; section++)
            {
                Assert.That(Combat.Phase, Is.EqualTo(section - 1), "le sonneur n'est pas dans la phase " + (section - 1));
                Assert.That(Combat.Chancelle, Is.False, "le sonneur chancelle déjà");
                ViderLaPart();
                Assert.That(horloge.PlanDesSections.SectionVoulue, Is.EqualTo(section), "la part vidée ne demande pas la section " + section + " : le test ne prouve rien");
                ambiance.Actualiser();
                Assert.That(ambiance.Section, Is.EqualTo(section - 1), "la teinte suit la section demandée avant qu'elle s'entende");
                double fin = source.TempsDsp + 10;
                int avant = 0;
                while (ambiance.Section != section)
                {
                    Assert.That(source.TempsDsp, Is.LessThan(fin), "la section " + section + " ne s'entend pas");
                    ImageEtAmbiance();
                    Assert.That(ambiance.Section, Is.EqualTo(horloge.PlanDesSections.SectionEntendue(horloge.EchantillonsJoues)), "la teinte n'est pas celle de la section entendue");
                    if (ambiance.Section == section - 1) avant++;
                }
                Assert.That(avant, Is.GreaterThan(0), "aucune image entre la demande et la section " + section + " : le test ne prouve rien");
                FinirLeFondu();
                AmbianceDeLAreneTests.EstLAmbianceDe(ambiance, AmbianceDeLArene.Lieu.Boss, section, "à la section " + section + " des Orgues");
            }
        }

        // ------------------------------- le sonneur endurci par la porte de la run

        // La porte de la dernière halte des Orgues engage le sonneur avec la contrainte « ennemis endurcis » de la run : sur
        // la scène d'essai de la run, comme pour le premier boss, sur le fichier de run complet.
        public class Endurci : RunEnSceneEnEssai
        {
            protected override string CheminDuFichierDeRun => CHEMIN_DE_LA_RUN_COMPLETE;

            const string ENDURCIS = "ennemis-endurcis";

            // L'état écrit d'un joueur qui connaît le départ du butin, n'a rien gardé, compte `victoires` et a pris `prises`.
            string Etat(int victoires, params string[] prises) => new EtatDuJoueur(Butin, Butin.Depart, new Objet[0], victoires, prises).Ecrire();

            // Avec la contrainte, chaque part du sonneur engagé par la porte a sa vie du plan fois le facteur de la run,
            // arrondie au point supérieur, et la barre a ses parts à la mesure de ces vies, pleine à l'entrée de la phase,
            // à moitié vide quand le sonneur a perdu la moitié de la vie de sa part. Sans elle, les vies sont celles du plan.
            [TestCase(true, TestName = "LeSonneurDeLaRunEstEndurciPartParPartEtSaBarreSuitSesVies")]
            [TestCase(false, TestName = "LeSonneurDeLaRunSansContrainteALesViesDuPlan")]
            public void LeSonneurEngageParLaPorteALaVieDeLaContrainteEtSaBarreLaSuit(bool avec)
            {
                UtiliserUnFichierDuJoueur(avec ? Etat(1, ENDURCIS) : Etat(1));
                Assert.That(run.ChangerDeLieu(), Is.True, "les Orgues ne se choisissent pas : le test ne prouve rien");
                EntrerDansLeCercle(TEMPS_DE_L_ENTREE);
                Assert.That(run.Run.Lieu.Nom, Is.EqualTo(ORGUES), "la run ne part pas aux Orgues");
                Assert.That(run.Run.Contraintes.Select(c => c.Nom).Contains(ENDURCIS), Is.EqualTo(avec), "la run ne part pas avec la contrainte prise, ou la prend sans elle");
                JouerJusquALaHalteDuBoss();
                Franchir(0);
                Assert.That(run.AuBoss, Is.True, "la porte de la dernière halte ne mène pas au boss");
                Assert.That(boss.Engage, Is.True, "la porte du boss des Orgues n'engage aucun boss");
                Assert.That(boss.Fichier.name, Is.EqualTo(SonneurTests.NOM_DU_FICHIER), "la porte des Orgues n'engage pas le sonneur");

                var plan = boss.Plan;
                decimal facteur = run.Run.Chiffres.FacteurDeVie;
                if (avec) Assert.That(facteur, Is.GreaterThan(1m), "le facteur de vie de la run vaut 1 : le test ne prouve rien");
                else Assert.That(facteur, Is.EqualTo(1m), "la run sans contrainte endurcit le boss");
                // La vie du plan fois le facteur, arrondie au point supérieur.
                var attendues = plan.Phases.Select(p => (int)decimal.Ceiling(p.Vie * facteur)).ToList();
                Assert.That(attendues, Has.Count.EqualTo(plan.Phases.Count));
                for (int i = 0; i < plan.Phases.Count; i++)
                {
                    if (avec) Assert.That(attendues[i], Is.GreaterThan(plan.Phases[i].Vie), "la part " + i + " n'est pas endurcie : le test ne prouve rien");
                    Assert.That(boss.Combat.VieDeLaPhase(i), Is.EqualTo(attendues[i]), "la part " + i + " du sonneur de la run n'a pas " + attendues[i] + " points");
                }
                Assert.That(boss.Combat.VieDeLaPart, Is.EqualTo(attendues[0]), "la part du sonneur de la run ne part pas de " + attendues[0] + " points");
                TestContext.WriteLine("vies du plan " + string.Join(" / ", plan.Phases.Select(p => p.Vie)) + " ; facteur " + facteur + " ; vies du combat " + string.Join(" / ", attendues));

                var barre = Poser(new GameObject("Barre du boss d'essai")).AddComponent<BarreDuBoss>();
                barre.boss = boss;
                for (int images = 0; boss.Combat.Phase != 0 || boss.Combat.Chancelle; images++)
                {
                    Assert.That(images, Is.LessThan(TEMPS_MAX_PAR_SALLE / PAS), "la première phase du sonneur ne s'entend pas");
                    Image(atteint + PAS);
                }
                barre.Actualiser();
                Assert.That(barre.Fonds, Has.Count.EqualTo(plan.Phases.Count), "la barre n'a pas une part par phase");
                var r = boss.Reglages;
                float total = attendues.Sum();
                float utile = r.largeurDeLaBarre - (attendues.Count - 1) * r.ecartEntreLesParts;
                for (int i = 0; i < attendues.Count; i++)
                    Assert.That(barre.Fonds[i].rectTransform.sizeDelta.x, Is.EqualTo(utile * attendues[i] / total).Within(0.5f), "la largeur de la part " + i + " n'est pas à la mesure de sa vie");
                Assert.That(barre.Allumee(0), Is.True, "la part de la première phase n'est pas allumée");
                Assert.That(barre.Remplissage(0), Is.EqualTo(1f).Within(1e-4), "la part de la première phase ne part pas pleine");

                int moitie = attendues[0] / 2;
                boss.Corps.Encaisser(reglages, moitie, true);
                Assert.That(boss.Combat.VieDeLaPart, Is.EqualTo(attendues[0] - moitie), "le coup du test ne mord pas sur la part : la barre ne prouve rien");
                barre.Actualiser();
                Assert.That(barre.Remplissage(0), Is.EqualTo((attendues[0] - moitie) / (float)attendues[0]).Within(1e-4), "la barre ne se vide pas à la mesure de la vie de la part");
            }
        }
    }
}
