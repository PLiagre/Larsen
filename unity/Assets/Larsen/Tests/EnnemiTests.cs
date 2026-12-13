using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'ennemi de contact, joué sans scène : ses coups tombent sur les temps de la carte. Le morceau joue sur une horloge
    // audio simulée, qui avance par tampons de mixage entiers et se lit à des images irrégulières, de 7 à 33 ms. Le héros
    // se tient à portée : l'ennemi enchaîne annonce, frappe et récupération. Chaque attaque est relevée (son temps de
    // début, celui de sa frappe, l'instant où sa zone se voit, où elle est pleine, où le coup se résout), et un contrôle
    // pur juge le relevé : il échoue sur un relevé vide, et sur celui d'un ennemi fautif qui montre sa zone dès qu'il
    // décide. Tous les chiffres viennent du réglage livré.
    public class EnnemiTests
    {
        public const string CHEMIN_DU_REGLAGE = "Assets/Larsen/Ennemis/ReglagesDeLEnnemi.asset";

        const int ATTAQUES = 200;
        const int IMAGES_MAX = 2000000;
        // Les durées des images, en secondes, jouées en boucle : de 7 à 33 ms, irrégulières.
        static readonly double[] IMAGES_S = { 0.0167, 0.007, 0.033, 0.011, 0.025, 0.0167, 0.009, 0.031, 0.014, 0.02, 0.0083 };
        // Le retard de résolution d'un joueur sans décalage, à la demi-fenêtre de départ : 90 ms.
        const double RETARD_S = 0.09;
        const double TEMPO = 120;
        // La carte son bat un dix-millième plus vite que l'horloge du système.
        const double DERIVE = 1e-4;

        // Une image, plus le tampon dont l'horloge audio avance : la lecture qui suit un temps le voit au plus si tard.
        static double Tolerance(int frequence, int tampon) => IMAGES_S.Max() * (1 + DERIVE) + (double)tampon / frequence;

        // Une copie du réglage livré : un test qui la change ne touche pas à l'asset.
        public static ReglagesDeLEnnemi ReglageLivre()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDeLEnnemi>(CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null, "le réglage de l'ennemi n'est pas à " + CHEMIN_DU_REGLAGE);
            return Object.Instantiate(livre);
        }

        ReglagesDeLEnnemi r;

        [SetUp]
        public void Preparer() => r = ReglageLivre();

        [TearDown]
        public void Ranger() => Object.DestroyImmediate(r);

        // Ce qu'on a vu d'une attaque ; -1 pour un instant que le relevé n'a pas vu.
        public sealed class Releve
        {
            public long Debut, Frappe;
            public double Decision = -1, Apparition = -1, Pleine = -1, Resolution = -1;
        }

        // Joue l'ennemi, le héros à portée, jusqu'à `attaques` attaques résolues ; rend leur relevé, et la plus longue
        // avance de l'horloge audio d'une lecture à la suivante.
        static List<Releve> Jouer(ReglagesDeLEnnemi reglage, int frequence, int tampon, int attaques, out double pasMax)
        {
            var source = new HorlogeDuMorceauTests.SourceAudioSimulee(frequence, tampon, DERIVE);
            var lecture = new LectureDuMorceau(source, CarteDesTemps.ATempoConstant(TEMPO, 0), source.TempsDsp + IMAGES_S[0]);
            var ennemi = new Ennemi(reglage);
            var ici = Vector2.zero;
            var heros = Vector2.right * (reglage.porteeDeDeclenchement / 2);
            var releves = new List<Releve>();
            Releve enCours = null;
            double precedent = double.NaN;
            pasMax = 0;
            int resolues = 0;
            for (int i = 0; i < IMAGES_MAX && resolues < attaques; i++)
            {
                double dt = IMAGES_S[i % IMAGES_S.Length];
                source.Avancer(dt);
                var horloge = lecture.Commence ? lecture.Horloge : null;
                long joues = lecture.EchantillonsJoues;
                double instant = horloge != null ? horloge.Instant(joues) : double.NaN;
                if (!double.IsNaN(precedent)) pasMax = Math.Max(pasMax, instant - precedent);
                if (horloge != null) precedent = instant;

                int avant = ennemi.AttaquesLancees;
                var pas = ennemi.Avancer((float)dt, ici, heros, horloge, joues, RETARD_S);
                if (ennemi.AttaquesLancees > avant)
                {
                    enCours = new Releve { Debut = ennemi.Attaque.Debut, Frappe = ennemi.Attaque.Frappe, Decision = instant };
                    releves.Add(enCours);
                }
                if (enCours != null && ennemi.ZoneVisible && enCours.Apparition < 0) enCours.Apparition = instant;
                if (enCours != null && ennemi.ZoneVisible && ennemi.PartRemplie >= 1 && enCours.Pleine < 0) enCours.Pleine = instant;
                if (pas.Frappe)
                {
                    Assert.That(enCours, Is.Not.Null, "un coup se résout sans attaque décidée");
                    Assert.That(pas.Attaque.Debut, Is.EqualTo(enCours.Debut), "le coup résolu n'est pas celui de l'attaque relevée");
                    enCours.Resolution = instant;
                    resolues++;
                    // La zone a pu se remplir et le coup se résoudre à la même image : elle était pleine à cette image-là.
                    if (enCours.Pleine < 0 && instant >= ennemi.Attaque.InstantDeLaFrappe) enCours.Pleine = instant;
                    enCours = null;
                }
            }
            return releves.Where(x => x.Resolution >= 0).ToList();
        }

        // Les fautes d'un relevé : chaque attaque commence sur un temps de la carte et frappe `tempsDAnnonce` temps plus
        // loin ; sa zone apparaît au plus `tolerance` secondes après le temps du début, sans jamais le précéder, et est
        // pleine au plus `tolerance` après le temps de la frappe ; le coup ne se résout pas avant la frappe. Un relevé
        // vide est une faute : il ne prouve rien.
        public static List<string> Fautes(IList<Releve> releves, CarteDesTemps carte, int tempsDAnnonce, double tolerance)
        {
            var fautes = new List<string>();
            if (releves.Count == 0)
            {
                fautes.Add("aucune attaque relevée : le contrôle ne prouve rien");
                return fautes;
            }
            for (int i = 0; i < releves.Count; i++)
            {
                var a = releves[i];
                string nom = "attaque " + i + " (temps " + a.Debut + " → " + a.Frappe + ")";
                if (a.Debut < 0) fautes.Add(nom + " : elle ne commence sur aucun temps");
                if (a.Frappe - a.Debut != tempsDAnnonce) fautes.Add(nom + " : elle frappe " + (a.Frappe - a.Debut) + " temps après son début, au lieu de " + tempsDAnnonce);
                if (a.Debut < 0 || a.Frappe < 0) continue;
                double debut = carte.InstantDuTemps(a.Debut);
                double frappe = carte.InstantDuTemps(a.Frappe);
                double apparition = a.Apparition - debut;
                if (a.Apparition < 0 || apparition < 0 || apparition > tolerance)
                    fautes.Add(nom + " : sa zone apparaît à " + (apparition * 1000).ToString("F1") + " ms de son temps");
                double pleine = a.Pleine - frappe;
                if (a.Pleine < 0 || pleine < 0 || pleine > tolerance)
                    fautes.Add(nom + " : sa zone est pleine à " + (pleine * 1000).ToString("F1") + " ms du temps de la frappe");
                if (a.Resolution < frappe) fautes.Add(nom + " : le coup se résout avant son temps");
            }
            return fautes;
        }

        [TestCase(48000, 256)]
        [TestCase(48000, 512)]
        [TestCase(44100, 256)]
        [TestCase(44100, 512)]
        public void DeuxCentsAttaquesCommencentEtFrappentSurLesTempsDeLaCarte(int frequence, int tampon)
        {
            var releves = Jouer(r, frequence, tampon, ATTAQUES, out double pasMax);
            Assert.That(releves, Has.Count.EqualTo(ATTAQUES), "l'ennemi n'a pas mené ses " + ATTAQUES + " attaques");
            double tolerance = Tolerance(frequence, tampon);
            Assert.That(pasMax, Is.LessThanOrEqualTo(tolerance), "l'horloge audio a sauté plus d'une image : la tolérance ne tient plus");
            var fautes = Fautes(releves, CarteDesTemps.ATempoConstant(TEMPO, 0), r.tempsDAnnonce, tolerance);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(20)));
        }

        [Test]
        public void UnReleveVideEchoue()
        {
            var fautes = Fautes(new List<Releve>(), CarteDesTemps.ATempoConstant(TEMPO, 0), r.tempsDAnnonce, Tolerance(48000, 256));
            Assert.That(fautes, Is.Not.Empty);
        }

        // Un ennemi fautif montre sa zone à l'image où il décide son attaque, sans attendre le temps du début : le
        // contrôle le voit hors des temps.
        [Test]
        public void UnEnnemiQuiPartALImageDeLaDecisionEstVuHorsDesTemps()
        {
            var releves = Jouer(r, 48000, 256, ATTAQUES, out _);
            Assert.That(releves, Has.Count.EqualTo(ATTAQUES));
            foreach (var a in releves) a.Apparition = a.Decision;
            var fautes = Fautes(releves, CarteDesTemps.ATempoConstant(TEMPO, 0), r.tempsDAnnonce, Tolerance(48000, 256));
            Assert.That(fautes.Count, Is.GreaterThan(ATTAQUES / 2), "le contrôle ne voit pas l'ennemi qui part à sa décision");
        }

        // Un ennemi qui frappe un temps trop tôt est vu.
        [Test]
        public void UneAnnonceTropCourteEstVue()
        {
            var releves = Jouer(r, 48000, 256, ATTAQUES, out _);
            var fautes = Fautes(releves, CarteDesTemps.ATempoConstant(TEMPO, 0), r.tempsDAnnonce + 1, Tolerance(48000, 256));
            Assert.That(fautes.Count, Is.GreaterThanOrEqualTo(ATTAQUES));
        }

        [Test]
        public void LaDureeDeLAnnonceVientDuReglage()
        {
            r.tempsDAnnonce += 1;
            var releves = Jouer(r, 48000, 256, ATTAQUES / 10, out _);
            Assert.That(releves, Has.Count.EqualTo(ATTAQUES / 10));
            Assert.That(releves.All(a => a.Frappe - a.Debut == r.tempsDAnnonce), Is.True, "l'annonce ne suit pas son réglage");
            var fautes = Fautes(releves, CarteDesTemps.ATempoConstant(TEMPO, 0), r.tempsDAnnonce, Tolerance(48000, 256));
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [Test]
        public void SansMorceauLEnnemiApprocheMaisNeFrappePas()
        {
            var ennemi = new Ennemi(r);
            ennemi.Eveiller();
            var ici = Vector2.zero;
            var heros = Vector2.right * (r.porteeDeDeclenchement * 4);
            for (int i = 0; i < IMAGES_S.Length * 100; i++)
            {
                float dt = (float)IMAGES_S[i % IMAGES_S.Length];
                var pas = ennemi.Avancer(dt, ici, heros, null, 0, RETARD_S);
                Assert.That(pas.Frappe, Is.False, "l'ennemi frappe sans morceau");
                ici += pas.Deplacement;
            }
            Assert.That(ennemi.AttaquesLancees, Is.EqualTo(0));
            Assert.That(ennemi.ZoneVisible, Is.False);
            Assert.That(Vector2.Distance(ici, heros), Is.EqualTo(r.porteeDeDeclenchement).Within(1e-3), "l'ennemi ne vient pas jusqu'à sa portée");
        }

        [Test]
        public void LEnnemiMarcheSurLeHerosASaVitesseEtSArreteASaPortee()
        {
            var ennemi = new Ennemi(r);
            ennemi.Eveiller();
            var heros = Vector2.up * (r.porteeDeDeclenchement * 4);
            var pas = ennemi.Avancer(0.1f, Vector2.zero, heros, null, 0, RETARD_S);
            Assert.That(pas.Deplacement.y, Is.EqualTo(r.vitesseDApproche * 0.1f).Within(1e-5));
            Assert.That(pas.Deplacement.x, Is.EqualTo(0).Within(1e-6));
            var collee = ennemi.Avancer(1, heros - Vector2.up * r.porteeDeDeclenchement, heros, null, 0, RETARD_S);
            Assert.That(collee.Deplacement.magnitude, Is.LessThan(1e-5), "à portée, l'ennemi pousse encore");
        }

        // Rouge d'abord : le pas qui amène l'ennemi à sa portée est celui où il décide son attaque. Un corps ne fait pas un
        // déplacement plus court que son plus petit pas : décider au pas suivant, sur la place où le corps est vraiment,
        // laissait l'ennemi planté en approche à un cheveu de sa portée, face à un héros immobile. Un pas qui ne
        // l'amène pas à sa portée ne décide rien.
        [Test]
        public void LePasQuiAmeneLEnnemiASaPorteeEstCeluiOuIlDecide()
        {
            var h = HorlogeDEssai();
            var heros = Vector2.right * (r.porteeDeDeclenchement * 4);
            float dt = 0.02f;
            var ennemi = new Ennemi(r);
            ennemi.Eveiller();
            var avant = heros - Vector2.right * (r.porteeDeDeclenchement + r.vitesseDApproche * dt * 2);
            ennemi.Avancer(dt, avant, heros, h, Echantillons(h, 2.5), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "l'ennemi décide alors que ce pas ne l'amène pas à sa portée");

            // Un millième de millimètre de reste : le corps ne le ferait pas, l'ennemi décide quand même.
            ennemi = new Ennemi(r);
            ennemi.Eveiller();
            var presque = heros - Vector2.right * (r.porteeDeDeclenchement + 1e-6f);
            var pas = ennemi.Avancer(dt, presque, heros, h, Echantillons(h, 2.5), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "arrivé à un cheveu de sa portée, l'ennemi ne décide pas son attaque");
            Assert.That(pas.Deplacement.magnitude, Is.LessThan(1e-3f));
            Assert.That(ennemi.AttaquesLancees, Is.EqualTo(1));
        }

        // ------------------------------- l'attente

        // Le héros immobile, plus loin que la portée d'éveil : pendant 60 s d'horloge audio, l'ennemi ne bouge pas, ne
        // décide aucune attaque et ne montre aucune zone. Le relevé compte ses images : vide, il ne prouverait rien.
        static (int images, int attaques, float deplacement, bool zone, bool eveille) Attendre(ReglagesDeLEnnemi reglage, float distance)
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(reglage);
            var ici = Vector2.zero;
            var heros = Vector2.right * distance;
            int images = 0;
            bool zone = false;
            float deplacement = 0;
            long echantillons = 0;
            while (echantillons < 60L * h.Frequence)
            {
                float dt = (float)IMAGES_S[images % IMAGES_S.Length];
                echantillons += (long)Math.Round(dt * h.Frequence);
                var pas = ennemi.Avancer(dt, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                deplacement += pas.Deplacement.magnitude;
                zone |= ennemi.ZoneVisible;
                images++;
            }
            return (images, ennemi.AttaquesLancees, deplacement, zone, ennemi.Eveille);
        }

        [Test]
        public void TantQueLeHerosResteLoinLEnnemiAttendSansBougerNiFrapper()
        {
            Assert.That(r.porteeDEveil, Is.GreaterThan(r.porteeDeDeclenchement), "l'ennemi s'éveillerait plus près que sa portée de frappe");
            var releve = Attendre(r, r.porteeDEveil * 2.5f);
            Assert.That(releve.images, Is.GreaterThan(1000), "le relevé n'a pas d'image : il ne prouve rien");
            Assert.That(releve.eveille, Is.False, "l'ennemi s'est éveillé sans que le héros approche");
            Assert.That(releve.attaques, Is.EqualTo(0), "l'ennemi en attente a décidé une attaque");
            Assert.That(releve.deplacement, Is.EqualTo(0), "l'ennemi en attente a marché");
            Assert.That(releve.zone, Is.False, "l'ennemi en attente a montré une zone");
        }

        // Le même montage, la portée d'éveil portée au-delà de la distance du héros : l'ennemi s'éveille, marche et
        // attaque. La preuve de l'attente peut donc échouer, et la borne vient de la donnée.
        [Test]
        public void UnePorteeDEveilPlusGrandeQueLaDistanceEveilleLEnnemi()
        {
            float distance = r.porteeDEveil * 2.5f;
            var large = UnityEngine.Object.Instantiate(r);
            try
            {
                large.porteeDEveil = distance + 1;
                var releve = Attendre(large, distance);
                Assert.That(releve.eveille, Is.True, "la portée d'éveil de la donnée ne déplace pas la borne");
                Assert.That(releve.deplacement, Is.GreaterThan(0), "l'ennemi éveillé ne marche pas");
                Assert.That(releve.attaques, Is.GreaterThan(0), "l'ennemi éveillé n'attaque pas");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(large);
            }
        }

        [Test]
        public void LEnnemiSEveilleQuandLeHerosPasseSousSaPorteeDEveilPuisAnnonceSonCoupEnEntier()
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Attente), "l'ennemi ne part pas en attente");
            var juste = Vector2.right * (r.porteeDEveil + 0.01f);
            ennemi.Avancer(0.01f, Vector2.zero, juste, h, Echantillons(h, 2.2), RETARD_S);
            Assert.That(ennemi.Eveille, Is.False, "l'ennemi s'éveille au-delà de sa portée d'éveil");

            var dedans = Vector2.right * (r.porteeDEveil - 0.01f);
            var pas = ennemi.Avancer(0.01f, Vector2.zero, dedans, h, Echantillons(h, 2.3), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "l'ennemi ne s'éveille pas sous sa portée d'éveil");
            Assert.That(pas.Deplacement.x, Is.GreaterThan(0), "l'ennemi éveillé n'approche pas au même pas");

            // À portée de frappe, il annonce : le début au prochain temps, la frappe `tempsDAnnonce` temps plus loin.
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, 2.5), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce));
            Assert.That(ennemi.Attaque.Debut, Is.EqualTo(3));
            Assert.That(ennemi.Attaque.Frappe, Is.EqualTo(3 + r.tempsDAnnonce));
        }

        [Test]
        public void UnCoupRecuEveilleLEnnemi()
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            Assert.That(ennemi.Encaisser(1, h, Echantillons(h, 2)), Is.False);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "un coup reçu n'éveille pas l'ennemi");
        }

        [Test]
        public void SuspenduLEnnemiEnAttenteNeSEveillePas()
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, 2.5), RETARD_S, true);
            Assert.That(ennemi.Eveille, Is.False, "l'ennemi s'éveille pendant la pause");
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, 2.6), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "à la reprise, l'ennemi à portée ne s'éveille pas et ne décide pas au même pas");
        }

        // Tombé puis revenu, il n'attend plus : il approche, même le héros loin.
        [Test]
        public void RevenuDeSaChuteLEnnemiNAttendPlus()
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            var loin = Vector2.right * (r.porteeDEveil * 3);
            Assert.That(ennemi.Encaisser(r.pointsDeVie, h, Echantillons(h, 2)), Is.True);
            var pas = ennemi.Avancer(0.01f, Vector2.zero, loin, h, Echantillons(h, 2 + r.tempsAvantLeRetour), RETARD_S);
            Assert.That(pas.Revenu, Is.True);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche));
            pas = ennemi.Avancer(0.1f, Vector2.zero, loin, h, Echantillons(h, 2.5 + r.tempsAvantLeRetour), RETARD_S);
            Assert.That(pas.Deplacement.x, Is.GreaterThan(0), "revenu de sa chute, l'ennemi attend de nouveau");
        }

        // Rouge d'abord : le pillard livré sort de la neige. Entré au milieu du temps 4, sa marque court jusqu'au temps
        // 4 + `tempsDeLaMarque`, puis il sort jusqu'au temps suivant de `tempsDeLaSortie`. Tout ce temps, le héros à sa
        // portée comme loin, il ne marche pas, ne décide aucune attaque, n'a pas de zone et ne perd rien sous un coup ; il
        // approche au pas qui suit la fin de sa sortie.
        [Test]
        public void SortantDeLaNeigeLEnnemiNeMarcheNiNeDecideNiNEstToucheEtApprocheEnsuite()
        {
            Assert.That(r.tempsDeLaMarque, Is.GreaterThan(0), "le pillard livré n'a pas de marque : le test ne prouve rien");
            Assert.That(r.tempsDeLaSortie, Is.GreaterThan(0), "le pillard livré n'a pas de sortie : le test ne prouve rien");
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            long entree = 4;
            double debut = entree + r.tempsDeLaMarque;
            double fin = debut + r.tempsDeLaSortie;
            var aPortee = Vector2.right * (r.porteeDeDeclenchement / 2);
            var loin = Vector2.right * (r.porteeDEveil * 3);

            ennemi.SortirDeLaNeige(h, Echantillons(h, entree + 0.4));
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Sortie), "l'ennemi entré ne sort pas de la neige");
            Assert.That(ennemi.Eveille, Is.True, "l'ennemi qui sort de la neige attend encore");
            Assert.That(ennemi.EnMarque, Is.True, "sa marque ne se voit pas à son entrée");
            Assert.That(ennemi.PartDeLaSortie, Is.EqualTo(0));

            // Un relevé tous les vingtièmes de temps, du temps 4,45 à la fin de la sortie exclue ; le héros tour à tour à
            // portée et loin.
            var instants = new List<double>();
            for (int k = (int)(entree * 20) + 9; k < fin * 20; k++) instants.Add(k / 20.0);
            Assert.That(instants.Any(t => t < debut) && instants.Any(t => t >= debut), Is.True, "le relevé ne couvre pas la marque et la sortie");
            for (int i = 0; i < instants.Count; i++)
            {
                double t = instants[i];
                var pas = ennemi.Avancer(0.05f, Vector2.zero, i % 2 == 0 ? aPortee : loin, h, Echantillons(h, t), RETARD_S);
                string quand = "au temps " + t.ToString("0.00");
                Assert.That(pas.Deplacement, Is.EqualTo(Vector2.zero), quand + " : l'ennemi marche pendant sa sortie");
                Assert.That(pas.Frappe, Is.False, quand + " : l'ennemi frappe pendant sa sortie");
                Assert.That(ennemi.AttaquesLancees, Is.EqualTo(0), quand + " : l'ennemi décide une attaque pendant sa sortie");
                Assert.That(ennemi.ZoneVisible, Is.False, quand + " : l'ennemi a une zone pendant sa sortie");
                Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Sortie), quand);
                Assert.That(ennemi.EnMarque, Is.EqualTo(t < debut), quand + " : la marque ne finit pas sur le temps de la grille");
                if (t >= debut) Assert.That(ennemi.PartDeLaSortie, Is.EqualTo((float)((t - debut) / (fin - debut))).Within(1e-3), quand + " : la part de la sortie ne suit pas l'horloge audio");
                Assert.That(ennemi.Encaisser(r.pointsDeVie, h, Echantillons(h, t), ForceDuCoup.CoupFort, Vector2.right), Is.False, quand + " : l'ennemi tombe pendant sa sortie");
                Assert.That(ennemi.PointsDeVie, Is.EqualTo(r.pointsDeVie), quand + " : l'ennemi perd de la vie pendant sa sortie");
                Assert.That(ennemi.Repousse, Is.False, quand + " : un coup le déplace pendant sa sortie");
            }

            var auBout = ennemi.Avancer(0.05f, Vector2.zero, loin, h, Echantillons(h, fin), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "sa sortie ne finit pas sur son temps");
            Assert.That(auBout.Deplacement, Is.EqualTo(Vector2.zero), "il marche au pas même où sa sortie finit");
            Assert.That(ennemi.PartDeLaSortie, Is.EqualTo(1));
            var ensuite = ennemi.Avancer(0.1f, Vector2.zero, loin, h, Echantillons(h, fin + 0.1), RETARD_S);
            Assert.That(ensuite.Deplacement.x, Is.GreaterThan(0), "sorti de la neige, il n'approche pas");
        }

        // La pause n'arrête pas la sortie, lue sur l'horloge audio comme une récupération.
        [Test]
        public void LaPauseNArretePasLaSortieDeLaNeige()
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            ennemi.SortirDeLaNeige(h, Echantillons(h, 4.4));
            double fin = 4 + r.tempsDeLaMarque + r.tempsDeLaSortie;
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, fin - 0.1), RETARD_S, true);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Sortie));
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, fin + 0.01), RETARD_S, true);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "la pause arrête la sortie de la neige");
        }

        // Un type sans marque, ou sans morceau qui joue, s'éveille tout de suite, comme avant.
        [Test]
        public void SansMarqueOuSansMorceauLEnnemiSEveilleToutDeSuite()
        {
            var h = HorlogeDEssai();
            var sansMorceau = new Ennemi(r);
            sansMorceau.SortirDeLaNeige(null, 0);
            Assert.That(sansMorceau.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "sans morceau, l'ennemi reste dans la neige");

            r.tempsDeLaMarque = 0;
            r.tempsDeLaSortie = 0;
            var sansMarque = new Ennemi(r);
            sansMarque.SortirDeLaNeige(h, Echantillons(h, 4.4));
            Assert.That(sansMarque.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "un type sans marque sort de la neige");
            var pas = sansMarque.Avancer(0.1f, Vector2.zero, Vector2.right * (r.porteeDEveil * 3), h, Echantillons(h, 4.5), RETARD_S);
            Assert.That(pas.Deplacement.x, Is.GreaterThan(0), "un type sans marque n'approche pas tout de suite");
        }

        // Une horloge posée à l'échantillon voulu, à 48 kHz et 120 battements par minute : 24 000 échantillons par temps.
        static Horloge HorlogeDEssai() => new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), 48000);

        static long Echantillons(Horloge h, double temps) => (long)Math.Round(temps * 60 / TEMPO * h.Frequence);

        [Test]
        public void LAttaqueDecideeEntreDeuxTempsCommenceAuSuivantEtPileSurUnTempsACeTempsLa()
        {
            var h = HorlogeDEssai();
            Assert.That(AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 4.3), r.tempsDAnnonce, RETARD_S, Vector2.zero, r.rayonDeLaZone, out var entre), Is.True);
            Assert.That(entre.Debut, Is.EqualTo(5));
            Assert.That(entre.Frappe, Is.EqualTo(5 + r.tempsDAnnonce));
            Assert.That(AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 4), r.tempsDAnnonce, RETARD_S, Vector2.zero, r.rayonDeLaZone, out var pile), Is.True);
            Assert.That(pile.Debut, Is.EqualTo(4));
        }

        [Test]
        public void LaZoneSeRemplitDuDebutALaFrappeEtSeResoutApresSonRetard()
        {
            var h = HorlogeDEssai();
            AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 3.5), r.tempsDAnnonce, RETARD_S, Vector2.zero, r.rayonDeLaZone, out var a);
            Assert.That(a.Visible(h.Instant(Echantillons(h, 3.9))), Is.False, "la zone se voit avant son temps");
            Assert.That(a.Visible(a.InstantDuDebut), Is.True);
            Assert.That(a.PartRemplie(a.InstantDuDebut), Is.EqualTo(0));
            Assert.That(a.PartRemplie((a.InstantDuDebut + a.InstantDeLaFrappe) / 2), Is.EqualTo(0.5f).Within(1e-6));
            Assert.That(a.PartRemplie(a.InstantDeLaFrappe), Is.EqualTo(1));
            Assert.That(a.Resolue(a.InstantDeLaFrappe), Is.False, "le coup se résout avant la fin de la fenêtre du joueur");
            Assert.That(a.Resolue(a.InstantDeLaFrappe + RETARD_S), Is.True);
        }

        [Test]
        public void UnRetardNegatifNeFaitPasFrapperAvantLeTemps()
        {
            var h = HorlogeDEssai();
            AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 3.5), r.tempsDAnnonce, -RETARD_S, Vector2.zero, r.rayonDeLaZone, out var a);
            Assert.That(a.RetardDeResolution, Is.EqualTo(0));
            Assert.That(a.Resolue(a.InstantDeLaFrappe - RETARD_S / 2), Is.False);
        }

        [Test]
        public void UneListeDeTempsQuiFinitAvantLaFrappeNeLanceAucuneAttaque()
        {
            var h = new Horloge(CarteDesTemps.ATempoVariable(TEMPO, 0, new[] { 0.0, 0.5, 1.0 }), 48000);
            Assert.That(AttaqueDeLEnnemi.Preparer(h, Echantillons(h, 1.5), r.tempsDAnnonce, RETARD_S, Vector2.zero, r.rayonDeLaZone, out _), Is.False);
        }

        [Test]
        public void LaZoneEstPoseeDevantLEnnemiVersLeHeros()
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            var heros = Vector2.right * (r.porteeDeDeclenchement / 2);
            ennemi.Avancer(0.01f, Vector2.zero, heros, h, Echantillons(h, 2.5), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce));
            Assert.That(ennemi.Attaque.Centre.x, Is.EqualTo(r.avanceeDeLaZone).Within(1e-5));
            Assert.That(ennemi.Attaque.Centre.y, Is.EqualTo(0).Within(1e-5));
            Assert.That(ennemi.Attaque.Rayon, Is.EqualTo(r.rayonDeLaZone));
            var pas = ennemi.Avancer(0.01f, Vector2.zero, heros * 10, h, Echantillons(h, 2.6), RETARD_S);
            Assert.That(pas.Deplacement, Is.EqualTo(Vector2.zero), "l'ennemi bouge pendant son annonce");
        }

        // Mène l'ennemi, le héros à portée, jusqu'à l'annonce d'une attaque à partir du temps `temps`.
        static Ennemi EnAnnonce(ReglagesDeLEnnemi r, Horloge h, double temps)
        {
            var ennemi = new Ennemi(r);
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, temps), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce));
            return ennemi;
        }

        // ------------------------------- la perte d'élan

        // Frappe d'un coup l'ennemi éveillé, loin du héros (il approche sans pouvoir décider), puis le joue à `images` images
        // par seconde : rend, pour chaque image après la fin du recul, le temps de jeu passé depuis cette fin et son pas.
        static List<(float depuis, Vector2 pas)> ApresLeRecul(ReglagesDeLEnnemi r, int images, out Vector2 versLeHeros)
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            var ici = Vector2.zero;
            var heros = Vector2.right * (r.porteeDeDeclenchement + 50);
            versLeHeros = Vector2.right;
            float dt = 1f / images;
            long echantillons = Echantillons(h, 2.1);
            ennemi.Eveiller();
            ici += ennemi.Avancer(dt, ici, heros, h, echantillons, RETARD_S).Deplacement;
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "l'ennemi n'approche pas : le test ne prouve rien");
            ennemi.Encaisser(1, h, echantillons, ForceDuCoup.Coup, Vector2.left, 1, 0);
            Assert.That(ennemi.Repousse, Is.True, "le coup ne repousse pas l'ennemi : le test ne prouve rien");
            float temps = 0;
            float finDuRecul = -1;
            var releve = new List<(float, Vector2)>();
            for (int i = 0; i < 100000 && temps < r.dureeDuRecul + r.dureeMaximaleDeLaPerteDElan * 4; i++)
            {
                echantillons += (long)Math.Round(dt * (double)h.Frequence);
                bool repoussait = ennemi.Repousse;
                var pas = ennemi.Avancer(dt, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                temps += dt;
                if (repoussait && !ennemi.Repousse) finDuRecul = r.dureeDuRecul;
                else if (finDuRecul >= 0) releve.Add((temps - finDuRecul, pas.Deplacement));
            }
            Assert.That(finDuRecul, Is.GreaterThanOrEqualTo(0), "le recul ne finit pas");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "la perte d'élan change son état");
            return releve;
        }

        // Après son recul, il ne marche ni ne décide avant la fin de la perte d'élan, en secondes de jeu, puis repart vers le
        // héros, à toute cadence.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void ApresLeReculIlNeMarchePasAvantLaFinDeLaPerteDElanPuisRepart(int images)
        {
            float perte = r.DureeDeLaPerteDElan;
            Assert.That(perte, Is.GreaterThan(0), "la perte d'élan du pillard n'est pas réglée : le test ne prouve rien");
            var releve = ApresLeRecul(r, images, out var versLeHeros);
            float dt = 1f / images;
            var pendant = releve.Where(p => p.depuis < perte - 1e-4f).ToList();
            var apres = releve.Where(p => p.depuis > perte + dt + 1e-4f).ToList();
            Assert.That(pendant, Is.Not.Empty, "aucune image pendant la perte d'élan : le test ne prouve rien");
            Assert.That(pendant.Where(p => p.pas != Vector2.zero), Is.Empty, "il marche pendant sa perte d'élan, à " + images + " images/s");
            Assert.That(apres, Is.Not.Empty, "aucune image après la perte d'élan : le test ne prouve rien");
            Assert.That(apres.All(p => Vector2.Dot(p.pas, versLeHeros) > 0), Is.True, "il ne repart pas vers le héros après sa perte d'élan, à " + images + " images/s");
        }

        // Rouge d'abord : une perte d'élan réglée au-delà de son plafond est ramenée au plafond ; réglée à rien, il repart au
        // pas qui suit son recul.
        [Test]
        public void UnePerteDElanAuDelaDuPlafondEstRamenee()
        {
            r.dureeDeLaPerteDElan = r.dureeMaximaleDeLaPerteDElan * 3;
            Assert.That(r.DureeDeLaPerteDElan, Is.EqualTo(r.dureeMaximaleDeLaPerteDElan));
            var releve = ApresLeRecul(r, 60, out _);
            float plafond = r.dureeMaximaleDeLaPerteDElan;
            Assert.That(releve.Where(p => p.depuis < plafond - 1e-4f && p.pas != Vector2.zero), Is.Empty, "il marche avant la fin du plafond");
            Assert.That(releve.Where(p => p.depuis > plafond + 1f / 60 + 1e-4f).All(p => p.pas != Vector2.zero), Is.True, "il ne repart pas au plafond : la perte réglée au-delà n'est pas ramenée");

            r.dureeDeLaPerteDElan = 0;
            var sansPerte = ApresLeRecul(r, 60, out _);
            Assert.That(sansPerte[0].pas, Is.Not.EqualTo(Vector2.zero), "sans perte d'élan, il ne repart pas au pas qui suit son recul");
        }

        // En annonce, un coup ne le repousse pas et ne lui fait pas perdre son élan : il reste planté et frappe sur son temps.
        [Test]
        public void EnAnnonceNiReculNiPerteDElan()
        {
            var h = HorlogeDEssai();
            var ennemi = EnAnnonce(r, h, 2.5);
            var frappe = ennemi.Attaque.Frappe;
            ennemi.Encaisser(1, h, Echantillons(h, 2.6), ForceDuCoup.Coup, Vector2.left, 1.6f, 0.05f);
            Assert.That(ennemi.Repousse, Is.False, "un coup repousse l'ennemi en annonce");
            Assert.That(ennemi.PerdSonElan, Is.False, "un coup fait perdre son élan à l'ennemi en annonce");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "un coup change son annonce");
            var pas = ennemi.Avancer(0.3f, Vector2.zero, Vector2.right, h, Echantillons(h, 2.8), RETARD_S);
            Assert.That(pas.Deplacement, Is.EqualTo(Vector2.zero), "l'ennemi bouge en annonce après un coup");
            Assert.That(ennemi.PerdSonElan, Is.False);
            Assert.That(ennemi.Attaque.Frappe, Is.EqualTo(frappe), "le coup déplace le temps de sa frappe");
        }

        // Un type sans recul ne perd pas son élan : frappé en approche, il continue d'approcher au pas suivant.
        [Test]
        public void UnTypeSansReculNePerdPasSonElan()
        {
            var lourd = Object.Instantiate(TroisEnnemisTests.CatalogueLivre().Trouver("lourd"));
            try
            {
                Assert.That(lourd.sansRecul, Is.True, "le porte-bouclier livré recule : le test ne prouve rien");
                var h = HorlogeDEssai();
                var ennemi = new Ennemi(lourd);
                ennemi.Eveiller();
                var heros = Vector2.right * (lourd.porteeDeDeclenchement + 50);
                ennemi.Encaisser(1, h, Echantillons(h, 2.1), ForceDuCoup.Coup, Vector2.left, 1, 0);
                Assert.That(ennemi.PerdSonElan, Is.False, "le porte-bouclier perd son élan");
                var pas = ennemi.Avancer(1f / 60, Vector2.zero, heros, h, Echantillons(h, 2.15), RETARD_S);
                Assert.That(pas.Deplacement.x, Is.GreaterThan(0), "le porte-bouclier n'approche plus après un coup");
            }
            finally
            {
                Object.DestroyImmediate(lourd);
            }
        }

        [Test]
        public void ApresSaFrappeLEnnemiRecupereSesTempsPuisRepart()
        {
            var h = HorlogeDEssai();
            var ennemi = EnAnnonce(r, h, 2.5);
            var a = ennemi.Attaque;
            var pas = ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, a.Frappe + 0.3), RETARD_S);
            Assert.That(pas.Frappe, Is.True);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Recuperation));
            Assert.That(ennemi.ZoneVisible, Is.False, "la zone reste après le coup");
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, a.Frappe + r.tempsDeRecuperation - 0.1), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Recuperation));
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, a.Frappe + r.tempsDeRecuperation), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche));
        }

        [Test]
        public void EtourdiLEnnemiPerdSonAttaqueEtResteSesTemps()
        {
            var h = HorlogeDEssai();
            var ennemi = EnAnnonce(r, h, 2.5);
            ennemi.Etourdir(h, Echantillons(h, 3.2));
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Etourdi));
            Assert.That(ennemi.ZoneVisible, Is.False);
            var pas = ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, 3 + r.tempsDEtourdissement - 0.1), RETARD_S);
            Assert.That(pas.Frappe, Is.False, "l'attaque perdue frappe quand même");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Etourdi));
            ennemi.Avancer(0.01f, Vector2.zero, Vector2.right, h, Echantillons(h, 3 + r.tempsDEtourdissement), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche));
        }

        [Test]
        public void AZeroLEnnemiTombePuisRevientLaViePleine()
        {
            var h = HorlogeDEssai();
            var ennemi = EnAnnonce(r, h, 2.5);
            Assert.That(ennemi.Encaisser(r.pointsDeVie / 2, h, Echantillons(h, 3.1)), Is.False);
            Assert.That(ennemi.PointsDeVie, Is.EqualTo(r.pointsDeVie / 2).Within(1e-4));
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "un coup reçu coupe l'annonce");
            Assert.That(ennemi.Encaisser(r.pointsDeVie, h, Echantillons(h, 3.2)), Is.True);
            Assert.That(ennemi.PointsDeVie, Is.EqualTo(0));
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Tombe));
            Assert.That(ennemi.ZoneVisible, Is.False);
            Assert.That(ennemi.Encaisser(1, h, Echantillons(h, 3.3)), Is.False, "l'ennemi tombé tombe deux fois");

            var tombe = ennemi.Avancer(0.01f, Vector2.zero, Vector2.right * 10, h, Echantillons(h, 3 + r.tempsAvantLeRetour - 0.1), RETARD_S);
            Assert.That(tombe.Deplacement, Is.EqualTo(Vector2.zero), "l'ennemi tombé bouge");
            Assert.That(tombe.Revenu, Is.False);
            var retour = ennemi.Avancer(0.01f, Vector2.zero, Vector2.right * 10, h, Echantillons(h, 3 + r.tempsAvantLeRetour), RETARD_S);
            Assert.That(retour.Revenu, Is.True);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche));
            Assert.That(ennemi.PointsDeVie, Is.EqualTo(r.pointsDeVie));
        }
    }
}
