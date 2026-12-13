using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // L'appui gardé du héros en scène : une pression que l'état du héros refuse est gardée la fenêtre de l'appui gardé et
    // part à la première image où elle le peut.
    //   - À 30, 60 et 144 images par seconde, l'attaque et la spéciale pressées pendant un coup, le dash et la parade
    //     pressés pendant un dash, partent à la fin de l'image où l'état les permet, dans un état neuf ; pressées trop tôt,
    //     elles sont perdues. Une pression qui peut partir part dans l'appel, sans rien garder.
    //   - L'ultime non chargé n'est jamais gardé. Un seul appui attend, le dernier pressé ; une action qui part l'efface.
    //   - Une fenêtre ramenée à presque rien dans la donnée perd les appuis ; une fenêtre au-dessus de son plafond est
    //     ramenée au plafond.
    //   - Un appui pressé sur le temps et parti hors du temps garde son bonus et sa charge ; l'inverse n'en gagne pas.
    // Tous les chiffres de jeu viennent des réglages livrés ; les cadences et les tolérances sont celles du test.
    public class AppuiGardeTests
    {
        static readonly Vector3 AILLEURS = new Vector3(560, 1, 560);
        static readonly int[] CADENCES = { 30, 60, 144 };
        const int TEMPS_VISE = 8;
        // Plus d'images qu'aucun geste n'en demande.
        const int IMAGES_MAX = 2000;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        ReglagesDuHeros r;
        ReglagesDuTemps temps;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();
        readonly List<Object> aDetruire = new List<Object>();

        [SetUp]
        public void Preparer()
        {
            r = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            var objet = new GameObject("Héros qui garde");
            aDetruire.Add(objet);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            controle.Placer(AILLEURS);
            controle.UnGesteEstJuge += gestes.Add;
            Physics.SyncTransforms();
        }

        [TearDown]
        public void Ranger()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
            gestes.Clear();
            Object.DestroyImmediate(r);
            Object.DestroyImmediate(temps);
        }

        Heros Automate => controle.Automate;

        // ------------------------------- partir à la première image permise

        // L'état d'où chaque action est refusée puis permise : le milieu du coup d'une attaque pour l'attaque et la
        // spéciale (elles partent de sa récupération), le milieu d'un dash pour le dash et la parade (ils partent à sa fin).
        // Rend le temps qu'il reste jusqu'à l'état qui permet l'action.
        float MenerOuLActionEstRefusee(ActionDuHeros action)
        {
            if (action == ActionDuHeros.Attaque || action == ActionDuHeros.Speciale)
            {
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
                var a = Automate.AttaqueEnCours;
                controle.Avancer(a.elan + a.coup * 0.45f);
                Assert.That(Automate.Etat, Is.EqualTo(EtatDuHeros.Coup), "le héros n'est pas au milieu de son coup : le test ne prouve rien");
                return a.coup - Automate.TempsDansLEtat;
            }
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            controle.Avancer(r.dureeDuDash * 0.45f);
            Assert.That(Automate.Etat, Is.EqualTo(EtatDuHeros.Dash), "le héros n'est pas au milieu de son dash : le test ne prouve rien");
            return r.dureeDuDash - Automate.TempsDansLEtat;
        }

        static IEnumerable<TestCaseData> ChaqueActionGardableEtChaqueCadence()
        {
            foreach (var action in new[] { ActionDuHeros.Attaque, ActionDuHeros.Speciale, ActionDuHeros.Dash, ActionDuHeros.Parade })
                foreach (int images in CADENCES)
                    yield return new TestCaseData(action, images).SetName(action + "_GardeeA" + images + "ImagesParSeconde");
        }

        // Rouge d'abord : la pression refusée est gardée, puis part à la fin de la première image où l'état la permet, dans
        // un état neuf, et s'annonce alors. Sans appui gardé, elle serait perdue et rien ne partirait.
        [TestCaseSource(nameof(ChaqueActionGardableEtChaqueCadence))]
        public void UnePressionRefuseePartALaPremiereImagePermise(ActionDuHeros action, int images)
        {
            float dt = 1f / images;
            float reste = MenerOuLActionEstRefusee(action);
            Assert.That(reste, Is.GreaterThan(0).And.LessThan(r.FenetreDeLAppuiGarde - dt), "l'état ne finit pas dans la fenêtre : le test ne prouve rien");
            int annonces = gestes.Count;
            int numero = Automate.NumeroDAttaque;

            Assert.That(controle.Commander(action), Is.False, action + " n'est pas refusée : le test ne prouve rien");
            Assert.That(controle.Appui.Garde, Is.True, action + " refusée n'est pas gardée");
            Assert.That(controle.Appui.Action, Is.EqualTo(action));
            Assert.That(gestes, Has.Count.EqualTo(annonces), "la pression gardée s'annonce avant de partir");

            int attendue = Mathf.CeilToInt(reste / dt - 1e-3f);
            int image = 0;
            while (controle.Appui.Garde)
            {
                Assert.That(++image, Is.LessThanOrEqualTo(IMAGES_MAX), "l'appui gardé ne part ni ne se perd");
                controle.Avancer(dt);
            }
            Assert.That(image, Is.EqualTo(attendue), action + " gardée ne part pas à la première image permise, à " + images + " images/s");
            Assert.That(Automate.Etat, Is.EqualTo(CinqActionsTests.PremierEtat(action)), action + " gardée n'est pas partie");
            Assert.That(Automate.TempsDansLEtat, Is.EqualTo(0), action + " gardée part en retard sur la fin de l'image");
            Assert.That(gestes, Has.Count.EqualTo(annonces + 1), action + " partie ne s'annonce pas une fois");
            Assert.That(gestes[gestes.Count - 1].Action, Is.EqualTo(action));
            if (action == ActionDuHeros.Attaque) Assert.That(Automate.AttaqueEnCours.rang, Is.EqualTo(1), "l'attaque gardée n'enchaîne pas le coup suivant");
            if (action == ActionDuHeros.Attaque || action == ActionDuHeros.Speciale) Assert.That(Automate.NumeroDAttaque, Is.EqualTo(numero + 1));
        }

        // Rouge d'abord : pressées au début d'une parade, qui les refuse bien plus longtemps que la fenêtre, l'attaque, la
        // spéciale et une nouvelle parade sont perdues : la parade finie, rien ne part. Le dash n'est refusé que pendant un
        // dash, plus court que la fenêtre : il n'est jamais pressé trop tôt.
        [TestCase(ActionDuHeros.Attaque, 30)]
        [TestCase(ActionDuHeros.Speciale, 60)]
        [TestCase(ActionDuHeros.Parade, 144)]
        public void UnePressionTropTotEstPerdue(ActionDuHeros action, int images)
        {
            float dt = 1f / images;
            Assert.That(r.dureeDeLaParade + r.dureeDeLaRecuperationDeLaParade, Is.GreaterThan(r.FenetreDeLAppuiGarde + dt), "la parade est plus courte que la fenêtre : le test ne prouve rien");
            Assert.That(r.dureeDuDash, Is.LessThan(r.FenetreDeLAppuiGarde), "le dash dure plus que la fenêtre : un dash pressé trop tôt se perdrait");
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True);
            int annonces = gestes.Count;
            int numero = Automate.NumeroDAttaque;
            Assert.That(controle.Commander(action), Is.False);
            Assert.That(controle.Appui.Garde, Is.True);

            int perdue = 0;
            for (int image = 1; image <= IMAGES_MAX && Automate.Etat != EtatDuHeros.Libre; image++)
            {
                controle.Avancer(dt);
                if (perdue == 0 && !controle.Appui.Garde) perdue = image;
            }
            Assert.That(Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "la parade ne rend pas la main");
            // Perdu à la première image où son âge passe la fenêtre : ni avant, ni une image plus tard.
            Assert.That(perdue, Is.GreaterThan(0), "l'appui n'est jamais perdu");
            Assert.That(perdue * dt, Is.GreaterThanOrEqualTo(r.FenetreDeLAppuiGarde - 1e-4f), "l'appui est perdu avant la fin de sa fenêtre");
            Assert.That((perdue - 1) * dt, Is.LessThanOrEqualTo(r.FenetreDeLAppuiGarde + 1e-4f), "l'appui vit une image de plus que sa fenêtre");
            for (int i = 0; i < images; i++) controle.Avancer(dt);
            Assert.That(gestes, Has.Count.EqualTo(annonces), action + " pressée trop tôt est partie");
            Assert.That(Automate.NumeroDAttaque, Is.EqualTo(numero));
            Assert.That(Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));
        }

        // Une pression qui peut partir part dans l'appel, sans un pas de retard ni rien de gardé.
        [TestCase(ActionDuHeros.Attaque)]
        [TestCase(ActionDuHeros.Speciale)]
        [TestCase(ActionDuHeros.Dash)]
        [TestCase(ActionDuHeros.Parade)]
        public void UnePressionQuiPeutPartirPartDansLAppel(ActionDuHeros action)
        {
            Assert.That(controle.Commander(action), Is.True);
            Assert.That(Automate.Etat, Is.EqualTo(CinqActionsTests.PremierEtat(action)));
            Assert.That(Automate.TempsDansLEtat, Is.EqualTo(0));
            Assert.That(controle.Appui.Garde, Is.False, "une pression partie est aussi gardée");
            Assert.That(gestes, Has.Count.EqualTo(1));
        }

        // L'ultime non chargé n'est jamais gardé : chargé ensuite, il ne part pas tout seul.
        [Test]
        public void LUltimeNonChargeNEstJamaisGarde()
        {
            Assert.That(Automate.UltimePret, Is.False);
            Assert.That(controle.Commander(ActionDuHeros.Ultime), Is.False);
            Assert.That(controle.Appui.Garde, Is.False, "l'ultime non chargé est gardé");
            for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) Automate.Charger();
            controle.Avancer(r.FenetreDeLAppuiGarde / 2);
            Assert.That(Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "l'ultime pressé avant d'être chargé part une fois chargé");
            Assert.That(Automate.ChargeDeLUltime, Is.EqualTo(r.chargeMaximaleDeLUltime));
        }

        // Un seul appui attend : le dernier pressé remplace l'autre.
        [Test]
        public void SeulLeDernierAppuiPressePart()
        {
            MenerOuLActionEstRefusee(ActionDuHeros.Attaque);
            Assert.That(controle.Commander(ActionDuHeros.Speciale), Is.False);
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            Assert.That(controle.Appui.Action, Is.EqualTo(ActionDuHeros.Attaque));
            for (int i = 0; i < IMAGES_MAX && controle.Appui.Garde; i++) controle.Avancer(1f / 60);
            Assert.That(Automate.Etat, Is.EqualTo(EtatDuHeros.Elan), "le dernier appui pressé n'est pas celui qui part");
        }

        // Un dash ou une parade qui part efface l'appui gardé : l'attaque gardée ne part pas après eux.
        [TestCase(ActionDuHeros.Dash)]
        [TestCase(ActionDuHeros.Parade)]
        public void UnDashOuUneParadeQuiPartEffaceLAppuiGarde(ActionDuHeros coupure)
        {
            MenerOuLActionEstRefusee(ActionDuHeros.Attaque);
            int numero = Automate.NumeroDAttaque;
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            Assert.That(controle.Appui.Garde, Is.True);
            Assert.That(controle.Commander(coupure), Is.True);
            Assert.That(controle.Appui.Garde, Is.False, coupure + " parti n'efface pas l'appui gardé");
            for (int i = 0; i < IMAGES_MAX && Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(1f / 60);
            Assert.That(Automate.NumeroDAttaque, Is.EqualTo(numero), "l'attaque gardée est partie après " + coupure);
        }

        // La chute, la relance et les entrées coupées effacent l'appui gardé.
        [Test]
        public void LaChuteLaRelanceEtLesEntreesCoupeesEffacentLAppui()
        {
            MenerOuLActionEstRefusee(ActionDuHeros.Attaque);
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            controle.CouperLesEntrees(true);
            Assert.That(controle.Appui.Garde, Is.False, "les entrées coupées gardent l'appui");
            controle.CouperLesEntrees(false);

            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            controle.Relever(AILLEURS, Quaternion.identity);
            Assert.That(controle.Appui.Garde, Is.False, "la relance garde l'appui");

            MenerOuLActionEstRefusee(ActionDuHeros.Attaque);
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            controle.Recevoir(r.pointsDeVie);
            Assert.That(controle.Tombe, Is.True);
            Assert.That(controle.Appui.Garde, Is.False, "le héros tombé garde l'appui");
        }

        // ------------------------------- la fenêtre est une donnée

        // Rouge d'abord : la fenêtre ramenée à presque rien dans la donnée, l'attaque pressée au milieu du coup est perdue
        // avant la récupération ; une fenêtre au-dessus de son plafond est ramenée au plafond.
        [Test]
        public void UneFenetreRameneeAPresqueRienPerdLesAppuis()
        {
            r.fenetreDeLAppuiGarde = 1e-4f;
            MenerOuLActionEstRefusee(ActionDuHeros.Attaque);
            int numero = Automate.NumeroDAttaque;
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            for (int i = 0; i < 30; i++) controle.Avancer(1f / 60);
            Assert.That(controle.Appui.Garde, Is.False);
            Assert.That(Automate.NumeroDAttaque, Is.EqualTo(numero), "une fenêtre de presque rien garde encore l'attaque");
        }

        [Test]
        public void UneFenetreAuDessusDeSonPlafondEstRameneeAuPlafond()
        {
            r.fenetreDeLAppuiGarde = r.fenetreMaximaleDeLAppuiGarde * 10;
            Assert.That(r.FenetreDeLAppuiGarde, Is.EqualTo(r.fenetreMaximaleDeLAppuiGarde));
            // Pressée au début d'une parade, qui la refuse plus longtemps que le plafond : elle est perdue.
            Assert.That(r.dureeDeLaParade + r.dureeDeLaRecuperationDeLaParade, Is.GreaterThan(r.fenetreMaximaleDeLAppuiGarde));
            Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True);
            int numero = Automate.NumeroDAttaque;
            Assert.That(controle.Commander(ActionDuHeros.Attaque), Is.False);
            for (int i = 0; i < IMAGES_MAX && Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(1f / 60);
            Assert.That(Automate.NumeroDAttaque, Is.EqualTo(numero), "l'appui a vécu au-delà du plafond de la fenêtre");
        }

        // ------------------------------- le jugement de la pression

        double DureeDUnTemps => 60.0 / temps.tempo;

        void PoserLHorloge(int numero, double ecartMs) => source.TempsDsp = horloge.Depart + numero * DureeDUnTemps + ecartMs / 1000;

        // Un morceau sur une horloge audio posée par le test, et un mannequin devant le héros, à portée du coup.
        Mannequin PoserLeMorceauEtLeMannequin()
        {
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            aDetruire.Add(morceau);
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            var corps = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aDetruire.Add(corps);
            var mannequin = corps.AddComponent<Mannequin>();
            corps.transform.position = controle.transform.position + Vector3.forward * (AttaqueDuHeros.DeLaSuite(r, 0).portee * 0.8f);
            Physics.SyncTransforms();
            return mannequin;
        }

        // Rouge d'abord : le premier coup touche le mannequin ; pendant son coup, l'attaque est pressée à `ecartALaPression`
        // millisecondes du temps (gardée), puis l'horloge passe à `ecartAuDepart` avant qu'elle parte. Le deuxième coup
        // touche avec le bonus et la charge de la pression, jamais ceux de l'instant où il part.
        [TestCase(true)]
        [TestCase(false)]
        public void LAppuiGardeEstJugeALaPression(bool surLeTemps)
        {
            var mannequin = PoserLeMorceauEtLeMannequin();
            double demiTempsMs = DureeDUnTemps * 1000 / 2;
            double ecartALaPression = surLeTemps ? 0 : demiTempsMs;
            double ecartAuDepart = surLeTemps ? demiTempsMs : 0;

            PoserLHorloge(TEMPS_VISE, demiTempsMs);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            float dt = 1f / 60;
            for (int i = 0; i < IMAGES_MAX && mannequin.CoupsRecus == 0; i++) controle.Avancer(dt);
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(1), "le premier coup ne touche pas le mannequin : le test ne prouve rien");
            Assert.That(Automate.Etat, Is.EqualTo(EtatDuHeros.Coup));
            int charge = Automate.ChargeDeLUltime;

            PoserLHorloge(TEMPS_VISE + 1, ecartALaPression);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.False, "l'attaque pendant le coup n'est pas refusée : le test ne prouve rien");
            Assert.That(controle.Appui.Garde, Is.True);
            PoserLHorloge(TEMPS_VISE + 1, ecartAuDepart);
            for (int i = 0; i < IMAGES_MAX && mannequin.CoupsRecus == 1; i++) controle.Avancer(dt);
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(2), "l'attaque gardée ne touche pas le mannequin");

            var deuxieme = Automate.AttaqueEnCours;
            Assert.That(deuxieme.rang, Is.EqualTo(1));
            float attendus = surLeTemps ? deuxieme.degats * (1 + temps.bonusDeDegats) : deuxieme.degats;
            Assert.That(mannequin.DerniersDegats, Is.EqualTo(attendus).Within(1e-3), surLeTemps ? "pressée sur le temps, partie à côté : le bonus est perdu" : "pressée à côté, partie sur le temps : un bonus est gagné");
            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.EqualTo(surLeTemps), "l'annonce ne porte pas le jugement de la pression");
            Assert.That(Automate.ChargeDeLUltime - charge, Is.EqualTo(surLeTemps ? r.chargeParGesteJuste : 0), "la charge ne suit pas le jugement de la pression");
        }
    }
}
