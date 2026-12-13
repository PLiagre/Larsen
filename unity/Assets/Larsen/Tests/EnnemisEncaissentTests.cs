using System;
using System.Collections.Generic;
using System.Linq;
using Larsen.Coeur;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les ennemis encaissent les coups du héros : un coup les repousse, un coup fort les projette à terre ou, pour ceux qui
    // restent debout, les fait reculer. Tous les chiffres viennent des réglages livrés de chaque type, lus au catalogue ;
    // seuls des cas qui le disent changent un chiffre, dans une copie.
    //   - Un coup en approche déplace chaque type de son recul, dans le sens du coup, en sa durée, à 30, 60 et 144 images
    //     par seconde ; un recul doublé double le déplacement ; le porte-bouclier ne bouge pas. Un contrôle pur juge le
    //     relevé des pas, et échoue sur un relevé vide.
    //   - 200 attaques de chaque type, frappées d'un coup à chaque annonce, frappent toutes sur leur temps, la zone à sa
    //     place et l'ennemi planté ; un ennemi fautif qui glisse pendant son annonce est vu.
    //   - Un coup fort à mi-annonce efface la zone du pillard et de l'archer, ne résout aucun coup, et ils se relèvent au
    //     dernier temps atteint plus leur temps à terre ; le porte-bouclier recule, garde son annonce et frappe sur son temps.
    //   - À terre, un coup blesse sans déplacer ; hors de l'annonce, le recul déplace sans changer l'état.
    //   - En scène : un ennemi projeté contre un bord ne le traverse pas ; un coup hors du temps et un coup sur le temps
    //     donnent le même déplacement.
    public class EnnemisEncaissentTests
    {
        const double TEMPO = 120;
        const int FREQUENCE = 48000;
        // Le retard de résolution d'un joueur sans décalage, à la demi-fenêtre de départ : 90 ms.
        const double RETARD_S = 0.09;
        const int ATTAQUES = 200;
        // Les durées des images, en secondes, jouées en boucle : de 7 à 33 ms, irrégulières.
        static readonly double[] IMAGES_S = { 0.0167, 0.007, 0.033, 0.011, 0.025, 0.0167, 0.009, 0.031, 0.014, 0.02, 0.0083 };
        // Le pas d'image des cas joués à la main : 10 ms.
        const float PAS = 0.01f;
        static readonly Vector3 AILLEURS = new Vector3(400, 0, -400);

        static readonly string[] TYPES = { "contact", "tireur", "lourd", "rodeur", "mortier" };

        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
        }

        // Une copie du réglage livré du type : un cas qui la change ne touche pas à l'asset.
        ReglagesDeLEnnemi Copie(string type)
        {
            var livre = TroisEnnemisTests.CatalogueLivre().Trouver(type);
            Assert.That(livre, Is.Not.Null, "le catalogue n'a pas le type " + type);
            var copie = Object.Instantiate(livre);
            aDetruire.Add(copie);
            return copie;
        }

        // Une horloge posée à l'échantillon voulu, à 48 kHz et 120 battements par minute : 24 000 échantillons par temps.
        static Horloge HorlogeDEssai() => new Horloge(CarteDesTemps.ATempoConstant(TEMPO, 0), FREQUENCE);

        static long Echantillons(Horloge h, double temps) => (long)Math.Round(temps * 60 / TEMPO * h.Frequence);

        static long EchantillonsDe(double secondes) => (long)Math.Round(secondes * FREQUENCE);

        // ------------------------------- (a) le recul d'un coup

        // Les pas qu'un coup a fait jouer à l'ennemi, tant qu'il le déplaçait, avec la durée de chaque image.
        public sealed class ReleveDuRecul
        {
            public readonly List<(float dt, Vector2 pas)> Pas = new List<(float dt, Vector2 pas)>();
            public Vector2 Total => Pas.Aggregate(Vector2.zero, (somme, p) => somme + p.pas);
            public float Duree => Pas.Sum(p => p.dt);
        }

        // Les fautes d'un relevé face au déplacement attendu : `distance` mètres dans `sens`, en `duree` secondes, au plus
        // une image de plus. Un relevé vide est une faute : il ne prouve rien.
        public static List<string> FautesDuRecul(ReleveDuRecul releve, Vector2 sens, float distance, float duree)
        {
            var fautes = new List<string>();
            if (releve.Pas.Count == 0)
            {
                fautes.Add("aucun pas relevé : le contrôle ne prouve rien");
                return fautes;
            }
            var total = releve.Total;
            if (Mathf.Abs(total.magnitude - distance) > 1e-3f)
                fautes.Add("il glisse de " + total.magnitude.ToString("F4") + " m au lieu de " + distance + " m");
            if (total == Vector2.zero || Vector2.Dot(total.normalized, sens.normalized) < 0.9999f)
                fautes.Add("il ne glisse pas dans le sens du coup : " + total + " pour " + sens);
            float image = releve.Pas.Max(p => p.dt);
            if (releve.Duree < duree - 1e-4f || releve.Duree > duree + image + 1e-4f)
                fautes.Add("il glisse " + releve.Duree.ToString("F4") + " s au lieu de " + duree + " s");
            return fautes;
        }

        // Éveille l'ennemi loin du héros (il approche sans pouvoir décider), le frappe d'un coup de `force` dans le sens du
        // héros vers lui, puis joue des images de 1 / `images` s tant que le coup le déplace.
        static ReleveDuRecul Repousser(ReglagesDeLEnnemi r, ForceDuCoup force, int images, out Ennemi ennemi, out Vector2 sens)
        {
            var h = HorlogeDEssai();
            ennemi = new Ennemi(r);
            var ici = Vector2.zero;
            var heros = Vector2.right * (r.porteeDeDeclenchement + 20);
            float dt = 1f / images;
            long echantillons = Echantillons(h, 2);
            ennemi.Eveiller();
            ici += ennemi.Avancer(dt, ici, heros, h, echantillons, RETARD_S).Deplacement;
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "l'ennemi n'approche pas : le test ne prouve rien");
            sens = (ici - heros).normalized;
            ennemi.Encaisser(1, h, echantillons, force, sens);
            var releve = new ReleveDuRecul();
            for (int i = 0; i < 100000 && ennemi.Repousse; i++)
            {
                echantillons += EchantillonsDe(dt);
                var pas = ennemi.Avancer(dt, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                releve.Pas.Add((dt, pas.Deplacement));
            }
            Assert.That(ennemi.Repousse, Is.False, "le coup déplace l'ennemi sans fin");
            return releve;
        }

        static IEnumerable<string> TypesQuiReculent() => TYPES.Where(t => !TroisEnnemisTests.CatalogueLivre().Trouver(t).sansRecul);
        static IEnumerable<string> TypesSansRecul() => TYPES.Where(t => TroisEnnemisTests.CatalogueLivre().Trouver(t).sansRecul);

        [Test]
        public void LePillardEtLArcherReculentEtLePorteBouclierNon()
        {
            Assert.That(TypesQuiReculent(), Is.SupersetOf(new[] { "contact", "tireur" }), "le pillard ou l'archer ne reculent pas");
            Assert.That(TypesSansRecul(), Has.Member("lourd"), "le porte-bouclier recule");
        }

        [Test]
        public void UnCoupEnApprocheLeRepousseDeSonReculEnSaDuree([ValueSource(nameof(TypesQuiReculent))] string type, [Values(30, 60, 144)] int images)
        {
            var r = Copie(type);
            Assert.That(r.distanceDuRecul, Is.GreaterThan(0), type + " : le recul n'est pas réglé");
            var releve = Repousser(r, ForceDuCoup.Coup, images, out var ennemi, out var sens);
            var fautes = FautesDuRecul(releve, sens, r.distanceDuRecul, r.dureeDuRecul);
            Assert.That(fautes, Is.Empty, type + " à " + images + " images/s :\n" + string.Join("\n", fautes));
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "le recul change son état");
        }

        // Rouge d'abord : la distance du recul vient de la donnée ; doublée dans une copie, le déplacement double, et le
        // contrôle du recul livré le voit.
        [TestCase("contact")]
        [TestCase("tireur")]
        public void UnReculDoubleDoubleLeDeplacement(string type)
        {
            var r = Copie(type);
            var simple = Repousser(r, ForceDuCoup.Coup, 60, out _, out _);
            var double_ = Copie(type);
            double_.distanceDuRecul *= 2;
            var deux = Repousser(double_, ForceDuCoup.Coup, 60, out _, out var sens);
            Assert.That(simple.Total.magnitude, Is.GreaterThan(0), "le recul livré ne déplace pas : le test ne prouve rien");
            Assert.That(deux.Total.magnitude, Is.EqualTo(2 * simple.Total.magnitude).Within(2e-3f), "un recul doublé ne double pas le déplacement");
            Assert.That(FautesDuRecul(deux, sens, r.distanceDuRecul, r.dureeDuRecul), Is.Not.Empty, "un recul doublé passe pour le recul livré");
        }

        // Le porte-bouclier, frappé d'un coup en approche, ne recule pas : il continue d'approcher au pas suivant.
        [Test]
        public void LePorteBouclierNeBougePasSousUnCoup([ValueSource(nameof(TypesSansRecul))] string type)
        {
            var r = Copie(type);
            var releve = Repousser(r, ForceDuCoup.Coup, 60, out var ennemi, out var sens);
            Assert.That(releve.Pas, Is.Empty, type + " sans recul est déplacé par un coup");
            var h = HorlogeDEssai();
            var pas = ennemi.Avancer(1f / 60, Vector2.zero, -sens * (r.porteeDeDeclenchement + 20), h, Echantillons(h, 2.1), RETARD_S);
            Assert.That(Vector2.Dot(pas.Deplacement, sens), Is.LessThan(0), type + " n'approche plus après le coup");
        }

        [Test]
        public void UnReleveVideEchoue()
        {
            Assert.That(FautesDuRecul(new ReleveDuRecul(), Vector2.right, 0.5f, 0.1f), Has.Some.Contain("ne prouve rien"));
            Assert.That(FautesDesAttaques(new List<ReleveDUneAttaque>(), 2, 0.033), Has.Some.Contain("ne prouve rien"));
        }

        // ------------------------------- (b) 200 attaques frappées pendant leur annonce

        // Ce qu'on a vu d'une attaque ; -1 pour un instant que le relevé n'a pas vu.
        public sealed class ReleveDUneAttaque
        {
            public long Debut, Frappe;
            public double InstantDeResolution;
            public double Resolution = -1;
            public Vector2 Centre, CentreALaResolution;
            // m : le plus grand écart de l'ennemi à sa place de la décision, pendant l'annonce.
            public float Glissement;
            // Le héros l'a frappée d'un coup pendant son annonce.
            public bool Frappee;
        }

        // Les fautes d'un relevé : chaque attaque a été frappée pendant son annonce, frappe `tempsDAnnonce` temps après son
        // début, et se résout à l'image qui suit son instant de résolution, au plus `image` secondes après ; sa zone n'a
        // pas bougé, ni l'ennemi. Un relevé vide est une faute : il ne prouve rien.
        public static List<string> FautesDesAttaques(IList<ReleveDUneAttaque> releves, int tempsDAnnonce, double image)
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
                if (!a.Frappee) fautes.Add(nom + " : le héros ne l'a pas frappée pendant son annonce, elle ne prouve rien");
                if (a.Frappe - a.Debut != tempsDAnnonce) fautes.Add(nom + " : elle frappe " + (a.Frappe - a.Debut) + " temps après son début, au lieu de " + tempsDAnnonce);
                if (a.Resolution < 0) fautes.Add(nom + " : son coup ne s'est pas résolu");
                else if (a.Resolution < a.InstantDeResolution || a.Resolution > a.InstantDeResolution + image + 1e-6)
                    fautes.Add(nom + " : son coup se résout à " + ((a.Resolution - a.InstantDeResolution) * 1000).ToString("F1") + " ms de son instant");
                if (a.Glissement > 1e-5f) fautes.Add(nom + " : l'ennemi glisse de " + a.Glissement.ToString("F4") + " m pendant son annonce");
                if ((a.CentreALaResolution - a.Centre).magnitude > 1e-5f) fautes.Add(nom + " : sa zone a bougé de " + a.Centre + " à " + a.CentreALaResolution);
            }
            return fautes;
        }

        // Joue l'ennemi, le héros à portée, jusqu'à `attaques` coups résolus : à mi-annonce de chaque attaque, le héros le
        // frappe d'un coup, dans le sens du héros vers lui. `glissementFautif` (m/s) fait glisser l'ennemi pendant ses
        // annonces, comme le ferait un automate fautif : 0 pour l'ennemi du jeu.
        static List<ReleveDUneAttaque> Jouer(ReglagesDeLEnnemi r, int attaques, float glissementFautif)
        {
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            // Un tireur ou un mortier à mi-portée de déclenchement est encore au-delà de sa portée d'éveil.
            ennemi.Eveiller();
            var ici = Vector2.zero;
            var heros = Vector2.right * (r.porteeDeDeclenchement / 2);
            var releves = new List<ReleveDUneAttaque>();
            ReleveDUneAttaque enCours = null;
            var place = Vector2.zero;
            long echantillons = Echantillons(h, 1);
            int resolues = 0;
            for (int i = 0; i < 4000000 && resolues < attaques; i++)
            {
                double dt = IMAGES_S[i % IMAGES_S.Length];
                echantillons += EchantillonsDe(dt);
                double instant = h.Instant(echantillons);
                // Le héros passe avant l'ennemi à chaque image : son coup tombe avant le pas de l'ennemi.
                if (enCours != null && !enCours.Frappee && ennemi.Etat == EtatDeLEnnemi.Annonce
                    && instant >= (ennemi.Attaque.InstantDuDebut + ennemi.Attaque.InstantDeLaFrappe) / 2)
                {
                    ennemi.Encaisser(0.001f, h, echantillons, ForceDuCoup.Coup, (ici - heros).normalized);
                    enCours.Frappee = true;
                }
                int avant = ennemi.AttaquesLancees;
                bool annoncait = ennemi.Etat == EtatDeLEnnemi.Annonce;
                var pas = ennemi.Avancer((float)dt, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                if (annoncait && ennemi.Etat == EtatDeLEnnemi.Annonce) ici += Vector2.up * (glissementFautif * (float)dt);
                if (ennemi.AttaquesLancees > avant)
                {
                    enCours = new ReleveDUneAttaque
                    {
                        Debut = ennemi.Attaque.Debut,
                        Frappe = ennemi.Attaque.Frappe,
                        InstantDeResolution = ennemi.Attaque.InstantDeResolution,
                        Centre = ennemi.Attaque.Centre,
                    };
                    place = ici;
                    releves.Add(enCours);
                }
                if (enCours != null) enCours.Glissement = Mathf.Max(enCours.Glissement, (ici - place).magnitude);
                if (pas.Frappe)
                {
                    Assert.That(enCours, Is.Not.Null, "un coup se résout sans attaque décidée");
                    Assert.That(pas.Attaque.Debut, Is.EqualTo(enCours.Debut), "le coup résolu n'est pas celui de l'attaque relevée");
                    enCours.Resolution = instant;
                    enCours.CentreALaResolution = pas.Attaque.Centre;
                    resolues++;
                    enCours = null;
                }
            }
            return releves.Where(a => a.Resolution >= 0).ToList();
        }

        [TestCaseSource(nameof(TYPES))]
        public void DeuxCentsAttaquesFrappeesAChaqueAnnonceFrappentToutesSurLeurTemps(string type)
        {
            var r = Copie(type);
            var releves = Jouer(r, ATTAQUES, 0);
            Assert.That(releves, Has.Count.EqualTo(ATTAQUES), type + " : le relevé n'a pas ses " + ATTAQUES + " attaques");
            var fautes = FautesDesAttaques(releves, r.tempsDAnnonce, IMAGES_S.Max());
            Assert.That(fautes, Is.Empty, type + " :\n" + string.Join("\n", fautes.Take(10)));
        }

        // Rouge d'abord : un ennemi qui glisse pendant son annonce est vu.
        [Test]
        public void UnEnnemiQuiGlissePendantSonAnnonceEstVu()
        {
            var r = Copie("contact");
            var releves = Jouer(r, 5, 0.2f);
            Assert.That(releves, Is.Not.Empty, "aucune attaque relevée : le test ne prouve rien");
            Assert.That(FautesDesAttaques(releves, r.tempsDAnnonce, IMAGES_S.Max()), Has.Some.Contain("glisse"), "un ennemi qui glisse pendant son annonce n'est pas vu");
        }

        // ------------------------------- (c) le coup fort à mi-annonce

        // Mène l'ennemi, le héros à portée, jusqu'au milieu de l'annonce d'une attaque, sa zone visible ; rend l'horloge,
        // les échantillons joués et la position du héros.
        static Ennemi AMiAnnonce(ReglagesDeLEnnemi r, out Horloge h, out long echantillons, out Vector2 heros)
        {
            h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            // Un tireur ou un mortier à mi-portée de déclenchement est encore au-delà de sa portée d'éveil.
            ennemi.Eveiller();
            heros = Vector2.right * (r.porteeDeDeclenchement / 2);
            echantillons = Echantillons(h, 2.5);
            ennemi.Avancer(PAS, Vector2.zero, heros, h, echantillons, RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'annonce pas : le test ne prouve rien");
            var a = ennemi.Attaque;
            // Un dixième de temps après le milieu : jamais pile sur un temps.
            echantillons = Echantillons(h, (a.Debut + a.Frappe) / 2.0 + 0.1);
            ennemi.Avancer(PAS, Vector2.zero, heros, h, echantillons, RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'annonce plus à mi-annonce : le test ne prouve rien");
            Assert.That(ennemi.ZoneVisible, Is.True, "à mi-annonce, la zone ne se voit pas : le test ne prouve rien");
            return ennemi;
        }

        [TestCase("contact")]
        [TestCase("tireur")]
        [TestCase("rodeur")]
        public void UnCoupFortAMiAnnonceLeMetATerreEffaceSaZoneEtNeResoutAucunCoup(string type)
        {
            var r = Copie(type);
            Assert.That(r.resteDeboutAuCoupFort, Is.False, type + " reste debout : le test ne prouve rien");
            var ennemi = AMiAnnonce(r, out var h, out long echantillons, out var heros);
            var a = ennemi.Attaque;
            var ici = Vector2.zero;
            var sens = (ici - heros).normalized;
            long dernier = h.TempsEnCours(echantillons);
            double releve = h.Carte.InstantDuTemps(dernier + r.tempsATerre);
            Assert.That(releve, Is.GreaterThan(a.InstantDeResolution), "le relevé tombe avant l'instant où le coup se serait résolu : le test ne prouve rien");

            Assert.That(ennemi.Encaisser(1, h, echantillons, ForceDuCoup.CoupFort, sens), Is.False, "un coup fort de 1 point le tue");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.ATerre), "le coup fort ne le met pas à terre");
            Assert.That(ennemi.ZoneVisible, Is.False, "sa zone ne s'efface pas");
            Assert.That(ennemi.InstantDuRelever, Is.EqualTo(releve).Within(1e-9), "il ne se relève pas au dernier temps atteint plus " + r.tempsATerre);

            var deplace = new ReleveDuRecul();
            double vuRelever = -1;
            for (int i = 0; i < 100000; i++)
            {
                echantillons += EchantillonsDe(PAS);
                bool repousse = ennemi.Repousse;
                var pas = ennemi.Avancer(PAS, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                if (repousse) deplace.Pas.Add((PAS, pas.Deplacement));
                Assert.That(pas.Frappe, Is.False, "le coup de l'annonce abandonnée se résout");
                if (ennemi.Etat != EtatDeLEnnemi.ATerre)
                {
                    vuRelever = h.Instant(echantillons);
                    break;
                }
                Assert.That(ennemi.ZoneVisible, Is.False, "à terre, sa zone se voit");
                if (!repousse) Assert.That(pas.Deplacement, Is.EqualTo(Vector2.zero), "à terre, il marche");
            }
            Assert.That(vuRelever, Is.GreaterThanOrEqualTo(releve), "il se relève avant son temps");
            Assert.That(vuRelever, Is.LessThan(releve + PAS + 1e-6), "il se relève après son temps");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Approche), "relevé, il n'approche pas");
            var fautes = FautesDuRecul(deplace, sens, r.distanceDuCoupFort, r.dureeDuCoupFort);
            Assert.That(fautes, Is.Empty, "la projection :\n" + string.Join("\n", fautes));

            // Relevé, sa prochaine attaque s'annonce en entier.
            int lancees = ennemi.AttaquesLancees;
            for (int i = 0; i < 100000 && ennemi.AttaquesLancees == lancees; i++)
            {
                echantillons += EchantillonsDe(PAS);
                ici += ennemi.Avancer(PAS, ici, heros, h, echantillons, RETARD_S).Deplacement;
            }
            Assert.That(ennemi.AttaquesLancees, Is.EqualTo(lancees + 1), "relevé, il n'attaque plus");
            Assert.That(ennemi.Attaque.Frappe - ennemi.Attaque.Debut, Is.EqualTo(r.tempsDAnnonce), "l'attaque qui suit le relevé ne s'annonce pas en entier");
            Assert.That(ennemi.Attaque.InstantDuDebut, Is.GreaterThanOrEqualTo(releve - 1e-9), "l'attaque qui suit commence avant le relevé");
        }

        [TestCase("lourd")]
        [TestCase("mortier")]
        public void UnCoupFortAMiAnnonceFaitReculerLePorteBouclierQuiGardeSonAnnonce(string type)
        {
            var r = Copie(type);
            Assert.That(r.resteDeboutAuCoupFort, Is.True, type + " ne reste pas debout : le test ne prouve rien");
            var ennemi = AMiAnnonce(r, out var h, out long echantillons, out var heros);
            var a = ennemi.Attaque;
            var ici = Vector2.zero;
            var sens = (ici - heros).normalized;
            Assert.That(ennemi.Encaisser(1, h, echantillons, ForceDuCoup.CoupFort, sens), Is.False, "un coup fort de 1 point le tue");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "le coup fort lui fait perdre son annonce");

            var deplace = new ReleveDuRecul();
            double frappe = -1;
            for (int i = 0; i < 100000; i++)
            {
                echantillons += EchantillonsDe(PAS);
                bool repousse = ennemi.Repousse;
                var pas = ennemi.Avancer(PAS, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                if (repousse) deplace.Pas.Add((PAS, pas.Deplacement));
                else Assert.That(pas.Deplacement, Is.EqualTo(Vector2.zero), "en annonce, il bouge hors du recul du coup fort");
                if (pas.Frappe)
                {
                    frappe = h.Instant(echantillons);
                    Assert.That(pas.Attaque.Centre, Is.EqualTo(a.Centre), "sa zone a bougé avec lui");
                    break;
                }
                Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "il quitte son annonce avant la frappe");
                Assert.That(ennemi.ZoneVisible, Is.True, "sa zone s'efface");
            }
            Assert.That(frappe, Is.GreaterThanOrEqualTo(a.InstantDeResolution), "son coup ne frappe pas, ou avant son temps");
            Assert.That(frappe, Is.LessThan(a.InstantDeResolution + PAS + 1e-6), "son coup frappe après son temps");
            var fautes = FautesDuRecul(deplace, sens, r.distanceDuCoupFort, r.dureeDuCoupFort);
            Assert.That(fautes, Is.Empty, "le recul du coup fort :\n" + string.Join("\n", fautes));
        }

        // ------------------------------- (d) à terre, et hors de l'annonce

        [Test]
        public void ATerreUnCoupLeBlesseSansLeDeplacer()
        {
            var r = Copie("contact");
            Repousser(r, ForceDuCoup.CoupFort, 60, out var ennemi, out var sens);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.ATerre), "le coup fort ne le met pas à terre : le test ne prouve rien");
            double relever = ennemi.InstantDuRelever;
            float vie = ennemi.PointsDeVie;
            var h = HorlogeDEssai();
            long echantillons = Echantillons(h, 2.2);
            Assert.That(ennemi.Encaisser(1, h, echantillons, ForceDuCoup.Coup, sens), Is.False);
            Assert.That(ennemi.Encaisser(1, h, echantillons, ForceDuCoup.CoupFort, sens), Is.False);
            Assert.That(ennemi.PointsDeVie, Is.EqualTo(vie - 2).Within(1e-4), "à terre, un coup ne le blesse pas");
            Assert.That(ennemi.Repousse, Is.False, "à terre, un coup le déplace");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.ATerre));
            Assert.That(ennemi.InstantDuRelever, Is.EqualTo(relever), "un coup reçu à terre repousse son relevé");
            var pas = ennemi.Avancer(PAS, Vector2.zero, Vector2.right * 50, h, echantillons + EchantillonsDe(PAS), RETARD_S);
            Assert.That(pas.Deplacement, Is.EqualTo(Vector2.zero), "à terre, il bouge");
        }

        // Après sa frappe, en récupération, un coup le repousse de son recul sans changer son état.
        [Test]
        public void HorsDeLAnnonceLeReculLeDeplaceSansChangerSonEtat()
        {
            var r = Copie("contact");
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            var heros = Vector2.right * (r.porteeDeDeclenchement / 2);
            var ici = Vector2.zero;
            ennemi.Avancer(PAS, ici, heros, h, Echantillons(h, 2.5), RETARD_S);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'annonce pas : le test ne prouve rien");
            long echantillons = Echantillons(h, ennemi.Attaque.Frappe + 0.3);
            Assert.That(ennemi.Avancer(PAS, ici, heros, h, echantillons, RETARD_S).Frappe, Is.True);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Recuperation), "l'ennemi ne récupère pas : le test ne prouve rien");

            var sens = (ici - heros).normalized;
            ennemi.Encaisser(1, h, echantillons, ForceDuCoup.Coup, sens);
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Recuperation), "le coup change son état");
            var releve = new ReleveDuRecul();
            for (int i = 0; i < 1000 && ennemi.Repousse; i++)
            {
                echantillons += EchantillonsDe(PAS);
                var pas = ennemi.Avancer(PAS, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                releve.Pas.Add((PAS, pas.Deplacement));
                Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Recuperation), "le recul change son état");
            }
            var fautes = FautesDuRecul(releve, sens, r.distanceDuRecul, r.dureeDuRecul);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Abattu, il glisse dans le sens du coup (de son recul pour un coup, de sa distance de coup fort pour un coup fort),
        // ne marche plus, et son corps reste à terre jusqu'au dernier temps atteint plus son temps à terre. L'archer, réglé
        // « non » pour l'éclatement, le montre ; le pillard, qui éclate en tombant, a ses tests (`PillardEclateTests`).
        [TestCase(ForceDuCoup.Coup)]
        [TestCase(ForceDuCoup.CoupFort)]
        public void AbattuIlTombeDansLeSensDuCoupEtSonCorpsResteSonTempsATerre(ForceDuCoup force)
        {
            var r = Copie("tireur");
            Assert.That(r.eclateEnTombant, Is.False, "l'archer livré éclate en tombant : le test ne prouve rien");
            var h = HorlogeDEssai();
            var ennemi = new Ennemi(r);
            var heros = Vector2.right * (r.porteeDeDeclenchement + 20);
            var ici = Vector2.zero;
            long echantillons = Echantillons(h, 2.25);
            ennemi.Eveiller();
            var sens = (ici - heros).normalized;
            Assert.That(ennemi.Encaisser(r.pointsDeVie, h, echantillons, force, sens), Is.True, "le coup ne l'abat pas");
            Assert.That(ennemi.Etat, Is.EqualTo(EtatDeLEnnemi.Tombe));
            Assert.That(ennemi.ZoneVisible, Is.False);
            double retire = h.Carte.InstantDuTemps(2 + r.tempsDuCorpsATerre);
            Assert.That(ennemi.InstantDuCorpsRetire, Is.EqualTo(retire).Within(1e-9), "son corps n'est pas retiré au dernier temps atteint plus " + r.tempsDuCorpsATerre);
            Assert.That(ennemi.CorpsATerre(retire - 1e-6), Is.True, "son corps part avant son temps à terre");
            Assert.That(ennemi.CorpsATerre(retire), Is.False, "son corps reste après son temps à terre");

            var releve = new ReleveDuRecul();
            for (int i = 0; i < 1000 && ennemi.Repousse; i++)
            {
                echantillons += EchantillonsDe(PAS);
                var pas = ennemi.Avancer(PAS, ici, heros, h, echantillons, RETARD_S);
                ici += pas.Deplacement;
                releve.Pas.Add((PAS, pas.Deplacement));
            }
            bool fort = force == ForceDuCoup.CoupFort;
            var fautes = FautesDuRecul(releve, sens, fort ? r.distanceDuCoupFort : r.distanceDuRecul, fort ? r.dureeDuCoupFort : r.dureeDuRecul);
            Assert.That(fautes, Is.Empty, "sa chute :\n" + string.Join("\n", fautes));
            var apres = ennemi.Avancer(PAS, ici, heros, h, echantillons + EchantillonsDe(PAS), RETARD_S);
            Assert.That(apres.Deplacement, Is.EqualTo(Vector2.zero), "tombé, il marche");
            Assert.That(ennemi.Eclate, Is.False, "un type réglé « non » éclate en tombant");
            Assert.That(ennemi.CorpsATerre(retire - 1e-6), Is.True, "le corps d'un type réglé « non » n'est plus à terre après sa glissade");
        }

        // ------------------------------- (e) en scène : les bords et le tempo

        ControleDuHeros PoserLeHeros(Vector3 position)
        {
            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            var heros = objet.AddComponent<ControleDuHeros>();
            var reglages = HerosTests.ReglageLivre();
            aDetruire.Add(reglages);
            heros.reglages = reglages;
            heros.Placer(position + Vector3.up);
            Physics.SyncTransforms();
            return heros;
        }

        // Un ennemi du réglage `r` à `position`, son corps aux mesures du réglage, sans morceau : il est projeté sans aller
        // à terre, et ne décide aucune attaque.
        ControleDeLEnnemi PoserLEnnemi(ReglagesDeLEnnemi r, ControleDuHeros heros, Vector3 position)
        {
            var objet = new GameObject("Ennemi d'essai " + r.type);
            aDetruire.Add(objet);
            objet.AddComponent<MeshFilter>();
            objet.AddComponent<MeshRenderer>();
            var ennemi = objet.AddComponent<ControleDeLEnnemi>();
            ennemi.reglages = r;
            ennemi.heros = heros;
            var corps = ennemi.CorpsDeLEnnemi;
            corps.radius = r.rayonDuCorps;
            corps.height = r.hauteurDuCorps;
            corps.center = Vector3.up * (r.hauteurDuCorps / 2);
            ennemi.Poser(position);
            Physics.SyncTransforms();
            return ennemi;
        }

        // Fait avancer les ennemis par images de 1/60 s tant qu'un coup en déplace un.
        static void JouerLesCoups(params ControleDeLEnnemi[] ennemis)
        {
            for (int i = 0; i < 1000 && ennemis.Any(e => e.Automate.Repousse); i++)
                foreach (var ennemi in ennemis) ennemi.Avancer(1f / 60);
            Assert.That(ennemis.Any(e => e.Automate.Repousse), Is.False, "un coup déplace un ennemi sans fin");
        }

        // Un mur en travers du coup, sa face à un mètre devant le corps de l'ennemi : le corps s'arrête contre elle. Le
        // même coup, sans mur, le projette de toute sa distance : le mur seul l'arrête.
        [TestCase("contact")]
        [TestCase("tireur")]
        public void UnEnnemiProjeteContreUnBordNeLeTraversePas(string type)
        {
            var r = Copie(type);
            const float JUSQU_AU_BORD = 1f;
            Assert.That(r.distanceDuCoupFort, Is.GreaterThan(JUSQU_AU_BORD + 0.5f), "le coup fort ne porte pas jusqu'au bord : le test ne prouve rien");
            var heros = PoserLeHeros(AILLEURS);
            var depart = AILLEURS + Vector3.forward * 3;
            var contre = PoserLEnnemi(r, heros, depart);
            var libre = PoserLEnnemi(r, heros, AILLEURS + new Vector3(30, 0, 3));
            float face = depart.z + r.rayonDuCorps + JUSQU_AU_BORD;
            var mur = GameObject.CreatePrimitive(PrimitiveType.Cube);
            aDetruire.Add(mur);
            mur.transform.position = new Vector3(depart.x, 1, face + 0.5f);
            mur.transform.localScale = new Vector3(10, 4, 1);
            Physics.SyncTransforms();

            contre.Encaisser(heros.reglages, 1, null, ForceDuCoup.CoupFort, Vector2.up);
            libre.Encaisser(heros.reglages, 1, null, ForceDuCoup.CoupFort, Vector2.up);
            JouerLesCoups(contre, libre);

            float devant = contre.transform.position.z + r.rayonDuCorps;
            Assert.That(devant, Is.LessThanOrEqualTo(face + 0.02f), "le corps traverse le bord : son avant est à " + devant + ", la face à " + face);
            Assert.That(contre.transform.position.z - depart.z, Is.GreaterThan(JUSQU_AU_BORD * 0.5f), "l'ennemi n'a pas été projeté vers le bord : le test ne prouve rien");
            Assert.That(libre.transform.position.z - 3 - AILLEURS.z, Is.EqualTo(r.distanceDuCoupFort).Within(0.02f), "sans bord, le coup fort ne le projette pas de sa distance");
        }

        // Le même coup, jugé sur le temps puis hors du temps, sur deux ennemis pareils : le même déplacement.
        [TestCase(ForceDuCoup.Coup)]
        [TestCase(ForceDuCoup.CoupFort)]
        public void UnCoupHorsDuTempsDeplaceCommeUnCoupSurLeTemps(ForceDuCoup force)
        {
            var r = Copie("contact");
            var heros = PoserLeHeros(AILLEURS);
            var departSur = AILLEURS + new Vector3(-20, 0, 3);
            var departHors = AILLEURS + new Vector3(20, 0, 3);
            var surLeTemps = PoserLEnnemi(r, heros, departSur);
            var horsDuTemps = PoserLEnnemi(r, heros, departHors);
            surLeTemps.Encaisser(heros.reglages, 1, true, force, Vector2.up);
            horsDuTemps.Encaisser(heros.reglages, 1, false, force, Vector2.up);
            JouerLesCoups(surLeTemps, horsDuTemps);
            var sur = surLeTemps.transform.position - departSur;
            var hors = horsDuTemps.transform.position - departHors;
            Assert.That(sur.magnitude, Is.GreaterThan(0.1f), "le coup sur le temps ne déplace pas : le test ne prouve rien");
            Assert.That(Vector3.Distance(sur, hors), Is.LessThan(1e-4f), "hors du temps, le coup déplace autrement : " + hors + " pour " + sur);
        }
    }
}
