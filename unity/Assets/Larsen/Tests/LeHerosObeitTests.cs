using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le héros obéit à la pression, dans l'appel, avec ce que le joueur voit :
    //   - le dash et la parade coupent l'attaque, la spéciale et l'ultime à chacune de leurs phases (élan, coup,
    //     récupération), à 30, 60 et 144 images par seconde, avec ou sans arrêt sur image en cours. Dans l'appel de la
    //     pression : l'état change, le temps passé dedans est nul, l'arrêt est levé, l'effet du coup coupé est éteint, et
    //     l'habit prend la part du nouveau geste, pas celle du geste coupé ; sur le héros à squelette, le lecteur prend le
    //     geste du nouvel état. Ensuite le coup coupé ne touche plus personne pendant toute sa durée.
    //   - de même pour le deuxième et le troisième coup de la suite et pour le coup de dash, à chacune de leurs phases, à
    //     chaque cadence.
    //   - chaque action que le tableau de CinqActionsTests permet depuis un état part dans l'appel, sans un pas de temps
    //     de retard ; la fonction qui le juge échoue sur un héros qui retient la pression, et sur un héros qui change
    //     d'état mais garde du temps passé dedans.
    //   - chaque cas se joue sur le héros sans corps et sur le héros à squelette (le corps livré) : les règles de
    //     l'automate sont les mêmes.
    // Tous les chiffres de jeu viennent des réglages livrés ; les cadences, les tolérances et l'arrêt d'essai sont ceux du
    // test.
    public class LeHerosObeitTests
    {
        static readonly Vector3 AILLEURS = new Vector3(700, 1, 700);
        static readonly int[] CADENCES = { 30, 60, 144 };
        // Plus d'images qu'aucun geste n'en demande : un héros qui n'atteint pas sa phase échoue au lieu de tourner.
        const int IMAGES_MAX = 2000;
        // La durée de l'arrêt sur image posé par le test quand le coup n'en a pas posé.
        const float ARRET_D_ESSAI_S = 0.1f;
        const float TOLERANCE_DE_LA_POSE = 1e-3f;
        const float TOLERANCE_DE_LA_PART = 1e-4f;
        const float IMAGE_DE_LA_RELANCE_S = 1f / 60;

        // Les trois coups, avec leurs phases dans l'ordre : élan, coup, récupération.
        static readonly (ActionDuHeros coup, EtatDuHeros[] phases)[] COUPS =
        {
            (ActionDuHeros.Attaque, new[] { EtatDuHeros.Elan, EtatDuHeros.Coup, EtatDuHeros.Recuperation }),
            (ActionDuHeros.Speciale, new[] { EtatDuHeros.ElanDeLaSpeciale, EtatDuHeros.CoupDeLaSpeciale, EtatDuHeros.RecuperationDeLaSpeciale }),
            (ActionDuHeros.Ultime, new[] { EtatDuHeros.ElanDeLUltime, EtatDuHeros.CoupDeLUltime, EtatDuHeros.RecuperationDeLUltime }),
        };
        static readonly ActionDuHeros[] COUPURES = { ActionDuHeros.Dash, ActionDuHeros.Parade };

        ReglagesDuHeros r;
        ControleDuHeros controle;
        EffetsDuHeros effets;
        GestesDuHeros gestes;
        readonly List<Object> aDetruire = new List<Object>();

        [TearDown]
        public void Ranger() => Defaire();

        // Détruit ce que la scène d'essai a posé. Hors du jeu, la destruction d'un composant n'appelle pas son
        // `OnDestroy` : les maillages des effets se rendent à la main.
        void Defaire()
        {
            if (effets != null)
            {
                if (effets.MaillageDeLEventail != null) Object.DestroyImmediate(effets.MaillageDeLEventail);
                if (effets.MaillageDeLOnde != null) Object.DestroyImmediate(effets.MaillageDeLOnde);
                if (effets.MaillageDeLaTrace != null) Object.DestroyImmediate(effets.MaillageDeLaTrace);
                if (effets.MaillageDeLaTrainee != null) Object.DestroyImmediate(effets.MaillageDeLaTrainee);
            }
            gestes?.Liberer();
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            if (r != null) Object.DestroyImmediate(r);
            r = null;
            controle = null;
            effets = null;
            gestes = null;
        }

        // Pose un héros comme celui de l'arène (sa capsule, une visière, un éclat d'impact éteint), ses effets et ses
        // gestes ; avec `mannequin`, un mannequin devant lui, à portée de l'attaque, de la spéciale et de l'ultime. Défait
        // d'abord la scène d'avant.
        Mannequin Poser(bool mannequin, bool squelette = false)
        {
            Defaire();
            r = HerosTests.ReglageLivre();
            var matiere = AssetDatabase.LoadAssetAtPath<Material>(EffetsDuHerosTests.CHEMIN_DE_LA_MATIERE);
            Assert.That(matiere, Is.Not.Null, "la matière des effets du héros n'est pas à " + EffetsDuHerosTests.CHEMIN_DE_LA_MATIERE);

            var source = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            var objet = new GameObject("Héros qui obéit", typeof(MeshFilter), typeof(MeshRenderer));
            aDetruire.Add(objet);
            objet.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            objet.GetComponent<MeshRenderer>().sharedMaterial = source.GetComponent<MeshRenderer>().sharedMaterial;
            Object.DestroyImmediate(source);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;

            var visiere = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(visiere.GetComponent<Collider>());
            visiere.name = "Visière";
            visiere.transform.SetParent(objet.transform, false);
            visiere.transform.localPosition = new Vector3(0, 0.45f, 0.4f);
            visiere.transform.localScale = new Vector3(0.6f, 0.2f, 0.3f);
            var eclat = new GameObject("Éclat", typeof(MeshFilter), typeof(MeshRenderer));
            eclat.transform.SetParent(objet.transform, false);
            controle.eclat = eclat.GetComponent<MeshRenderer>();
            controle.eclat.enabled = false;
            controle.Placer(AILLEURS);

            gestes = controle.Gestes;
            Assert.That(gestes, Is.Not.Null);
            gestes.reglages = PosesDuCorpsTests.CorpsLivres();
            if (squelette)
            {
                gestes.corps = BancDuHeros.CorpsLivre();
                gestes.modeles = BancDuHeros.ModelesLivres();
            }
            gestes.Actualiser(0);
            Assert.That(gestes.MeneUnSquelette, Is.EqualTo(squelette), squelette ? "le héros ne mène pas son squelette : le cas ne prouve rien" : "le héros sans corps mène un squelette");

            var plan = new GameObject("Effets qui obéissent");
            aDetruire.Add(plan);
            effets = plan.AddComponent<EffetsDuHeros>();
            effets.heros = controle;
            effets.matiere = matiere;
            Physics.SyncTransforms();
            effets.Actualiser();

            if (!mannequin) return null;
            var corps = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aDetruire.Add(corps);
            var cible = corps.AddComponent<Mannequin>();
            corps.transform.position = controle.transform.position + Vector3.forward * (r.suiteDeLAttaque[0].portee * 0.6f);
            Physics.SyncTransforms();
            return cible;
        }

        // Une image du jeu : le héros avance de `dt`, puis ses effets et ses gestes se posent.
        void Image(float dt)
        {
            controle.Avancer(dt);
            effets.Actualiser();
            gestes.Actualiser(dt);
        }

        // Charge l'ultime à plein.
        void Charger()
        {
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            Assert.That(controle.Automate.UltimePret, Is.True, "l'ultime n'est pas prêt après " + r.chargeMaximaleDeLUltime + " crans");
        }

        // La durée entière d'un coup, de sa pression à la fin de sa récupération.
        float DureeDuCoup(ActionDuHeros coup, AttaqueDuHeros attaque)
        {
            switch (coup)
            {
                case ActionDuHeros.Attaque: return attaque.elan + attaque.coup + attaque.recuperation;
                case ActionDuHeros.Speciale: return r.dureeDeLElanDeLaSpeciale + r.dureeDuCoupDeLaSpeciale + r.dureeDeLaRecuperationDeLaSpeciale;
                default: return r.dureeDeLElanDeLUltime + r.dureeDuCoupDeLUltime + r.dureeDeLaRecuperationDeLUltime;
            }
        }

        static bool EstUnElanOuUnCoup(EtatDuHeros phase) =>
            phase == EtatDuHeros.Elan || phase == EtatDuHeros.Coup
            || phase == EtatDuHeros.ElanDeLaSpeciale || phase == EtatDuHeros.CoupDeLaSpeciale
            || phase == EtatDuHeros.ElanDeLUltime || phase == EtatDuHeros.CoupDeLUltime;

        // L'effet du coup : sa visibilité et son rendu.
        (bool visible, MeshRenderer rendu) EffetDe(ActionDuHeros coup)
        {
            switch (coup)
            {
                case ActionDuHeros.Attaque: return (effets.TraceVisible, effets.RenduDeLaTrace);
                case ActionDuHeros.Speciale: return (effets.EventailVisible, effets.RenduDeLEventail);
                default: return (effets.OndeVisible, effets.RenduDeLOnde);
            }
        }

        static bool PoseDiffere(PoseDuCorps a, PoseDuCorps b) =>
            Mathf.Abs(a.avancee - b.avancee) > TOLERANCE_DE_LA_POSE
            || Mathf.Abs(a.elevation - b.elevation) > TOLERANCE_DE_LA_POSE
            || Mathf.Abs(a.inclinaison - b.inclinaison) > TOLERANCE_DE_LA_POSE
            || Mathf.Abs(a.roulis - b.roulis) > TOLERANCE_DE_LA_POSE
            || Mathf.Abs(a.rotation - b.rotation) > TOLERANCE_DE_LA_POSE
            || Mathf.Abs(a.ecrasement - b.ecrasement) > TOLERANCE_DE_LA_POSE;

        // ------------------------------- la coupure d'un coup, phase par phase

        static IEnumerable<TestCaseData> ChaqueCoupChaquePhaseChaqueCoupureChaqueCadenceChaqueArret()
        {
            foreach (var (coup, phases) in COUPS)
                foreach (var phase in phases)
                    foreach (var coupure in COUPURES)
                        foreach (int cadence in CADENCES)
                            foreach (bool pendantUnArret in new[] { false, true })
                                foreach (bool squelette in new[] { false, true })
                                    yield return new TestCaseData(coup, phase, coupure, cadence, pendantUnArret, squelette)
                                        .SetName("Coupe_" + coup + "_" + phase + "_par_" + coupure + "_a_" + cadence + "ips_" + (pendantUnArret ? "pendant_un_arret" : "sans_arret") + (squelette ? "_squelette" : "_habit"));
        }

        // La source produit chaque combinaison une fois : une source vide ou incomplète ne joue aucune pression, et ne doit
        // jamais passer pour un vert.
        [Test]
        public void LaSourceDesCoupuresProduitChaqueCasUneFois()
        {
            var cas = ChaqueCoupChaquePhaseChaqueCoupureChaqueCadenceChaqueArret().ToList();
            int attendu = COUPS.Sum(c => c.phases.Length) * COUPURES.Length * CADENCES.Length * 2 * 2;
            Assert.That(attendu, Is.GreaterThan(0), "le test ne définit aucun cas : il ne prouve rien");
            Assert.That(cas, Has.Count.EqualTo(attendu), "la source ne produit pas toutes les combinaisons");
            Assert.That(cas.Select(c => string.Join("|", c.Arguments)).Distinct().Count(), Is.EqualTo(cas.Count), "la source produit un cas en double");
            Assert.That(cas.Select(c => (ActionDuHeros)c.Arguments[0]).Distinct().Count(), Is.EqualTo(3), "la source ne couvre pas les trois coups");
            Assert.That(cas.Select(c => (EtatDuHeros)c.Arguments[1]).Distinct().Count(), Is.EqualTo(9), "la source ne couvre pas les trois phases de chaque coup");
            Assert.That(cas.Select(c => (ActionDuHeros)c.Arguments[2]).Distinct().Count(), Is.EqualTo(2), "la source ne couvre pas le dash et la parade");
            Assert.That(cas.Select(c => (int)c.Arguments[3]).Distinct().Count(), Is.EqualTo(CADENCES.Length), "la source ne couvre pas chaque cadence");
            Assert.That(cas.Select(c => (bool)c.Arguments[4]).Distinct().Count(), Is.EqualTo(2), "la source ne couvre pas les deux arrêts");
            Assert.That(cas.Select(c => (bool)c.Arguments[5]).Distinct().Count(), Is.EqualTo(2), "la source ne couvre pas le héros à squelette et le héros sans corps");
        }

        [TestCaseSource(nameof(ChaqueCoupChaquePhaseChaqueCoupureChaqueCadenceChaqueArret))]
        public void UneCoupureArreteLeCoupDansLAppelEtLeLaisseArrete(ActionDuHeros coup, EtatDuHeros phase, ActionDuHeros coupure, int cadence, bool pendantUnArret, bool squelette)
        {
            float dt = 1f / cadence;
            var mannequin = Poser(true, squelette);
            if (coup == ActionDuHeros.Ultime) Charger();
            Assert.That(controle.Commander(coup, Vector2.up), Is.True, coup + " est refusée");
            CouperLeCoupEnCours(coup, phase, coupure, cadence, pendantUnArret, squelette, mannequin);
        }

        // Les coups de l'attaque au-delà du premier : le deuxième et le troisième coup de la suite, chacun pressé dans la
        // récupération du précédent, et le coup de dash, pressé à l'image où le dash part.
        const string COUP_2 = "coup-2";
        const string COUP_3 = "coup-3";
        const string COUP_DE_DASH = "coup-de-dash";
        static readonly string[] COUPS_DE_LA_SUITE = { COUP_2, COUP_3, COUP_DE_DASH };
        static readonly EtatDuHeros[] PHASES_DE_L_ATTAQUE = { EtatDuHeros.Elan, EtatDuHeros.Coup, EtatDuHeros.Recuperation };

        static IEnumerable<TestCaseData> ChaqueCoupDeLaSuiteChaquePhaseChaqueCoupureChaqueCadence()
        {
            foreach (string coup in COUPS_DE_LA_SUITE)
                foreach (var phase in PHASES_DE_L_ATTAQUE)
                    foreach (var coupure in COUPURES)
                        foreach (int cadence in CADENCES)
                            foreach (bool squelette in new[] { false, true })
                                yield return new TestCaseData(coup, phase, coupure, cadence, squelette)
                                    .SetName("Coupe_" + coup + "_" + phase + "_par_" + coupure + "_a_" + cadence + "ips" + (squelette ? "_squelette" : "_habit"));
        }

        [Test]
        public void LaSourceDesCoupsDeLaSuiteProduitChaqueCasUneFois()
        {
            var cas = ChaqueCoupDeLaSuiteChaquePhaseChaqueCoupureChaqueCadence().ToList();
            Assert.That(cas, Has.Count.EqualTo(COUPS_DE_LA_SUITE.Length * PHASES_DE_L_ATTAQUE.Length * COUPURES.Length * CADENCES.Length * 2), "la source ne produit pas toutes les combinaisons");
            Assert.That(cas.Select(c => string.Join("|", c.Arguments)).Distinct().Count(), Is.EqualTo(cas.Count), "la source produit un cas en double");
        }

        // Le dash et la parade coupent aussi le deuxième et le troisième coup de la suite et le coup de dash, à chacune de
        // leurs phases, dans l'appel de la pression ; le coup coupé ne touche plus personne.
        [TestCaseSource(nameof(ChaqueCoupDeLaSuiteChaquePhaseChaqueCoupureChaqueCadence))]
        public void UneCoupureArreteChaqueCoupDeLaSuiteDansLAppel(string coup, EtatDuHeros phase, ActionDuHeros coupure, int cadence, bool squelette)
        {
            float dt = 1f / cadence;
            var mannequin = Poser(true, squelette);
            if (coup == COUP_DE_DASH)
            {
                // Le dash part à l'opposé du mannequin, et l'attaque pressée à la même image le coupe : le coup de dash part
                // d'où le héros se tient, vers le mannequin.
                controle.Automate.Diriger(Vector2.down);
                Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
                controle.Automate.Diriger(Vector2.zero);
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque est refusée pendant le dash");
                Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque pressée pendant le dash n'est pas le coup de dash : le cas ne prouve rien");
            }
            else
            {
                int rang = coup == COUP_2 ? 1 : 2;
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le premier coup est refusé");
                for (int suivant = 1; suivant <= rang; suivant++)
                {
                    for (int i = 0; i < IMAGES_MAX && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) Image(dt);
                    Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Recuperation), "le coup " + suivant + " n'arrive pas à sa récupération : le cas ne prouve rien");
                    Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le coup " + (suivant + 1) + " est refusé");
                }
                Assert.That(controle.Automate.AttaqueEnCours.rang, Is.EqualTo(rang), "l'attaque pressée n'est pas le " + coup + " : le cas ne prouve rien");
            }
            CouperLeCoupEnCours(ActionDuHeros.Attaque, phase, coupure, cadence, false, squelette, mannequin);
        }

        // Le coup `coup` vient de partir : le mène jusqu'à `phase`, avec du temps passé dedans (et un arrêt sur image en
        // cours avec `pendantUnArret`), presse `coupure`, et vérifie qu'elle part dans l'appel, que l'effet du coup s'éteint
        // et que le corps prend le nouveau geste, puis que le coup coupé ne touche plus personne pendant toute sa durée.
        void CouperLeCoupEnCours(ActionDuHeros coup, EtatDuHeros phase, ActionDuHeros coupure, int cadence, bool pendantUnArret, bool squelette, Mannequin mannequin)
        {
            float dt = 1f / cadence;
            Assert.That(CinqActionsTests.CE_QUI_PART[phase], Does.Contain(coupure), coupure + " ne part pas depuis " + phase + " selon le tableau : le cas ne prouve rien");
            float duree = DureeDuCoup(coup, controle.Automate.AttaqueEnCours);
            int numero = controle.Automate.NumeroDAttaque;

            // Jusqu'à la phase voulue, avec du temps passé dedans ; sans arrêt en cours quand le cas n'en veut pas.
            bool atteinte = false;
            for (int i = 0; i < IMAGES_MAX && !atteinte; i++)
            {
                Image(dt);
                var a = controle.Automate;
                if (a.Etat == EtatDuHeros.Libre) break;
                atteinte = a.Etat == phase && a.TempsDansLEtat > 0 && (pendantUnArret || !controle.Arret.EnCours);
            }
            Assert.That(atteinte, Is.True, "le héros n'atteint pas " + phase + " (état " + controle.Automate.Etat + ") : le cas ne prouve rien");
            Assert.That(controle.Automate.NumeroDAttaque, Is.EqualTo(numero), "un autre coup est parti avant " + phase + " : le cas ne prouve rien");

            if (pendantUnArret && !controle.Arret.EnCours) controle.Arret.Declencher(ARRET_D_ESSAI_S);
            Assert.That(controle.Arret.EnCours, Is.EqualTo(pendantUnArret), pendantUnArret ? "aucun arrêt sur image en cours : le cas ne prouve rien" : "un arrêt sur image est en cours : le cas ne prouve rien");

            int coupsAvant = mannequin.CoupsRecus;
            var poseAvant = gestes.Pose;
            if (squelette)
                Assert.That(gestes.Animation.Geste, Is.EqualTo(AnimationDuHeros.GesteDeLEtat(phase)), "le squelette ne joue pas le geste de " + phase + " : le cas ne prouve rien");
            else
                Assert.That(gestes.Ecart, Is.GreaterThan(1e-3f), "l'habit est au repos pendant " + phase + " : le cas ne prouve rien");
            if (EstUnElanOuUnCoup(phase))
            {
                var (visibleAvant, renduAvant) = EffetDe(coup);
                Assert.That(visibleAvant, Is.True, "l'effet de " + coup + " n'est pas visible pendant " + phase + " : le cas ne prouve rien");
                Assert.That(renduAvant.enabled, Is.True);
            }

            Assert.That(controle.Commander(coupure), Is.True, coupure + " est refusée pendant " + phase);
            effets.Actualiser();
            gestes.Actualiser(0);

            var etat = controle.Automate.Etat;
            Assert.That(etat, Is.EqualTo(CinqActionsTests.PremierEtat(coupure)), coupure + " ne part pas dans l'appel pendant " + phase);
            Assert.That(controle.Automate.TempsDansLEtat, Is.EqualTo(0), coupure + " garde du temps passé dans son état");
            Assert.That(controle.Arret.EnCours, Is.False, "une pression acceptée ne lève pas l'arrêt sur image");
            var (visible, rendu) = EffetDe(coup);
            Assert.That(visible, Is.False, "l'effet de " + coup + " reste visible après " + coupure);
            Assert.That(rendu, Is.Not.Null, "l'effet de " + coup + " n'est pas fabriqué");
            Assert.That(rendu.enabled, Is.False, "le rendu de l'effet de " + coup + " reste allumé après " + coupure);
            if (squelette)
            {
                // Avec un squelette, l'habit ne se pose plus : le geste du lecteur est celui du nouvel état dès l'appel.
                Assert.That(gestes.Animation.Geste, Is.EqualTo(AnimationDuHeros.GesteDeLEtat(etat)), "le squelette garde le geste coupé au lieu de celui de " + etat);
            }
            else
            {
                Assert.That(PoseDiffere(gestes.Pose, poseAvant), Is.True, "l'habit ne change pas de pose à la pression de " + coupure);
                float partDuNouveauGeste = Mathf.Abs(PoseDuCorps.PartDuHeros(etat, 0, r, gestes.Reglages, controle.Automate.AttaqueEnCours));
                Assert.That(gestes.Part, Is.EqualTo(partDuNouveauGeste).Within(TOLERANCE_DE_LA_PART), "l'habit garde la part du geste coupé au lieu de celle de " + etat);
            }

            // Le coup coupé ne touche plus jamais, pendant toute sa durée.
            int images = Mathf.CeilToInt(duree * cadence) + 1;
            for (int i = 0; i < images; i++)
            {
                Image(dt);
                Assert.That(controle.Automate.CoupOuvert, Is.Not.EqualTo((ActionDuHeros?)coup), "le coup coupé se rouvre à l'image " + i);
                Assert.That(mannequin.CoupsRecus, Is.EqualTo(coupsAvant), "le coup coupé touche encore à l'image " + i);
            }
        }

        // ------------------------------- chaque action part dans l'appel

        // Rend nul si `presser` a rendu vrai et que, juste après, l'état est `attendu` avec zéro seconde passée dedans ;
        // sinon une phrase qui dit la faute.
        static string PartieDansLAppel(Func<bool> presser, Func<EtatDuHeros> etat, Func<float> tempsDansLEtat, EtatDuHeros attendu)
        {
            if (!presser()) return "la pression est refusée";
            var apres = etat();
            if (apres != attendu) return "l'état est " + apres + " juste après la pression, au lieu de " + attendu + " : l'action attend un pas de temps pour partir";
            float temps = tempsDansLEtat();
            if (temps != 0) return "l'état " + attendu + " a déjà " + temps + " s passées dedans juste après la pression";
            return null;
        }

        // Le héros qui retient la pression : il ne change d'état qu'à son prochain `Avancer`.
        sealed class HerosParesseux
        {
            ActionDuHeros? retenue;
            public EtatDuHeros Etat { get; private set; } = EtatDuHeros.Libre;
            public float TempsDansLEtat { get; private set; }

            public bool Presser(ActionDuHeros action)
            {
                retenue = action;
                return true;
            }

            public void Avancer(float dt)
            {
                if (retenue.HasValue)
                {
                    Etat = CinqActionsTests.PremierEtat(retenue.Value);
                    TempsDansLEtat = 0;
                    retenue = null;
                }
                TempsDansLEtat += dt;
            }
        }

        // Le héros qui change d'état dans l'appel, mais compte déjà du temps passé dans le nouvel état.
        sealed class HerosEnRetard
        {
            public EtatDuHeros Etat { get; private set; } = EtatDuHeros.Libre;
            public float TempsDansLEtat { get; private set; }

            public bool Presser(ActionDuHeros action)
            {
                Etat = CinqActionsTests.PremierEtat(action);
                TempsDansLEtat = 0.01f;
                return true;
            }
        }

        // Mène le héros en scène dans `etat`, à 60 images par seconde, avec du temps passé dedans.
        void Mener(EtatDuHeros etat)
        {
            Charger();
            ActionDuHeros depart;
            switch (etat)
            {
                case EtatDuHeros.Elan:
                case EtatDuHeros.Coup:
                case EtatDuHeros.Recuperation: depart = ActionDuHeros.Attaque; break;
                case EtatDuHeros.Dash: depart = ActionDuHeros.Dash; break;
                case EtatDuHeros.Parade:
                case EtatDuHeros.RecuperationDeLaParade: depart = ActionDuHeros.Parade; break;
                case EtatDuHeros.ElanDeLaSpeciale:
                case EtatDuHeros.CoupDeLaSpeciale:
                case EtatDuHeros.RecuperationDeLaSpeciale: depart = ActionDuHeros.Speciale; break;
                default: depart = ActionDuHeros.Ultime; break;
            }
            Assert.That(controle.Commander(depart, Vector2.up), Is.True, depart + " est refusée au départ");
            for (int i = 0; i < IMAGES_MAX; i++)
            {
                var a = controle.Automate;
                if (a.Etat == etat && a.TempsDansLEtat > 0) break;
                Image(IMAGE_DE_LA_RELANCE_S);
            }
            Assert.That(controle.Automate.Etat, Is.EqualTo(etat), "le héros n'est pas dans l'état voulu : le cas ne prouve rien");
        }

        // Presse `action` dans l'état où le héros se trouve, par la fonction qui juge le départ dans l'appel.
        string Presser(ActionDuHeros action)
        {
            if (action == ActionDuHeros.Ultime) Charger();
            return PartieDansLAppel(() => controle.Commander(action, Vector2.up), () => controle.Automate.Etat, () => controle.Automate.TempsDansLEtat, CinqActionsTests.PremierEtat(action));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChaqueActionPermiseDepuisChaqueEtatPartDansLAppel(bool squelette)
        {
            int joues = 0;
            int attendus = 0;
            foreach (var ligne in CinqActionsTests.CE_QUI_PART)
            {
                if (ligne.Key == EtatDuHeros.Libre) continue;
                attendus += ligne.Value.Length;
                foreach (var action in ligne.Value)
                {
                    Poser(false, squelette);
                    Mener(ligne.Key);
                    var faute = Presser(action);
                    Assert.That(faute, Is.Null, action + " depuis " + ligne.Key + " : " + faute);
                    joues++;
                }
            }
            Assert.That(joues, Is.GreaterThan(0), "aucune pression jouée : le test ne prouve rien");
            Assert.That(joues, Is.EqualTo(attendus), "des pressions du tableau n'ont pas été jouées");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ChaqueActionPartDansLAppelDepuisLeHerosLibre(bool squelette)
        {
            int joues = 0;
            foreach (var action in CinqActionsTests.CE_QUI_PART[EtatDuHeros.Libre])
            {
                Poser(false, squelette);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros n'est pas libre au départ");
                var faute = Presser(action);
                Assert.That(faute, Is.Null, action + " depuis Libre : " + faute);
                joues++;
            }
            Assert.That(joues, Is.GreaterThan(0), "aucune pression jouée : le test ne prouve rien");
        }

        [Test]
        public void LaFonctionVoitUnHerosQuiRetientLaPression()
        {
            var paresseux = new HerosParesseux();
            var attendu = CinqActionsTests.PremierEtat(ActionDuHeros.Dash);
            var faute = PartieDansLAppel(() => paresseux.Presser(ActionDuHeros.Dash), () => paresseux.Etat, () => paresseux.TempsDansLEtat, attendu);
            Assert.That(faute, Is.Not.Null.And.Not.Empty, "un héros qui attend son prochain pas passe pour un héros qui obéit");
            Assert.That(paresseux.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros paresseux a changé d'état dans l'appel : l'essai ne prouve rien");
            paresseux.Avancer(IMAGE_DE_LA_RELANCE_S);
            Assert.That(paresseux.Etat, Is.EqualTo(attendu), "le héros paresseux ne finit jamais par obéir : l'essai ne prouve rien");
        }

        [Test]
        public void LaFonctionVoitUnHerosQuiGardeDuTempsPasseDansSonNouvelEtat()
        {
            var enRetard = new HerosEnRetard();
            var attendu = CinqActionsTests.PremierEtat(ActionDuHeros.Parade);
            var faute = PartieDansLAppel(() => enRetard.Presser(ActionDuHeros.Parade), () => enRetard.Etat, () => enRetard.TempsDansLEtat, attendu);
            Assert.That(faute, Is.Not.Null.And.Not.Empty, "un état qui garde du temps passé dedans passe pour un départ dans l'appel");
            Assert.That(enRetard.Etat, Is.EqualTo(attendu), "le héros en retard n'a pas changé d'état : l'essai ne prouve rien");
        }

        [Test]
        public void LaFonctionVoitUneActionRefusee()
        {
            var faute = PartieDansLAppel(() => false, () => EtatDuHeros.Dash, () => 0, EtatDuHeros.Dash);
            Assert.That(faute, Is.Not.Null.And.Not.Empty, "une pression refusée passe pour une action partie");
        }

        [Test]
        public void LaFonctionRendNulPourUnHerosQuiObeit()
        {
            var attendu = CinqActionsTests.PremierEtat(ActionDuHeros.Speciale);
            Assert.That(PartieDansLAppel(() => true, () => attendu, () => 0, attendu), Is.Null);
        }
    }
}
