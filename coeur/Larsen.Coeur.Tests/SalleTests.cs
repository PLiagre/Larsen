using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Larsen.Coeur.Tests
{
    /// <summary>
    /// Une salle se décrit en données : une suite de vagues, chacune avec ses ennemis et ce qui la fait
    /// partir. Son déroulement se compte en temps du morceau, lus sur l'horloge audio : une vague part
    /// sur un temps, la première des deux fois où un nombre de temps est passé depuis la précédente, ou
    /// où il reste assez peu d'ennemis.
    /// </summary>
    public class SalleTests
    {
        private static string CheminDeLaSalleDEssai => Path.Combine(DossierDuCoeur.Racine(), "salles", "essai.txt");

        private static Salle SalleDEssai() => Salle.LireFichier(CheminDeLaSalleDEssai);

        // Un combat joué temps par temps : la salle s'ouvre au temps `ouverture`, et `tombes` dit combien
        // d'ennemis sont tombés quand le morceau atteint chaque temps (le total depuis l'ouverture). Rend
        // le temps de départ de chaque vague, dans l'ordre où elles partent.
        private static List<DepartDeVague> Jouer(Salle salle, long ouverture, long dernierTemps, Func<long, int> tombes, decimal facteurDeDelai = 1m)
        {
            var deroulement = new DeroulementDeLaSalle(salle, facteurDeDelai);
            deroulement.Ouvrir(ouverture);
            var departs = new List<DepartDeVague>();
            int entres = 0;
            for (long temps = ouverture; temps <= dernierTemps; temps++)
            {
                int restants = Math.Max(0, entres - tombes(temps));
                foreach (DepartDeVague depart in deroulement.Avancer(temps, restants))
                {
                    departs.Add(depart);
                    entres += depart.Vague.Ennemis.Count;
                }
            }
            return departs;
        }

        // Ce qui sépare un relevé de ce qu'il devait être : un relevé vide ne prouve rien, une vague de
        // trop ou de moins, une vague hors de son rang, ou partie à un autre temps.
        internal static List<string> Fautes(IReadOnlyList<DepartDeVague> departs, IReadOnlyList<long> tempsAttendus)
        {
            var fautes = new List<string>();
            if (departs.Count == 0)
            {
                fautes.Add("aucune vague n'est partie : le relevé ne prouve rien");
                return fautes;
            }
            if (departs.Count != tempsAttendus.Count)
            {
                fautes.Add($"{departs.Count} vagues parties au lieu de {tempsAttendus.Count}");
            }
            for (int i = 0; i < Math.Min(departs.Count, tempsAttendus.Count); i++)
            {
                if (departs[i].Indice != i)
                {
                    fautes.Add($"la vague partie au rang {i + 1} est la vague {departs[i].Indice + 1}");
                }
                if (departs[i].Temps != tempsAttendus[i])
                {
                    fautes.Add($"la vague {i + 1} part au temps {departs[i].Temps} au lieu de {tempsAttendus[i]}");
                }
            }
            return fautes;
        }

        // ------------------------------- la salle d'essai

        [Test]
        public void LaSalleDEssaiSeLitAvecSesVaguesDansLOrdre()
        {
            Salle salle = SalleDEssai();

            Assert.That(salle.Vagues.Count, Is.EqualTo(3));
            Assert.That(salle.NombreDEnnemis, Is.EqualTo(7));

            Assert.That(salle.Vagues[0].TempsApres, Is.EqualTo(4));
            Assert.That(salle.Vagues[0].EnnemisRestants, Is.EqualTo(-1), "la première vague n'attend aucun ennemi restant");
            Assert.That(salle.Vagues[0].Ennemis.Select(e => e.Type), Is.EqualTo(new[] { "contact", "contact" }));

            Assert.That(salle.Vagues[1].TempsApres, Is.EqualTo(16));
            Assert.That(salle.Vagues[1].EnnemisRestants, Is.EqualTo(1));
            Assert.That(salle.Vagues[1].Ennemis.Select(e => e.Type), Is.EqualTo(new[] { "contact", "tireur" }));

            Assert.That(salle.Vagues[2].TempsApres, Is.EqualTo(16));
            Assert.That(salle.Vagues[2].EnnemisRestants, Is.EqualTo(0));
            Assert.That(salle.Vagues[2].Ennemis.Select(e => e.Type), Is.EqualTo(new[] { "lourd", "tireur", "contact" }));
        }

        [Test]
        public void SansEnnemiTombeChaqueVagueDeLaSalleDEssaiPartAuBoutDeSesTemps()
        {
            List<DepartDeVague> departs = Jouer(SalleDEssai(), ouverture: 8, dernierTemps: 80, tombes: _ => 0);

            // L'ouverture au temps 8 : 4 temps plus tard, puis 16, puis 16.
            Assert.That(Fautes(departs, new long[] { 12, 28, 44 }), Is.Empty);
            Assert.That(departs.Select(d => d.Cause), Has.All.EqualTo(CauseDuDepart.Temps));
        }

        [Test]
        public void UneVaguePartPlusTotQuandIlResteAssezPeuDEnnemis()
        {
            // La première vague part au temps 12 avec deux ennemis. Un tombe au temps 15 : il en reste un,
            // la deuxième vague part. Ses deux ennemis et le dernier de la première tombent au temps 20 :
            // il n'en reste aucun, la troisième part.
            int Tombes(long temps) => temps < 15 ? 0 : temps < 20 ? 1 : 4;

            List<DepartDeVague> departs = Jouer(SalleDEssai(), ouverture: 8, dernierTemps: 80, tombes: Tombes);

            Assert.That(Fautes(departs, new long[] { 12, 15, 20 }), Is.Empty);
            Assert.That(departs[0].Cause, Is.EqualTo(CauseDuDepart.Temps));
            Assert.That(departs[1].Cause, Is.EqualTo(CauseDuDepart.EnnemisRestants));
            Assert.That(departs[2].Cause, Is.EqualTo(CauseDuDepart.EnnemisRestants));
        }

        [Test]
        public void LesInstantsDesVaguesSontCeuxDeLaCarteDesTemps()
        {
            CarteDesTemps carte = CarteDesTemps.LireFichier(Path.Combine(DossierDuCoeur.Racine(), "cartes", "essai-120.txt"));
            List<DepartDeVague> departs = Jouer(SalleDEssai(), ouverture: 0, dernierTemps: 80, tombes: _ => 0);

            // À 120 battements par minute, un temps dure une demi-seconde : 2 s, 10 s, 18 s.
            Assert.That(departs.Select(d => carte.InstantDuTemps(d.Temps)), Is.EqualTo(new[] { 2.0, 10.0, 18.0 }));
        }

        // ------------------------------- le contrôle sait échouer

        [Test]
        public void UnReleveVideEchoue()
        {
            Assert.That(Fautes(new List<DepartDeVague>(), new long[] { 12, 28, 44 }), Is.Not.Empty);
            // La salle jamais ouverte ne rend aucune vague : son relevé est vide, donc fautif.
            var fermee = new DeroulementDeLaSalle(SalleDEssai());
            Assert.That(fermee.Avancer(100, 0), Is.Empty);
            Assert.That(Fautes(fermee.Avancer(200, 0), new long[] { 12, 28, 44 }), Is.Not.Empty);
        }

        [Test]
        public void UnDeroulementFautifEstVu()
        {
            List<DepartDeVague> departs = Jouer(SalleDEssai(), ouverture: 8, dernierTemps: 80, tombes: _ => 0);

            Assert.That(Fautes(departs, new long[] { 12, 28, 45 }), Has.Count.EqualTo(1), "un temps faux d'un seul temps n'est pas vu");
            Assert.That(Fautes(departs, new long[] { 12, 28 }), Is.Not.Empty, "une vague de trop n'est pas vue");
            Assert.That(Fautes(departs, new long[] { 12, 28, 44, 60 }), Is.Not.Empty, "une vague manquante n'est pas vue");
            // Une salle qui s'ouvre plus tard décale tout : le relevé le voit.
            Assert.That(Fautes(Jouer(SalleDEssai(), 9, 80, _ => 0), new long[] { 12, 28, 44 }), Has.Count.EqualTo(3));
        }

        // ------------------------------- le déroulement

        [Test]
        public void AvantLOuvertureRienNePart()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());

            Assert.That(deroulement.Ouverte, Is.False);
            Assert.That(deroulement.Avancer(1000, 0), Is.Empty);
            Assert.That(deroulement.VaguesParties, Is.EqualTo(0));
            Assert.That(deroulement.Finie(0), Is.False, "une salle jamais ouverte n'est pas finie");
        }

        [Test]
        public void LaSalleNeSOuvreQuUneFois()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(8);

            Assert.That(deroulement.Ouverte, Is.True);
            Assert.That(deroulement.TempsDOuverture, Is.EqualTo(8));
            Assert.Throws<InvalidOperationException>(() => deroulement.Ouvrir(9));
            Assert.Throws<ArgumentOutOfRangeException>(() => new DeroulementDeLaSalle(SalleDEssai()).Ouvrir(-1));
        }

        [Test]
        public void UneVagueNePartQuUneFoisQuelQueSoitLeNombreDeLectures()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(0);

            Assert.That(deroulement.Avancer(3, 0), Is.Empty);
            Assert.That(deroulement.Avancer(4, 0).Select(d => d.Indice), Is.EqualTo(new[] { 0 }));
            Assert.That(deroulement.Avancer(4, 2), Is.Empty, "relire le même temps fait repartir la vague");
            Assert.That(deroulement.Avancer(5, 2), Is.Empty);
            Assert.That(deroulement.VaguesParties, Is.EqualTo(1));
            Assert.That(deroulement.TempsDuDernierDepart, Is.EqualTo(4));
        }

        // Une image longue saute des temps : la vague part quand même, et garde le temps où elle devait partir.
        // Le délai de la suivante se compte depuis ce temps-là, pas depuis l'image qui l'a vue.
        [Test]
        public void UneLectureEnRetardGardeLeTempsOuLaVagueDevaitPartir()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(0);

            IReadOnlyList<DepartDeVague> departs = deroulement.Avancer(9, 0);

            Assert.That(departs.Select(d => d.Temps), Is.EqualTo(new long[] { 4 }));
            Assert.That(deroulement.Avancer(19, 2), Is.Empty);
            Assert.That(deroulement.Avancer(20, 2).Select(d => d.Temps), Is.EqualTo(new long[] { 20 }));
        }

        // Une lecture très en retard fait partir plusieurs vagues d'un coup, chacune à son temps.
        [Test]
        public void UneLectureTresEnRetardFaitPartirLesVaguesDuesChacuneASonTemps()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(0);

            IReadOnlyList<DepartDeVague> departs = deroulement.Avancer(100, 0);

            Assert.That(departs.Select(d => d.Indice), Is.EqualTo(new[] { 0, 1, 2 }));
            Assert.That(departs.Select(d => d.Temps), Is.EqualTo(new long[] { 4, 20, 36 }));
        }

        [Test]
        public void UnTempsQuiReculeNeFaitRienPartirNiRevenir()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(0);
            deroulement.Avancer(10, 0);

            Assert.That(deroulement.Avancer(2, 2), Is.Empty);
            Assert.That(deroulement.VaguesParties, Is.EqualTo(1));
        }

        // Les ennemis d'une vague qui vient de partir comptent tout de suite : la suivante, qui attend qu'il
        // en reste un, ne part pas dans la même lecture.
        [Test]
        public void LesEnnemisDUneVagueQuiPartComptentPourLaSuivante()
        {
            Salle salle = Salle.Lire("vague apres 0 : contact contact\nvague restants 1 : tireur\n");
            var deroulement = new DeroulementDeLaSalle(salle);
            deroulement.Ouvrir(0);

            Assert.That(deroulement.Avancer(0, 0).Select(d => d.Indice), Is.EqualTo(new[] { 0 }), "la seconde vague part avant que la première ait perdu un ennemi");
            Assert.That(deroulement.Avancer(1, 2), Is.Empty);
            Assert.That(deroulement.Avancer(2, 1).Select(d => d.Indice), Is.EqualTo(new[] { 1 }));
        }

        // Quand la vague précédente n'a pas plus d'ennemis que le seuil de la suivante, les deux partent ensemble.
        [Test]
        public void UnSeuilAuMoinsEgalAuxEnnemisEntresFaitPartirLesDeuxVaguesEnsemble()
        {
            Salle salle = Salle.Lire("vague apres 2 : contact\nvague restants 1 : tireur\n");
            var deroulement = new DeroulementDeLaSalle(salle);
            deroulement.Ouvrir(10);

            IReadOnlyList<DepartDeVague> departs = deroulement.Avancer(12, 0);

            Assert.That(departs.Select(d => d.Temps), Is.EqualTo(new long[] { 12, 12 }));
            Assert.That(departs[1].Cause, Is.EqualTo(CauseDuDepart.EnnemisRestants));
        }

        [Test]
        public void LaSalleEstFinieQuandLaDerniereVagueEstPartieEtQuIlNeResteAucunEnnemi()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(0);

            deroulement.Avancer(4, 0);
            Assert.That(deroulement.Finie(0), Is.False, "la salle est finie alors que deux vagues ne sont pas parties");
            deroulement.Avancer(40, 0);
            Assert.That(deroulement.ToutesLesVaguesSontParties, Is.True);
            Assert.That(deroulement.Finie(1), Is.False, "la salle est finie alors qu'un ennemi vit");
            Assert.That(deroulement.Finie(0), Is.True);
            Assert.Throws<ArgumentOutOfRangeException>(() => deroulement.Finie(-1));
            Assert.Throws<ArgumentOutOfRangeException>(() => deroulement.Avancer(41, -1));
        }

        // ------------------------------- le prochain départ par les temps

        [Test]
        public void SalleFermeeLeTempsDuProchainDepartEstMoinsUn()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());

            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(-1), "une salle fermée annonce un prochain départ");
        }

        [Test]
        public void SalleOuverteLeProchainDepartEstLOuverturePlusLeDelaiDeLaPremiere()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(8);

            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(12), "la première vague est due à l'ouverture plus son délai");
            deroulement.Avancer(11, 0);
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(12), "lire un temps avant l'échéance a déplacé le prochain départ");
        }

        // La précédente lue en retard garde son temps dû : la suivante se compte depuis lui, pas depuis la lecture.
        [Test]
        public void SalleEntreDeuxVaguesLeProchainDepartSeCompteDepuisLeTempsDuDeLaPrecedente()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(8);

            deroulement.Avancer(15, 0);

            Assert.That(deroulement.VaguesParties, Is.EqualTo(1));
            Assert.That(deroulement.TempsDuDernierDepart, Is.EqualTo(12));
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(28), "la deuxième vague est due à 12 + 16, pas à 15 + 16");
        }

        // Partie par les ennemis restants, la précédente a le temps lu : la suivante se compte depuis lui.
        [Test]
        public void SalleApresUnDepartParLesEnnemisRestantsLeProchainDepartSeCompteDepuisLeTempsLu()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(8);
            deroulement.Avancer(12, 0);

            IReadOnlyList<DepartDeVague> departs = deroulement.Avancer(15, 1);

            Assert.That(departs.Select(d => d.Cause), Is.EqualTo(new[] { CauseDuDepart.EnnemisRestants }));
            Assert.That(deroulement.TempsDuDernierDepart, Is.EqualTo(15));
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(31), "la troisième vague est due à 15 + 16");
        }

        [Test]
        public void SalleApresLaDerniereVagueLeProchainDepartEstMoinsUn()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(0);

            deroulement.Avancer(100, 0);

            Assert.That(deroulement.ToutesLesVaguesSontParties, Is.True);
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(-1), "il reste un prochain départ alors que toutes les vagues sont parties");
        }

        [Test]
        public void SalleDontLaProchaineVagueNAttendQueDesEnnemisLeProchainDepartEstMoinsUn()
        {
            Salle salle = Salle.Lire("vague apres 2 : contact contact\nvague restants 1 : tireur\n");
            var deroulement = new DeroulementDeLaSalle(salle);
            deroulement.Ouvrir(0);
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(2));

            deroulement.Avancer(2, 2);

            Assert.That(deroulement.VaguesParties, Is.EqualTo(1));
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(-1), "une vague sans délai annonce un temps de départ");
        }

        [Test]
        public void SalleUnTempsDeProchainDepartFauxDUnSeulTempsEstVu()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai());
            deroulement.Ouvrir(8);
            deroulement.Avancer(15, 0);

            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(28));
            Assert.That(deroulement.TempsDuProchainDepart, Is.Not.EqualTo(27), "un temps de moins n'est pas vu");
            Assert.That(deroulement.TempsDuProchainDepart, Is.Not.EqualTo(29), "un temps de plus n'est pas vu");
            Assert.That(deroulement.TempsDuProchainDepart, Is.Not.EqualTo(31), "le temps compté depuis la lecture et non depuis le temps dû n'est pas vu");
        }

        // ------------------------------- le format

        [Test]
        public void UnEnnemiPeutNommerSonEntree()
        {
            Salle salle = Salle.Lire("vague apres 0 : contact@nord tireur lourd@sud\n");

            Assert.That(salle.Vagues[0].Ennemis.Select(e => e.Type), Is.EqualTo(new[] { "contact", "tireur", "lourd" }));
            Assert.That(salle.Vagues[0].Ennemis.Select(e => e.Entree), Is.EqualTo(new[] { "nord", null, "sud" }));
        }

        [Test]
        public void LesCommentairesLesLignesVidesEtLesFinsDeLigneWindowsSontIgnores()
        {
            const string texte =
                "﻿# une salle\r\n" +
                "\r\n" +
                "vague apres 4 : contact   # la première\r\n" +
                "   \r\n" +
                "vague   restants   0   :   tireur   \r\n";

            Salle salle = Salle.Lire(texte);

            Assert.That(salle.Vagues.Count, Is.EqualTo(2));
            Assert.That(salle.Vagues[0].Ligne, Is.EqualTo(3));
            Assert.That(salle.Vagues[1].Ligne, Is.EqualTo(5));
            Assert.That(salle.Vagues[1].TempsApres, Is.EqualTo(-1));
            Assert.That(salle.Vagues[1].EnnemisRestants, Is.EqualTo(0));
        }

        [Test]
        public void LesDeuxPointsPeuventSeCollerAuxMots()
        {
            Salle salle = Salle.Lire("vague apres 4: contact\nvague restants 0 :tireur\n");

            Assert.That(salle.Vagues[0].TempsApres, Is.EqualTo(4));
            Assert.That(salle.Vagues[1].Ennemis[0].Type, Is.EqualTo("tireur"));
        }

        [Test]
        public void LesTypesEtLesEntreesConnusSontAcceptes()
        {
            var types = new[] { "contact", "tireur", "lourd" };
            var entrees = new[] { "nord", "sud" };

            Salle salle = Salle.Lire("vague apres 0 : contact@nord lourd\n", types, entrees);

            Assert.That(salle.NombreDEnnemis, Is.EqualTo(2));
            Assert.That(Salle.LireFichier(CheminDeLaSalleDEssai, types).Vagues.Count, Is.EqualTo(3), "la salle d'essai nomme un type que le jeu ne connaît pas");
        }

        // ------------------------------- le relevé au plus tard

        [Test]
        public void LeReleveAuPlusTardDitLeTempsDeChaqueVagueSiAucunEnnemiNeTombe()
        {
            Assert.That(SalleDEssai().DepartsAuPlusTard(), Is.EqualTo(new long[] { 4, 20, 36 }));
        }

        // Une vague qui n'attend que des ennemis tombés ne part jamais si aucun ne tombe : -1, et les
        // suivantes avec elle.
        [Test]
        public void UneVagueQuiNAttendQueDesEnnemisTombesNAPasDeTempsAuPlusTard()
        {
            Salle salle = Salle.Lire("vague apres 2 : contact contact\nvague restants 1 : tireur\nvague apres 8 : lourd\n");

            Assert.That(salle.DepartsAuPlusTard(), Is.EqualTo(new long[] { 2, -1, -1 }));
        }

        // ------------------------------- le délai pressé par une contrainte

        private static readonly decimal[] FacteursRefuses = { 0m, -0.5m, 1.01m, 2m };

        [Test]
        public void AvecLeFacteurUnDemiLaSalleDEssaiPartAuPlusTardAQuatreDouzeEtVingtTemps()
        {
            Salle salle = SalleDEssai();

            Assert.That(salle.DepartsAuPlusTard(0.5m), Is.EqualTo(new long[] { 4, 12, 20 }));
            Assert.That(salle.DepartsAuPlusTard(), Is.EqualTo(new long[] { 4, 20, 36 }), "sans facteur : le délai plein");

            List<DepartDeVague> departs = Jouer(salle, 0, 40, _ => 0, 0.5m);
            Assert.That(Fautes(departs, new long[] { 4, 12, 20 }), Is.Empty);
            Assert.That(departs.Select(d => d.Cause), Is.All.EqualTo(CauseDuDepart.Temps));
            Assert.That(Fautes(Jouer(salle, 0, 40, _ => 0), new long[] { 4, 20, 36 }), Is.Empty, "sans facteur : le déroulement d'aujourd'hui");
        }

        [Test]
        public void LeDeroulementPresseGardeLeTempsDuAvantLEcheanceEtLeProchainDepart()
        {
            var deroulement = new DeroulementDeLaSalle(SalleDEssai(), 0.5m);
            Assert.That(deroulement.FacteurDeDelai, Is.EqualTo(0.5m));
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(-1), "fermée");
            deroulement.Ouvrir(10);
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(14), "la première vague garde son délai");

            deroulement.Avancer(14, 2);
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(22), "8 temps, non 16, après le départ du temps 14");
            Assert.That(deroulement.Avancer(21, 2), Is.Empty);
            Assert.That(deroulement.Avancer(22, 2).Select(d => d.Temps), Is.EqualTo(new long[] { 22 }));
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(30));
        }

        [Test]
        public void SansFacteurLeFacteurDeDelaiVautUn()
        {
            Assert.That(new DeroulementDeLaSalle(SalleDEssai()).FacteurDeDelai, Is.EqualTo(1m));
            Assert.That(new DeroulementDeLaSalle(SalleDEssai(), 1m).FacteurDeDelai, Is.EqualTo(1m));
        }

        [Test]
        public void LaPremiereVagueNeBougePasSousLeFacteur()
        {
            Salle salle = Salle.Lire("vague apres 5 : contact\nvague apres 8 : tireur\n");

            Assert.That(salle.DepartsAuPlusTard(0.5m), Is.EqualTo(new long[] { 5, 9 }));
            Assert.That(Fautes(Jouer(salle, 0, 20, _ => 0, 0.5m), new long[] { 5, 9 }), Is.Empty);
            Assert.That(Fautes(Jouer(salle, 7, 30, _ => 0, 0.1m), new long[] { 12, 13 }), Is.Empty, "ouverte au temps 7, avec un facteur très bas");
        }

        [Test]
        public void UnDelaiImpairMonteAuTempsSuperieurEtUnDelaiDeUnResteUn()
        {
            Assert.That(Salle.Lire("vague apres 2 : contact\nvague apres 5 : contact\n").DepartsAuPlusTard(0.5m), Is.EqualTo(new long[] { 2, 5 }));
            Assert.That(Salle.Lire("vague apres 2 : contact\nvague apres 1 : contact\n").DepartsAuPlusTard(0.5m), Is.EqualTo(new long[] { 2, 3 }));
            Assert.That(Salle.Lire("vague apres 2 : contact\nvague apres 0 : contact\n").DepartsAuPlusTard(0.5m), Is.EqualTo(new long[] { 2, 2 }), "un délai de 0 reste 0");

            var deroulement = new DeroulementDeLaSalle(Salle.Lire("vague apres 2 : contact\nvague apres 5 : contact\n"), 0.5m);
            deroulement.Ouvrir(0);
            deroulement.Avancer(2, 1);
            Assert.That(deroulement.TempsDuProchainDepart, Is.EqualTo(5), "2 temps et demi montent à 3");
            Assert.That(deroulement.Avancer(4, 1), Is.Empty);
            Assert.That(deroulement.Avancer(5, 1).Select(d => d.Temps), Is.EqualTo(new long[] { 5 }));
        }

        [Test]
        public void LesEnnemisRestantsNeChangentPasSousLeFacteur()
        {
            Salle salle = Salle.Lire("vague apres 4 : contact contact\nvague apres 100 restants 1 : tireur\nvague restants 0 : lourd\n");

            // Un ennemi tombe au temps 6, deux de plus au temps 7 : la deuxième vague part au temps 6, la troisième au temps 7.
            Func<long, int> tombes = t => t >= 7 ? 3 : t >= 6 ? 1 : 0;
            foreach (decimal facteur in new[] { 1m, 0.5m, 0.1m })
            {
                List<DepartDeVague> departs = Jouer(salle, 0, 30, tombes, facteur);

                Assert.That(Fautes(departs, new long[] { 4, 6, 7 }), Is.Empty, $"facteur {facteur}");
                Assert.That(departs.Select(d => d.Cause), Is.EqualTo(new[] { CauseDuDepart.Temps, CauseDuDepart.EnnemisRestants, CauseDuDepart.EnnemisRestants }), $"facteur {facteur}");
            }
            Assert.That(salle.DepartsAuPlusTard(0.5m), Is.EqualTo(new long[] { 4, 54, -1 }), "sans ennemi tombé, la troisième ne part pas");
        }

        [Test]
        public void UnFacteurHorsDeZeroExcluUnInclusEstRefuseParLeConstructeurEtParLeReleve()
        {
            foreach (decimal facteur in FacteursRefuses)
            {
                Assert.Throws<ArgumentOutOfRangeException>(() => new DeroulementDeLaSalle(SalleDEssai(), facteur), $"constructeur, facteur {facteur}");
                Assert.Throws<ArgumentOutOfRangeException>(() => SalleDEssai().DepartsAuPlusTard(facteur), $"relevé, facteur {facteur}");
            }
            Assert.Throws<ArgumentNullException>(() => new DeroulementDeLaSalle(null!, 0.5m));
        }

        [Test]
        public void LeFacteurUnRedonneExactementLeDeroulementDAujourdHui()
        {
            Salle salle = SalleDEssai();
            Func<long, int> tombes = t => t >= 9 ? 1 : 0;

            Assert.That(salle.DepartsAuPlusTard(1m), Is.EqualTo(salle.DepartsAuPlusTard()));
            Assert.That(Jouer(salle, 3, 60, tombes, 1m).Select(d => (d.Indice, d.Temps, d.Cause)),
                Is.EqualTo(Jouer(salle, 3, 60, tombes).Select(d => (d.Indice, d.Temps, d.Cause))));
            Assert.That(new DeroulementDeLaSalle(salle).Salle, Is.SameAs(salle));
        }
    }
}
