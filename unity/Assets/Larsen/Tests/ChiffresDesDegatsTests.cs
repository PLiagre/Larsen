using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les chiffres des dégâts : chaque coup que le héros porte écrit, au-dessus de la cible touchée, les dégâts qu'elle
    // encaisse, à la taille et dans la teinte de ce coup ; chaque coup qu'il reçoit écrit « −N » au-dessus de lui. Un vrai
    // héros frappe un vrai pillard et le mannequin, sur le temps et hors du temps, sur une horloge audio que le test pose ;
    // la première salle jouée en entier avec ses dix pillards garde chaque chiffre hors des zones et de l'interface, aux
    // quatre tailles d'écran ; la durée, la montée, le nombre maximal et le décalage se prouvent sans scène. Tous les
    // chiffres viennent des réglages livrés.
    public class ChiffresDesDegatsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-420, 0, 420);
        static readonly Vector3 AILLEURS_DE_LA_SALLE = new Vector3(1300, 0, -1300);
        // Le temps du morceau où les gestes se jouent : assez loin du départ pour que rien ne tombe avant.
        const int TEMPS_VISE = 8;
        // Le pas que le test donne au héros jusqu'au coup : une fraction de la durée du premier coup.
        const int PAS_PAR_COUP = 5;
        const int PAS_MAX = 400;
        // La vie d'un pillard d'essai, en part de la sienne : il ne tombe sous aucune des suites du test.
        const int VIE_DU_PILLARD_D_ESSAI = 1000;
        const float TOLERANCE = 1e-4f;
        const float TOLERANCE_PX = 0.5f;
        static readonly (int largeur, int hauteur)[] RESOLUTIONS = { (1280, 720), (1600, 900), (1920, 1080), (1280, 800) };

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => 48000;
        }

        ReglagesDuHeros reglages;
        ReglagesDuTemps temps;
        ReglagesDeLEnnemi pillard;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        PreferencesDuTemps preferences;
        readonly List<Object> aDetruire = new List<Object>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();

        float PasDuCoup => reglages.suiteDeLAttaque[0].coup / PAS_PAR_COUP;
        double DureeDUnTemps => 60.0 / temps.tempo;

        [SetUp]
        public void Preparer()
        {
            reglages = Garder(HerosTests.ReglageLivre());
            temps = Garder(HorlogeDuMorceauTests.ReglagesLivres());
            pillard = Garder(EnnemiTests.ReglageLivre());
            pillard.pointsDeVie *= VIE_DU_PILLARD_D_ESSAI;

            var morceau = Garder(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            preferences = new PreferencesDuTemps(temps, null);
            horloge.UtiliserLesPreferences(preferences);
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);

            controle = Garder(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
            controle.reglages = reglages;
            controle.horloge = horloge;
            controle.Placer(AILLEURS + Vector3.up);
            controle.UnGesteEstJuge += gestes.Add;
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in aDetruire)
                if (objet != null) Object.DestroyImmediate(objet);
            aDetruire.Clear();
            gestes.Clear();
        }

        T Garder<T>(T objet) where T : Object
        {
            aDetruire.Add(objet);
            return objet;
        }

        // Le dernier chiffre posé par `heros` ; la preuve échoue s'il n'en a posé aucun.
        public static ChiffreALEcran Dernier(ControleDuHeros heros)
        {
            Assert.That(heros.ChiffresFabriques, Is.Not.Null, "aucun chiffre fabriqué");
            var vivants = heros.ChiffresFabriques.Chiffres.Vivants;
            Assert.That(vivants, Is.Not.Empty, "aucun chiffre vivant");
            return vivants[vivants.Count - 1];
        }

        // Pose l'horloge audio pile sur le temps visé, ou au demi-temps qui suit : hors de toute fenêtre.
        void PoserLHorloge(bool surLeTemps) =>
            source.TempsDsp = horloge.Depart + TEMPS_VISE * DureeDUnTemps + (surLeTemps ? 0 : DureeDUnTemps / 2);

        // Un pillard (ses réglages livrés, une vie qui ne s'épuise pas) ou le mannequin, à mi-portée du coup, à droite du héros.
        Cible PoserLaCible(bool mannequin)
        {
            Cible cible;
            if (mannequin)
            {
                var corps = Garder(GameObject.CreatePrimitive(PrimitiveType.Cylinder));
                corps.name = "Mannequin d'essai";
                var m = corps.AddComponent<Mannequin>();
                m.reglages = reglages;
                cible = m;
                corps.transform.position = controle.transform.position + Vector3.right * (reglages.suiteDeLAttaque[0].portee * 0.8f);
            }
            else
            {
                var corps = Garder(new GameObject("Pillard d'essai"));
                corps.AddComponent<MeshFilter>();
                corps.AddComponent<MeshRenderer>();
                var ennemi = corps.AddComponent<ControleDeLEnnemi>();
                ennemi.reglages = pillard;
                ennemi.heros = controle;
                ennemi.CorpsDeLEnnemi.enabled = false;
                ennemi.transform.position = controle.transform.position + Vector3.right * (reglages.suiteDeLAttaque[0].portee * 0.8f);
                ennemi.CorpsDeLEnnemi.enabled = true;
                cible = ennemi;
            }
            Physics.SyncTransforms();
            Assert.That(cible.Touchable, Is.True, "la cible d'essai ne se touche pas : la preuve ne porte sur rien");
            return cible;
        }

        Vector2 Vers(Cible cible)
        {
            var vers = cible.transform.position - controle.transform.position;
            return new Vector2(vers.x, vers.z);
        }

        // Presse `action` vers la cible et avance jusqu'à ce que le coup la touche, puis jusqu'à sa récupération : rend le
        // chiffre que ce coup a posé.
        ChiffreALEcran Toucher(Cible cible, ActionDuHeros action)
        {
            int portes = controle.CoupsPortes;
            Assert.That(controle.Commander(action, Vers(cible)), Is.True, action + " est refusé");
            for (int pas = 0; controle.CoupsPortes == portes; pas++)
            {
                Assert.That(pas, Is.LessThan(PAS_MAX), action + " ne touche pas la cible");
                controle.Avancer(PasDuCoup);
            }
            Assert.That(controle.CoupsPortes, Is.EqualTo(portes + 1), action + " touche plus d'une fois");
            var chiffre = Dernier(controle);
            for (int pas = 0; pas < PAS_MAX && Coupant(controle.Automate.Etat); pas++) controle.Avancer(PasDuCoup);
            return chiffre;
        }

        // L'élan ou le coup d'une attaque, d'une spéciale ou d'un ultime : une pression d'attaque y serait refusée.
        static bool Coupant(EtatDuHeros etat) =>
            etat == EtatDuHeros.Elan || etat == EtatDuHeros.Coup || etat == EtatDuHeros.ElanDeLaSpeciale || etat == EtatDuHeros.CoupDeLaSpeciale
            || etat == EtatDuHeros.ElanDeLUltime || etat == EtatDuHeros.CoupDeLUltime;

        // Un chiffre relevé, et ce que les données donnent à son coup.
        sealed class Releve
        {
            public string quoi;
            public object cible;
            public float degats;
            public float echelle;
            public bool dore;
            public bool surLeTempsAttendu;
            public bool surLeTempsJuge;
            public ChiffreALEcran chiffre;
        }

        // Les fautes d'un relevé de chiffres : un chiffre dont le texte, la taille, la teinte ou la cible ne sont pas ceux
        // que les données donnent à son coup, ou un coup qui n'a pas été jugé comme le test le voulait. Aucun chiffre relevé
        // ne prouve rien : c'est une faute.
        static List<string> Fautes(IReadOnlyList<Releve> releves, ReglagesDuHeros r, float bonus)
        {
            var fautes = new List<string>();
            if (releves == null || releves.Count == 0)
            {
                fautes.Add("aucun chiffre relevé : la preuve ne porte sur rien");
                return fautes;
            }
            foreach (var releve in releves)
            {
                float attendus = releve.surLeTempsAttendu ? releve.degats * (1 + bonus) : releve.degats;
                string texte = Mathf.RoundToInt(attendus).ToString();
                int taille = Mathf.RoundToInt(Mathf.Min(r.tailleDuChiffre, r.tailleMaximaleDuChiffre) * Mathf.Min(releve.echelle, r.echelleMaximaleDuChiffre));
                var couleur = releve.dore ? r.couleurDuChiffreDore : r.couleurDuChiffre;
                if (releve.surLeTempsJuge != releve.surLeTempsAttendu)
                    fautes.Add(releve.quoi + " : la pression n'a pas été jugée " + (releve.surLeTempsAttendu ? "sur" : "hors du") + " temps");
                if (releve.chiffre == null) { fautes.Add(releve.quoi + " : aucun chiffre"); continue; }
                if (releve.chiffre.texte != texte) fautes.Add(releve.quoi + " : le chiffre dit « " + releve.chiffre.texte + " » au lieu de « " + texte + " »");
                if (releve.chiffre.taille != taille) fautes.Add(releve.quoi + " : le chiffre fait " + releve.chiffre.taille + " points au lieu de " + taille);
                if (releve.chiffre.couleur != couleur) fautes.Add(releve.quoi + " : le chiffre est " + releve.chiffre.couleur + " au lieu de " + couleur);
                if (!ReferenceEquals(releve.chiffre.cible, releve.cible)) fautes.Add(releve.quoi + " : le chiffre n'est pas posé sur la cible touchée");
            }
            return fautes;
        }

        // Les quatre suites du test sur une cible neuve, la pression sur le temps ou hors du temps : les trois coups de la
        // suite, le coup de dash, la spéciale, l'ultime chargé. Le héros est relevé entre deux suites.
        List<Releve> FrapperChaqueCoup(bool mannequin, bool surLeTemps)
        {
            var releves = new List<Releve>();
            string ou = (mannequin ? "le mannequin" : "le pillard") + (surLeTemps ? ", sur le temps" : ", hors du temps");
            var depart = controle.transform.position;

            void Noter(Cible c, string quoi, CoupDeLaSuite coup, ChiffreALEcran chiffre) =>
                releves.Add(new Releve
                {
                    quoi = quoi + " sur " + ou, cible = c, degats = coup.degats, echelle = coup.echelleDuChiffre, dore = coup.chiffreDore,
                    surLeTempsAttendu = surLeTemps, surLeTempsJuge = gestes[gestes.Count - 1].SurLeTemps, chiffre = chiffre,
                });

            // Les trois coups de la suite, chacun pressé à la récupération du précédent.
            controle.Relever(depart, Quaternion.identity);
            var cible = PoserLaCible(mannequin);
            PoserLHorloge(surLeTemps);
            for (int rang = 0; rang < reglages.suiteDeLAttaque.Length; rang++)
            {
                var chiffre = Toucher(cible, ActionDuHeros.Attaque);
                Assert.That(controle.Automate.AttaqueEnCours.rang, Is.EqualTo(rang), "la pression ne lance pas le coup " + (rang + 1));
                Noter(cible, "le coup " + (rang + 1), reglages.suiteDeLAttaque[rang], chiffre);
            }
            Object.DestroyImmediate(cible.gameObject);

            // Le coup de dash : l'attaque pressée pendant le dash.
            controle.Relever(depart, Quaternion.identity);
            cible = PoserLaCible(mannequin);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
            var duDash = Toucher(cible, ActionDuHeros.Attaque);
            Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque pressée pendant le dash n'est pas le coup de dash");
            Noter(cible, "le coup de dash", reglages.coupDeDash, duDash);
            Object.DestroyImmediate(cible.gameObject);

            // La spéciale.
            controle.Relever(depart, Quaternion.identity);
            cible = PoserLaCible(mannequin);
            var speciale = Toucher(cible, ActionDuHeros.Speciale);
            releves.Add(new Releve
            {
                quoi = "la spéciale sur " + ou, cible = cible, degats = reglages.degatsDeLaSpeciale, echelle = reglages.echelleDuChiffreDeLaSpeciale,
                dore = reglages.chiffreDeLaSpecialeDore, surLeTempsAttendu = surLeTemps, surLeTempsJuge = gestes[gestes.Count - 1].SurLeTemps, chiffre = speciale,
            });
            Object.DestroyImmediate(cible.gameObject);

            // L'ultime, la jauge chargée à plein.
            controle.Relever(depart, Quaternion.identity);
            cible = PoserLaCible(mannequin);
            for (int i = 0; i < PAS_MAX && !controle.Automate.UltimePret; i++) controle.Automate.Charger();
            Assert.That(controle.Automate.UltimePret, Is.True, "la jauge de l'ultime ne se remplit pas");
            var ultime = Toucher(cible, ActionDuHeros.Ultime);
            releves.Add(new Releve
            {
                quoi = "l'ultime sur " + ou, cible = cible, degats = reglages.degatsDeLUltime, echelle = reglages.echelleDuChiffreDeLUltime,
                dore = reglages.chiffreDeLUltimeDore, surLeTempsAttendu = surLeTemps, surLeTempsJuge = gestes[gestes.Count - 1].SurLeTemps, chiffre = ultime,
            });
            Object.DestroyImmediate(cible.gameObject);
            controle.Relever(depart, Quaternion.identity);
            return releves;
        }

        // ------------------------------- chaque coup écrit ce que les données lui donnent

        // Rouge d'abord : sur un pillard et sur le mannequin, sur le temps et hors du temps, chaque coup de la suite, le coup
        // de dash, la spéciale et l'ultime écrivent leurs dégâts (bonus du temps compris), à leur taille et dans leur teinte.
        [TestCase(false, TestName = "ChaqueCoupEcritSesDegatsSurUnPillard")]
        [TestCase(true, TestName = "ChaqueCoupEcritSesDegatsSurLeMannequin")]
        public void ChaqueCoupEcritSesDegats(bool mannequin)
        {
            var releves = new List<Releve>();
            foreach (bool surLeTemps in new[] { false, true }) releves.AddRange(FrapperChaqueCoup(mannequin, surLeTemps));
            int coups = (reglages.suiteDeLAttaque.Length + 3) * 2;
            Assert.That(releves, Has.Count.EqualTo(coups), "le relevé n'a pas un chiffre par coup, sur le temps et hors du temps");
            var fautes = Fautes(releves, reglages, temps.bonusDeDegats);
            Assert.That(fautes, Is.Empty, string.Join("\n", fautes));
            TestContext.WriteLine(string.Join(", ", releves.Select(r => r.quoi + " : " + r.chiffre.texte)));
        }

        // Avec les réglages livrés, la démo : « 15 », « 15 », un « 30 » doré plus gros, puis au sortir d'un dash un « 20 » doré,
        // hors du temps ; sur le temps, « 22 », « 22 », « 45 », « 30 ».
        [Test]
        public void SurLeMannequinLaSuiteEcrit15Puis15Puis30DoreEtLeCoupDeDash20Dore()
        {
            var hors = FrapperChaqueCoup(true, false);
            Assert.That(hors.Take(4).Select(r => r.chiffre.texte), Is.EqualTo(new[] { "15", "15", "30", "20" }));
            Assert.That(hors.Take(4).Select(r => r.chiffre.couleur == reglages.couleurDuChiffreDore), Is.EqualTo(new[] { false, false, true, true }));
            Assert.That(hors[2].chiffre.taille, Is.GreaterThan(hors[0].chiffre.taille), "le troisième coup n'écrit pas plus gros");
            Assert.That(hors[3].chiffre.taille, Is.GreaterThan(hors[0].chiffre.taille), "le coup de dash n'écrit pas plus gros");
            Assert.That(hors[3].chiffre.taille, Is.LessThan(hors[2].chiffre.taille), "le coup de dash écrit aussi gros que le troisième");
            var sur = FrapperChaqueCoup(true, true);
            Assert.That(sur.Take(4).Select(r => r.chiffre.texte), Is.EqualTo(new[] { "22", "22", "45", "30" }));
        }

        // Le contrôle sait échouer : un relevé vide, un chiffre faux, une teinte fausse, un jugement manqué sont vus.
        [Test]
        public void UnReleveVideOuFauxEstVu()
        {
            Assert.That(Fautes(new List<Releve>(), reglages, temps.bonusDeDegats), Is.Not.Empty, "un relevé vide passe");
            var cible = new object();
            Releve Juste() => new Releve
            {
                quoi = "essai", cible = cible, degats = 15, echelle = 1, dore = false, surLeTempsAttendu = false, surLeTempsJuge = false,
                chiffre = new ChiffreALEcran(cible, Vector3.zero, "15", Mathf.RoundToInt(reglages.tailleDuChiffre), reglages.couleurDuChiffre, 0),
            };
            Assert.That(Fautes(new List<Releve> { Juste() }, reglages, temps.bonusDeDegats), Is.Empty, "un chiffre juste est vu faux");
            var faux = Juste();
            faux.chiffre = new ChiffreALEcran(cible, Vector3.zero, "16", faux.chiffre.taille, faux.chiffre.couleur, 0);
            Assert.That(Fautes(new List<Releve> { faux }, reglages, temps.bonusDeDegats), Is.Not.Empty, "un chiffre faux passe");
            var dore = Juste();
            dore.dore = true;
            Assert.That(Fautes(new List<Releve> { dore }, reglages, temps.bonusDeDegats), Is.Not.Empty, "un chiffre blanc pour un coup doré passe");
            var juge = Juste();
            juge.surLeTempsJuge = true;
            Assert.That(Fautes(new List<Releve> { juge }, reglages, temps.bonusDeDegats), Is.Not.Empty, "un jugement manqué passe");
        }

        // ------------------------------- les coups reçus

        // Un coup reçu écrit les points perdus fois `valeurDUnPointDeVie`, au-dessus du héros, en rouge clair, lus dans les
        // dégâts du pillard et du lourd ; le dernier n'écrit que ce qu'il reste à perdre. Le héros encaisse autant de coups
        // qu'avant : la vie et les dégâts restent en points entiers.
        [TestCase("contact", 5)]
        [TestCase("lourd", 3)]
        public void UnCoupRecuEcritLesPointsPerdusFoisLaValeurDUnPoint(string type, int coupsPourTomber)
        {
            var ennemi = Garder(TroisEnnemisTests.ReglageLivre(type));
            Assert.That(reglages.valeurDUnPointDeVie, Is.GreaterThan(1), "un point de vie vaut 1 à l'écran : un « −1 » ne dit rien");
            int recus = 0;
            var textes = new List<string>();
            while (!controle.Tombe)
            {
                Assert.That(recus, Is.LessThan(reglages.pointsDeVie + 1), "le héros ne tombe pas");
                int avant = controle.PointsDeVie;
                controle.Recevoir(ennemi.degatsDuCoup, ennemi.nomALEcran);
                recus++;
                var chiffre = Dernier(controle);
                int perdus = avant - controle.PointsDeVie;
                textes.Add(chiffre.texte);
                Assert.That(chiffre.texte, Is.EqualTo("−" + perdus * reglages.valeurDUnPointDeVie), "le coup " + recus + " du " + type);
                Assert.That(chiffre.couleur, Is.EqualTo(reglages.couleurDuChiffreRecu));
                Assert.That(chiffre.cible, Is.SameAs(controle), "le chiffre reçu n'est pas posé sur le héros");
            }
            Assert.That(recus, Is.EqualTo(Mathf.CeilToInt((float)reglages.pointsDeVie / ennemi.degatsDuCoup)), "le héros n'encaisse pas le nombre de coups que sa vie et les dégâts disent");
            Assert.That(recus, Is.EqualTo(coupsPourTomber), "le héros n'encaisse plus le même nombre de coups qu'avant");
            TestContext.WriteLine(type + " : " + string.Join(", ", textes));
        }

        // ------------------------------- cachés, ils ne s'écrivent pas

        // Les chiffres posés depuis que le héros les a préparés.
        long ChiffresPoses => controle.ChiffresFabriques != null ? controle.ChiffresFabriques.Chiffres.Poses : 0;

        // Les chiffres sont préparés avec le héros, cachés ou non : cachés, un coup porté et un coup reçu n'en posent aucun.
        [Test]
        public void ChiffresCachesAucunNEstEcrit()
        {
            controle.PreparerLesChiffres();
            preferences.ChiffresAffiches = false;
            var cible = PoserLaCible(true);
            PoserLHorloge(false);
            int portes = controle.CoupsPortes;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vers(cible)), Is.True);
            for (int pas = 0; pas < PAS_MAX && controle.CoupsPortes == portes; pas++) controle.Avancer(PasDuCoup);
            Assert.That(controle.CoupsPortes, Is.EqualTo(portes + 1), "le coup ne touche pas : la preuve ne porte sur rien");
            controle.Recevoir(pillard.degatsDuCoup);
            Assert.That(ChiffresPoses, Is.Zero, "chiffres cachés, un chiffre est posé");

            // Rouge : affichés, le même coup en pose un.
            preferences.ChiffresAffiches = true;
            controle.Recevoir(pillard.degatsDuCoup);
            Assert.That(ChiffresPoses, Is.EqualTo(1), "chiffres affichés, rien n'est posé : la preuve ne sait pas échouer");
        }

        // Le réglage se fait par la pause elle-même, pas en écrivant la préférence : la ligne de l'écran du temps cache les
        // chiffres, puis un coup porté et un coup reçu n'en posent aucun ; rouvrir la ligne les affiche et le même coup en
        // pose un.
        [Test]
        public void LaLigneDeLaPauseCacheLesChiffresDuHeros()
        {
            controle.PreparerLesChiffres();
            var ecran = Garder(new GameObject("Pause d'essai")).AddComponent<EcranDuTemps>();
            ecran.horloge = horloge;
            ecran.heros = controle;
            ecran.Ouvrir();
            ecran.Choisir(LigneDeLEcran.ChiffresDesDegats);
            Assert.That(preferences.ChiffresAffiches, Is.True, "les chiffres sont cachés au départ : la preuve ne porte sur rien");
            ecran.Gauche();
            Assert.That(preferences.ChiffresAffiches, Is.False, "la ligne de la pause ne cache pas les chiffres");
            Assert.That(controle.ChiffresAffiches, Is.False, "le héros ne lit pas le réglage de la pause");
            ecran.Fermer();

            var cible = PoserLaCible(true);
            PoserLHorloge(false);
            int portes = controle.CoupsPortes;
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vers(cible)), Is.True);
            for (int pas = 0; pas < PAS_MAX && controle.CoupsPortes == portes; pas++) controle.Avancer(PasDuCoup);
            Assert.That(controle.CoupsPortes, Is.EqualTo(portes + 1), "le coup ne touche pas : la preuve ne porte sur rien");
            controle.Recevoir(pillard.degatsDuCoup);
            Assert.That(ChiffresPoses, Is.Zero, "chiffres cachés par la pause, un chiffre est posé");

            // Rouge : la même ligne les affiche, et le même coup reçu en pose un.
            ecran.Ouvrir();
            ecran.Choisir(LigneDeLEcran.ChiffresDesDegats);
            ecran.Droite();
            ecran.Fermer();
            controle.Recevoir(pillard.degatsDuCoup);
            Assert.That(ChiffresPoses, Is.EqualTo(1), "chiffres affichés par la pause, rien n'est posé : la preuve ne sait pas échouer");
        }

        // Des chiffres vivants s'effacent à la pose qui suit le réglage qui les cache.
        [Test]
        public void CacherLesChiffresEffaceCeuxQuiVivent()
        {
            controle.Recevoir(pillard.degatsDuCoup);
            var chiffres = controle.ChiffresFabriques;
            Assert.That(chiffres.Chiffres.Vivants, Is.Not.Empty);
            var vue = Garder(new GameObject("Caméra d'essai", typeof(Camera))).GetComponent<Camera>();
            vue.transform.position = controle.transform.position + new Vector3(0, 15, -15);
            vue.transform.LookAt(controle.transform.position);
            preferences.ChiffresAffiches = false;
            chiffres.Placer(vue, 1600, 900);
            Assert.That(chiffres.Chiffres.Vivants, Is.Empty, "cachés, les chiffres vivants restent");
            Assert.That(chiffres.Textes.Where(t => t.enabled), Is.Empty, "cachés, un texte reste allumé");
        }

        // ------------------------------- la toile

        // La toile est fabriquée avec le héros, avant tout coup : fabriquée au premier chiffre, elle coûtait une image longue
        // au premier coup porté en combat.
        [Test]
        public void LaToileEstFabriqueeAvecLeHerosSousLaPauseSansEntree()
        {
            controle.PreparerLesChiffres();
            var chiffres = controle.ChiffresFabriques;
            Assert.That(chiffres, Is.Not.Null, "le héros ne prépare pas ses chiffres");
            var toile = chiffres.Toile;
            Assert.That(toile, Is.Not.Null, "le héros prépare ses chiffres sans toile");
            Assert.That(chiffres.Chiffres.Poses, Is.Zero, "un chiffre est posé avant le premier coup");
            controle.Recevoir(pillard.degatsDuCoup);
            Assert.That(chiffres.Toile, Is.SameAs(toile), "le premier chiffre fabrique une autre toile");
            controle.Recevoir(pillard.degatsDuCoup);
            Assert.That(chiffres.Toile, Is.SameAs(toile), "un deuxième chiffre fabrique une autre toile");
            Assert.That(controle.GetComponentsInChildren<Canvas>(true), Is.Empty, "la toile est sous le héros");
            Assert.That(chiffres.transform.parent, Is.Null, "les chiffres sont sous un autre objet");
            Assert.That(chiffres.gameObject.scene, Is.EqualTo(controle.gameObject.scene), "les chiffres ne sont pas dans la scène du héros");
            Assert.That(toile.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(toile.sortingOrder, Is.LessThan(EcranDuTemps.ORDRE_DE_LA_TOILE), "la toile passe par-dessus la pause");
            Assert.That(toile.GetComponent<GraphicRaycaster>(), Is.Null, "la toile reçoit des entrées");

            var vue = Garder(new GameObject("Caméra d'essai", typeof(Camera))).GetComponent<Camera>();
            vue.transform.position = controle.transform.position + new Vector3(0, 15, -15);
            vue.transform.LookAt(controle.transform.position);
            chiffres.Placer(vue, 1600, 900);
            var graphiques = toile.GetComponentsInChildren<Graphic>(true);
            Assert.That(graphiques, Is.Not.Empty, "aucun graphique : la preuve ne porte sur rien");
            foreach (var graphique in graphiques) Assert.That(graphique.raycastTarget, Is.False, graphique.name + " reçoit des entrées");
            Assert.That(chiffres.Textes.Count(t => t.enabled), Is.EqualTo(2), "les deux chiffres ne s'écrivent pas");
            var texte = chiffres.Textes[0];
            Assert.That(texte.text, Is.EqualTo(chiffres.Chiffres.Vivants[0].texte));
            Assert.That(texte.color, Is.EqualTo(reglages.couleurDuChiffreRecu), "un chiffre neuf n'a pas sa couleur pleine");
            Assert.That(texte.GetComponent<Outline>().effectColor, Is.EqualTo(reglages.couleurDuContourDuChiffre), "le contour n'a pas sa couleur");
        }

        // Préparés, les `chiffresMaximaux` textes sont là avant tout coup, et les glyphes des chiffres à chaque taille d'un
        // coup ; écrire autant de chiffres que le maximum, puis un de plus, ne fabrique aucun texte : les mêmes textes les
        // écrivent.
        [Test]
        public void UnChiffreQuiSEcritNeFabriqueAucunTexte()
        {
            controle.PreparerLesChiffres();
            var chiffres = controle.ChiffresFabriques;
            int maximaux = reglages.chiffresMaximaux;
            Assert.That(maximaux, Is.GreaterThan(1), "un seul chiffre au plus : la preuve ne porte sur rien");
            Assert.That(chiffres.Textes, Has.Count.EqualTo(maximaux), "les textes ne sont pas fabriqués d'avance");
            var prepares = chiffres.Textes.ToList();
            var police = prepares[0].font;
            Assert.That(police, Is.Not.Null, "un texte préparé n'a pas de police");
            var tailles = ChiffresDesDegats.TaillesDesChiffres(reglages);
            Assert.That(tailles, Is.Not.Empty, "aucune taille de chiffre : la preuve ne porte sur rien");
            foreach (int taille in tailles)
                foreach (char c in "0123456789−")
                    Assert.That(police.GetCharacterInfo(c, out _, taille, FontStyle.Bold), Is.True, "le glyphe « " + c + " » n'est pas préparé à la taille " + taille);

            var vue = Garder(new GameObject("Caméra d'essai", typeof(Camera))).GetComponent<Camera>();
            vue.transform.position = controle.transform.position + new Vector3(0, 15, -15);
            vue.transform.LookAt(controle.transform.position);
            for (int i = 0; i <= maximaux; i++)
            {
                Assert.That(chiffres.Recevoir(1), Is.Not.Null, "le chiffre " + (i + 1) + " ne se pose pas");
                chiffres.Placer(vue, 1600, 900);
                Assert.That(chiffres.Textes, Is.EqualTo(prepares), "le chiffre " + (i + 1) + " fabrique un texte");
            }
            Assert.That(chiffres.Chiffres.Vivants, Has.Count.EqualTo(maximaux), "les chiffres écrits ne remplissent pas les textes : la preuve ne porte sur rien");
            Assert.That(chiffres.Toile.GetComponentsInChildren<Text>(true), Has.Length.EqualTo(maximaux), "un texte de plus est sous la toile");
        }

        // Les tailles préparées sont celles que les coups prennent : chaque coup de la suite, le dash, la spéciale, l'ultime
        // et un coup reçu, sans doublon.
        [Test]
        public void LesTaillesDesChiffresSontCellesDesCoups()
        {
            var tailles = ChiffresDesDegats.TaillesDesChiffres(reglages);
            var echelles = reglages.suiteDeLAttaque.Select(c => c.echelleDuChiffre)
                .Concat(new[] { reglages.coupDeDash.echelleDuChiffre, reglages.echelleDuChiffreDeLaSpeciale, reglages.echelleDuChiffreDeLUltime, 1f });
            var chiffres = new ChiffresALEcran(reglages);
            foreach (float echelle in echelles)
            {
                int taille = chiffres.Ajouter("cible", Vector3.zero, "15", echelle, reglages.couleurDuChiffre).taille;
                Assert.That(tailles, Does.Contain(taille), "la taille " + taille + " d'un coup d'échelle " + echelle + " n'est pas préparée");
            }
            Assert.That(tailles, Is.Unique);
        }

        // Rien ne gêne : le chiffre neuf s'écrit au point projeté de son départ, `hauteurDuChiffre` au-dessus de la tête.
        [Test]
        public void UnChiffreLibreSEcritAuDessusDeLaTete()
        {
            var cible = PoserLaCible(true);
            PoserLHorloge(false);
            var chiffre = Toucher(cible, ActionDuHeros.Attaque);
            float tete = cible.Corps.bounds.max.y;
            Assert.That(chiffre.depart.y, Is.EqualTo(tete + reglages.hauteurDuChiffre).Within(TOLERANCE), "le chiffre ne part pas au-dessus de la tête");
            var vue = Garder(new GameObject("Caméra d'essai", typeof(Camera))).GetComponent<Camera>();
            vue.transform.position = chiffre.depart + new Vector3(0, 10, -10);
            vue.transform.LookAt(chiffre.depart);
            var chiffres = controle.ChiffresFabriques;
            chiffres.Placer(vue, 1600, 900);
            var attendu = PanneauDesCommandes.PointALEcran(vue, 1600, 900, chiffre.depart);
            Assert.That(chiffre.Montre, Is.True, "le chiffre libre ne s'écrit pas");
            Assert.That(Vector2.Distance(chiffre.Rectangle.center, attendu), Is.LessThan(TOLERANCE_PX), "le chiffre libre n'est pas à son point");
            Assert.That(chiffres.Textes[0].rectTransform.anchoredPosition, Is.EqualTo(chiffre.Rectangle.center));
        }

        // ------------------------------- sans scène : la durée, la montée, le nombre, le décalage, la place

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void UnChiffreADisparuApresSaDuree(int imagesParSeconde)
        {
            var chiffres = new ChiffresALEcran(reglages);
            var chiffre = chiffres.Ajouter("cible", Vector3.zero, "15", 1, reglages.couleurDuChiffre);
            float image = 1f / imagesParSeconde;
            float duree = reglages.DureeDuChiffre;
            int avant = Mathf.FloorToInt(duree * imagesParSeconde) - 1;
            for (int i = 0; i < avant; i++) chiffres.Avancer(image);
            Assert.That(chiffres.Vivants, Does.Contain(chiffre), "à " + imagesParSeconde + " images par seconde, le chiffre disparaît avant sa durée");
            int apres = Mathf.CeilToInt(duree * imagesParSeconde) + 1;
            for (int i = avant; i < apres; i++) chiffres.Avancer(image);
            Assert.That(chiffres.Vivants, Is.Empty, "à " + imagesParSeconde + " images par seconde, le chiffre vit après sa durée");
        }

        [Test]
        public void UnChiffreMonteEtSEffaceSurLaSecondeMoitie()
        {
            var chiffres = new ChiffresALEcran(reglages);
            var depart = new Vector3(1, 2, 3);
            var chiffre = chiffres.Ajouter("cible", depart, "15", 1, reglages.couleurDuChiffre);
            float duree = reglages.DureeDuChiffre;
            Assert.That(chiffres.Opacite(chiffre), Is.EqualTo(1));
            Assert.That(chiffres.PointDuMonde(chiffre), Is.EqualTo(depart));
            chiffres.Avancer(duree / 2);
            Assert.That(chiffres.Opacite(chiffre), Is.EqualTo(1).Within(TOLERANCE), "le chiffre s'efface dès la première moitié");
            Assert.That(chiffres.PointDuMonde(chiffre).y, Is.EqualTo(depart.y + reglages.MonteeDuChiffre / 2).Within(TOLERANCE));
            chiffres.Avancer(duree / 4);
            Assert.That(chiffres.Opacite(chiffre), Is.EqualTo(0.5f).Within(TOLERANCE), "à trois quarts de sa durée, le chiffre n'est pas à moitié effacé");
            Assert.That(chiffres.PointDuMonde(chiffre).y, Is.EqualTo(depart.y + reglages.MonteeDuChiffre * 3 / 4).Within(TOLERANCE));
            Assert.That(reglages.DureeDuChiffre, Is.LessThan(1), "un chiffre vit une seconde ou plus");
        }

        [Test]
        public void JamaisPlusDeVingtQuatreChiffresLePlusAncienCedeSaPlace()
        {
            Assert.That(reglages.chiffresMaximaux, Is.EqualTo(24));
            var chiffres = new ChiffresALEcran(reglages);
            int poses = reglages.chiffresMaximaux + 6;
            for (int i = 0; i < poses; i++)
            {
                chiffres.Ajouter("cible " + i, Vector3.zero, i.ToString(), 1, reglages.couleurDuChiffre);
                Assert.That(chiffres.Vivants.Count, Is.LessThanOrEqualTo(reglages.chiffresMaximaux));
            }
            Assert.That(chiffres.Vivants, Has.Count.EqualTo(reglages.chiffresMaximaux));
            Assert.That(chiffres.Vivants[0].texte, Is.EqualTo((poses - reglages.chiffresMaximaux).ToString()), "ce n'est pas le plus ancien qui a cédé sa place");
            Assert.That(chiffres.Vivants[chiffres.Vivants.Count - 1].texte, Is.EqualTo((poses - 1).ToString()));
        }

        [Test]
        public void DeuxChiffresDeSuiteSurLaMemeCibleSecartentDeCoteSansHasard()
        {
            float pas = reglages.decalageDeCoteDuChiffre;
            Assert.That(pas, Is.GreaterThan(0));
            Assert.That(new[] { 0, 1, 2, 3, 4 }.Select(k => ChiffresALEcran.Decalage(k, pas)), Is.EqualTo(new[] { 0, pas, -pas, pas + pas, -pas - pas }));
            var chiffres = new ChiffresALEcran(reglages);
            var a = chiffres.Ajouter("a", Vector3.zero, "1", 1, reglages.couleurDuChiffre);
            var a2 = chiffres.Ajouter("a", Vector3.zero, "2", 1, reglages.couleurDuChiffre);
            var b = chiffres.Ajouter("b", Vector3.zero, "3", 1, reglages.couleurDuChiffre);
            var a3 = chiffres.Ajouter("a", Vector3.zero, "4", 1, reglages.couleurDuChiffre);
            Assert.That(new[] { a.decalage, a2.decalage, b.decalage, a3.decalage }, Is.EqualTo(new[] { 0, pas, 0, -pas }));
            // Le premier passé, le suivant sur la même cible repart du milieu.
            chiffres.Vider();
            Assert.That(chiffres.Ajouter("a", Vector3.zero, "5", 1, reglages.couleurDuChiffre).decalage, Is.EqualTo(0));
        }

        [Test]
        public void LaPlaceEstLaVoulueOuLaPlusProcheLibreAQuatreVingtsPixelsAuPlusOuAucune()
        {
            var proches = new List<Rect>();
            var taille = new Vector2(40, 30);
            var voulu = new Vector2(800, 450);
            float max = reglages.deplacementMaximalDuChiffre;
            Assert.That(ChiffresALEcran.Placer(voulu, taille, 1600, 900, new List<Rect>(), max, proches, out var libre), Is.True);
            Assert.That(libre.center, Is.EqualTo(voulu));

            var zone = new Rect(780, 440, 60, 40);
            Assert.That(ChiffresALEcran.Placer(voulu, taille, 1600, 900, new[] { zone }, max, proches, out var ecarte), Is.True, "un chiffre près d'une zone ne trouve aucune place");
            Assert.That(Mannequin.Coupe(ecarte, new[] { zone }), Is.False, "le chiffre coupe la zone");
            Assert.That(Vector2.Distance(ecarte.center, voulu), Is.GreaterThan(0).And.LessThanOrEqualTo(max));

            var grande = new Rect(voulu - Vector2.one * (max + taille.x), Vector2.one * (max + taille.x) * 2);
            Assert.That(ChiffresALEcran.Placer(voulu, taille, 1600, 900, new[] { grande }, max, proches, out _), Is.False, "un chiffre au milieu d'une grande zone s'écrit quand même");
            Assert.That(ChiffresALEcran.Placer(new Vector2(-500, 450), taille, 1600, 900, new List<Rect>(), max, proches, out _), Is.False, "un chiffre loin hors de l'écran s'écrit au bord");
        }

        // ------------------------------- la première salle, dix pillards, quatre écrans

        // Les rectangles de l'interface de l'essai, chacun de la fonction de son écran : les deux jauges, la rangée du combo,
        // le bandeau et le rappel de la pause.
        static List<Rect> Interface(ControleDuHeros heros, HorlogeDuMorceau horloge, int largeur, int hauteur)
        {
            var r = heros.reglages;
            Assert.That(horloge.couches, Is.Not.Null, "le morceau de l'essai n'a pas de couches : la rangée du combo manquerait");
            var liste = new List<Rect>
            {
                JaugeDeVie.Rectangle(r, hauteur),
                JaugeDeLUltime.Rectangle(r, hauteur),
                CompteurDuCombo.RectangleDeLaRangee(r, horloge.couches, hauteur),
                BandeauDeLArene.Rectangle(r, largeur, hauteur),
                PanneauDesCommandes.RectangleDuRappel(r),
            };
            foreach (var rect in liste) Assert.That(rect.width > 0 && rect.height > 0, Is.True, "un rectangle de l'interface est vide : " + rect);
            return liste;
        }

        // Le rectangle à l'écran du disque d'une zone visible : celui de trente-deux points de son bord, à sa hauteur.
        static Rect ZoneALEcran(Camera camera, int largeur, int hauteur, ControleDeLEnnemi ennemi)
        {
            var r = ennemi.reglages;
            Assert.That(r.formeDeLaZone, Is.EqualTo(FormeDeLaZone.Disque), "la première salle a une zone qui n'est pas un disque : le contrôle ne sait pas la projeter");
            var centre = ennemi.Zone.transform.position + Vector3.up * r.hauteurDeLaZone;
            var bas = Vector2.positiveInfinity;
            var haut = Vector2.negativeInfinity;
            const int POINTS = 32;
            for (int i = 0; i < POINTS; i++)
            {
                float angle = i * Mathf.PI * 2 / POINTS;
                var ecran = PanneauDesCommandes.PointALEcran(camera, largeur, hauteur, centre + new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * r.rayonDeLaZone);
                bas = Vector2.Min(bas, ecran);
                haut = Vector2.Max(haut, ecran);
            }
            return Rect.MinMaxRect(bas.x, bas.y, haut.x, haut.y);
        }

        const double TEMPS_DE_L_ENTREE = 8.5;
        const int TEMPS_MAX = 300;
        const int TEMPS_ENTRE_DEUX_CHUTES = 2;
        const int TEMPS_ENTRE_DEUX_COUPS_RECUS = 4;

        // Rouge d'abord : la première salle jouée en entier, le héros dans le cercle, qui frappe à chaque temps et reçoit un
        // coup tous les quatre temps ; chaque pillard touchable reçoit un chiffre à chaque temps, et un pillard tombe tous les
        // deux temps. À chaque image, aucun chiffre écrit ne coupe la zone d'une attaque qui n'est pas tombée, ni un rectangle
        // de l'interface ; jamais plus de vingt-quatre chiffres. La preuve échoue si aucun chiffre ne s'écrit près d'une zone,
        // si aucun coup reçu ne s'écrit, ou si aucun chiffre, posé à sa place voulue, n'y aurait coupé une zone ou
        // l'interface : elle ne prouverait rien.
        [TestCase(1280, 720)]
        [TestCase(1600, 900)]
        [TestCase(1920, 1080)]
        [TestCase(1280, 800)]
        public void DansLaPremiereSalleAucunChiffreNeCoupeUneZoneNiLInterface(int largeur, int hauteur)
        {
            using (var essai = new SalleLivreeEnEssai(PremiereSalleTests.TexteLivre(), PremierCoupTests.ReglagesLivres(), AILLEURS_DE_LA_SALLE))
            {
                var heros = essai.Heros;
                var salle = essai.Salle;
                var chiffres = heros.Chiffres;
                chiffres.SalleDeLaScene = salle;
                var interfaceDeLEcran = Interface(heros, essai.Horloge, largeur, hauteur);
                float image = (float)(essai.DureeDUnTemps / SalleLivreeEnEssai.IMAGES_PAR_TEMPS);
                essai.PlacerLeHerosDansLeCercle();

                long ouverture = -1;
                double derniereChute = double.NegativeInfinity;
                int montres = 0, aupresDUneZone = 0, recus = 0, evites = 0, auraientCoupe = 0, plusGrandNombre = 0;
                bool nettoyee = false;
                var fautes = new List<string>();
                for (int i = 0; ; i++)
                {
                    double t = TEMPS_DE_L_ENTREE + (double)i / SalleLivreeEnEssai.IMAGES_PAR_TEMPS;
                    if (ouverture >= 0 && t > ouverture + TEMPS_MAX) break;
                    essai.Image(t);
                    heros.Soigner();
                    if (ouverture < 0)
                    {
                        ouverture = salle.TempsDOuverture;
                        Assert.That(ouverture, Is.GreaterThanOrEqualTo(0), "le héros dans le cercle ne lance pas la salle");
                    }
                    if (salle.Etat == EtatDeLaSalle.Nettoyee)
                    {
                        nettoyee = true;
                        break;
                    }

                    bool unTemps = i % SalleLivreeEnEssai.IMAGES_PAR_TEMPS == 0;
                    if (unTemps) heros.Commander(ActionDuHeros.Attaque);
                    heros.Avancer(image);
                    if (unTemps)
                        foreach (var ennemi in salle.Ennemis.ToList())
                            if (ennemi.Touchable) chiffres.Porter(ennemi, heros.DegatsDe(ActionDuHeros.Attaque), 1, false);
                    if (i % (SalleLivreeEnEssai.IMAGES_PAR_TEMPS * TEMPS_ENTRE_DEUX_COUPS_RECUS) == 0) heros.Recevoir(1);
                    if (t - derniereChute >= TEMPS_ENTRE_DEUX_CHUTES)
                    {
                        var touchable = salle.Ennemis.FirstOrDefault(e => e != null && e.Touchable);
                        if (touchable != null)
                        {
                            touchable.Encaisser(heros.reglages, touchable.Automate.PointsDeVie);
                            derniereChute = t;
                        }
                    }
                    foreach (var ennemi in salle.Ennemis.ToList())
                        if (ennemi.Zone != null) ennemi.Zone.Actualiser();

                    chiffres.Avancer(image);
                    chiffres.Placer(essai.Camera, largeur, hauteur);

                    var vivants = chiffres.Chiffres.Vivants;
                    plusGrandNombre = Mathf.Max(plusGrandNombre, vivants.Count);
                    var zones = salle.Ennemis.Where(e => e.Zone != null && e.Zone.Visible).Select(e => ZoneALEcran(essai.Camera, largeur, hauteur, e)).ToList();
                    var ecrits = vivants.Where(c => c.Montre).Select(c => c.Rectangle).ToList();
                    montres += ecrits.Count;
                    recus += vivants.Count(c => c.Montre && c.texte.StartsWith("−", StringComparison.Ordinal));
                    foreach (var chiffre in vivants)
                    {
                        var aSaPlace = new Rect(chiffre.Voulu - chiffre.Rectangle.size / 2, chiffre.Rectangle.size);
                        bool fautif = aSaPlace.xMin < 0 || aSaPlace.yMin < 0 || aSaPlace.xMax > largeur || aSaPlace.yMax > hauteur
                            || ChiffresALEcran.Fautes(new[] { aSaPlace }, zones, interfaceDeLEcran).Count > 0;
                        if (fautif) auraientCoupe++;
                        if (!chiffre.Montre || Vector2.Distance(chiffre.Rectangle.center, chiffre.Voulu) > TOLERANCE_PX) evites++;
                    }
                    if (ecrits.Count == 0) continue;
                    if (zones.Count > 0) aupresDUneZone++;
                    foreach (var faute in ChiffresALEcran.Fautes(ecrits, zones, interfaceDeLEcran)) fautes.Add("au temps " + t.ToString("0.###") + " : " + faute);
                    foreach (var rect in ecrits)
                        if (rect.xMin < -TOLERANCE_PX || rect.yMin < -TOLERANCE_PX || rect.xMax > largeur + TOLERANCE_PX || rect.yMax > hauteur + TOLERANCE_PX)
                            fautes.Add("au temps " + t.ToString("0.###") + " : le chiffre " + rect + " sort de l'écran");
                }

                TestContext.WriteLine(largeur + " × " + hauteur + " : " + montres + " chiffres écrits, dont " + recus + " reçus, " + aupresDUneZone + " images avec une zone, "
                    + auraientCoupe + " poses voulues fautives, " + evites + " évités, " + plusGrandNombre + " vivants au plus");
                Assert.That(nettoyee, Is.True, "la salle ne va pas au bout");
                Assert.That(montres, Is.GreaterThan(0), "aucun chiffre ne s'écrit : la preuve ne porte sur rien");
                Assert.That(recus, Is.GreaterThan(0), "aucun coup reçu ne s'écrit");
                Assert.That(aupresDUneZone, Is.GreaterThan(0), "aucun chiffre ne s'écrit quand une zone se voit");
                Assert.That(auraientCoupe, Is.GreaterThan(0), "aucun chiffre, à sa place voulue, n'aurait coupé une zone ou l'interface : l'évitement n'est pas éprouvé");
                Assert.That(plusGrandNombre, Is.LessThanOrEqualTo(heros.reglages.chiffresMaximaux), "plus de chiffres vivants que le nombre maximal");
                Assert.That(fautes, Is.Empty, string.Join("\n", fautes.Take(8)));
            }
        }

        // Le contrôle voit la faute : un chiffre forgé sur une zone, ou sur un rectangle de l'interface, est fautif ; aucun
        // chiffre aussi.
        [Test]
        public void UnChiffreForgeSurUneZoneOuSurLInterfaceEstVu()
        {
            var zone = new Rect(700, 300, 200, 120);
            var interfaceDeLEcran = new List<Rect> { new Rect(16, 16, 380, 44) };
            var taille = new Vector2(40, 30);
            Assert.That(ChiffresALEcran.Fautes(new[] { new Rect(zone.center - taille / 2, taille) }, new[] { zone }, interfaceDeLEcran), Is.Not.Empty, "un chiffre sur une zone passe");
            Assert.That(ChiffresALEcran.Fautes(new[] { new Rect(interfaceDeLEcran[0].center - taille / 2, taille) }, new[] { zone }, interfaceDeLEcran), Is.Not.Empty, "un chiffre sur l'interface passe");
            Assert.That(ChiffresALEcran.Fautes(new Rect[0], new[] { zone }, interfaceDeLEcran), Is.Not.Empty, "aucun chiffre passe");
            Assert.That(ChiffresALEcran.Fautes(new[] { new Rect(1200, 600, 40, 30) }, new[] { zone }, interfaceDeLEcran), Is.Empty, "un chiffre libre est vu fautif");
        }

        // ------------------------------- un vrai coup ennemi, reçu, paré, traversé

        // Le coup d'un vrai pillard, joué image par image sur une horloge audio posée : reçu, il écrit « −10 » au-dessus du
        // héros ; paré sur le temps (renvoyé) ou hors du temps (bloqué), ou traversé d'un dash sur le temps, il n'écrit rien.
        public class UnVraiCoupEnnemi
        {
            static readonly Vector3 LA = new Vector3(520, 0, 520);
            const int FREQUENCE = 48000;
            const int TEMPS_DU_DEBUT = 8;
            const int PAS_DE_L_IMAGE = 192;

            sealed class SourceAudio : ISourceAudio
            {
                public double TempsDsp { get; set; }
                public int Frequence => FREQUENCE;
            }

            ReglagesDuHeros reglages;
            ReglagesDuTemps temps;
            ReglagesDeLEnnemi reglagesDeLEnnemi;
            ControleDuHeros controle;
            ControleDeLEnnemi ennemi;
            HorlogeDuMorceau horloge;
            SourceAudio source;
            PreferencesDuTemps preferences;
            readonly List<GameObject> poses = new List<GameObject>();
            readonly List<IssueDuCoup> issues = new List<IssueDuCoup>();

            long EchantillonsParTemps => (long)Math.Round(60.0 / temps.tempo * FREQUENCE);
            long Frappe => (TEMPS_DU_DEBUT + reglagesDeLEnnemi.tempsDAnnonce) * EchantillonsParTemps;
            long DemiFenetre => (long)Math.Round(preferences.DemiFenetreMs / 1000 * FREQUENCE);
            long DemiTemps => EchantillonsParTemps / 2;

            [SetUp]
            public void Preparer()
            {
                reglages = HerosTests.ReglageLivre();
                temps = HorlogeDuMorceauTests.ReglagesLivres();
                reglagesDeLEnnemi = EnnemiTests.ReglageLivre();

                var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
                horloge = morceau.AddComponent<HorlogeDuMorceau>();
                horloge.reglages = temps;
                preferences = new PreferencesDuTemps(temps, null);
                horloge.UtiliserLesPreferences(preferences);
                source = new SourceAudio { TempsDsp = 10 };
                Assert.That(horloge.Demarrer(source), Is.True);

                controle = Poser(new GameObject("Héros d'essai")).AddComponent<ControleDuHeros>();
                controle.reglages = reglages;
                controle.horloge = horloge;
                controle.Placer(LA + Vector3.up);

                var corps = Poser(new GameObject("Pillard d'essai"));
                corps.AddComponent<MeshFilter>();
                corps.AddComponent<MeshRenderer>();
                ennemi = corps.AddComponent<ControleDeLEnnemi>();
                ennemi.reglages = reglagesDeLEnnemi;
                ennemi.heros = controle;
                ennemi.horloge = horloge;
                ennemi.CorpsDeLEnnemi.enabled = false;
                ennemi.transform.position = controle.transform.position + Vector3.right * (reglagesDeLEnnemi.porteeDeDeclenchement * 0.8f);
                ennemi.CorpsDeLEnnemi.enabled = true;
                ennemi.UnCoupEstResolu += issues.Add;
                Physics.SyncTransforms();
            }

            [TearDown]
            public void Ranger()
            {
                foreach (var objet in poses)
                    if (objet != null) Object.DestroyImmediate(objet);
                poses.Clear();
                issues.Clear();
                Object.DestroyImmediate(reglages);
                Object.DestroyImmediate(temps);
                Object.DestroyImmediate(reglagesDeLEnnemi);
            }

            GameObject Poser(GameObject objet)
            {
                poses.Add(objet);
                return objet;
            }

            // Joue une attaque du pillard image par image ; le héros presse `action` à `ecart` échantillons de la frappe (rien
            // si nulle), le dash vers l'arrière. Rend l'issue du coup, qui doit être la seule.
            IssueDuCoup Jouer(ActionDuHeros? action, long ecart)
            {
                long debut = TEMPS_DU_DEBUT * EchantillonsParTemps - DemiTemps;
                long fin = Frappe + (long)(FREQUENCE * 0.3) + Math.Max(0, ecart);
                long presse = Frappe + ecart;
                var images = new SortedSet<long>();
                for (long e = debut; e <= fin; e += PAS_DE_L_IMAGE) images.Add(e);
                images.Add(presse);
                long precedente = debut;
                foreach (long image in images)
                {
                    source.TempsDsp = horloge.Depart + (double)image / FREQUENCE;
                    float dt = (float)(image - precedente) / FREQUENCE;
                    precedente = image;
                    if (action.HasValue && image == presse)
                    {
                        controle.Automate.Diriger(Vector2.left);
                        Assert.That(controle.Commander(action.Value), Is.True, action + " est refusé");
                        controle.Automate.Diriger(Vector2.zero);
                    }
                    controle.Avancer(dt);
                    ennemi.Avancer(dt);
                    if (image == debut) Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "le pillard n'annonce pas son coup");
                }
                Assert.That(issues, Has.Count.EqualTo(1), "le coup ne s'est pas résolu une fois");
                return issues[0];
            }

            int ChiffresVivants => controle.ChiffresFabriques != null ? controle.ChiffresFabriques.Chiffres.Vivants.Count : 0;

            [Test]
            public void RecuLeCoupDuPillardEcritSesPointsFoisDix()
            {
                Assert.That(Jouer(null, 0), Is.EqualTo(IssueDuCoup.Touche), "le coup ne touche pas le héros : la preuve ne porte sur rien");
                Assert.That(ChiffresVivants, Is.EqualTo(1), "le coup reçu n'écrit pas un chiffre");
                var chiffre = Dernier(controle);
                Assert.That(chiffre.texte, Is.EqualTo("−" + reglagesDeLEnnemi.degatsDuCoup * reglages.valeurDUnPointDeVie));
                Assert.That(chiffre.texte, Is.EqualTo("−10"));
                Assert.That(chiffre.cible, Is.SameAs(controle));
            }

            [Test]
            public void PareSurLeTempsLeCoupNEcritRien()
            {
                Assert.That(Jouer(ActionDuHeros.Parade, 0), Is.EqualTo(IssueDuCoup.Renvoye));
                Assert.That(ChiffresVivants, Is.EqualTo(0), "le coup renvoyé écrit un chiffre");
            }

            [Test]
            public void PareHorsDuTempsLeCoupNEcritRien()
            {
                Assert.That(Jouer(ActionDuHeros.Parade, -DemiFenetre - 1), Is.EqualTo(IssueDuCoup.Bloque));
                Assert.That(ChiffresVivants, Is.EqualTo(0), "le coup bloqué écrit un chiffre");
            }

            [Test]
            public void TraverseLeCoupNEcritRien()
            {
                // Le dash court laisse le corps du héros dans la zone.
                reglages.distanceDuDash = reglagesDeLEnnemi.rayonDeLaZone / 4;
                Assert.That(Jouer(ActionDuHeros.Dash, 0), Is.EqualTo(IssueDuCoup.Traverse));
                Assert.That(ChiffresVivants, Is.EqualTo(0), "le coup traversé écrit un chiffre");
            }
        }
    }
}
