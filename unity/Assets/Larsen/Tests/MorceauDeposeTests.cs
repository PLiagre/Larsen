using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using SourceAudioSimulee = Larsen.Tests.HorlogeDuMorceauTests.SourceAudioSimulee;

namespace Larsen.Tests
{
    // Le morceau déposé joué par l'horloge, à la place de la synthèse des salles. Le morceau d'essai (`MorceauDEssai` :
    // 100 battements par minute, 44 100 Hz, stéréo, 16 mesures, au format d'un morceau découpé) joue sur une sortie
    // simulée à 48 000 Hz, qui avance par tampons entiers et se lit à des images irrégulières.
    //   - Vingt minutes de boucle : le temps que l'horloge annonce (ramené dans la boucle) ne s'écarte jamais de plus de
    //     10 ms du temps qu'on entend (la position que joue la source, au vrai tempo de l'essai), et les quatre sources
    //     jouent le même échantillon, en clips stéréo à 44 100 Hz. Une boucle coupée un demi-temps trop longue, et une
    //     carte au tempo faussé de 0,5 battement par minute, sortent des 10 ms : le contrôle sait échouer.
    //   - Les temps du jeu sont ceux du morceau : une annonce d'ennemi de 2 temps dure 1,2 s d'horloge audio et frappe
    //     sur un temps entendu ; un geste sur un temps est jugé juste, à un demi-temps il ne l'est pas.
    //   - Le boss engagé puis quitté, le morceau déposé repart au début de sa boucle.
    //   - Sans morceau nommé, la synthèse joue et le journal le dit une fois ; chaque refus est dit avec sa raison, et la
    //     synthèse joue.
    public class MorceauDeposeTests
    {
        const int SORTIE = 48000;
        const int TAMPON = 256;
        const double SEUIL_MS = 10;
        const double VINGT_MINUTES_S = 1200;
        // Deux tours de boucle et un peu plus : assez pour qu'une boucle fausse se voie.
        const double DEUX_BOUCLES_S = 80;
        // Les durées des images, en millisecondes, jouées en boucle : de 7 à 33 ms, irrégulières.
        static readonly double[] IMAGES_MS = { 16.7, 7, 33, 11, 25, 16.7, 9, 31, 14, 20, 8.3 };
        const int ATTAQUES = 30;
        const int IMAGES_MAX = 200000;

        GameObject objet;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ReglagesDuMorceauEnSections boss;
        SourceAudioSimulee source;
        readonly List<SortieDuMorceauSimulee> simulees = new List<SortieDuMorceauSimulee>();
        readonly List<Object> aDetruire = new List<Object>();

        static double UnTempsS => 60.0 / MorceauDEssai.TEMPO;
        // Une image, plus le tampon dont l'horloge audio avance : ce qu'on voit d'un instant le suit au plus de cela.
        static double Tolerance => IMAGES_MS.Max() / 1000 * (1 + 1e-4) + (double)TAMPON / SORTIE;

        [TearDown]
        public void Ranger()
        {
            if (objet != null) Object.DestroyImmediate(objet);
            foreach (var o in aDetruire)
                if (o != null) Object.DestroyImmediate(o);
            aDetruire.Clear();
            if (temps != null) Object.DestroyImmediate(temps);
            if (couches != null) Object.DestroyImmediate(couches);
            if (boss != null) Object.DestroyImmediate(boss);
        }

        // L'horloge sur la sortie simulée, avec les réglages livrés, sans morceau parti.
        HorlogeDuMorceau PoserLHorloge()
        {
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();
            boss = SectionsEnSceneTests.BossLivre();
            Assert.That(couches.tempsParMesure, Is.EqualTo(MorceauDEssai.TEMPS_PAR_MESURE), "l'essai est écrit en mesures de " + MorceauDEssai.TEMPS_PAR_MESURE + " temps");
            objet = new GameObject("Morceau déposé d'essai", typeof(AudioSource));
            var horloge = objet.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioSimulee(SORTIE, TAMPON);
            simulees.Clear();
            horloge.FabriqueDesSorties = (rang, audio) =>
            {
                var sortie = new SortieDuMorceauSimulee(source, rang);
                simulees.Add(sortie);
                return sortie;
            };
            return horloge;
        }

        // Le morceau d'essai en donnée de morceau déposé, sa boucle sur toutes ses mesures depuis le premier temps.
        MorceauDepose Essai(string texteDeLaCarte = null)
        {
            var morceau = ScriptableObject.CreateInstance<MorceauDepose>();
            var clips = MorceauDEssai.Clips();
            aDetruire.AddRange(clips);
            aDetruire.Add(morceau);
            morceau.nom = "essai";
            morceau.premierTemps = 0;
            morceau.mesures = MorceauDEssai.MESURES;
            morceau.percussions = clips[0];
            morceau.basse = clips[1];
            morceau.reste = clips[2];
            morceau.voix = clips[3];
            morceau.carte = Texte(texteDeLaCarte ?? MorceauDEssai.TexteDeLaCarte());
            return morceau;
        }

        TextAsset Texte(string texte)
        {
            var asset = new TextAsset(texte);
            aDetruire.Add(asset);
            return asset;
        }

        AudioClip Clip(string nom, long trames, int frequence)
        {
            var clip = AudioClip.Create(nom, (int)trames, MorceauDEssai.CANAUX, frequence, false);
            aDetruire.Add(clip);
            return clip;
        }

        HorlogeDuMorceau PartirSur(MorceauDepose morceau)
        {
            var horloge = PoserLHorloge();
            Assert.That(horloge.ChoisirLeMorceauDesSalles(morceau), Is.True, "le morceau d'essai est refusé");
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.Boucle, Is.Not.Null, "le morceau déposé ne joue pas");
            return horloge;
        }

        static double Modulo(double a, double n) => (a % n + n) % n;

        // Le temps de l'essai qu'on entend à la position `position` de sa boucle, en temps (fractionnaires) : la boucle
        // commence sur un temps, au vrai tempo de l'essai.
        static double TempsEntendu(long position) => position / (double)MorceauDEssai.FREQUENCE * MorceauDEssai.TEMPO / 60;

        // Joue `duree` secondes d'horloge audio, image après image, et rend le plus grand écart, en millisecondes au vrai
        // tempo de l'essai, entre le temps que l'horloge annonce, ramené dans la boucle, et le temps qu'on entend. Les
        // quatre sources jouent le même échantillon à chaque image ; sans lecture, le relevé lève.
        double PireEcartMs(HorlogeDuMorceau horloge, double duree, out int recalages)
        {
            double tempsDeLaBoucle = (double)MorceauDEssai.MESURES * couches.tempsParMesure;
            double fin = source.TempsDsp + duree;
            double pire = 0;
            int lectures = 0;
            recalages = 0;
            for (int i = 0; source.TempsDsp < fin; i++)
            {
                source.Avancer(IMAGES_MS[i % IMAGES_MS.Length] / 1000);
                if (horloge.Actualiser() != 0) recalages++;
                if (!horloge.Commence) continue;
                var h = horloge.Horloge;
                double annonce = (h.Instant(horloge.EchantillonsJoues) - h.Carte.Decalage) * h.Carte.Tempo / 60;
                long position = horloge.Sorties[0].Position;
                for (int s = 1; s < horloge.Sorties.Count; s++)
                    if (horloge.Sorties[s].Position != position)
                        Assert.Fail("la source de « " + PistesDuMorceau.Noms[s] + " » joue l'échantillon " + horloge.Sorties[s].Position + ", celle des percussions " + position);
                double ecart = Modulo(annonce - TempsEntendu(position), tempsDeLaBoucle);
                ecart = Math.Min(ecart, tempsDeLaBoucle - ecart);
                pire = Math.Max(pire, ecart * UnTempsS * 1000);
                lectures++;
            }
            if (lectures == 0) throw new InvalidOperationException("aucune lecture de l'horloge : le relevé ne prouve rien");
            return pire;
        }

        // ------------------------------- l'horloge sur le morceau déposé

        [Test]
        public void VingtMinutesDeBoucleRestentDansLesDixMillisecondes()
        {
            var horloge = PartirSur(Essai());
            double pire = PireEcartMs(horloge, VINGT_MINUTES_S, out int recalages);
            Assert.That(pire, Is.LessThanOrEqualTo(SEUIL_MS), "le temps annoncé s'écarte du temps entendu");
            Assert.That(recalages, Is.EqualTo(0), "l'horloge a dû se recaler sans interruption de la musique");
            Assert.That(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), Is.GreaterThan(VINGT_MINUTES_S / UnTempsS - 2), "les vingt minutes n'ont pas été jouées");
        }

        [Test]
        public void LesQuatreSourcesJouentLaBoucleEnStereoASaFrequence()
        {
            var horloge = PartirSur(Essai());
            var pistes = MorceauDEssai.Pistes();
            Assert.That(horloge.Clips, Has.Count.EqualTo(PistesDuMorceau.Noms.Count), "une source par piste");
            Assert.That(simulees, Has.Count.EqualTo(PistesDuMorceau.Noms.Count));
            for (int i = 0; i < horloge.Clips.Count; i++)
            {
                var clip = horloge.Clips[i];
                string nom = PistesDuMorceau.Noms[i];
                Assert.That(clip.frequency, Is.EqualTo(MorceauDEssai.FREQUENCE), "« " + nom + " » ne joue pas à la fréquence de sa piste");
                Assert.That(clip.channels, Is.EqualTo(MorceauDEssai.CANAUX), "« " + nom + " » ne joue pas en stéréo");
                Assert.That(clip.samples, Is.EqualTo(MorceauDEssai.TramesDeLaBoucle), "« " + nom + " » n'a pas la longueur de la boucle");
                Assert.That(simulees[i].Clip, Is.SameAs(clip), "la source " + i + " ne joue pas le clip de sa piste");
                Assert.That(simulees[i].DepartProgramme, Is.EqualTo(horloge.Depart), "« " + nom + " » ne part pas au départ de l'horloge");
                var lu = new float[MorceauDEssai.TramesDeLaBoucle * MorceauDEssai.CANAUX];
                Assert.That(clip.GetData(lu, 0), Is.True);
                var attendu = new float[lu.Length];
                Array.Copy(pistes[i], MorceauDEssai.PremiereTrameDeLaBoucle * MorceauDEssai.CANAUX, attendu, 0, attendu.Length);
                Assert.That(lu, Is.EqualTo(attendu), "le clip de « " + nom + " » n'est pas la boucle de sa piste");
            }
            Assert.That(horloge.Horloge.Frequence, Is.EqualTo(SORTIE), "l'horloge compte à la fréquence de la sortie");
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(MorceauDEssai.TEMPO), "le tempo vient de la carte");
            Assert.That(horloge.PlanDesCouches, Is.Not.Null, "les couches du morceau déposé n'ont pas de plan");
            Assert.That(horloge.Gains.Select(g => g.Couche), Is.EqualTo(Enumerable.Range(0, PistesDuMorceau.Noms.Count)), "chaque source n'est pas branchée sur sa couche");
        }

        [Test]
        public void UneBoucleDUnDemiTempsDeTropSortDesDixMillisecondes()
        {
            var horloge = PoserLHorloge();
            long trop = MorceauDEssai.TramesParTemps / 2;
            long longueur = MorceauDEssai.TramesDeLaBoucle + trop;
            var pistes = MorceauDEssai.Pistes();
            var clips = new List<AudioClip>();
            for (int i = 0; i < pistes.Length; i++)
            {
                var donnees = new float[longueur * MorceauDEssai.CANAUX];
                Array.Copy(pistes[i], MorceauDEssai.PremiereTrameDeLaBoucle * MorceauDEssai.CANAUX, donnees, 0, donnees.Length);
                var clip = AudioClip.Create("fautive " + PistesDuMorceau.Noms[i], (int)longueur, MorceauDEssai.CANAUX, MorceauDEssai.FREQUENCE, false);
                clip.SetData(donnees, 0);
                clips.Add(clip);
            }
            horloge.ChoisirLaBoucleDesSalles(new BoucleDuMorceau("fautive", CarteDesTemps.ATempoConstant(MorceauDEssai.TEMPO, 0), clips));
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.Boucle, Is.Not.Null);
            Assert.That(PireEcartMs(horloge, DEUX_BOUCLES_S, out _), Is.GreaterThan(SEUIL_MS), "une boucle trop longue d'un demi-temps passe le contrôle");
        }

        [Test]
        public void UneCarteAuTempoFausseSortDesDixMillisecondes()
        {
            var horloge = PartirSur(Essai(MorceauDEssai.TexteDeLaCarte(MorceauDEssai.TEMPO + 0.5)));
            Assert.That(PireEcartMs(horloge, DEUX_BOUCLES_S, out _), Is.GreaterThan(SEUIL_MS), "une carte faussée d'un demi-battement par minute passe le contrôle");
        }

        // ------------------------------- les temps du jeu

        // Le premier échantillon de l'horloge audio à partir de `instant`, et l'horloge relue là.
        void AllerA(HorlogeDuMorceau horloge, double instant)
        {
            while (source.TempsDsp < instant) source.Avancer(0.001);
            horloge.Actualiser();
        }

        [Test]
        public void UneAnnonceDUnTempsDureSixDixiemes()
        {
            var horloge = PartirSur(Essai());
            var reglage = EnnemiTests.ReglageLivre();
            aDetruire.Add(reglage);
            Assert.That(reglage.tempsDAnnonce, Is.EqualTo(1), "l'ennemi livré annonce son coup sur 1 temps");
            double duree = reglage.tempsDAnnonce * UnTempsS;
            Assert.That(duree, Is.EqualTo(0.6).Within(1e-9), "1 temps du morceau d'essai (100 battements par minute) ne font pas 0,6 s");
            var ennemi = new Ennemi(reglage);
            var ici = Vector2.zero;
            var heros = Vector2.right * (reglage.porteeDeDeclenchement / 2);
            double apparition = -1;
            bool enCours = false;
            int frappes = 0;
            for (int i = 0; i < IMAGES_MAX && frappes < ATTAQUES; i++)
            {
                double dt = IMAGES_MS[i % IMAGES_MS.Length] / 1000;
                source.Avancer(dt);
                horloge.Actualiser();
                int avant = ennemi.AttaquesLancees;
                var pas = ennemi.Avancer((float)dt, ici, heros, horloge.Commence ? horloge.Horloge : null, horloge.EchantillonsJoues, 0);
                if (ennemi.AttaquesLancees > avant)
                {
                    enCours = true;
                    apparition = -1;
                }
                if (enCours && ennemi.ZoneVisible && apparition < 0) apparition = source.TempsDsp;
                if (!pas.Frappe) continue;
                Assert.That(apparition, Is.GreaterThanOrEqualTo(0), "le coup frappe sans que sa zone se soit montrée");
                Assert.That(pas.Attaque.Frappe - pas.Attaque.Debut, Is.EqualTo(reglage.tempsDAnnonce), "l'annonce ne dure pas 1 temps du morceau");
                Assert.That(pas.Attaque.InstantDeLaFrappe - pas.Attaque.InstantDuDebut, Is.EqualTo(duree).Within(1e-9), "1 temps du morceau ne font pas 0,6 s");
                Assert.That(source.TempsDsp - apparition, Is.EqualTo(duree).Within(Tolerance), "l'annonce ne dure pas 0,6 s d'horloge audio");
                double entendu = TempsEntendu(horloge.Sorties[0].Position);
                Assert.That(Math.Abs(entendu - Math.Round(entendu)) * UnTempsS, Is.LessThanOrEqualTo(Tolerance), "le coup ne frappe pas sur un temps qu'on entend");
                enCours = false;
                frappes++;
            }
            Assert.That(frappes, Is.EqualTo(ATTAQUES), "l'ennemi n'a pas frappé assez de coups : le relevé ne prouve rien");
            Assert.That(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), Is.GreaterThan(MorceauDEssai.MESURES * MorceauDEssai.TEMPS_PAR_MESURE), "les coups n'ont pas passé un tour de boucle");
        }

        [Test]
        public void UnGesteSeJugeSurLesTempsDuMorceauDepose()
        {
            var horloge = PartirSur(Essai());
            // Des temps du premier tour de boucle et du suivant.
            foreach (long k in new long[] { 0, 1, 7, 63, 64, 70 })
            {
                AllerA(horloge, horloge.Depart + k * UnTempsS);
                Assert.That(horloge.Juger(out var juste), Is.True, "le geste du temps " + k + " n'est pas jugé");
                Assert.That(juste.SurLeTemps, Is.True, "un geste sur le temps " + k + " est jugé hors du temps (" + juste + ")");
                Assert.That(juste.Indice, Is.EqualTo(k));
                double entendu = TempsEntendu(horloge.Sorties[0].Position);
                Assert.That(Math.Abs(entendu - Math.Round(entendu)) * UnTempsS, Is.LessThanOrEqualTo(Tolerance), "le temps " + k + " jugé n'est pas un temps qu'on entend");

                AllerA(horloge, horloge.Depart + (k + 0.5) * UnTempsS);
                Assert.That(horloge.Juger(out var aCote), Is.True);
                Assert.That(aCote.SurLeTemps, Is.False, "un geste à un demi-temps du temps " + k + " est jugé sur le temps");
            }
        }

        // ------------------------------- le boss

        [Test]
        public void AuRetourDuBossLeMorceauDeposeRepartAuDebutDeSaBoucle()
        {
            var horloge = PartirSur(Essai());
            var boucle = horloge.Boucle;
            source.Avancer(temps.delaiDuDepart + 7.3);
            var deLEssai = simulees.ToList();

            Assert.That(horloge.ChangerDeMorceau(boss), Is.True, "le morceau du boss ne part pas");
            Assert.That(horloge.Boucle, Is.Null, "le morceau déposé joue encore face au boss");
            Assert.That(horloge.ReglagesEnSections, Is.SameAs(boss));
            Assert.That(deLEssai.Select(s => s.Joue), Is.All.False, "une piste du morceau déposé joue encore face au boss");

            source.Avancer(temps.delaiDuDepart + 5.1);
            double retour = source.TempsDsp;
            Assert.That(horloge.RevenirAuMorceauDuLieu(), Is.True, "le jeu ne revient pas au morceau des salles");

            Assert.That(horloge.Boucle, Is.SameAs(boucle), "le morceau déposé ne revient pas");
            Assert.That(horloge.Morceau, Is.Null, "la synthèse revient à sa place");
            Assert.That(horloge.Horloge.Carte.Tempo, Is.EqualTo(MorceauDEssai.TEMPO));
            Assert.That(horloge.Depart, Is.EqualTo(retour + temps.delaiDuDepart), "le morceau déposé ne repart pas délai du départ plus loin");
            Assert.That(horloge.EchantillonsJoues, Is.EqualTo(0), "les temps du morceau déposé ne repartent pas de zéro");
            var revenues = horloge.Sorties.Cast<SortieDuMorceauSimulee>().ToList();
            Assert.That(revenues, Has.Count.EqualTo(PistesDuMorceau.Noms.Count));
            for (int i = 0; i < revenues.Count; i++)
            {
                Assert.That(revenues[i].Clip, Is.SameAs(boucle.Clips[i]), "la source " + i + " ne rejoue pas la boucle de sa piste");
                Assert.That(revenues[i].DepartProgramme, Is.EqualTo(horloge.Depart), "les pistes ne repartent pas ensemble");
            }

            AllerA(horloge, horloge.Depart);
            Assert.That(horloge.Horloge.TempsEnCours(horloge.EchantillonsJoues), Is.EqualTo(0), "le morceau déposé ne repart pas sur son premier temps");
            Assert.That(revenues[0].Position, Is.LessThanOrEqualTo((long)Math.Ceiling(Tolerance * MorceauDEssai.FREQUENCE)), "le morceau déposé ne repart pas au début de sa boucle");
            Assert.That(PireEcartMs(horloge, DEUX_BOUCLES_S, out _), Is.LessThanOrEqualTo(SEUIL_MS), "après le boss, le temps annoncé quitte le temps entendu");
        }

        // ------------------------------- sans morceau, ou refusé

        [Test]
        public void SansMorceauNommeLaSyntheseJoueEtLeJournalLeDitUneFois()
        {
            Assert.That(MorceauDesSalles.Livre(), Is.Not.Null, "la donnée du morceau des salles n'est pas dans Resources");
            var horloge = PoserLHorloge();
            int vues = 0;
            Application.LogCallback compter = (message, pile, type) =>
            {
                if (message.Contains(HorlogeDuMorceau.AUCUN_MORCEAU_DEPOSE)) vues++;
            };
            Application.logMessageReceived += compter;
            try
            {
                LogAssert.Expect(LogType.Log, new Regex(Regex.Escape(HorlogeDuMorceau.AUCUN_MORCEAU_DEPOSE)));
                Assert.That(horloge.ChoisirLeMorceauDesSalles(null), Is.False);
                Assert.That(horloge.Demarrer(source), Is.True);
                Assert.That(horloge.Boucle, Is.Null, "un morceau déposé joue sans être nommé");
                Assert.That(horloge.Morceau, Is.Not.Null, "la synthèse ne joue pas");

                source.Avancer(temps.delaiDuDepart + 3);
                Assert.That(horloge.ChangerDeMorceau(boss), Is.True);
                source.Avancer(temps.delaiDuDepart + 3);
                Assert.That(horloge.RevenirAuMorceauDuLieu(), Is.True);
                Assert.That(horloge.Morceau, Is.Not.Null, "la synthèse ne revient pas après le boss");
            }
            finally
            {
                Application.logMessageReceived -= compter;
            }
            Assert.That(vues, Is.EqualTo(1), "le journal ne dit pas une seule fois que la synthèse joue");
        }

        public enum Refus { PisteAbsente, PisteCourte, FrequenceDifferente, CarteSansTempo, CarteQuiListeSesTemps, BoucleTropLongue, BoucleSansMesure }

        [TestCase(Refus.PisteAbsente, "la piste « voix » est absente")]
        [TestCase(Refus.PisteCourte, "la piste « basse » fait")]
        [TestCase(Refus.FrequenceDifferente, "la piste « basse » est à 48000 Hz")]
        [TestCase(Refus.CarteSansTempo, "la carte est refusée")]
        [TestCase(Refus.CarteQuiListeSesTemps, "tempo constant")]
        [TestCase(Refus.BoucleTropLongue, "après la fin du morceau")]
        [TestCase(Refus.BoucleSansMesure, "au moins une mesure")]
        public void UnMorceauFautifEstRefuseAvecSaRaisonEtLaSyntheseJoue(Refus refus, string raison)
        {
            var horloge = PoserLHorloge();
            var morceau = Essai();
            switch (refus)
            {
                case Refus.PisteAbsente: morceau.voix = null; break;
                case Refus.PisteCourte: morceau.basse = Clip("basse courte", MorceauDEssai.Trames - MorceauDEssai.TramesParTemps, MorceauDEssai.FREQUENCE); break;
                case Refus.FrequenceDifferente: morceau.basse = Clip("basse à 48 kHz", MorceauDEssai.Trames, SORTIE); break;
                case Refus.CarteSansTempo: morceau.carte = Texte(MorceauDEssai.TexteDeLaCarteSansTempo()); break;
                case Refus.CarteQuiListeSesTemps: morceau.carte = Texte(MorceauDEssai.TexteDeLaCarte() + "temps 0 0.6 1.2\n"); break;
                case Refus.BoucleTropLongue: morceau.mesures = MorceauDEssai.MESURES + 1; break;
                case Refus.BoucleSansMesure: morceau.mesures = 0; break;
            }
            LogAssert.Expect(LogType.Error, new Regex("refusé.*" + Regex.Escape(raison)));
            Assert.That(horloge.ChoisirLeMorceauDesSalles(morceau), Is.False, "le morceau fautif est accepté");
            Assert.That(horloge.BoucleDesSalles, Is.Null);
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.Boucle, Is.Null, "le morceau fautif joue");
            Assert.That(horloge.Morceau, Is.Not.Null, "la synthèse ne joue pas à la place du morceau refusé");
        }

        [Test]
        public void SansLesReglagesDesCouchesLeMorceauDeposeEstDitEtLaSyntheseJoue()
        {
            var horloge = PoserLHorloge();
            horloge.couches = null;
            LogAssert.Expect(LogType.Error, new Regex("demande les réglages des couches"));
            Assert.That(horloge.ChoisirLeMorceauDesSalles(Essai()), Is.False);
            Assert.That(horloge.Demarrer(source), Is.True);
            Assert.That(horloge.Boucle, Is.Null);
            Assert.That(horloge.Morceau, Is.Not.Null, "la synthèse ne joue pas");
        }

        [Test]
        public void LaVerificationDitSaRaisonSansLireLeSon()
        {
            var noms = PistesDuMorceau.Noms;
            PisteDeposee Saine(int i) => new PisteDeposee(noms[i], true, MorceauDEssai.Trames, MorceauDEssai.FREQUENCE, MorceauDEssai.CANAUX);
            var saines = Enumerable.Range(0, noms.Count).Select(Saine).ToArray();
            var plan = BoucleDuMorceau.Verifier(saines, MorceauDEssai.TexteDeLaCarte(), 0, MorceauDEssai.MESURES, MorceauDEssai.TEMPS_PAR_MESURE);
            Assert.That(plan.Debut, Is.EqualTo(MorceauDEssai.PremiereTrameDeLaBoucle), "la boucle ne commence pas sur le premier temps");
            Assert.That(plan.Longueur, Is.EqualTo(MorceauDEssai.TramesDeLaBoucle), "la boucle ne fait pas ses seize mesures");
            Assert.That(plan.Tempo, Is.EqualTo(MorceauDEssai.TEMPO));
            Assert.That(plan.Carte.Decalage, Is.EqualTo(0).Within(1.0 / MorceauDEssai.FREQUENCE), "la carte de la boucle ne part pas de son premier temps");

            var decalee = BoucleDuMorceau.Verifier(saines, MorceauDEssai.TexteDeLaCarte(), MorceauDEssai.TEMPS_PAR_MESURE, MorceauDEssai.MESURES - 1, MorceauDEssai.TEMPS_PAR_MESURE);
            Assert.That(decalee.Debut, Is.EqualTo(MorceauDEssai.PremiereTrameDeLaBoucle + MorceauDEssai.TEMPS_PAR_MESURE * MorceauDEssai.TramesParTemps), "une boucle qui part plus loin ne part pas sur son premier temps");

            Assert.That(() => BoucleDuMorceau.Verifier(saines, MorceauDEssai.TexteDeLaCarte(), -1, MorceauDEssai.MESURES, MorceauDEssai.TEMPS_PAR_MESURE),
                Throws.TypeOf<MorceauDeposeRefuse>().With.Message.Contains("négatif"));
            Assert.That(() => BoucleDuMorceau.Verifier(saines, null, 0, MorceauDEssai.MESURES, MorceauDEssai.TEMPS_PAR_MESURE),
                Throws.TypeOf<MorceauDeposeRefuse>().With.Message.Contains("carte"));
            Assert.That(() => BoucleDuMorceau.Verifier(saines.Take(noms.Count - 1).ToArray(), MorceauDEssai.TexteDeLaCarte(), 0, MorceauDEssai.MESURES, MorceauDEssai.TEMPS_PAR_MESURE),
                Throws.TypeOf<MorceauDeposeRefuse>().With.Message.Contains("« voix » est absente"));
        }
    }
}
