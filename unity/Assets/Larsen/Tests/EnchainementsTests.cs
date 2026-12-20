using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Deux animations du héros s'enchaînent sans saut de pose. Sur le corps livré, mené par son animation et son lecteur à
    // `imagesParSecondeDeLaMesure` images par seconde, chaque passage est joué, coupé au début, au milieu et à la fin de
    // l'état d'où il part :
    //   - chaque action que le tableau des cinq actions (`CinqActionsTests.CE_QUI_PART`) permet depuis chaque état : depuis
    //     la récupération du premier coup, l'attaque est le passage du coup 1 au coup 2, et depuis le dash, celui du dash
    //     au coup de dash ;
    //   - le coup 2 vers le coup 3, l'attaque pressée dans la récupération du deuxième coup de la suite ;
    //   - le repos vers la course et la course vers le repos ;
    //   - chaque état vers la chute ;
    //   - et, une fois chacune, la fin naturelle de chaque geste qui rend le héros libre.
    // Sur le corps d'essai, qui porte les trois gestes facultatifs (`attaque-2`, `attaque-3`, `coup-de-dash`) : le passage
    // vers chacun, et depuis chacun le dash et la parade, au milieu de l'élan puis du coup. Le geste d'arrivée d'un coup est
    // celui que son rang demande (`CalageDesGestes.GesteDuCoup`).
    // On lit la pose de l'image d'avant le passage, puis de chaque image jusqu'après la fin du plus long fondu. Le plus grand
    // tour d'un os en une image tient sous `margeDuFondu` fois la référence, le plus grand écart entre deux images voisines
    // des deux animations (`SautDePose.MesurerLePassage`). Avec des fondus de 0 seconde, des passages sont refusés, chacun
    // nommé ; une liste de passages vide est refusée.
    public class EnchainementsTests
    {
        enum Sorte { Action, Chute, VersLaCourse, VersLeRepos, FinNaturelle, CoupRecu }

        sealed class Passage
        {
            public string nom;
            // Joué sur le corps d'essai et ses gestes facultatifs ; sinon sur le corps livré.
            public bool essai;
            // Le passage part de l'élan ou du coup du coup de rang `rangDuCoup` de la suite, ou du coup de dash (`duDash`).
            public bool dansLeCoup;
            public int rangDuCoup;
            public bool duDash;
            public EtatDuHeros depuis;
            // Le héros libre court avant le passage ; sinon il est au repos.
            public bool court;
            // Le temps passé dans l'état d'où il part, quand le passage commence.
            public float temps;
            public Sorte sorte;
            public ActionDuHeros action;
            // Le rang du coup de la suite d'où part le passage, quand il part d'un coup après le premier ; 0 sinon.
            public int rang;
        }

        static readonly EtatDuHeros[] FINS_NATURELLES =
            { EtatDuHeros.Recuperation, EtatDuHeros.RecuperationDeLaSpeciale, EtatDuHeros.RecuperationDeLUltime, EtatDuHeros.Dash, EtatDuHeros.RecuperationDeLaParade };

        static Dictionary<string, float> references;
        static Dictionary<string, float> referencesDEssai;
        static CorpsDuHeros corpsDEssai;

        // La référence de chaque geste du corps livré et du corps d'essai : le plus grand écart entre deux images voisines de
        // son animation, lue à la cadence de la mesure.
        [OneTimeSetUp]
        public void LireLesReferences()
        {
            var modeles = BancDuHeros.ModelesLivres();
            references = References(BancDuHeros.CorpsLivre(), modeles);
            corpsDEssai = BancDuHeros.CorpsDEssai();
            referencesDEssai = References(corpsDEssai, modeles);
        }

        [OneTimeTearDown]
        public void Liberer()
        {
            if (corpsDEssai != null) Object.DestroyImmediate(corpsDEssai);
        }

        static Dictionary<string, float> References(CorpsDuHeros corps, ReglagesDesModeles modeles)
        {
            var refs = new Dictionary<string, float>();
            var instance = Object.Instantiate(corps.corps);
            try
            {
                var animateur = instance.GetComponent<Animator>();
                foreach (var paire in corps.Animations())
                {
                    bool boucle = CalageDesGestes.GESTES_EN_BOUCLE.Contains(paire.Key);
                    var poses = ControleDesModeles.PosesDe(animateur, paire.Value, boucle, modeles.imagesParSecondeDeLaMesure);
                    refs[paire.Key] = SautDePose.PlusGrandEcartVoisin(poses);
                    TestContext.Out.WriteLine(corps.nom + ", référence de « " + paire.Key + " » : " + refs[paire.Key].ToString("0.##", CultureInfo.InvariantCulture) + "°");
                }
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
            return refs;
        }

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

        // Le temps de la pression qui mène à `etat` jusqu'à l'entrée dans `etat`, et la durée de `etat` ; pour Libre, la
        // durée de l'animation qu'il joue.
        static (float avant, float duree) Phase(EtatDuHeros etat, bool court, ReglagesDuHeros r, IReadOnlyDictionary<string, float> durees)
        {
            var a = AttaqueDuHeros.DeLaSuite(r, 0);
            switch (etat)
            {
                case EtatDuHeros.Elan: return (0, a.elan);
                case EtatDuHeros.Coup: return (a.elan, a.coup);
                case EtatDuHeros.Recuperation: return (a.elan + a.coup, a.recuperation);
                case EtatDuHeros.Dash: return (0, r.dureeDuDash);
                case EtatDuHeros.Parade: return (0, r.dureeDeLaParade);
                case EtatDuHeros.RecuperationDeLaParade: return (r.dureeDeLaParade, r.dureeDeLaRecuperationDeLaParade);
                case EtatDuHeros.ElanDeLaSpeciale: return (0, r.dureeDeLElanDeLaSpeciale);
                case EtatDuHeros.CoupDeLaSpeciale: return (r.dureeDeLElanDeLaSpeciale, r.dureeDuCoupDeLaSpeciale);
                case EtatDuHeros.RecuperationDeLaSpeciale: return (r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale, r.dureeDeLaRecuperationDeLaSpeciale);
                case EtatDuHeros.ElanDeLUltime: return (0, r.dureeDeLElanDeLUltime);
                case EtatDuHeros.CoupDeLUltime: return (r.dureeDeLElanDeLUltime, r.dureeDuCoupDeLUltime);
                case EtatDuHeros.RecuperationDeLUltime: return (r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime, r.dureeDeLaRecuperationDeLUltime);
                default: return (0, durees[court ? AnimationDuHeros.COURSE : AnimationDuHeros.REPOS]);
            }
        }

        // Les trois instants d'un état de `duree` secondes, lu image par image : une image après son début, sa moitié, une
        // image avant sa fin.
        static IEnumerable<(string nom, float temps)> Coupes(float duree, float image)
        {
            yield return ("au début", image);
            yield return ("au milieu", duree / 2);
            yield return ("à la fin", duree - image);
        }

        static List<Passage> Passages(ReglagesDuHeros r, ReglagesDesModeles m, IReadOnlyDictionary<string, float> durees)
        {
            float image = 1f / m.imagesParSecondeDeLaMesure;
            var passages = new List<Passage>();
            foreach (var ligne in CinqActionsTests.CE_QUI_PART)
            {
                var (_, duree) = Phase(ligne.Key, false, r, durees);
                foreach (var (coupe, temps) in Coupes(duree, image))
                {
                    foreach (var action in ligne.Value)
                        passages.Add(new Passage { nom = ligne.Key + " " + coupe + ", par " + action, depuis = ligne.Key, temps = temps, sorte = Sorte.Action, action = action });
                    passages.Add(new Passage { nom = ligne.Key + " " + coupe + ", vers la chute", depuis = ligne.Key, temps = temps, sorte = Sorte.Chute });
                }
            }
            foreach (bool court in new[] { false, true })
            {
                var (_, duree) = Phase(EtatDuHeros.Libre, court, r, durees);
                foreach (var (coupe, temps) in Coupes(duree, image))
                    passages.Add(new Passage
                    {
                        nom = (court ? "la course " + coupe + ", vers le repos" : "le repos " + coupe + ", vers la course"),
                        depuis = EtatDuHeros.Libre, court = court, temps = temps, sorte = court ? Sorte.VersLeRepos : Sorte.VersLaCourse,
                    });
            }
            foreach (var etat in FINS_NATURELLES)
            {
                var (_, duree) = Phase(etat, false, r, durees);
                passages.Add(new Passage { nom = etat + ", sa fin naturelle", depuis = etat, temps = duree - image, sorte = Sorte.FinNaturelle });
            }
            // Un coup reçu au milieu de chaque état, au repos et en pleine course, joué jusqu'à la fin de sa durée.
            foreach (var etat in CinqActionsTests.CE_QUI_PART.Keys.Where(e => e != EtatDuHeros.Libre))
            {
                var (_, duree) = Phase(etat, false, r, durees);
                passages.Add(new Passage { nom = etat + " au milieu, un coup reçu", depuis = etat, temps = duree / 2, sorte = Sorte.CoupRecu });
            }
            foreach (bool court in new[] { false, true })
            {
                var (_, duree) = Phase(EtatDuHeros.Libre, court, r, durees);
                passages.Add(new Passage { nom = (court ? "la course" : "le repos") + " au milieu, un coup reçu", depuis = EtatDuHeros.Libre, court = court, temps = duree / 2, sorte = Sorte.CoupRecu });
            }
            // Le deuxième coup de la suite vers le troisième, pressé dans sa récupération ; le premier vers le deuxième et le
            // dash vers le coup de dash sont les passages du tableau depuis la récupération de l'attaque et depuis le dash.
            for (int rang = 1; rang < AttaqueDuHeros.CoupsDeLaSuite(r) - 1; rang++)
            {
                var coup = AttaqueDuHeros.DeLaSuite(r, rang);
                foreach (var (coupe, temps) in Coupes(coup.recuperation, image))
                    passages.Add(new Passage
                    {
                        nom = "le coup " + (rang + 1) + " en récupération " + coupe + ", par Attaque : le coup " + (rang + 2),
                        depuis = EtatDuHeros.Recuperation, temps = temps, sorte = Sorte.Action, action = ActionDuHeros.Attaque, rang = rang,
                    });
            }
            return passages;
        }

        // Le geste que le passage doit atteindre : celui que l'automate `a` joue après la pression, sur un corps qui joue les
        // gestes facultatifs `jouables` (`CalageDesGestes.GesteDuCoup` pour un coup de l'attaque).
        static string Arrivee(Passage p, Heros a, IEnumerable<string> jouables)
        {
            switch (p.sorte)
            {
                case Sorte.Action: return AnimationDuHeros.GesteJoue(CinqActionsTests.PremierEtat(p.action), a.AttaqueEnCours, jouables);
                case Sorte.Chute: return AnimationDuHeros.CHUTE;
                case Sorte.VersLaCourse: return AnimationDuHeros.COURSE;
                default: return AnimationDuHeros.REPOS;
            }
        }

        // Joue le passage `p` sur le banc : mène le héros jusqu'à son instant, puis lit la pose de cette image et de chaque
        // image du passage. Rend la mesure du passage sous la marge des réglages du banc.
        static SautDePose.Mesure Jouer(BancDuHeros banc, Passage p, IReadOnlyDictionary<string, float> refs)
        {
            float image = 1f / banc.modeles.imagesParSecondeDeLaMesure;
            banc.Recommencer();
            if (p.court) banc.Stick = Vector2.right;
            if (p.dansLeCoup) MenerDansLeCoup(banc, p, image);
            else if (p.rang > 0) MenerAuCoupDeLaSuite(banc, p, image);
            else
            {
                var (avant, _) = Phase(p.depuis, p.court, banc.reglages, banc.corps.Durees());
                var depart = Depart(p.depuis);
                Avancer(banc, depart, avant + p.temps, image, p.nom + " : " + depart + " ne part pas de Libre");
            }
            Assert.That(banc.Automate.Etat, Is.EqualTo(p.depuis), p.nom + " : le héros n'est pas dans l'état voulu, le passage ne prouve rien");
            string parti = banc.Animation.Geste;
            var joues = new HashSet<string> { parti };

            var poses = new List<Quaternion[]> { banc.Pose() };
            // Le coup reçu se joue jusqu'à la fin de sa durée ; un autre passage, jusqu'après la fin du fondu livré qui le
            // mène (vers le repos ou la course, ou vers un geste) : un passage sec se lit sur autant d'images que son fondu.
            var livres = BancDuHeros.ModelesLivres();
            bool versLeRepos = p.sorte == Sorte.VersLaCourse || p.sorte == Sorte.VersLeRepos || p.sorte == Sorte.FinNaturelle;
            float duree = p.sorte == Sorte.CoupRecu ? banc.modeles.dureeDuCoupRecu : versLeRepos ? livres.fonduVersLeRepos : livres.fonduVersUnGeste;
            int images = Mathf.CeilToInt(duree / image) + 2;
            bool pese = false;
            for (int i = 0; i < images; i++)
            {
                ActionDuHeros? pression = null;
                if (i == 0)
                {
                    if (p.sorte == Sorte.Action) pression = p.action;
                    else if (p.sorte == Sorte.Chute) banc.Tombe = true;
                    else if (p.sorte == Sorte.VersLaCourse) banc.Stick = Vector2.right;
                    else if (p.sorte == Sorte.VersLeRepos) banc.Stick = Vector2.zero;
                    else if (p.sorte == Sorte.CoupRecu) banc.CoupsRecus++;
                }
                Assert.That(banc.Image(image, pression), Is.True, p.nom + " : " + pression + " est refusée");
                pese |= banc.Animation.PoidsDuCoupRecu > 0;
                foreach (var place in banc.Animation.Places) joues.Add(place.geste);
                poses.Add(banc.Pose());
            }
            float reference;
            if (p.sorte == Sorte.CoupRecu)
            {
                Assert.That(pese, Is.True, p.nom + " : le coup reçu n'a jamais de poids, le passage ne prouve rien");
                Assert.That(banc.Animation.PoidsDuCoupRecu, Is.EqualTo(0), p.nom + " : le coup reçu pèse encore à la fin de sa durée");
                joues.Add(AnimationDuHeros.COUP_RECU);
                reference = joues.Max(g => refs[g]);
            }
            else
            {
                Assert.That(banc.Animation.Geste, Is.EqualTo(Arrivee(p, banc.Automate, banc.Animation.GestesJouables)), p.nom + " : le passage n'arrive pas au geste voulu, il ne prouve rien");
                reference = Mathf.Max(refs[parti], refs[banc.Animation.Geste]);
            }
            return SautDePose.MesurerLePassage(poses, reference, banc.modeles.margeDuFondu);
        }

        // Presse `pression` (s'il y en a une) à la première image, puis fait passer `duree` secondes par images d'au plus
        // `image` secondes.
        static void Avancer(BancDuHeros banc, ActionDuHeros? pression, double duree, float image, string refus)
        {
            double reste = duree;
            bool premiere = true;
            while (reste > 1e-6)
            {
                float dt = (float)Math.Min(image, reste);
                Assert.That(banc.Image(dt, premiere ? pression : null), Is.True, refus);
                premiere = false;
                reste -= dt;
            }
        }

        // Mène le héros jusqu'au coup de rang `p.rang` de la suite, chaque coup pressé dans la récupération du précédent,
        // puis jusqu'à `p.temps` secondes dans la récupération de ce coup.
        static void MenerAuCoupDeLaSuite(BancDuHeros banc, Passage p, float image)
        {
            Assert.That(banc.Image(image, ActionDuHeros.Attaque), Is.True, p.nom + " : le premier coup ne part pas");
            for (int rang = 1; rang <= p.rang; rang++)
            {
                for (int i = 0; i < 100000 && banc.Automate.Etat != EtatDuHeros.Recuperation; i++) banc.Image(image);
                Assert.That(banc.Automate.Etat, Is.EqualTo(EtatDuHeros.Recuperation), p.nom + " : le coup " + rang + " n'arrive pas à sa récupération");
                var coup = AttaqueDuHeros.DeLaSuite(banc.reglages, rang);
                double jusqua = coup.elan + coup.coup + (rang == p.rang ? p.temps : 0);
                Avancer(banc, ActionDuHeros.Attaque, jusqua, image, p.nom + " : le coup " + (rang + 1) + " est refusé dans la récupération du précédent");
                Assert.That(banc.Automate.AttaqueEnCours.rang, Is.EqualTo(rang), p.nom + " : la pression ne lance pas le coup " + (rang + 1));
            }
        }

        // Mène le héros jusqu'à l'état `p.depuis` (l'élan ou le coup) du coup de rang `p.rangDuCoup` de la suite, chaque coup
        // pressé dans la récupération du précédent, ou du coup de dash, pressé pendant le dash ; puis, à pas d'un millième de
        // seconde, jusqu'à `p.temps` secondes dans cet état. Le geste de départ est le geste facultatif de ce coup.
        static void MenerDansLeCoup(BancDuHeros banc, Passage p, float image)
        {
            if (p.duDash)
            {
                Assert.That(banc.Image(image, ActionDuHeros.Dash), Is.True, p.nom + " : le dash ne part pas");
                Assert.That(banc.Image(image, ActionDuHeros.Attaque), Is.True, p.nom + " : le coup de dash ne part pas");
            }
            else
            {
                Assert.That(banc.Image(image, ActionDuHeros.Attaque), Is.True, p.nom + " : le premier coup ne part pas");
                for (int rang = 1; rang <= p.rangDuCoup; rang++)
                {
                    for (int i = 0; i < 100000 && banc.Automate.Etat != EtatDuHeros.Recuperation; i++) banc.Image(image);
                    Assert.That(banc.Image(image, ActionDuHeros.Attaque), Is.True, p.nom + " : le coup " + (rang + 1) + " est refusé dans la récupération du précédent");
                }
            }
            const float PAS = 0.001f;
            for (int i = 0; i < 100000 && !(banc.Automate.Etat == p.depuis && banc.Automate.TempsDansLEtat >= p.temps - 1e-6f); i++) banc.Image(PAS);
            var a = banc.Automate.AttaqueEnCours;
            Assert.That(a.duDash == p.duDash && (p.duDash || a.rang == p.rangDuCoup), Is.True, p.nom + " : le héros n'est pas dans le coup voulu");
            Assert.That(banc.Animation.Geste, Is.EqualTo(CalageDesGestes.GesteDuCoup(p.rangDuCoup, p.duDash, CalageDesGestes.GESTES_FACULTATIFS_DU_HEROS)),
                p.nom + " : le corps ne joue pas le geste facultatif de ce coup, le passage ne le prouve pas");
        }

        // Les passages des gestes facultatifs, joués sur le corps d'essai : vers chacun (le coup 1 vers le coup 2, le coup 2
        // vers le coup 3, le dash vers le coup de dash, pressés au milieu de l'état d'où ils partent) ; et depuis chacun, le
        // dash et la parade pressés au milieu de l'élan puis au milieu du coup.
        static List<Passage> PassagesDesGestesFacultatifs(ReglagesDuHeros r)
        {
            var passages = new List<Passage>
            {
                new Passage { nom = "essai : le coup 1 en récupération au milieu, par Attaque : le coup 2", essai = true, depuis = EtatDuHeros.Recuperation, temps = AttaqueDuHeros.DeLaSuite(r, 0).recuperation / 2, sorte = Sorte.Action, action = ActionDuHeros.Attaque },
                new Passage { nom = "essai : le coup 2 en récupération au milieu, par Attaque : le coup 3", essai = true, depuis = EtatDuHeros.Recuperation, temps = AttaqueDuHeros.DeLaSuite(r, 1).recuperation / 2, sorte = Sorte.Action, action = ActionDuHeros.Attaque, rang = 1 },
                new Passage { nom = "essai : le dash au milieu, par Attaque : le coup de dash", essai = true, depuis = EtatDuHeros.Dash, temps = r.dureeDuDash / 2, sorte = Sorte.Action, action = ActionDuHeros.Attaque },
            };
            foreach (var (nom, rang, duDash) in new[] { ("le coup 2", 1, false), ("le coup 3", 2, false), ("le coup de dash", 0, true) })
            {
                var coup = duDash ? AttaqueDuHeros.DuDash(r) : AttaqueDuHeros.DeLaSuite(r, rang);
                foreach (var (etat, duree) in new[] { (EtatDuHeros.Elan, coup.elan), (EtatDuHeros.Coup, coup.coup) })
                    foreach (var action in new[] { ActionDuHeros.Dash, ActionDuHeros.Parade })
                        passages.Add(new Passage
                        {
                            nom = "essai : " + nom + ", " + etat + " au milieu, par " + action, essai = true, dansLeCoup = true, rangDuCoup = rang, duDash = duDash,
                            depuis = etat, temps = duree / 2, sorte = Sorte.Action, action = action,
                        });
            }
            return passages;
        }

        static List<(string nom, SautDePose.Mesure mesure)> JouerLesGestesFacultatifs(ReglagesDesModeles modeles)
        {
            var releves = new List<(string nom, SautDePose.Mesure mesure)>();
            using (var banc = new BancDuHeros(true, null, modeles, corpsDEssai))
            {
                foreach (var p in PassagesDesGestesFacultatifs(banc.reglages))
                    releves.Add((p.nom, Jouer(banc, p, referencesDEssai)));
            }
            foreach (var r in releves.OrderByDescending(r => r.mesure.reference > 0 ? r.mesure.saut / r.mesure.reference : 0))
                TestContext.Out.WriteLine(r.nom + " : saut " + r.mesure.saut.ToString("0.##", CultureInfo.InvariantCulture) + "°, référence "
                    + r.mesure.reference.ToString("0.##", CultureInfo.InvariantCulture) + "°, rapport "
                    + (r.mesure.saut / r.mesure.reference).ToString("0.###", CultureInfo.InvariantCulture));
            return releves;
        }

        // Chaque passage refusé, une faute par passage, commençant par son nom ; une liste vide est une faute : elle ne
        // prouverait rien.
        static List<string> Fautes(IList<(string nom, SautDePose.Mesure mesure)> releves)
        {
            if (releves == null || releves.Count == 0) return new List<string> { "aucun passage joué : le contrôle ne prouve rien" };
            return releves.SelectMany(r => r.mesure.fautes.Select(f => r.nom + " : " + f)).ToList();
        }

        static List<(string nom, SautDePose.Mesure mesure)> JouerTout(ReglagesDesModeles modeles)
        {
            var releves = new List<(string nom, SautDePose.Mesure mesure)>();
            using (var banc = new BancDuHeros(true, null, modeles))
            {
                foreach (var p in Passages(banc.reglages, banc.modeles, banc.corps.Durees()))
                    releves.Add((p.nom, Jouer(banc, p, references)));
            }
            foreach (var r in releves.OrderByDescending(r => r.mesure.reference > 0 ? r.mesure.saut / r.mesure.reference : 0).Take(8))
                TestContext.Out.WriteLine(r.nom + " : saut " + r.mesure.saut.ToString("0.##", CultureInfo.InvariantCulture) + "°, référence "
                    + r.mesure.reference.ToString("0.##", CultureInfo.InvariantCulture) + "°, rapport "
                    + (r.mesure.saut / r.mesure.reference).ToString("0.###", CultureInfo.InvariantCulture));
            return releves;
        }

        [Test]
        public void LaListeDesPassagesCouvreLeTableauLaCourseEtLaChute()
        {
            using (var banc = new BancDuHeros(false))
            {
                var passages = Passages(banc.reglages, banc.modeles, banc.corps.Durees());
                int actions = CinqActionsTests.CE_QUI_PART.Sum(l => l.Value.Length);
                int etats = CinqActionsTests.CE_QUI_PART.Count;
                Assert.That(actions, Is.GreaterThan(0), "le tableau des cinq actions est vide : la liste ne prouve rien");
                Assert.That(passages.Count(p => p.sorte == Sorte.Action && p.rang == 0), Is.EqualTo(actions * 3));
                int suite = AttaqueDuHeros.CoupsDeLaSuite(banc.reglages);
                Assert.That(suite, Is.GreaterThan(2), "la suite n'a pas de coup après le deuxième : le passage du deuxième au troisième ne se joue pas");
                Assert.That(passages.Count(p => p.sorte == Sorte.Action && p.rang > 0), Is.EqualTo((suite - 2) * 3), "les passages d'un coup de la suite au suivant ne sont pas tous joués");
                Assert.That(CinqActionsTests.CE_QUI_PART[EtatDuHeros.Recuperation], Does.Contain(ActionDuHeros.Attaque), "le premier coup ne passe pas au deuxième par le tableau");
                Assert.That(CinqActionsTests.CE_QUI_PART[EtatDuHeros.Dash], Does.Contain(ActionDuHeros.Attaque), "le dash ne passe pas au coup de dash par le tableau");
                Assert.That(passages.Count(p => p.sorte == Sorte.Chute), Is.EqualTo(etats * 3));
                Assert.That(passages.Count(p => p.sorte == Sorte.VersLaCourse), Is.EqualTo(3));
                Assert.That(passages.Count(p => p.sorte == Sorte.VersLeRepos), Is.EqualTo(3));
                Assert.That(passages.Count(p => p.sorte == Sorte.FinNaturelle), Is.EqualTo(FINS_NATURELLES.Length));
                Assert.That(passages.Count(p => p.sorte == Sorte.CoupRecu), Is.EqualTo((etats - 1) + 2), "un coup reçu n'est pas joué dans chaque état, au repos et en course");
                Assert.That(passages.Select(p => p.nom).Distinct().Count(), Is.EqualTo(passages.Count), "deux passages portent le même nom");
            }
        }

        [Test]
        public void ChaquePassageTientSousLaMargeDuFondu()
        {
            var releves = JouerTout(BancDuHeros.ModelesLivres());
            var fautes = Fautes(releves);
            Assert.That(fautes, Is.Empty, "des passages sautent avec les fondus livrés :\n" + string.Join("\n", fautes));
        }

        // Le fondu sépare la coupe sèche, passage par passage. Chaque passage du corps livré est joué avec ses fondus livrés
        // puis avec des fondus de 0 seconde, lu sur les mêmes images. Sur chaque passage où la coupe sèche se voit (son saut
        // au-delà d'une fois la référence), le fondu réduit son saut d'au moins `reductionDuFondu` ; les autres, où les deux
        // poses coïncident à l'échelle du geste ou que le fondu ne change pas, sont écrits comme coïncidants
        // (`PassagesJuges`). Le rapport de chaque passage, fondu puis sec, est écrit. Le rouge d'abord : la coupe sèche,
        // jugée contre elle-même, ne se réduit pas, et chaque passage jugé est refusé, chacun nommé.
        [Test]
        public void UnPassageSecEstVu()
        {
            var livres = BancDuHeros.ModelesLivres();
            var sec = Object.Instantiate(livres);
            try
            {
                sec.fonduVersUnGeste = 0;
                sec.fonduVersLeRepos = 0;
                var fondus = JouerTout(livres);
                var secs = JouerTout(sec);
                var juges = PassagesJuges(fondus, secs, out var coincidants);
                TestContext.Out.WriteLine("coïncidants :\n" + string.Join("\n", coincidants));
                Assert.That(juges, Is.Not.Empty, "aucune coupe sèche ne se voit : la réduction ne prouve rien");
                var fautes = FautesDeLaReduction(fondus, secs, livres.reductionDuFondu, juges);
                Assert.That(fautes, Is.Empty, "des fondus ne réduisent pas assez la coupe sèche :\n" + string.Join("\n", fautes));
                var rouges = FautesDeLaReduction(secs, secs, livres.reductionDuFondu, juges);
                Assert.That(rouges, Has.Count.EqualTo(juges.Count), "une coupe sèche jugée contre elle-même passe :\n" + string.Join("\n", rouges));
                var noms = secs.Select(r => r.nom).ToList();
                Assert.That(rouges.All(f => noms.Any(n => f.StartsWith(n + " : "))), Is.True, "une faute ne nomme pas son passage :\n" + string.Join("\n", rouges));
            }
            finally
            {
                Object.DestroyImmediate(sec);
            }
        }

        // Le saut d'un passage sur sa référence ; 0 sans référence.
        static float Rapport(SautDePose.Mesure m) => m.reference > 0 ? m.saut / m.reference : 0;

        // L'arrondi des flottants dans le rapport d'une coupe sèche à sa référence : pas un réglage.
        const float ARRONDI_DU_RAPPORT = 1e-3f;

        // Les passages jugés parmi `fondus` et `secs` (les mêmes passages, lus sur les mêmes images) : ceux où la coupe sèche
        // se voit, au-delà d'une fois sa référence, à l'arrondi près. Ne sont pas jugés, et vont dans `coincidants`, les
        // passages où elle ne se voit pas, et ceux où le fondu ne change aucune pose (aucun geste ne change : le saut lu avec
        // et sans fondu est le même, au bit près).
        internal static List<string> PassagesJuges(IList<(string nom, SautDePose.Mesure mesure)> fondus, IList<(string nom, SautDePose.Mesure mesure)> secs,
            out List<string> coincidants)
        {
            Assert.That(secs.Select(r => r.nom), Is.EqualTo(fondus.Select(r => r.nom)), "les passages secs ne sont pas ceux des fondus");
            var juges = new List<string>();
            coincidants = new List<string>();
            for (int i = 0; i < secs.Count; i++)
            {
                var f = fondus[i].mesure;
                var s = secs[i].mesure;
                bool sansFondu = s.saut == f.saut && s.reference == f.reference;
                if (sansFondu || !(Rapport(s) > 1 + ARRONDI_DU_RAPPORT)) coincidants.Add(secs[i].nom);
                else juges.Add(secs[i].nom);
            }
            return juges;
        }

        // Ce que les fondus `fondus` ont de faux contre les coupes sèches `secs` des mêmes passages, lus sur les mêmes
        // images : une faute par passage de `aJuger` que le fondu ne réduit pas d'au moins `reduction`, qui le nomme. Le
        // rapport de chaque passage, fondu puis sec, est écrit.
        internal static List<string> FautesDeLaReduction(IList<(string nom, SautDePose.Mesure mesure)> fondus, IList<(string nom, SautDePose.Mesure mesure)> secs,
            float reduction, ICollection<string> aJuger)
        {
            Assert.That(secs.Select(r => r.nom), Is.EqualTo(fondus.Select(r => r.nom)), "les passages secs ne sont pas ceux des fondus");
            var fautes = new List<string>();
            string Nombre(float x) => x.ToString("0.###", CultureInfo.InvariantCulture);
            for (int i = 0; i < secs.Count; i++)
            {
                var f = fondus[i].mesure;
                var s = secs[i].mesure;
                bool juge = aJuger.Contains(secs[i].nom);
                TestContext.Out.WriteLine(secs[i].nom + " : fondu " + Nombre(Rapport(f)) + ", sec " + Nombre(Rapport(s)) + (juge ? "" : ", non jugé"));
                if (!juge) continue;
                if (!(s.saut >= reduction * f.saut))
                    fautes.Add(secs[i].nom + " : la coupe sèche tourne un os de " + Nombre(s.saut) + "° en une image, le fondu de " + Nombre(f.saut) + "° : il ne la réduit que de "
                        + Nombre(f.saut > 0 ? s.saut / f.saut : 0) + " fois, moins de " + Nombre(reduction));
            }
            TestContext.Out.WriteLine(aJuger.Count + " passages jugés sur " + secs.Count + " ; pire fondu " + Nombre(fondus.Max(r => Rapport(r.mesure))));
            return fautes;
        }

        // Les passages des gestes facultatifs : vers chacun des trois, et depuis chacun, le dash et la parade au milieu de
        // l'élan et du coup ; chacun nommé une fois.
        [Test]
        public void LaListeDesPassagesDesGestesFacultatifsLesCouvreTous()
        {
            using (var banc = new BancDuHeros(false))
            {
                var passages = PassagesDesGestesFacultatifs(banc.reglages);
                Assert.That(passages.All(p => p.essai), Is.True);
                Assert.That(passages.Count(p => !p.dansLeCoup), Is.EqualTo(3), "les passages vers les trois gestes ne sont pas tous joués");
                Assert.That(passages.Count(p => p.dansLeCoup), Is.EqualTo(3 * 2 * 2), "le dash et la parade ne partent pas de l'élan et du coup de chacun des trois gestes");
                Assert.That(passages.Select(p => p.nom).Distinct().Count(), Is.EqualTo(passages.Count), "deux passages portent le même nom");
            }
        }

        // Sur le corps d'essai, chaque passage vers un geste facultatif et depuis lui tient sous la marge du fondu livrée.
        [Test]
        public void ChaquePassageDesGestesFacultatifsTientSousLaMargeDuFondu()
        {
            var fautes = Fautes(JouerLesGestesFacultatifs(BancDuHeros.ModelesLivres()));
            Assert.That(fautes, Is.Empty, "des passages des gestes facultatifs sautent avec les fondus livrés :\n" + string.Join("\n", fautes));
        }

        // Avec des fondus de 0 seconde, des passages des gestes facultatifs sont refusés, chacun nommé. Les animations du
        // corps d'essai sont si vives (une image de son coup lourd tourne un os de plus de 170°) que la marge livrée, réglée
        // sur les poses presque immobiles de Brandr, ne sépare pas une coupe sèche d'une image de l'animation : la marge
        // jugée est celle du pire passage fondu du corps d'essai, avec les fondus livrés.
        [Test]
        public void UnPassageSecDesGestesFacultatifsEstVu()
        {
            var fondus = JouerLesGestesFacultatifs(BancDuHeros.ModelesLivres());
            float pire = fondus.Max(r => r.mesure.reference > 0 ? r.mesure.saut / r.mesure.reference : 0);
            Assert.That(pire, Is.GreaterThan(0), "aucun passage fondu mesuré : la marge ne se lit pas");
            var sec = Object.Instantiate(BancDuHeros.ModelesLivres());
            try
            {
                sec.margeDuFondu = pire * 1.01f;
                sec.fonduVersUnGeste = 0;
                sec.fonduVersLeRepos = 0;
                var releves = JouerLesGestesFacultatifs(sec);
                var fautes = Fautes(releves);
                TestContext.Out.WriteLine(fautes.Count + " passages secs refusés sur " + releves.Count);
                Assert.That(fautes, Is.Not.Empty, "aucun passage sec des gestes facultatifs n'est refusé : la marge du fondu ne les sépare pas d'une coupure sèche");
                var noms = releves.Select(r => r.nom).ToList();
                Assert.That(fautes.All(f => noms.Any(n => f.StartsWith(n + " : "))), Is.True, "une faute ne nomme pas son passage :\n" + string.Join("\n", fautes));
            }
            finally
            {
                Object.DestroyImmediate(sec);
            }
        }

        [Test]
        public void UneListeDePassagesVideEchoue()
        {
            Assert.That(Fautes(new List<(string, SautDePose.Mesure)>()), Has.Count.EqualTo(1));
            Assert.That(Fautes(null), Has.Count.EqualTo(1));
        }

        [Test]
        public void LeSautDUnPassageSeMesure()
        {
            var a = new[] { Quaternion.identity, Quaternion.identity };
            var b = new[] { Quaternion.Euler(10, 0, 0), Quaternion.identity };
            var c = new[] { Quaternion.Euler(40, 0, 0), Quaternion.identity };
            Assert.That(SautDePose.MesurerLePassage(new List<Quaternion[]> { a, b }, 10, 1.5f).fautes, Is.Empty, "un passage de 10° sur une référence de 10° est refusé");
            Assert.That(SautDePose.MesurerLePassage(new List<Quaternion[]> { a, b, c }, 10, 1.5f).fautes, Has.Count.EqualTo(1), "un tour de 30° en une image passe sous 1,5 fois 10°");
            Assert.That(SautDePose.MesurerLePassage(new List<Quaternion[]> { a, b }, 0, 1.5f).fautes, Has.Count.EqualTo(1), "une référence nulle juge le passage");
            Assert.That(SautDePose.MesurerLePassage(new List<Quaternion[]> { a }, 10, 1.5f).fautes, Has.Count.EqualTo(1), "une pose seule juge le passage");
            Assert.That(SautDePose.MesurerLePassage(new List<Quaternion[]>(), 10, 1.5f).fautes, Has.Count.EqualTo(1), "une suite vide juge le passage");
        }
    }
}
