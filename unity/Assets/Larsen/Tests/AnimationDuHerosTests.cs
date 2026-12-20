using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'automate mène, l'animation suit : l'état du héros et le temps passé dedans, en secondes de jeu, donnent l'instant
    // de l'animation (`AnimationDuHeros`), que le lecteur pose sur le corps livré (`LecteurDuSquelette`).
    //   - À la première image de chacun des trois coups de la suite, du coup de dash, de la spéciale et de l'ultime, à 30,
    //     60 et 144 images par seconde, l'animation est au début du coup de son calage, à une image près ; un relevé en
    //     retard d'une image est vu, un relevé vide échoue.
    //   - L'élan de chacun de ces six coups, mené à pas d'un millième de seconde, ne joue jamais l'animation à plus de
    //     `vitesseMaximaleDeLElan` fois sa vitesse, avec les réglages livrés comme avec des élans de 0,01 s ; un élan trop
    //     vif et un relevé vide échouent.
    //   - Une durée doublée sur une copie des réglages du héros double la durée jouée de l'animation ; les fenêtres de coup
    //     de l'automate restent celles des réglages, et l'animation ne les change pas.
    //   - À la première image de chacun des trois coups de la suite, du coup de dash et de la spéciale, à 30, 60 et 144
    //     images par seconde, sur le héros monté comme dans l'arène, la lame (du poignet à la pointe de l'arme) pointe dans
    //     la part de disque que le coup touche ; l'ultime touche tout autour, la règle y est sans objet ; une lame derrière
    //     est vue, un relevé vide échoue.
    //   - Le même état donne la même pose à 30, 60 et 144 images par seconde ; un relevé vide échoue.
    //   - Sur des héros montés comme dans l'arène, à 30, 60 et 144 images par seconde, pour chaque action que le tableau des
    //     cinq actions permet depuis chaque état, et pour le dash et la parade au milieu de l'élan puis du coup des trois
    //     coups, la pose de l'image de la pression a quitté l'animation coupée et s'est rapprochée du nouveau geste ; aucun
    //     départ n'est sauté. Quand aucune image de la cadence ne tombe dans l'état hors du fondu (l'élan du premier coup,
    //     0,06 s, est plus court que le fondu vers un geste, 0,04 s, plus une image à 30 images par seconde), les héros y
    //     sont menés à pas fin, et l'image de la pression garde la durée d'une image de la cadence. Un lecteur qui finit
    //     l'animation coupée, ou qui fige, est vu depuis le coup à 60 images par seconde et depuis l'élan à 30.
    //   - L'arrêt sur image ne fait rien passer ; la chute tient sa dernière pose jusqu'à la relance, qui rend le repos sans
    //     fondu ; le coup reçu ne change pas le geste en cours.
    public class AnimationDuHerosTests
    {
        static readonly int[] CADENCES = { 30, 60, 144 };
        // L'écart toléré entre deux instants calculés, en secondes, et entre deux poses du même instant, par composante.
        const double ARRONDI_S = 1e-5;
        const float MEME_POSE = 1e-4f;
        // Plus d'images qu'aucun geste n'en demande.
        const int IMAGES_MAX = 5000;

        static readonly (string geste, ActionDuHeros action, EtatDuHeros coup)[] COUPS =
        {
            (AnimationDuHeros.ATTAQUE, ActionDuHeros.Attaque, EtatDuHeros.Coup),
            (AnimationDuHeros.SPECIALE, ActionDuHeros.Speciale, EtatDuHeros.CoupDeLaSpeciale),
            (AnimationDuHeros.ULTIME, ActionDuHeros.Ultime, EtatDuHeros.CoupDeLUltime),
        };

        static void Doubler(ref CoupDeLaSuite coup)
        {
            coup.elan *= 2;
            coup.coup *= 2;
            coup.recuperation *= 2;
        }

        static float DureeDuCoup(ReglagesDuHeros r, string geste) =>
            geste == AnimationDuHeros.ATTAQUE ? r.suiteDeLAttaque[0].coup : geste == AnimationDuHeros.SPECIALE ? r.dureeDuCoupDeLaSpeciale : r.dureeDuCoupDeLUltime;

        // ---- Le calage, à la première image du coup ----

        // Ce qu'on relève à la première image d'un coup : l'instant de l'animation, le début du coup au calage, et ce que
        // l'animation avance en une image de coup.
        public struct ReleveDuCoup
        {
            public string nom;
            public double instant;
            public double repere;
            public double uneImage;
        }

        // Chaque relevé dont l'instant n'est pas au repère, à une image près (ni avant le repère, ni plus d'une image
        // après) ; un relevé vide est une faute.
        public static List<string> FautesDuRepere(IList<ReleveDuCoup> releves)
        {
            if (releves == null || releves.Count == 0) return new List<string> { "aucun relevé : le calage ne se prouve pas" };
            var fautes = new List<string>();
            foreach (var r in releves)
                if (r.instant < r.repere - ARRONDI_S || r.instant > r.repere + r.uneImage + ARRONDI_S)
                    fautes.Add(r.nom + " : à la première image du coup, l'animation est à " + r.instant + " s, le coup commence à " + r.repere + " s (une image : " + r.uneImage + " s)");
            return fautes;
        }

        // Un coup que l'automate mène jusqu'à sa première image de coup : son nom, le nom de son cas de test, le geste que
        // l'animation y joue, l'action qui le lance, l'état de son coup, son rang dans la suite et s'il est le coup de dash.
        sealed class CoupMene
        {
            public readonly string nom, cas, geste;
            public readonly ActionDuHeros action;
            public readonly EtatDuHeros coup;
            public readonly int rang;
            public readonly bool duDash;

            public CoupMene(string nom, string cas, string geste, ActionDuHeros action, EtatDuHeros coup, int rang = 0, bool duDash = false)
            {
                this.nom = nom;
                this.cas = cas;
                this.geste = geste;
                this.action = action;
                this.coup = coup;
                this.rang = rang;
                this.duDash = duDash;
            }

            // Vrai pour un coup que le geste d'attaque joue : un coup de la suite ou le coup de dash.
            public bool DeLAttaque => geste == AnimationDuHeros.ATTAQUE;
        }

        // Les six coups : les trois de la suite, le coup de dash, la spéciale et l'ultime.
        static readonly CoupMene[] COUPS_MENES =
        {
            new CoupMene("le coup 1", "coup1", AnimationDuHeros.ATTAQUE, ActionDuHeros.Attaque, EtatDuHeros.Coup, 0),
            new CoupMene("le coup 2", "coup2", AnimationDuHeros.ATTAQUE, ActionDuHeros.Attaque, EtatDuHeros.Coup, 1),
            new CoupMene("le coup 3", "coup3", AnimationDuHeros.ATTAQUE, ActionDuHeros.Attaque, EtatDuHeros.Coup, 2),
            new CoupMene("le coup de dash", "coupDeDash", AnimationDuHeros.ATTAQUE, ActionDuHeros.Attaque, EtatDuHeros.Coup, 0, true),
            new CoupMene("la spéciale", "speciale", AnimationDuHeros.SPECIALE, ActionDuHeros.Speciale, EtatDuHeros.CoupDeLaSpeciale),
            new CoupMene("l'ultime", "ultime", AnimationDuHeros.ULTIME, ActionDuHeros.Ultime, EtatDuHeros.CoupDeLUltime),
        };

        static CoupMene CoupDuCas(string cas) => COUPS_MENES.Single(x => x.cas == cas);

        // Vrai si l'automate `a` est à son état de coup `c` : le coup de rang voulu de la suite, ou le coup de dash, pour le
        // geste d'attaque.
        static bool EstAuCoup(CoupMene c, Heros a) =>
            a.Etat == c.coup && (!c.DeLAttaque || (a.AttaqueEnCours.duDash == c.duDash && (c.duDash || a.AttaqueEnCours.rang == c.rang)));

        // Mène l'automate, par `image(dt, pression)` (une image de `dt` secondes avec la pression s'il y en a une, qui doit
        // partir), jusqu'à la première image où il est à son coup `c`.
        //   - Un coup de la suite : l'attaque pressée, puis pressée de nouveau à chaque image où l'automate est en
        //     récupération d'un coup de rang inférieur.
        //   - Le coup de dash : le dash pressé, puis l'attaque pressée à l'image suivante, pendant le dash.
        //   - La spéciale et l'ultime : leur action pressée.
        // Un enchaînement qui n'arrive pas fait échouer le test : il ne prouverait rien.
        static void MenerAuCoup(CoupMene c, float dt, Func<Heros> automate, Action<float, ActionDuHeros?> image)
        {
            if (c.duDash)
            {
                image(dt, ActionDuHeros.Dash);
                image(dt, ActionDuHeros.Attaque);
            }
            else image(dt, c.action);
            for (int i = 0; i < IMAGES_MAX && !EstAuCoup(c, automate()); i++)
            {
                var a = automate();
                bool enchaine = c.DeLAttaque && !c.duDash && a.Etat == EtatDuHeros.Recuperation && !a.AttaqueEnCours.duDash && a.AttaqueEnCours.rang < c.rang;
                image(dt, enchaine ? ActionDuHeros.Attaque : (ActionDuHeros?)null);
            }
            Assert.That(EstAuCoup(c, automate()), Is.True, c.nom + " n'arrive pas : le test ne prouve rien (état " + automate().Etat + ")");
        }

        // Une image du banc, avec sa pression qui doit partir.
        static Action<float, ActionDuHeros?> ImageDuBanc(BancDuHeros banc) =>
            (dt, pression) => Assert.That(banc.Image(dt, pression), Is.True, pression + " ne part pas");

        // La durée du coup de `c` que l'automate `a` mène, avec les réglages `r`.
        static float DureeDuCoupMene(CoupMene c, Heros a, ReglagesDuHeros r) => c.DeLAttaque ? a.AttaqueEnCours.coup : DureeDuCoup(r, c.geste);

        static IEnumerable<TestCaseData> ChaqueCoupChaqueCadence()
        {
            foreach (var c in COUPS_MENES)
                foreach (int cadence in CADENCES)
                    yield return new TestCaseData(c.cas, cadence).SetName("Repere_" + c.cas + "_a_" + cadence + "ips");
        }

        // À la première image de chacun des trois coups de la suite, du coup de dash, de la spéciale et de l'ultime, à
        // chaque cadence, l'animation est au début du coup de son calage, à une image de coup près.
        [TestCaseSource(nameof(ChaqueCoupChaqueCadence))]
        public void ALaPremiereImageDuCoupLAnimationEstAuRepereDeSonCalage(string cas, int cadence)
        {
            var c = CoupDuCas(cas);
            float dt = 1f / cadence;
            using (var banc = new BancDuHeros(false))
            {
                var cale = banc.corps.Calage.gestes[c.geste];
                MenerAuCoup(c, dt, () => banc.Automate, ImageDuBanc(banc));
                Assert.That(banc.Animation.Geste, Is.EqualTo(c.geste));
                var releve = new ReleveDuCoup
                {
                    nom = c.nom + " à " + cadence + " images par seconde",
                    instant = banc.Animation.Instant,
                    repere = cale.debut,
                    uneImage = dt * (cale.fin - cale.debut) / DureeDuCoupMene(c, banc.Automate, banc.reglages),
                };
                var fautes = FautesDuRepere(new[] { releve });
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

                var enRetard = releve;
                enRetard.instant += 2 * releve.uneImage;
                Assert.That(FautesDuRepere(new[] { enRetard }), Has.Count.EqualTo(1), "un coup joué deux images trop tard passe");
            }
        }

        // L'élan part de son départ, ou plus tard quand il irait au-delà de la vitesse maximale : jamais avant 0, jamais après
        // le début du coup ; un élan nul part du début du coup.
        [Test]
        public void LElanPartDeSonDepartOuPlusTardSousSonPlafond()
        {
            Assert.That(AnimationDuHeros.DepartJoue(0.04, 0, 0.08, 2.5), Is.EqualTo(0).Within(ARRONDI_S), "un élan sous le plafond ne part pas du début");
            Assert.That(AnimationDuHeros.DepartJoue(0.04, 0.03, 0.08, 2.5), Is.EqualTo(0.03).Within(ARRONDI_S), "un élan ne part pas de son départ");
            Assert.That(AnimationDuHeros.DepartJoue(0.01, 0, 0.08, 2.5), Is.EqualTo(0.055).Within(ARRONDI_S), "un élan trop court ne part pas plus tard");
            Assert.That(AnimationDuHeros.DepartJoue(0.01, 0.07, 0.08, 2.5), Is.EqualTo(0.07).Within(ARRONDI_S), "un départ tardif est avancé par le plafond");
            Assert.That(AnimationDuHeros.DepartJoue(0, 0, 0.08, 2.5), Is.EqualTo(0.08).Within(ARRONDI_S), "un élan nul joue de l'animation");
            Assert.That(AnimationDuHeros.DepartJoue(0.04, -0.1, 0.08, 2.5), Is.EqualTo(0).Within(ARRONDI_S), "un départ négatif sort de l'animation");
        }

        [Test]
        public void UnReleveVideDuRepereEchoue()
        {
            Assert.That(FautesDuRepere(new List<ReleveDuCoup>()), Has.Count.EqualTo(1));
            Assert.That(FautesDuRepere(null), Has.Count.EqualTo(1));
        }

        // ---- Chaque coup joue son geste ----

        // Ce qu'on relève à la première image d'un coup : le geste que son rang demande, et celui que l'animation joue.
        public struct ReleveDuGeste
        {
            public string nom;
            public string attendu;
            public string joue;
        }

        // Chaque relevé où l'animation ne joue pas le geste de son coup ; un relevé vide est une faute.
        public static List<string> FautesDuGeste(IList<ReleveDuGeste> releves)
        {
            if (releves == null || releves.Count == 0) return new List<string> { "aucun relevé : le geste de chaque coup ne se prouve pas" };
            return releves.Where(r => r.joue != r.attendu)
                .Select(r => r.nom + " : l'animation joue « " + r.joue + " », le coup joue « " + r.attendu + " »").ToList();
        }

        // Les trois coups qui ont un geste facultatif : le deuxième et le troisième de la suite, et le coup de dash, avec ce
        // geste.
        static readonly (string cas, string geste)[] COUPS_A_GESTE_FACULTATIF =
        {
            ("coup2", AnimationDuHeros.ATTAQUE_2), ("coup3", AnimationDuHeros.ATTAQUE_3), ("coupDeDash", AnimationDuHeros.COUP_DE_DASH),
        };

        static IEnumerable<TestCaseData> ChaqueGesteFacultatifChaqueCadence()
        {
            foreach (var (cas, geste) in COUPS_A_GESTE_FACULTATIF)
                foreach (int cadence in CADENCES)
                    yield return new TestCaseData(cas, geste, cadence).SetName("GesteFacultatif_" + cas + "_a_" + cadence + "ips");
        }

        // Sur le corps d'essai, qui porte les trois gestes facultatifs : à la première image du deuxième coup, du troisième et
        // du coup de dash, à chaque cadence, l'animation joue le geste de ce coup, au début du coup de son propre calage, à
        // une image de coup près. Rouge d'abord : un relevé qui dit `attaque` pour ce coup est vu, comme un relevé en retard.
        [TestCaseSource(nameof(ChaqueGesteFacultatifChaqueCadence))]
        public void SurLeCorpsDEssaiChaqueCoupJoueSonGesteAuRepereDeSonCalage(string cas, string geste, int cadence)
        {
            var c = CoupDuCas(cas);
            float dt = 1f / cadence;
            var corps = BancDuHeros.CorpsDEssai();
            try
            {
                using (var banc = new BancDuHeros(false, null, null, corps))
                {
                    MenerAuCoup(c, dt, () => banc.Automate, ImageDuBanc(banc));
                    var releveDuGeste = new ReleveDuGeste { nom = c.nom + " à " + cadence + " images par seconde", attendu = geste, joue = banc.Animation.Geste };
                    var fautes = FautesDuGeste(new[] { releveDuGeste });
                    Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
                    var commeAvant = releveDuGeste;
                    commeAvant.joue = AnimationDuHeros.ATTAQUE;
                    Assert.That(FautesDuGeste(new[] { commeAvant }), Has.Count.EqualTo(1), "un coup qui joue « attaque » au lieu de son geste passe");

                    var cale = corps.Calage.gestes[geste];
                    Assert.That(cale.debut, Is.Not.EqualTo(corps.Calage.gestes[AnimationDuHeros.ATTAQUE].debut), "le geste et l'attaque commencent leur coup au même instant : le repère ne les distingue pas");
                    var releve = new ReleveDuCoup
                    {
                        nom = c.nom + " à " + cadence + " images par seconde",
                        instant = banc.Animation.Instant,
                        repere = cale.debut,
                        uneImage = dt * (cale.fin - cale.debut) / DureeDuCoupMene(c, banc.Automate, banc.reglages),
                    };
                    var fautesDuRepere = FautesDuRepere(new[] { releve });
                    Assert.That(fautesDuRepere, Is.Empty, string.Join("\n", fautesDuRepere));
                    var enRetard = releve;
                    enRetard.instant += 2 * releve.uneImage;
                    Assert.That(FautesDuRepere(new[] { enRetard }), Has.Count.EqualTo(1), "un coup joué deux images trop tard passe");
                }
            }
            finally
            {
                Object.DestroyImmediate(corps);
            }
        }

        [Test]
        public void UnReleveVideDuGesteEchoue()
        {
            Assert.That(FautesDuGeste(new List<ReleveDuGeste>()), Has.Count.EqualTo(1));
            Assert.That(FautesDuGeste(null), Has.Count.EqualTo(1));
        }

        // Le héros livré n'a pas encore ses gestes facultatifs : les trois coups de la suite et le coup de dash jouent
        // `attaque`, et à chaque image de leur élan, de leur coup et de leur récupération, l'instant joué est celui que donne
        // le calage de `attaque` (`InstantDansLEtat` sans geste), comme avant que les coups aient leur geste.
        [Test]
        public void SurLeHerosLivreLesQuatreCoupsJouentLAttaqueCommeAvant()
        {
            const int CADENCE = 60;
            float dt = 1f / CADENCE;
            using (var banc = new BancDuHeros(false))
            {
                Assert.That(banc.Animation.GestesJouables, Is.Empty, "le héros livré joue des gestes facultatifs : ce test dit ce qu'il joue sans eux");
                var releves = new List<ReleveDuGeste>();
                foreach (var c in COUPS_MENES.Where(x => x.DeLAttaque))
                {
                    banc.Recommencer();
                    MenerAuCoup(c, dt, () => banc.Automate, ImageDuBanc(banc));
                    int images = 0;
                    for (; images < IMAGES_MAX && banc.Automate.Etat != EtatDuHeros.Libre; images++)
                    {
                        var a = banc.Automate;
                        releves.Add(new ReleveDuGeste { nom = c.nom + ", " + a.Etat + " à " + a.TempsDansLEtat + " s", attendu = AnimationDuHeros.ATTAQUE, joue = banc.Animation.Geste });
                        double avant = AnimationDuHeros.InstantDansLEtat(a.Etat, a.TempsDansLEtat, a.AttaqueEnCours, banc.reglages, banc.corps.Calage, banc.corps.Durees(), banc.modeles.vitesseMaximaleDeLElan);
                        Assert.That(banc.Animation.Instant, Is.EqualTo(avant).Within(ARRONDI_S), c.nom + " (" + a.Etat + ") ne joue pas l'instant du calage de « attaque »");
                        banc.Image(dt);
                    }
                    Assert.That(banc.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), c.nom + " ne finit pas");
                }
                var fautes = FautesDuGeste(releves);
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            }
        }

        // ---- L'élan sous son plafond ----

        // Ce qu'on relève à chaque pas d'un élan : l'instant de l'animation avant et après un pas de `pas` secondes de jeu.
        public struct ReleveDeLElan
        {
            public string nom;
            public double avant;
            public double apres;
            public double pas;
        }

        // Chaque relevé où l'élan joue l'animation à plus de `vitesseMaximale` fois sa vitesse ; un relevé vide est une
        // faute, et un pas qui ne dure pas aussi.
        public static List<string> FautesDeLaVitesseDeLElan(IList<ReleveDeLElan> releves, double vitesseMaximale)
        {
            if (releves == null || releves.Count == 0) return new List<string> { "aucun relevé : la vitesse de l'élan ne se prouve pas" };
            var fautes = new List<string>();
            foreach (var r in releves)
            {
                if (!(r.pas > 0))
                {
                    fautes.Add(r.nom + " : un pas de " + r.pas + " s ne mesure aucune vitesse");
                    continue;
                }
                double vitesse = (r.apres - r.avant) / r.pas;
                if (vitesse > vitesseMaximale * (1 + 1e-3))
                    fautes.Add(r.nom + " : l'élan joue l'animation de " + r.avant + " s à " + r.apres + " s en " + r.pas + " s, à " + vitesse + " fois sa vitesse, au-delà de " + vitesseMaximale + " fois");
            }
            return fautes;
        }

        static bool EstUnElan(EtatDuHeros etat) => etat == EtatDuHeros.Elan || etat == EtatDuHeros.ElanDeLaSpeciale || etat == EtatDuHeros.ElanDeLUltime;

        // Le nom de l'élan que mène l'automate `a`, dans un état d'élan.
        static string NomDeLElan(Heros a)
        {
            switch (a.Etat)
            {
                case EtatDuHeros.ElanDeLaSpeciale: return "l'élan de la spéciale";
                case EtatDuHeros.ElanDeLUltime: return "l'élan de l'ultime";
                default: return a.AttaqueEnCours.duDash ? "l'élan du coup de dash" : "l'élan du coup " + (a.AttaqueEnCours.rang + 1);
            }
        }

        // Mène le coup `c` du banc, à `pas` secondes par image, et relève chaque pas où l'automate reste dans le même état
        // d'élan, du même coup : le saut de l'image qui entre dans l'élan n'est pas un élan joué. Rend aussi le relevé de la
        // première image du coup, contre le début du coup du calage.
        static (List<ReleveDeLElan> elans, ReleveDuCoup coup) ReleverLElan(CoupMene c, BancDuHeros banc, float pas)
        {
            var elans = new List<ReleveDeLElan>();
            var cale = banc.corps.Calage.gestes[c.geste];
            MenerAuCoup(c, pas, () => banc.Automate, (dt, pression) =>
            {
                var a = banc.Automate;
                var etat = a.Etat;
                int numero = a.NumeroDAttaque;
                string nom = EstUnElan(etat) ? NomDeLElan(a) : null;
                double avant = banc.Animation.Instant;
                Assert.That(banc.Image(dt, pression), Is.True, pression + " ne part pas");
                if (nom != null && a.Etat == etat && a.NumeroDAttaque == numero)
                    elans.Add(new ReleveDeLElan { nom = nom, avant = avant, apres = banc.Animation.Instant, pas = dt });
            });
            var coup = new ReleveDuCoup
            {
                nom = c.nom + " à pas de " + pas + " s",
                instant = banc.Animation.Instant,
                repere = cale.debut,
                uneImage = pas * (cale.fin - cale.debut) / DureeDuCoupMene(c, banc.Automate, banc.reglages),
            };
            return (elans, coup);
        }

        // Les relevés de l'élan de chacun des six coups menés à pas de `pas` avec les réglages `reglages` (nuls : les livrés,
        // que le banc détruit), et les fautes de leur première image de coup.
        static List<ReleveDeLElan> ReleverLesElans(ReglagesDuHeros reglages, float pas, List<string> fautesDuRepere)
        {
            var releves = new List<ReleveDeLElan>();
            foreach (var c in COUPS_MENES)
                using (var banc = new BancDuHeros(false, reglages))
                {
                    var (elans, coup) = ReleverLElan(c, banc, pas);
                    releves.AddRange(elans);
                    fautesDuRepere.AddRange(FautesDuRepere(new[] { coup }));
                }
            return releves;
        }

        static readonly string[] ELANS_RELEVES =
        {
            "l'élan du coup 1", "l'élan du coup 2", "l'élan du coup 3", "l'élan du coup de dash", "l'élan de la spéciale", "l'élan de l'ultime",
        };

        // Chaque pas de l'élan de chacun des six coups, mené à pas d'un millième de seconde, joue l'animation à au plus
        // `vitesseMaximaleDeLElan` fois sa vitesse. Avec des élans de 0,01 s, que le plafond ralentit sans changer le coup,
        // la vitesse tient encore, et l'animation est au début du coup à la première image du coup.
        [Test]
        public void LElanNEstJamaisJouePlusViteQueSonPlafond()
        {
            const float PAS = 1f / 1000;
            float plafond = BancDuHeros.ModelesLivres().vitesseMaximaleDeLElan;
            Assert.That(plafond, Is.GreaterThan(0f));

            var repere = new List<string>();
            var livres = ReleverLesElans(null, PAS, repere);
            Assert.That(livres.Select(r => r.nom).Distinct(), Is.EquivalentTo(ELANS_RELEVES), "un élan n'est pas relevé : le test ne prouve rien");
            var fautes = FautesDeLaVitesseDeLElan(livres, plafond);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            Assert.That(repere, Is.Empty, string.Join("\n", repere));
            Assert.That(FautesDeLaVitesseDeLElan(livres, 0.001), Is.Not.Empty, "les élans livrés ne jouent aucune animation : le test ne prouve rien");

            var court = HerosTests.ReglageLivre();
            try
            {
                for (int i = 0; i < court.suiteDeLAttaque.Length; i++) court.suiteDeLAttaque[i].elan = 0.01f;
                court.coupDeDash.elan = 0.01f;
                court.dureeDeLElanDeLaSpeciale = 0.01f;
                court.dureeDeLElanDeLUltime = 0.01f;
                // Sans le plafond, chacun de ces élans irait bien au-delà : c'est lui qui les ralentit.
                using (var banc = new BancDuHeros(false))
                    foreach (var geste in new[] { AnimationDuHeros.ATTAQUE, AnimationDuHeros.SPECIALE, AnimationDuHeros.ULTIME })
                    {
                        var cale = banc.corps.Calage.gestes[geste];
                        Assert.That(CalageDesGestes.VitesseDeLElan(cale.DepartDeLElan, cale.debut, 0.01f), Is.GreaterThan(plafond), geste + " : un élan de 0,01 s ne dépasse pas le plafond, l'essai ne prouve rien");
                    }
                var repereCourt = new List<string>();
                var courts = ReleverLesElans(court, PAS, repereCourt);
                Assert.That(courts.Select(r => r.nom).Distinct(), Is.EquivalentTo(ELANS_RELEVES), "un élan court n'est pas relevé : le test ne prouve rien");
                var fautesCourtes = FautesDeLaVitesseDeLElan(courts, plafond);
                Assert.That(fautesCourtes, Is.Empty, string.Join("\n", fautesCourtes));
                Assert.That(repereCourt, Is.Empty, string.Join("\n", repereCourt));
            }
            finally
            {
                Object.DestroyImmediate(court);
            }
        }

        [Test]
        public void UnElanTropVifOuUnReleveVideEchoue()
        {
            Assert.That(FautesDeLaVitesseDeLElan(new List<ReleveDeLElan>(), 2.5), Has.Count.EqualTo(1));
            Assert.That(FautesDeLaVitesseDeLElan(null, 2.5), Has.Count.EqualTo(1));
            Assert.That(FautesDeLaVitesseDeLElan(new[] { new ReleveDeLElan { nom = "au bord", avant = 0.1, apres = 0.1 + 2.5 * 0.001, pas = 0.001 } }, 2.5), Is.Empty);
            var vif = new ReleveDeLElan { nom = "l'élan du coup 1", avant = 0.1, apres = 0.1 + 3 * 2.5 * 0.001, pas = 0.001 };
            var fautes = FautesDeLaVitesseDeLElan(new[] { vif }, 2.5);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.StartWith("l'élan du coup 1 :"));
            Assert.That(FautesDeLaVitesseDeLElan(new[] { new ReleveDeLElan { nom = "à l'arrêt", avant = 0.1, apres = 0.1, pas = 0 } }, 2.5), Has.Count.EqualTo(1), "un pas nul passe");
        }

        // ---- Une durée doublée ----

        // Ce qu'un coup donne, mené à pas fins : quand l'animation atteint le début du coup, sa fin, et quand le geste se
        // termine ; quand l'automate ouvre et ferme sa fenêtre de coup.
        struct Deroule
        {
            public double debutAnime, finAnime, finDuGeste;
            public double ouverture, fermeture;
        }

        static Deroule Derouler(ReglagesDuHeros r, string geste, ActionDuHeros action, EtatDuHeros coup, float pas)
        {
            var d = new Deroule { debutAnime = -1, finAnime = -1, finDuGeste = -1, ouverture = -1, fermeture = -1 };
            using (var banc = new BancDuHeros(false, r))
            {
                var cale = banc.corps.Calage.gestes[geste];
                // Le même automate mené seul, sans animation : l'animation ne lui change rien.
                var seul = new Heros(r);
                for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) seul.Charger();
                Assert.That(seul.Presser(action, Vector2.zero), Is.True);
                Assert.That(banc.Image(pas, action), Is.True);
                seul.Avancer(pas);
                for (int i = 0; i < IMAGES_MAX && d.finDuGeste < 0; i++)
                {
                    double t = banc.Temps;
                    Assert.That(banc.Automate.Etat, Is.EqualTo(seul.Etat), "l'animation change l'état de l'automate");
                    Assert.That(banc.Automate.TempsDansLEtat, Is.EqualTo(seul.TempsDansLEtat), "l'animation change le temps de l'automate");
                    if (d.debutAnime < 0 && banc.Animation.Geste == geste && banc.Animation.Instant >= cale.debut - ARRONDI_S) d.debutAnime = t;
                    if (d.finAnime < 0 && banc.Animation.Geste == geste && banc.Animation.Instant >= cale.fin - ARRONDI_S) d.finAnime = t;
                    if (banc.Animation.Geste != geste) d.finDuGeste = t;
                    if (d.ouverture < 0 && banc.Automate.Etat == coup) d.ouverture = t;
                    if (d.ouverture >= 0 && d.fermeture < 0 && banc.Automate.Etat != coup) d.fermeture = t;
                    banc.Image(pas);
                    seul.Avancer(pas);
                }
            }
            Assert.That(d.finDuGeste, Is.GreaterThan(0), geste + " ne finit pas : le test ne prouve rien");
            return d;
        }

        [TestCase(AnimationDuHeros.ATTAQUE)]
        [TestCase(AnimationDuHeros.SPECIALE)]
        [TestCase(AnimationDuHeros.ULTIME)]
        public void UneDureeDoubleeDoubleLaDureeJoueeSansChangerLesFenetresDeCoup(string geste)
        {
            var c = COUPS.Single(x => x.geste == geste);
            const float PAS = 1f / 1000;
            var livres = HerosTests.ReglageLivre();
            var doubles = HerosTests.ReglageLivre();
            try
            {
                switch (geste)
                {
                    case AnimationDuHeros.ATTAQUE:
                        // Chaque coup de la suite et le coup de dash, qui joue le même geste, durent le double.
                        for (int i = 0; i < doubles.suiteDeLAttaque.Length; i++) Doubler(ref doubles.suiteDeLAttaque[i]);
                        Doubler(ref doubles.coupDeDash);
                        break;
                    case AnimationDuHeros.SPECIALE:
                        doubles.dureeDeLElanDeLaSpeciale *= 2; doubles.dureeDuCoupDeLaSpeciale *= 2; doubles.dureeDeLaRecuperationDeLaSpeciale *= 2; break;
                    default:
                        doubles.dureeDeLElanDeLUltime *= 2; doubles.dureeDuCoupDeLUltime *= 2; doubles.dureeDeLaRecuperationDeLUltime *= 2; break;
                }
                var a = Derouler(livres, geste, c.action, c.coup, PAS);
                var b = Derouler(doubles, geste, c.action, c.coup, PAS);
                double tolerance = 3 * PAS;
                Assert.That(b.debutAnime, Is.EqualTo(2 * a.debutAnime).Within(tolerance), "l'animation n'atteint pas le début du coup en deux fois le temps");
                Assert.That(b.finAnime, Is.EqualTo(2 * a.finAnime).Within(tolerance), "l'animation n'atteint pas la fin du coup en deux fois le temps");
                Assert.That(b.finDuGeste, Is.EqualTo(2 * a.finDuGeste).Within(tolerance), "l'animation ne dure pas deux fois plus");

                // Les fenêtres de coup sont celles des réglages, et l'animation touche le coup quand elle s'ouvre.
                foreach (var (d, r) in new[] { (a, livres), (b, doubles) })
                {
                    var attaque = AttaqueDuHeros.DeLaSuite(r, 0);
                    float elan = geste == AnimationDuHeros.ATTAQUE ? attaque.elan : geste == AnimationDuHeros.SPECIALE ? r.dureeDeLElanDeLaSpeciale : r.dureeDeLElanDeLUltime;
                    Assert.That(d.ouverture, Is.EqualTo(elan).Within(tolerance), "la fenêtre de coup ne s'ouvre pas au bout de l'élan des réglages");
                    Assert.That(d.fermeture - d.ouverture, Is.EqualTo(DureeDuCoup(r, geste)).Within(tolerance), "la fenêtre de coup ne dure pas le coup des réglages");
                    Assert.That(d.debutAnime, Is.EqualTo(d.ouverture).Within(tolerance), "l'animation n'est pas au début du coup quand la fenêtre s'ouvre");
                    Assert.That(d.finAnime, Is.EqualTo(d.fermeture).Within(tolerance), "l'animation n'est pas à la fin du coup quand la fenêtre se ferme");
                }
            }
            finally
            {
                Object.DestroyImmediate(livres);
                Object.DestroyImmediate(doubles);
            }
        }

        // ---- Le même état, la même pose ----

        // Les instants, en secondes, où les trois cadences ont toutes une image : des sixièmes de seconde.
        const int SIXIEMES = 6;

        // Le même parcours à `cadence` : un sixième de seconde au repos, le premier coup de la suite, le deuxième pressé dans
        // sa récupération, puis le dash et l'attaque qui le coupe à la même image (le coup de dash), puis la course, du
        // cinquième sixième à la fin de la seconde, qui abrège la récupération du coup de dash. La pose de chaque sixième de
        // seconde. Le dash (0,14 s) finit avant le sixième qui suit sa pression, et son fondu vers le repos courrait encore
        // au relevé : il est coupé à l'image où il part, par le coup de dash, qu'on relève dans sa récupération.
        static List<Quaternion[]> Parcours(BancDuHeros banc, int cadence)
        {
            banc.Recommencer();
            float dt = 1f / cadence;
            int parSixieme = cadence / SIXIEMES;
            var poses = new List<Quaternion[]>();
            for (int sixieme = 0; sixieme < SIXIEMES; sixieme++)
            {
                ActionDuHeros? pression = sixieme >= 1 && sixieme <= 3 ? ActionDuHeros.Attaque : (ActionDuHeros?)null;
                // Le dash se presse à la même image que l'attaque qui le coupe : une pression de plus, sans pas de jeu.
                if (sixieme == 3) Assert.That(banc.Image(0, ActionDuHeros.Dash), Is.True, "le dash ne part pas");
                if (sixieme == 4) banc.Stick = Vector2.right;
                for (int i = 0; i < parSixieme; i++)
                    Assert.That(banc.Image(dt, i == 0 ? pression : null), Is.True, pression + " ne part pas");
                if (sixieme == 2) Assert.That(banc.Automate.AttaqueEnCours.rang, Is.EqualTo(1), "le deuxième sixième ne joue pas le deuxième coup de la suite");
                if (sixieme == 3) Assert.That(banc.Automate.AttaqueEnCours.duDash, Is.True, "le troisième sixième ne joue pas le coup de dash");
                Assert.That(banc.Animation.EnFondu, Is.False, "un fondu court encore au sixième " + (sixieme + 1) + " : le relevé dépendrait de la cadence");
                poses.Add(banc.Pose());
            }
            return poses;
        }

        // Chaque pose qui diffère de celle de la première cadence au même instant ; un relevé vide est une faute.
        public static List<string> FautesDesPoses(IDictionary<int, List<Quaternion[]>> parCadence)
        {
            if (parCadence == null || parCadence.Count < 2 || parCadence.Values.Any(p => p.Count == 0))
                return new List<string> { "moins de deux cadences relevées, ou un relevé vide : la pose ne se compare pas" };
            var fautes = new List<string>();
            var premiere = parCadence.First();
            foreach (var paire in parCadence.Skip(1))
            {
                if (paire.Value.Count != premiere.Value.Count)
                {
                    fautes.Add(paire.Key + " images par seconde : " + paire.Value.Count + " poses, " + premiere.Value.Count + " à " + premiere.Key);
                    continue;
                }
                for (int i = 0; i < paire.Value.Count; i++)
                {
                    var a = premiere.Value[i];
                    var b = paire.Value[i];
                    float ecart = a.Length != b.Length || a.Length == 0 ? float.PositiveInfinity
                        : a.Zip(b, (x, y) => Mathf.Max(Mathf.Max(Mathf.Abs(x.x - y.x), Mathf.Abs(x.y - y.y)), Mathf.Max(Mathf.Abs(x.z - y.z), Mathf.Abs(x.w - y.w)))).Max();
                    if (ecart > MEME_POSE)
                        fautes.Add("pose " + i + " : " + paire.Key + " et " + premiere.Key + " images par seconde diffèrent de " + ecart);
                }
            }
            return fautes;
        }

        [Test]
        public void LeMemeEtatDonneLaMemePoseAuxTroisCadences()
        {
            using (var banc = new BancDuHeros(true))
            {
                var parCadence = new Dictionary<int, List<Quaternion[]>>();
                foreach (int cadence in CADENCES) parCadence[cadence] = Parcours(banc, cadence);
                var poses = parCadence[CADENCES[0]];
                Assert.That(SautDePose.Ecart(poses[0], poses[1]), Is.GreaterThan(1), "le parcours ne quitte pas le repos : il ne prouve rien");
                Assert.That(SautDePose.Ecart(poses[1], poses[4]), Is.GreaterThan(1), "le parcours ne change pas de pose : il ne prouve rien");
                var fautes = FautesDesPoses(parCadence);
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

                var decale = new Dictionary<int, List<Quaternion[]>>(parCadence);
                decale[CADENCES[1]] = parCadence[CADENCES[1]].Skip(1).Append(parCadence[CADENCES[1]][0]).ToList();
                Assert.That(FautesDesPoses(decale), Is.Not.Empty, "des poses prises à d'autres instants passent pour les mêmes");
            }
        }

        [Test]
        public void UnReleveVideDesPosesEchoue()
        {
            Assert.That(FautesDesPoses(new Dictionary<int, List<Quaternion[]>>()), Has.Count.EqualTo(1));
            Assert.That(FautesDesPoses(new Dictionary<int, List<Quaternion[]>> { { 30, new List<Quaternion[]>() }, { 60, new List<Quaternion[]>() } }), Has.Count.EqualTo(1));
        }

        // ---- L'arrêt, la chute, la relance, le coup reçu ----

        static List<AnimationDuHeros.Place> Copie(AnimationDuHeros a) => a.Places.ToList();

        static void MemesPlaces(IList<AnimationDuHeros.Place> attendu, IList<AnimationDuHeros.Place> vu, string quoi)
        {
            Assert.That(vu.Select(p => p.geste), Is.EqualTo(attendu.Select(p => p.geste)), quoi + " : les gestes changent");
            for (int i = 0; i < attendu.Count; i++)
            {
                Assert.That(vu[i].instant, Is.EqualTo(attendu[i].instant).Within(ARRONDI_S), quoi + " : l'instant de « " + attendu[i].geste + " » change");
                Assert.That(vu[i].poids, Is.EqualTo(attendu[i].poids).Within((float)ARRONDI_S), quoi + " : le poids de « " + attendu[i].geste + " » change");
            }
        }

        [Test]
        public void LArretSurImageNeFaitRienPasser()
        {
            const float IMAGE = 1f / 60;
            using (var banc = new BancDuHeros(false))
            {
                Assert.That(banc.Image(IMAGE, ActionDuHeros.Attaque), Is.True);
                Assert.That(banc.Animation.EnFondu, Is.True, "aucun fondu en cours : l'arrêt ne prouve rien pendant un fondu");
                var avant = Copie(banc.Animation);
                for (int i = 0; i < 10; i++) banc.Image(0);
                MemesPlaces(avant, Copie(banc.Animation), "pendant l'arrêt sur image");
                banc.Image(IMAGE);
                Assert.That(banc.Animation.Instant, Is.GreaterThan(avant.Last().instant), "après l'arrêt, l'animation ne repart pas");
            }
        }

        [Test]
        public void LaChuteTientSaDernierePoseJusquALaRelanceQuiRendLeReposSansFondu()
        {
            const float IMAGE = 1f / 60;
            using (var banc = new BancDuHeros(false))
            {
                banc.Image(IMAGE, ActionDuHeros.Speciale);
                banc.Tombe = true;
                double dureeDeLaChute = banc.corps.Durees()[AnimationDuHeros.CHUTE];
                for (int i = 0; i < 3 * 60; i++) banc.Image(IMAGE);
                Assert.That(banc.Animation.Geste, Is.EqualTo(AnimationDuHeros.CHUTE));
                Assert.That(banc.Animation.Instant, Is.EqualTo(dureeDeLaChute).Within(ARRONDI_S), "la chute ne tient pas sa dernière pose");
                Assert.That(banc.Animation.Places, Has.Count.EqualTo(1), "la chute se mêle encore à un autre geste");

                banc.Relancer();
                banc.Image(IMAGE);
                Assert.That(banc.Animation.Geste, Is.EqualTo(AnimationDuHeros.REPOS), "la relance ne rend pas le repos");
                Assert.That(banc.Animation.EnFondu, Is.False, "la relance passe par un fondu");
                Assert.That(banc.Animation.Places.Single().poids, Is.EqualTo(1));
            }
        }

        [Test]
        public void LeCoupRecuNeChangePasLeGesteEnCours()
        {
            const float IMAGE = 1f / 60;
            using (var touche = new BancDuHeros(false))
            using (var temoin = new BancDuHeros(false))
            {
                foreach (var banc in new[] { touche, temoin }) banc.Image(IMAGE, ActionDuHeros.Parade);
                touche.CoupsRecus = 1;
                bool vu = false;
                double dureeDuCoupRecu = touche.modeles.dureeDuCoupRecu;
                for (int i = 0; i < Mathf.CeilToInt((float)dureeDuCoupRecu * 60) + 2; i++)
                {
                    touche.Image(IMAGE);
                    temoin.Image(IMAGE);
                    vu |= touche.Animation.PoidsDuCoupRecu > 0;
                    Assert.That(touche.Automate.Etat, Is.EqualTo(temoin.Automate.Etat), "le coup reçu change l'état de l'automate");
                    MemesPlaces(Copie(temoin.Animation), Copie(touche.Animation), "à l'image " + i + " du coup reçu");
                }
                Assert.That(vu, Is.True, "le coup reçu n'a jamais de poids : le test ne prouve rien");
                Assert.That(touche.Animation.PoidsDuCoupRecu, Is.EqualTo(0), "le coup reçu ne finit pas à sa durée");
            }
        }

        // À 30, 60 et 144 images par seconde, le coup reçu du héros livré, touché en pleine course, pèse puis retombe à 0 au
        // plus tard `dureeDuCoupRecu` après le coup, à une image près ; il joue sa portion sans jamais aller au-delà de
        // `vitesseMaximaleDUnGeste` fois sa vitesse. Le clip entier ne tiendrait pas dans cette durée sous le plafond.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LeCoupRecuFinitASaDureeSousSaVitesseATouteCadence(int ips)
        {
            float image = 1f / ips;
            using (var banc = new BancDuHeros(false))
            {
                float duree = banc.modeles.dureeDuCoupRecu;
                float plafond = banc.modeles.vitesseMaximaleDUnGeste;
                Assert.That(banc.corps.Durees()[AnimationDuHeros.COUP_RECU] / duree, Is.GreaterThan(plafond), "le clip entier du coup reçu tient sous le plafond : l'essai ne prouve rien");
                banc.Stick = Vector2.right;
                for (int i = 0; i < ips / 2; i++) banc.Image(image);
                Assert.That(banc.Animation.Geste, Is.EqualTo(AnimationDuHeros.COURSE), "le héros ne court pas : le coup n'est pas reçu en pleine course");
                banc.CoupsRecus = 1;
                double depuis = 0, fin = -1, avant = double.NaN;
                bool pese = false;
                for (int i = 0; i < 3 * ips && fin < 0; i++)
                {
                    banc.Image(image);
                    depuis += image;
                    var a = banc.Animation;
                    if (a.PoidsDuCoupRecu > 0)
                    {
                        pese = true;
                        if (!double.IsNaN(avant))
                            Assert.That((a.InstantDuCoupRecu - avant) / image, Is.LessThanOrEqualTo(plafond * 1.001), "le coup reçu va au-delà de son plafond à " + depuis + " s");
                        avant = a.InstantDuCoupRecu;
                    }
                    else if (pese) fin = depuis;
                }
                Assert.That(pese, Is.True, "le coup reçu n'a jamais de poids : le test ne prouve rien");
                Assert.That(fin, Is.GreaterThan(0), "le coup reçu ne retombe jamais");
                Assert.That(fin, Is.LessThanOrEqualTo(duree + image + 1e-6), "le coup reçu pèse encore " + fin + " s après le coup, au-delà de " + duree + " s");
                Assert.That(banc.Animation.Geste, Is.EqualTo(AnimationDuHeros.COURSE), "le coup reçu a changé le geste en cours");
            }
        }

        // À 30, 60 et 144 images par seconde, le dash du héros livré joue sa portion sans jamais aller au-delà de
        // `vitesseMaximaleDUnGeste` fois sa vitesse ; son clip entier, joué en `dureeDuDash`, irait au-delà.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LeDashNeVaJamaisAuDelaDeSaVitesseMaximale(int ips)
        {
            float image = 1f / ips;
            using (var banc = new BancDuHeros(false))
            {
                float plafond = banc.modeles.vitesseMaximaleDUnGeste;
                double clip = banc.corps.Durees()[AnimationDuHeros.DASH];
                Assert.That(clip / banc.reglages.dureeDuDash, Is.GreaterThan(plafond), "le clip entier du dash tient sous le plafond : l'essai ne prouve rien");
                Assert.That(banc.Image(image, ActionDuHeros.Dash), Is.True, "le dash ne part pas");
                Assert.That(banc.Animation.Geste, Is.EqualTo(AnimationDuHeros.DASH), "le dash ne joue pas son geste à l'image de la pression");
                double avant = banc.Animation.Instant, premier = avant;
                int vues = 0;
                for (int i = 0; i < 3 * ips && banc.Automate.Etat == EtatDuHeros.Dash; i++)
                {
                    banc.Image(image);
                    if (banc.Animation.Geste != AnimationDuHeros.DASH) break;
                    Assert.That((banc.Animation.Instant - avant) / image, Is.LessThanOrEqualTo(plafond * 1.001), "le dash va au-delà de son plafond");
                    avant = banc.Animation.Instant;
                    vues++;
                }
                Assert.That(vues, Is.GreaterThan(0), "le dash n'a duré aucune image : le test ne prouve rien");
                var (debut, fin) = CalageDesGestes.PortionDe(banc.corps.Calage, AnimationDuHeros.DASH, clip);
                Assert.That(premier, Is.GreaterThanOrEqualTo(debut - 1e-6).And.LessThanOrEqualTo(fin + 1e-6), "le dash ne joue pas sa portion");
                Assert.That(avant, Is.LessThanOrEqualTo(fin + 1e-6), "le dash sort de sa portion");
            }
        }

        // ---- En scène : le héros à squelette ----

        static readonly Vector3 AILLEURS = new Vector3(-900, 1, 900);
        static readonly Vector3 A_COTE = new Vector3(6, 0, 0);
        // Ce qu'un os doit avoir tourné, en degrés, pour qu'une pose diffère d'une autre ; ce que la racine peut bouger.
        const float TOLERANCE_DEG = 0.01f;
        const float IMMOBILE_M = 1e-5f;
        // Au-dessus de cette hauteur au-dessus des pieds, le héros est debout ; à terre, son bassin est sous cette part de sa
        // hauteur debout.
        const float BASSIN_DEBOUT_M = 0.8f;
        const float PART_DU_BASSIN_A_TERRE = 0.5f;

        readonly List<Object> enScene = new List<Object>();
        readonly List<GestesDuHeros> aLiberer = new List<GestesDuHeros>();
        GameObject temoin;

        [TearDown]
        public void RangerLaScene()
        {
            foreach (var g in aLiberer) g.Liberer();
            aLiberer.Clear();
            foreach (var objet in enScene)
                if (objet != null) Object.DestroyImmediate(objet);
            enScene.Clear();
            temoin = null;
        }

        // Un héros comme celui de l'arène (sa capsule, une visière, un éclat d'impact éteint), qui porte le corps livré,
        // posé à `ou`, l'ultime chargé à plein. Ce qu'il pose va dans `aDetruire` ; ses gestes vont dans `aLiberer`.
        public static ControleDuHeros MonterUnHerosASquelette(Vector3 ou, List<Object> aDetruire, List<GestesDuHeros> aLiberer)
        {
            var r = HerosTests.ReglageLivre();
            aDetruire.Add(r);
            var source = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            var objet = new GameObject("Héros à squelette", typeof(MeshFilter), typeof(MeshRenderer));
            aDetruire.Add(objet);
            objet.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            objet.GetComponent<MeshRenderer>().sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(source);
            var controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            var visiere = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(visiere.GetComponent<Collider>());
            visiere.name = "Visière";
            visiere.transform.SetParent(objet.transform, false);
            var eclat = new GameObject("Éclat", typeof(MeshFilter), typeof(MeshRenderer));
            eclat.transform.SetParent(objet.transform, false);
            controle.eclat = eclat.GetComponent<MeshRenderer>();
            controle.eclat.enabled = false;
            controle.Placer(ou);

            var gestes = controle.Gestes;
            aLiberer.Add(gestes);
            gestes.reglages = PosesDuCorpsTests.CorpsLivres();
            gestes.corps = BancDuHeros.CorpsLivre();
            gestes.modeles = BancDuHeros.ModelesLivres();
            gestes.Actualiser(0);
            Assert.That(gestes.MeneUnSquelette, Is.True, "le héros ne mène pas son squelette");
            Assert.That(gestes.CorpsPose, Is.Not.Null, "le corps n'est pas posé");
            Assert.That(gestes.CorpsPose.transform.parent, Is.SameAs(objet.transform), "le corps n'est pas sous la racine");
            Assert.That(gestes.CorpsPose.GetComponentsInChildren<Collider>(true), Is.Empty, "le corps porte une collision");
            Assert.That(gestes.CorpsPose.GetComponentsInChildren<SkinnedMeshRenderer>(), Is.Not.Empty, "le corps n'a aucun rendu pesé");
            var silhouette = objet.transform.Find(HabitDuCorps.SILHOUETTE_DU_HEROS);
            Assert.That(silhouette, Is.Not.Null, "la capsule n'est pas devenue sa silhouette");
            Assert.That(silhouette.gameObject.activeSelf, Is.False, "la silhouette se voit sous le corps");
            Assert.That(visiere.transform.IsChildOf(silhouette), Is.True, "la visière ne se cache pas avec la silhouette");
            Assert.That(objet.GetComponent<MeshRenderer>().enabled, Is.False, "la capsule de la racine reste allumée");
            Assert.That(eclat.transform.parent, Is.SameAs(objet.transform), "l'éclat d'impact est passé dans le corps");
            // Le corps se mesure sur sa pose de liaison, avant toute animation : sa hauteur ramenée est celle du
            // CharacterController, et le bas de son corps est aux pieds.
            var aLaLiaison = Object.Instantiate(gestes.corps.corps);
            aLaLiaison.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            Assert.That(HabilleurStudio.Bornes(aLaLiaison, out var bornes), Is.True, "le corps n'a aucun rendu");
            Object.DestroyImmediate(aLaLiaison);
            var t = gestes.CorpsPose.transform;
            Assert.That(bornes.size.y * t.localScale.y, Is.EqualTo(controle.Corps.height).Within(1e-3f), "le corps n'est pas ramené à la hauteur du CharacterController");
            Assert.That(t.localPosition.y + bornes.min.y * t.localScale.y, Is.EqualTo(gestes.Habit.Pieds.y).Within(1e-3f), "le bas du corps n'est pas aux pieds du corps qui touche");
            // Le bassin reste sur la racine : posé loin de l'origine du monde, le corps n'est pas rejeté ailleurs.
            var bassin = gestes.Animateur.GetBoneTransform(HumanBodyBones.Hips).position - controle.transform.position;
            Assert.That(new Vector2(bassin.x, bassin.z).magnitude, Is.LessThan(controle.Corps.radius), "le bassin du corps est à " + bassin + " de la racine");
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            return controle;
        }

        // Une image du jeu : le héros avance de `dt`, puis ses gestes posent son squelette. Le squelette ne déplace ni ne
        // tourne la racine, ni son CharacterController.
        static void ImageEnScene(ControleDuHeros c, float dt)
        {
            c.Avancer(dt);
            var t = c.transform;
            var position = t.position;
            var rotation = t.rotation;
            var centre = c.Corps.center;
            var bornes = c.Corps.bounds.center;
            c.Gestes.Actualiser(dt);
            Assert.That(Vector3.Distance(t.position, position), Is.LessThan(IMMOBILE_M), "le squelette déplace le héros");
            Assert.That(Quaternion.Angle(t.rotation, rotation), Is.LessThan(IMMOBILE_M), "le squelette tourne le héros");
            Assert.That(Vector3.Distance(c.Corps.center, centre), Is.LessThan(IMMOBILE_M), "le squelette déplace le centre du corps");
            Assert.That(Vector3.Distance(c.Corps.bounds.center, bornes), Is.LessThan(IMMOBILE_M), "le squelette déplace le CharacterController");
        }

        static Quaternion[] PoseEnScene(ControleDuHeros c) => SautDePose.LirePose(c.Gestes.Animateur);

        // L'action qui mène de Libre à `etat` ; nulle pour Libre.
        static ActionDuHeros? Depart(EtatDuHeros etat)
        {
            switch (AnimationDuHeros.GesteDeLEtat(etat))
            {
                case AnimationDuHeros.ATTAQUE: return ActionDuHeros.Attaque;
                case AnimationDuHeros.SPECIALE: return ActionDuHeros.Speciale;
                case AnimationDuHeros.ULTIME: return ActionDuHeros.Ultime;
                case AnimationDuHeros.DASH: return ActionDuHeros.Dash;
                case AnimationDuHeros.PARADE: return ActionDuHeros.Parade;
                default: return null;
            }
        }

        // Mène le héros dans `etat`, à `pas` par image, jusqu'à la première image où il y a passé au moins `cible` secondes
        // et où aucun fondu ne court ; faux s'il quitte l'état sans qu'une telle image arrive.
        static bool Atteindre(ControleDuHeros c, EtatDuHeros etat, float cible, float pas)
        {
            var depart = Depart(etat);
            if (depart.HasValue) Assert.That(c.Commander(depart.Value, Vector2.up), Is.True, depart + " ne part pas");
            bool vu = false;
            for (int i = 0; i < IMAGES_MAX; i++)
            {
                ImageEnScene(c, pas);
                var a = c.Automate;
                if (a.Etat == etat) vu = true;
                else if (vu) return false;
                if (a.Etat == etat && a.TempsDansLEtat >= cible && !c.Gestes.Animation.EnFondu) return true;
            }
            return false;
        }

        // `Atteindre`, qui doit arriver.
        static void Mener(ControleDuHeros c, EtatDuHeros etat, float cible, float dt)
        {
            Assert.That(Atteindre(c, etat, cible, dt), Is.True, "le héros n'atteint pas " + etat + " à " + cible + " s sans fondu (état " + c.Automate.Etat + ") : le cas ne prouve rien");
        }

        // La pose de l'animation de `geste` à `instant`, lue sur un corps témoin à part.
        Quaternion[] PoseDe(string geste, double instant)
        {
            var corps = BancDuHeros.CorpsLivre();
            if (temoin == null)
            {
                temoin = Object.Instantiate(corps.corps);
                temoin.transform.position = AILLEURS - A_COTE;
                enScene.Add(temoin);
            }
            var animateur = temoin.GetComponent<Animator>();
            using (var lecteur = new LecteurDuModele(animateur, corps.Animations()[geste], CalageDesGestes.GESTES_EN_BOUCLE.Contains(geste)))
            {
                lecteur.Poser(instant);
                return SautDePose.LirePose(animateur);
            }
        }

        // Le départ d'un geste à l'image de la pression : `avant` est la pose de l'image d'avant, `coupee` celle d'un
        // lecteur qui aurait continué l'animation coupée, `nouveau` le nouveau geste à son instant, `apres` la pose de
        // l'image de la pression. Le squelette doit s'être rapproché du nouveau geste et avoir quitté l'animation coupée ;
        // nul s'il l'a fait, sinon la faute.
        public static string FauteDuDepart(Quaternion[] avant, Quaternion[] coupee, Quaternion[] nouveau, Quaternion[] apres)
        {
            if (avant == null || avant.Length == 0 || apres == null || apres.Length != avant.Length) return "aucune pose lue : le départ ne se juge pas";
            float depuis = SautDePose.Ecart(avant, nouveau);
            float vers = SautDePose.Ecart(apres, nouveau);
            if (!(vers < depuis - TOLERANCE_DEG))
                return "le squelette ne se rapproche pas du nouveau geste : " + vers + "° de lui après la pression, " + depuis + "° avant";
            if (!(SautDePose.Ecart(apres, coupee) > TOLERANCE_DEG))
                return "le squelette suit encore l'animation coupée";
            return null;
        }

        // Le pas d'une approche à pas fin, en secondes de jeu : celui de `Derouler`.
        const float PAS_FIN = 1f / 1000;

        // Deux héros montés côte à côte et menés de même dans `etat` jusqu'à `cible` secondes, à `pas` par image ; nuls si
        // aucune image à ce pas ne tombe dans l'état hors du fondu.
        (ControleDuHeros presse, ControleDuHeros temoinDuCoup) Approcher(EtatDuHeros etat, float cible, float pas)
        {
            var presse = MonterUnHerosASquelette(AILLEURS, enScene, aLiberer);
            if (!Atteindre(presse, etat, cible, pas)) return (null, null);
            var temoinDuCoup = MonterUnHerosASquelette(AILLEURS + A_COTE, enScene, aLiberer);
            Assert.That(Atteindre(temoinDuCoup, etat, cible, pas), Is.True, "le témoin n'atteint pas " + etat + " comme le héros qui presse");
            return (presse, temoinDuCoup);
        }

        // Joue un départ : deux héros menés de même dans `etat` jusqu'à `cible` secondes ; l'un presse `action`, l'autre non
        // et continue l'animation coupée. Ils sont menés à la cadence ; si aucune image de la cadence ne tombe dans l'état
        // hors du fondu (l'élan du premier coup, 0,06 s, est plus court que le fondu vers un geste, 0,04 s, plus une image
        // à 30 images par seconde), ils sont remontés et menés à pas fin. L'image de la pression dure toujours une image de
        // la cadence. Rend les quatre poses du départ, le geste joué après la pression et le pas de l'approche.
        (Quaternion[] avant, Quaternion[] coupee, Quaternion[] nouveau, Quaternion[] apres, string geste, float pas) JouerUnDepart(EtatDuHeros etat, float cible, ActionDuHeros action, int cadence)
        {
            float dt = 1f / cadence;
            float pas = dt;
            var (presse, temoinDuCoup) = Approcher(etat, cible, pas);
            if (presse == null)
            {
                RangerLaScene();
                pas = PAS_FIN;
                (presse, temoinDuCoup) = Approcher(etat, cible, pas);
                Assert.That(presse, Is.Not.Null, "le héros n'atteint pas " + etat + " à " + cible + " s sans fondu, même à pas fin : le cas ne prouve rien");
            }
            var avant = PoseEnScene(presse);
            Assert.That(presse.Commander(action, Vector2.up), Is.True, action + " est refusée depuis " + etat);
            ImageEnScene(presse, dt);
            ImageEnScene(temoinDuCoup, dt);
            var animation = presse.Gestes.Animation;
            return (avant, PoseEnScene(temoinDuCoup), PoseDe(animation.Geste, animation.Instant), PoseEnScene(presse), animation.Geste, pas);
        }

        // Joue chaque départ à `cadence` et rend les fautes ; `joues` compte les départs joués, aucun n'est sauté.
        List<string> FautesDesDeparts(IEnumerable<(EtatDuHeros etat, float cible, ActionDuHeros action)> departs, int cadence, out int joues)
        {
            var fautes = new List<string>();
            joues = 0;
            foreach (var (etat, cible, action) in departs)
            {
                var d = JouerUnDepart(etat, cible, action, cadence);
                string attendu = AnimationDuHeros.GesteDeLEtat(CinqActionsTests.PremierEtat(action));
                string nom = action + " depuis " + etat + " à " + cible + " s, à " + cadence + " images par seconde";
                if (d.pas < 1f / cadence) TestContext.Out.WriteLine(nom + " : approché à pas fin, aucune image de la cadence hors du fondu");
                if (d.geste != attendu) fautes.Add(nom + " : le squelette joue « " + d.geste + " », pas « " + attendu + " »");
                var faute = FauteDuDepart(d.avant, d.coupee, d.nouveau, d.apres);
                if (faute != null) fautes.Add(nom + " : " + faute);
                joues++;
                RangerLaScene();
            }
            return fautes;
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void ChaqueActionPermiseQuitteLAnimationCoupeeALImageDeLaPression(int cadence)
        {
            var departs = CinqActionsTests.CE_QUI_PART.SelectMany(l => l.Value.Select(a => (l.Key, 0f, a))).ToList();
            var fautes = FautesDesDeparts(departs, cadence, out int joues);
            Assert.That(joues, Is.GreaterThan(0), "aucun départ joué : le test ne prouve rien");
            Assert.That(joues, Is.EqualTo(CinqActionsTests.CE_QUI_PART.Sum(l => l.Value.Length)), "des départs ne sont pas joués");
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LeDashEtLaParadeAuMilieuDeLElanEtDuCoupPartentACetteImage(int cadence)
        {
            var r = HerosTests.ReglageLivre();
            enScene.Add(r);
            var a = AttaqueDuHeros.DeLaSuite(r, 0);
            var phases = new (EtatDuHeros etat, float duree)[]
            {
                (EtatDuHeros.Elan, a.elan), (EtatDuHeros.Coup, a.coup),
                (EtatDuHeros.ElanDeLaSpeciale, r.dureeDeLElanDeLaSpeciale), (EtatDuHeros.CoupDeLaSpeciale, r.dureeDuCoupDeLaSpeciale),
                (EtatDuHeros.ElanDeLUltime, r.dureeDeLElanDeLUltime), (EtatDuHeros.CoupDeLUltime, r.dureeDuCoupDeLUltime),
            };
            var departs = phases.SelectMany(p => new[] { ActionDuHeros.Dash, ActionDuHeros.Parade }.Select(action => (p.etat, p.duree / 2, action))).ToList();
            var fautes = FautesDesDeparts(departs, cadence, out int joues);
            Assert.That(joues, Is.EqualTo(phases.Length * 2), "des départs ne sont pas joués");
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // Rouge d'abord, depuis le coup à 60 images par seconde, et depuis l'élan du premier coup à 30, où les héros sont
        // menés à pas fin.
        [TestCase(EtatDuHeros.Coup, 60, false)]
        [TestCase(EtatDuHeros.Elan, 30, true)]
        public void UnLecteurQuiFinitLAnimationEnCoursOuQuiFigeEstVu(EtatDuHeros etat, int cadence, bool aPasFin)
        {
            var d = JouerUnDepart(etat, 0, ActionDuHeros.Dash, cadence);
            Assert.That(d.pas < 1f / cadence, Is.EqualTo(aPasFin), aPasFin ? "l'approche se fait à la cadence : le pas fin n'est pas prouvé" : "l'approche passe au pas fin");
            Assert.That(FauteDuDepart(d.avant, d.coupee, d.nouveau, d.apres), Is.Null, "le vrai départ est refusé");
            Assert.That(FauteDuDepart(d.avant, d.coupee, d.nouveau, d.coupee), Is.Not.Null, "un lecteur qui finit l'animation coupée passe");
            Assert.That(FauteDuDepart(d.avant, d.coupee, d.nouveau, d.avant), Is.Not.Null, "un lecteur qui fige sans partir passe");
            Assert.That(FauteDuDepart(new Quaternion[0], d.coupee, d.nouveau, new Quaternion[0]), Is.Not.Null, "un relevé vide passe");
        }

        // ---- La lame sur la cible, à la première image du coup ----

        // Ce qu'on relève à la première image d'un coup : l'angle au sol que fait l'arme (du poignet à sa pointe) avec le
        // regard du héros, et le demi-angle de la part de disque que le coup touche.
        public struct ReleveDeLaLame
        {
            public string nom;
            public float angle;
            public float demiAngle;
        }

        // Chaque relevé dont la lame ne pointe pas dans la part de disque du coup ; un angle illisible est une faute, et un
        // relevé vide aussi.
        public static List<string> FautesDeLaLame(IList<ReleveDeLaLame> releves)
        {
            if (releves == null || releves.Count == 0) return new List<string> { "aucun relevé : la lame ne se juge pas" };
            var fautes = new List<string>();
            foreach (var r in releves)
                if (float.IsNaN(r.angle) || !(r.angle <= r.demiAngle))
                    fautes.Add(r.nom + " : à la première image du coup, la lame pointe à " + r.angle.ToString("0.#") + "° du regard, le coup touche à " + r.demiAngle + "° de part et d'autre");
            return fautes;
        }

        // Le demi-angle de la part de disque que touche le coup de `geste`, lu dans les réglages ; nul pour l'ultime, qui
        // touche tout autour du héros.
        static float? DemiAngleDuCoup(ReglagesDuHeros r, string geste) =>
            geste == AnimationDuHeros.ATTAQUE ? AttaqueDuHeros.DeLaSuite(r, 0).demiAngle
            : geste == AnimationDuHeros.SPECIALE ? r.demiAngleDeLaSpeciale
            : (float?)null;

        // Les coups qui touchent une part de disque : tous sauf l'ultime, qui touche tout autour.
        static IEnumerable<TestCaseData> ChaqueCoupEnPartDeDisqueChaqueCadence()
        {
            foreach (var c in COUPS_MENES.Where(x => x.geste != AnimationDuHeros.ULTIME))
                foreach (int cadence in CADENCES)
                    yield return new TestCaseData(c.cas, cadence).SetName("Lame_" + c.cas + "_a_" + cadence + "ips");
        }

        // Sur un héros monté comme dans l'arène, avec le corps livré, à la première image de chacun des trois coups de la
        // suite, du coup de dash et de la spéciale : la pointe de l'arme que tient la main droite, vue du poignet, tient
        // dans la part de disque que le coup touche.
        [TestCaseSource(nameof(ChaqueCoupEnPartDeDisqueChaqueCadence))]
        public void ALaPremiereImageDuCoupLaLamePointeDansLaPartDeDisqueDuCoup(string cas, int cadence)
        {
            var c = CoupDuCas(cas);
            float dt = 1f / cadence;
            var heros = MonterUnHerosASquelette(AILLEURS, enScene, aLiberer);
            var main = heros.Gestes.Animateur.GetBoneTransform(HumanBodyBones.RightHand);
            Assert.That(main, Is.Not.Null, "le corps n'a pas de main droite");
            Assert.That(ControleDesModeles.PointeDeLArme(heros.Gestes.CorpsPose, main, out var pointe), Is.True, "le corps ne tient aucune arme dans sa main droite");

            MenerAuCoup(c, dt, () => heros.Automate, (pas, pression) =>
            {
                if (pression.HasValue) Assert.That(heros.Commander(pression.Value, Vector2.up), Is.True, pression + " ne part pas");
                ImageEnScene(heros, pas);
            });
            Assert.That(heros.Gestes.Animation.Geste, Is.EqualTo(c.geste));

            float? demiAngle = c.DeLAttaque ? heros.Automate.AttaqueEnCours.demiAngle : DemiAngleDuCoup(heros.reglages, c.geste);
            Assert.That(demiAngle, Is.GreaterThan(0f), c.nom + " n'a pas de part de disque dans les réglages : le test ne prouve rien");
            var regard = heros.Automate.Regard;
            var releve = new ReleveDeLaLame
            {
                nom = c.nom + " à " + cadence + " images par seconde",
                angle = ControleDesModeles.AngleAuSol(main.TransformPoint(pointe) - main.position, new Vector3(regard.x, 0, regard.y)),
                demiAngle = demiAngle.Value,
            };
            TestContext.WriteLine(releve.nom + " : la lame à " + releve.angle + "° du regard");
            var fautes = FautesDeLaLame(new[] { releve });
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
        }

        // L'ultime touche tout autour du héros : la règle de la lame y est sans objet.
        [Test]
        public void LUltimeToucheToutAutourLaRegleDeLaLameYEstSansObjet()
        {
            var r = HerosTests.ReglageLivre();
            enScene.Add(r);
            Assert.That(r.rayonDeLUltime, Is.GreaterThan(0f), "l'ultime n'a pas de rayon : il ne touche pas tout autour");
            Assert.That(DemiAngleDuCoup(r, AnimationDuHeros.ULTIME), Is.Null);
            Assert.Pass("l'ultime touche tout autour du héros : la direction de la lame à la première image de son coup est sans objet");
        }

        [Test]
        public void UneLameDerriereOuIllisibleEstVueEtUnReleveVideEchoue()
        {
            Assert.That(FautesDeLaLame(new[] { new ReleveDeLaLame { nom = "devant", angle = 30, demiAngle = 60 } }), Is.Empty);
            Assert.That(FautesDeLaLame(new[] { new ReleveDeLaLame { nom = "au bord", angle = 60, demiAngle = 60 } }), Is.Empty);
            Assert.That(FautesDeLaLame(new[] { new ReleveDeLaLame { nom = "armée derrière l'épaule", angle = 165, demiAngle = 60 } }), Has.Count.EqualTo(1));
            Assert.That(FautesDeLaLame(new[] { new ReleveDeLaLame { nom = "dressée", angle = float.NaN, demiAngle = 100 } }), Has.Count.EqualTo(1));
            Assert.That(FautesDeLaLame(new List<ReleveDeLaLame>()), Has.Count.EqualTo(1));
            Assert.That(FautesDeLaLame(null), Has.Count.EqualTo(1));
            Assert.That(ControleDesModeles.AngleAuSol(Vector3.up, Vector3.forward), Is.NaN, "une lame dressée a un angle au sol");
            Assert.That(ControleDesModeles.AngleAuSol(Vector3.back + Vector3.up, Vector3.forward), Is.EqualTo(180f).Within(1e-3f));
        }

        [Test]
        public void LArretSurImageFigeLeSquelette()
        {
            const float IMAGE = 1f / 60;
            var c = MonterUnHerosASquelette(AILLEURS, enScene, aLiberer);
            Mener(c, EtatDuHeros.Coup, 0, IMAGE);
            c.Arret.Declencher(c.reglages.arretSurImageMaximal);
            var fige = PoseEnScene(c);
            int figees = 0;
            for (int i = 0; i < IMAGES_MAX; i++)
            {
                ImageEnScene(c, IMAGE);
                if (!c.Arret.EnCours) break;
                Assert.That(SautDePose.Ecart(PoseEnScene(c), fige), Is.LessThan(TOLERANCE_DEG), "le squelette bouge pendant l'arrêt sur image, à l'image " + i);
                figees++;
            }
            Assert.That(figees, Is.GreaterThan(0), "aucune image pendant l'arrêt : le test ne prouve rien");
            ImageEnScene(c, IMAGE);
            Assert.That(SautDePose.Ecart(PoseEnScene(c), fige), Is.GreaterThan(TOLERANCE_DEG), "après l'arrêt, le squelette ne repart pas");
        }

        // La hauteur du bassin au-dessus des pieds du corps qui touche.
        static float HauteurDuBassin(ControleDuHeros c) =>
            c.Gestes.Animateur.GetBoneTransform(HumanBodyBones.Hips).position.y - PiedsEnScene(c);

        // La hauteur des pieds du corps qui touche, dans la scène.
        static float PiedsEnScene(ControleDuHeros c) => c.transform.TransformPoint(c.Gestes.Habit.Pieds).y;

        [Test]
        public void LaChuteTientJusquALaRelanceOuLeHerosEstDebout()
        {
            const float IMAGE = 1f / 60;
            var c = MonterUnHerosASquelette(AILLEURS, enScene, aLiberer);
            ImageEnScene(c, IMAGE);
            float debout = HauteurDuBassin(c);
            Assert.That(debout, Is.GreaterThan(BASSIN_DEBOUT_M), "le héros n'est pas debout au départ : le test ne prouve rien");
            c.Recevoir(c.reglages.pointsDeVie);
            Assert.That(c.Tombe, Is.True);
            // La pose se relève une demi-seconde après la fin de la chute du corps livré, puis une seconde après : elle est tenue.
            float duree = c.Gestes.corps.Durees()[AnimationDuHeros.CHUTE];
            int tenueA = Mathf.CeilToInt((duree + 0.5f) * 60), images = Mathf.CeilToInt((duree + 1.5f) * 60);
            Quaternion[] tenue = null;
            for (int i = 0; i < images; i++)
            {
                ImageEnScene(c, IMAGE);
                if (i == tenueA) tenue = PoseEnScene(c);
            }
            Assert.That(c.Gestes.Animation.Geste, Is.EqualTo(AnimationDuHeros.CHUTE));
            Assert.That(SautDePose.Ecart(PoseEnScene(c), tenue), Is.LessThan(TOLERANCE_DEG), "la chute ne tient pas sa dernière pose");
            TestContext.WriteLine("bassin debout " + debout + " m, à terre " + HauteurDuBassin(c) + " m");
            Assert.That(HauteurDuBassin(c), Is.LessThan(debout * PART_DU_BASSIN_A_TERRE), "le héros tombé n'est pas à terre : son bassin est à " + HauteurDuBassin(c) + " m, debout à " + debout + " m");

            c.Relever(AILLEURS, Quaternion.identity);
            ImageEnScene(c, IMAGE);
            Assert.That(c.Gestes.Animation.Geste, Is.EqualTo(AnimationDuHeros.REPOS), "la relance ne rend pas le repos");
            Assert.That(c.Gestes.Animation.EnFondu, Is.False, "la relance passe par un fondu");
            Assert.That(HauteurDuBassin(c), Is.GreaterThan(BASSIN_DEBOUT_M), "le héros relevé n'est pas debout");
        }

        [Test]
        public void LeCoupRecuLaisseLeGesteEtLEtatEnCours()
        {
            const float IMAGE = 1f / 60;
            var touche = MonterUnHerosASquelette(AILLEURS, enScene, aLiberer);
            var temoinDuCoup = MonterUnHerosASquelette(AILLEURS + A_COTE, enScene, aLiberer);
            foreach (var c in new[] { touche, temoinDuCoup })
            {
                Assert.That(c.Commander(ActionDuHeros.Parade, Vector2.up), Is.True);
                ImageEnScene(c, IMAGE);
            }
            touche.Recevoir(0);
            bool pese = false;
            float plusGrandEcart = 0;
            for (int i = 0; i < 30; i++)
            {
                ImageEnScene(touche, IMAGE);
                ImageEnScene(temoinDuCoup, IMAGE);
                Assert.That(touche.Automate.Etat, Is.EqualTo(temoinDuCoup.Automate.Etat), "le coup reçu change l'état du héros");
                Assert.That(touche.Automate.TempsDansLEtat, Is.EqualTo(temoinDuCoup.Automate.TempsDansLEtat), "le coup reçu change le temps de l'état");
                Assert.That(touche.Gestes.Animation.Geste, Is.EqualTo(temoinDuCoup.Gestes.Animation.Geste), "le coup reçu change le geste en cours");
                Assert.That(touche.Gestes.Animation.Instant, Is.EqualTo(temoinDuCoup.Gestes.Animation.Instant).Within(ARRONDI_S), "le coup reçu change l'instant du geste en cours");
                pese |= touche.Gestes.Animation.PoidsDuCoupRecu > 0;
                plusGrandEcart = Mathf.Max(plusGrandEcart, SautDePose.Ecart(PoseEnScene(touche), PoseEnScene(temoinDuCoup)));
            }
            Assert.That(pese, Is.True, "le coup reçu n'a jamais de poids");
            Assert.That(plusGrandEcart, Is.GreaterThan(1), "le coup reçu ne se voit pas sur le squelette");
        }
    }
}
