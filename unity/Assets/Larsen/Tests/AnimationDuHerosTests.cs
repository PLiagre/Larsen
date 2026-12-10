using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'automate mène, l'animation suit : l'état du héros et le temps passé dedans, en secondes de jeu, donnent l'instant
    // de l'animation (`AnimationDuHeros`), que le lecteur pose sur le corps livré (`LecteurDuHeros`).
    //   - À la première image du coup de l'attaque, de la spéciale et de l'ultime, à 30, 60 et 144 images par seconde,
    //     l'animation est au début du coup de son calage, à une image près ; un relevé en retard d'une image est vu, un
    //     relevé vide échoue.
    //   - Une durée doublée sur une copie des réglages du héros double la durée jouée de l'animation ; les fenêtres de coup
    //     de l'automate restent celles des réglages, et l'animation ne les change pas.
    //   - Le même état donne la même pose à 30, 60 et 144 images par seconde ; un relevé vide échoue.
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

        static float DureeDuCoup(ReglagesDuHeros r, string geste) =>
            geste == AnimationDuHeros.ATTAQUE ? r.dureeDuCoup : geste == AnimationDuHeros.SPECIALE ? r.dureeDuCoupDeLaSpeciale : r.dureeDuCoupDeLUltime;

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

        static IEnumerable<TestCaseData> ChaqueCoupChaqueCadence()
        {
            foreach (var c in COUPS)
                foreach (int cadence in CADENCES)
                    yield return new TestCaseData(c.geste, cadence).SetName("Repere_" + c.geste + "_a_" + cadence + "ips");
        }

        [TestCaseSource(nameof(ChaqueCoupChaqueCadence))]
        public void ALaPremiereImageDuCoupLAnimationEstAuRepereDeSonCalage(string geste, int cadence)
        {
            var c = COUPS.Single(x => x.geste == geste);
            float dt = 1f / cadence;
            using (var banc = new BancDuHeros(false))
            {
                var cale = banc.corps.Calage.gestes[geste];
                Assert.That(banc.Image(dt, c.action), Is.True, c.action + " ne part pas");
                int i = 0;
                while (banc.Automate.Etat != c.coup && i++ < IMAGES_MAX) banc.Image(dt);
                Assert.That(banc.Automate.Etat, Is.EqualTo(c.coup), "le coup n'arrive pas : le test ne prouve rien");
                Assert.That(banc.Animation.Geste, Is.EqualTo(geste));
                var releve = new ReleveDuCoup
                {
                    nom = geste + " à " + cadence + " images par seconde",
                    instant = banc.Animation.Instant,
                    repere = cale.debut,
                    uneImage = dt * (cale.fin - cale.debut) / DureeDuCoup(banc.reglages, geste),
                };
                var fautes = FautesDuRepere(new[] { releve });
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes));

                var enRetard = releve;
                enRetard.instant += 2 * releve.uneImage;
                Assert.That(FautesDuRepere(new[] { enRetard }), Has.Count.EqualTo(1), "un coup joué deux images trop tard passe");
            }
        }

        [Test]
        public void UnReleveVideDuRepereEchoue()
        {
            Assert.That(FautesDuRepere(new List<ReleveDuCoup>()), Has.Count.EqualTo(1));
            Assert.That(FautesDuRepere(null), Has.Count.EqualTo(1));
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
                        doubles.dureeDeLElan *= 2; doubles.dureeDuCoup *= 2; doubles.dureeDeLaRecuperation *= 2; break;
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
                    var attaque = AttaqueDuHeros.De(r);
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

        // Le même parcours à `cadence` : un sixième de seconde au repos, l'attaque, le dash en plein coup au deuxième
        // sixième, le repos, puis la course du quatrième sixième à la fin de la seconde. La pose de chaque sixième de
        // seconde.
        static List<Quaternion[]> Parcours(BancDuHeros banc, int cadence)
        {
            banc.Recommencer();
            float dt = 1f / cadence;
            int parSixieme = cadence / SIXIEMES;
            var poses = new List<Quaternion[]>();
            for (int sixieme = 0; sixieme < SIXIEMES; sixieme++)
            {
                ActionDuHeros? pression = sixieme == 1 ? ActionDuHeros.Attaque : sixieme == 2 ? ActionDuHeros.Dash : (ActionDuHeros?)null;
                if (sixieme == 4) banc.Stick = Vector2.right;
                for (int i = 0; i < parSixieme; i++)
                    Assert.That(banc.Image(dt, i == 0 ? pression : null), Is.True, pression + " ne part pas");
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
                Assert.That(SautDePose.Ecart(parCadence[CADENCES[0]][1], parCadence[CADENCES[0]][3]), Is.GreaterThan(1), "le parcours ne change pas de pose : il ne prouve rien");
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
                double dureeDuCoupRecu = touche.corps.Durees()[AnimationDuHeros.COUP_RECU];
                for (int i = 0; i < Mathf.CeilToInt((float)dureeDuCoupRecu * 60) + 2; i++)
                {
                    touche.Image(IMAGE);
                    temoin.Image(IMAGE);
                    vu |= touche.Animation.PoidsDuCoupRecu > 0;
                    Assert.That(touche.Automate.Etat, Is.EqualTo(temoin.Automate.Etat), "le coup reçu change l'état de l'automate");
                    MemesPlaces(Copie(temoin.Animation), Copie(touche.Animation), "à l'image " + i + " du coup reçu");
                }
                Assert.That(vu, Is.True, "le coup reçu n'a jamais de poids : le test ne prouve rien");
                Assert.That(touche.Animation.PoidsDuCoupRecu, Is.EqualTo(0), "le coup reçu ne finit pas avec son animation");
            }
        }
    }
}
