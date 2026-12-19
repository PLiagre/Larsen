using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Les impacts du héros : la ligne de chaque coup qu'il porte, bloque, renvoie ou reçoit, en scène. L'attaque lancée
    // fraîche est le premier coup de la suite : c'est sa ligne que lisent les cas qui disent « l'attaque ».
    //   - Chaque coup rend sa ligne à l'image où il part : l'arrêt sur image, la secousse, l'éclat (de sa taille, à sa
    //     place) et l'annonce. Les coups portés touchent un mannequin ; le coup bloqué et le coup renvoyé sont résolus par
    //     un vrai ennemi, contre une parade posée sur le temps ou hors du temps ; le coup reçu passe par `Recevoir`.
    //   - Les plafonds bornent une ligne réglée trop haut, aucune ligne livrée n'en passe un, deux coups de suite ne
    //     s'additionnent pas, une pression acceptée lève l'arrêt, et l'éclat est blanc et atténué.
    //   - Le temps ne change rien : le même coup, sur le temps et hors du temps, rend la même ligne.
    //   - Le héros s'arrête en la durée de l'arrêt quand le stick est lâché, sans glisser plus que son aire, à toute
    //     cadence, arrêt sur image compris.
    //   - Le tableau « Les impacts » de docs/REGLES.md dit, case par case, ce que l'asset dit : chaque champ d'impact de
    //     tête, chaque coup de la suite et le coup de dash y ont leur ligne.
    //   - Les sons : le son de la ligne part une fois par impact, à l'image du coup, à son volume : sa banque à sa hauteur,
    //     ou, tant qu'elle n'a aucun clip, son repli à la hauteur du repli ; une ligne sans repli dont la banque est absente
    //     laisse le coup muet et se dit une fois au journal.
    // Tous les chiffres viennent des réglages livrés ; seul un cas change une ligne dans une copie des réglages.
    public class ImpactsTests
    {
        static readonly Vector3 AILLEURS = new Vector3(300, 0, 300);
        const int FREQUENCE = 48000;
        const int TEMPS_VISE = 8;
        // Le temps du morceau où l'ennemi décide son attaque : l'annonce commence ici.
        const int TEMPS_DU_DEBUT = 8;
        // L'écart, en échantillons, entre deux images du joueur scripté : 4 ms.
        const int PAS_DE_L_IMAGE = 192;
        // Le pas de temps d'un coup porté à la main : 5 ms.
        const float PAS = 0.005f;

        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence => FREQUENCE;
        }

        // L'état du héros à l'instant où un impact est annoncé : ce que la ligne a posé, avant que l'image suivante n'y touche.
        struct Instantane
        {
            public CoupRendu coup;
            public ImpactDUnCoup ligne;
            public bool arretEnCours;
            public float arret;
            public float amplitude, duree, frequence;
            public bool eclatAllume;
            public float taille;
            public Vector3 placeDeLEclat;
            public bool eclaire;
        }

        ReglagesDuHeros r;
        ReglagesDuTemps temps;
        ReglagesDeLEnnemi reglagesDeLEnnemi;
        ControleDuHeros controle;
        Renderer eclat;
        HorlogeDuMorceau horloge;
        SourceAudioPosee source;
        PreferencesDuTemps preferences;
        ControleDeLEnnemi ennemi;
        HabilleurStudio habilleur;
        readonly List<Object> aDetruire = new List<Object>();
        readonly List<Instantane> impacts = new List<Instantane>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();
        readonly List<IssueDuCoup> issues = new List<IssueDuCoup>();

        [SetUp]
        public void Preparer()
        {
            r = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            reglagesDeLEnnemi = EnnemiTests.ReglageLivre();
        }

        [TearDown]
        public void Ranger()
        {
            RangerLaScene();
            if (r != null) Object.DestroyImmediate(r);
            if (temps != null) Object.DestroyImmediate(temps);
            if (reglagesDeLEnnemi != null) Object.DestroyImmediate(reglagesDeLEnnemi);
        }

        // Détruit ce que la scène d'essai a posé, dans l'ordre inverse : objets, catalogue, clips. Les réglages restent.
        void RangerLaScene()
        {
            for (int i = aDetruire.Count - 1; i >= 0; i--)
                if (aDetruire[i] != null) Object.DestroyImmediate(aDetruire[i]);
            aDetruire.Clear();
            impacts.Clear();
            gestes.Clear();
            issues.Clear();
            controle = null;
            eclat = null;
            horloge = null;
            source = null;
            preferences = null;
            ennemi = null;
            habilleur = null;
        }

        // ------------------------------- la scène

        // Le héros, loin de l'arène, avec son éclat d'impact éteint ; chaque impact annoncé est retenu.
        void PoserLeHeros()
        {
            var objet = new GameObject("Héros d'essai");
            aDetruire.Add(objet);
            controle = objet.AddComponent<ControleDuHeros>();
            controle.reglages = r;
            var forme = new GameObject("Éclat d'essai", typeof(MeshFilter), typeof(MeshRenderer));
            aDetruire.Add(forme);
            eclat = forme.GetComponent<MeshRenderer>();
            eclat.enabled = false;
            controle.eclat = eclat;
            controle.Placer(AILLEURS + Vector3.up);
            controle.UnImpactEstRendu += Noter;
            controle.UnGesteEstJuge += gestes.Add;
            Physics.SyncTransforms();
        }

        void Noter(CoupRendu coup, ImpactDUnCoup ligne)
        {
            impacts.Add(new Instantane
            {
                coup = coup,
                ligne = ligne,
                arretEnCours = controle.Arret.EnCours,
                arret = controle.Arret.Restant,
                amplitude = controle.Tremblement.Amplitude,
                duree = controle.Tremblement.Duree,
                frequence = controle.Tremblement.Frequence,
                eclatAllume = eclat.enabled,
                taille = eclat.transform.localScale.x,
                placeDeLEclat = eclat.transform.position,
                eclaire = controle.Eclaire,
            });
        }

        // Un morceau sur une horloge audio arrêtée, que le test pose où il veut ; le héros le suit.
        void PoserLeMorceau()
        {
            var morceau = new GameObject("Morceau d'essai", typeof(AudioSource));
            aDetruire.Add(morceau);
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            preferences = new PreferencesDuTemps(temps, null);
            horloge.UtiliserLesPreferences(preferences);
            source = new SourceAudioPosee { TempsDsp = 10 };
            Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;
        }

        double DureeDUnTemps => 60.0 / temps.tempo;

        // Pose l'horloge audio à `ecartMs` du temps `numero` du morceau.
        void PoserLHorloge(int numero, double ecartMs = 0) => source.TempsDsp = horloge.Depart + numero * DureeDUnTemps + ecartMs / 1000;

        void PoserLHorlogeAuxEchantillons(long echantillons) => source.TempsDsp = horloge.Depart + (double)echantillons / FREQUENCE;

        // Un mannequin à `distance` du héros et à `angle` degrés de son regard (vers +z).
        Mannequin PoserUnMannequin(float distance, float angle)
        {
            var corps = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            aDetruire.Add(corps);
            var mannequin = corps.AddComponent<Mannequin>();
            corps.transform.position = controle.transform.position + new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad)) * distance;
            Physics.SyncTransforms();
            return mannequin;
        }

        // Le héros, et un mannequin devant lui, à portée du premier coup de la suite, de la spéciale et de l'ultime.
        Mannequin PoserLeHerosEtUnMannequin()
        {
            PoserLeHeros();
            return PoserUnMannequin(r.suiteDeLAttaque[0].portee * 0.8f, 0);
        }

        // Un vrai ennemi à mi-portée de déclenchement : il frappe sans approcher, et sa zone couvre le héros.
        void PoserLEnnemi()
        {
            var corps = new GameObject("Ennemi d'essai");
            aDetruire.Add(corps);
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

        // Fait passer le temps du jeu par petits pas jusqu'à ce que le héros soit libre.
        void FinirLeGeste()
        {
            for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Libre; i++) controle.Avancer(0.01f);
            Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre), "le héros ne redevient pas libre");
        }

        // Lance `coup` (l'ultime chargé à plein) vers +z, sans le faire avancer.
        void Lancer(CoupRendu coup)
        {
            Assert.That(coup, Is.EqualTo(CoupRendu.Attaque).Or.EqualTo(CoupRendu.Speciale).Or.EqualTo(CoupRendu.Ultime), coup + " n'est pas un coup porté");
            var action = coup == CoupRendu.Attaque ? ActionDuHeros.Attaque : coup == CoupRendu.Speciale ? ActionDuHeros.Speciale : ActionDuHeros.Ultime;
            if (action == ActionDuHeros.Ultime)
                for (int i = 0; i < r.chargeMaximaleDeLUltime; i++) controle.Automate.Charger();
            Assert.That(controle.Commander(action, Vector2.up), Is.True, action + " est refusé");
        }

        // Fait passer le temps par petits pas jusqu'à la première touche ; `apresChaquePas` est appelé après chaque pas qui
        // n'a encore rien touché.
        void JusquALaTouche(Action apresChaquePas = null)
        {
            for (int i = 0; i < 1000 && controle.CoupsPortes == 0; i++)
            {
                controle.Avancer(PAS);
                if (controle.CoupsPortes == 0) apresChaquePas?.Invoke();
            }
            Assert.That(controle.CoupsPortes, Is.GreaterThan(0), "le coup ne touche aucune cible : le test ne prouve rien");
        }

        // Rend l'impact de `coup` par le chemin qui lui est propre, sur un héros et un mannequin déjà posés, et rend ce que
        // le héros avait posé à l'annonce. Les coups portés touchent le mannequin, le coup bloqué et le coup renvoyé
        // s'annoncent au héros avec lui pour auteur, le coup reçu passe par `Recevoir`.
        Instantane Rendre(CoupRendu coup, Mannequin cible)
        {
            int avant = impacts.Count;
            switch (coup)
            {
                case CoupRendu.Bloque:
                    controle.Defendre(IssueDuCoup.Bloque, cible);
                    break;
                case CoupRendu.Renvoye:
                    controle.Defendre(IssueDuCoup.Renvoye, cible);
                    break;
                case CoupRendu.Recu:
                    controle.Recevoir(1);
                    break;
                default:
                    Lancer(coup);
                    JusquALaTouche();
                    break;
            }
            Assert.That(impacts.Count, Is.EqualTo(avant + 1), coup + " ne rend pas son impact une fois");
            return impacts[impacts.Count - 1];
        }

        static readonly CoupRendu[] LES_SIX_COUPS = (CoupRendu[])Enum.GetValues(typeof(CoupRendu));

        // La ligne d'impact de `coup` dans `reglages` : pour l'attaque, celle du premier coup de la suite, que lance une
        // attaque fraîche ; pour les autres, celle que dit `ImpactDe`.
        static ImpactDUnCoup Ligne(ReglagesDuHeros reglages, CoupRendu coup) =>
            coup == CoupRendu.Attaque ? reglages.suiteDeLAttaque[0].impact : reglages.ImpactDe(coup);

        static float Horizontale(Vector3 a, Vector3 b) => Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));

        // Ce que la ligne de `coup` pose à l'annonce : l'annonce porte la ligne des réglages, l'arrêt (sous son plafond)
        // sauf « aucun arrêt », la secousse (sous son plafond, à sa durée, à la fréquence des réglages), l'éclat de sa taille
        // (sous son plafond) sauf « aucun éclat ».
        void AssertLaLigne(Instantane s, CoupRendu coup)
        {
            var ligne = Ligne(r, coup);
            Assert.That(s.coup, Is.EqualTo(coup), "l'annonce ne dit pas le bon coup");
            Assert.That(controle.DernierImpact, Is.EqualTo(coup), "le héros ne retient pas le bon coup");
            Assert.That(s.ligne, Is.EqualTo(ligne), "l'annonce de " + coup + " ne porte pas sa ligne");
            Assert.That(ligne.EstReglee, Is.True, "la ligne de " + coup + " n'est pas réglée : le test ne prouve rien");

            if (ligne.sansArret)
                Assert.That(s.arretEnCours, Is.False, coup + " arrête l'image alors que sa ligne n'a aucun arrêt");
            else
            {
                Assert.That(s.arretEnCours, Is.True, coup + " n'arrête pas l'image");
                Assert.That(s.arret, Is.EqualTo(Mathf.Min(ligne.arret, r.arretSurImageMaximal)).Within(1e-5f), "l'arrêt de " + coup + " n'est pas celui de sa ligne");
            }

            Assert.That(s.amplitude, Is.EqualTo(Mathf.Min(ligne.amplitudeDeLaSecousse, r.amplitudeMaximaleDuTremblement)).Within(1e-5f), "la secousse de " + coup);
            Assert.That(s.duree, Is.EqualTo(ligne.dureeDeLaSecousse).Within(1e-5f), "la durée de la secousse de " + coup);
            Assert.That(s.frequence, Is.EqualTo(r.frequenceDuTremblement).Within(1e-5f), "la fréquence de la secousse de " + coup);

            if (ligne.AUnEclat)
            {
                Assert.That(s.eclatAllume, Is.True, coup + " n'allume pas son éclat");
                Assert.That(s.taille, Is.EqualTo(Mathf.Min(ligne.tailleDeLEclat, r.tailleMaximaleDesEffets)).Within(1e-5f), "la taille de l'éclat de " + coup);
            }
            else
                Assert.That(s.eclatAllume, Is.False, coup + " allume un éclat alors que sa ligne n'en a pas");
        }

        // ------------------------------- (a) chaque coup donne sa ligne

        [TestCase(CoupRendu.Attaque)]
        [TestCase(CoupRendu.Speciale)]
        [TestCase(CoupRendu.Ultime)]
        public void UnCoupPorteRendSaLigneALImageDeSaTouche(CoupRendu coup)
        {
            var mannequin = PoserLeHerosEtUnMannequin();
            Assert.That(eclat.enabled, Is.False, "l'éclat est allumé avant le coup : le test ne prouve rien");
            Assert.That(controle.Arret.EnCours, Is.False);
            Lancer(coup);
            JusquALaTouche(() => Assert.That(impacts, Is.Empty, coup + " rend son impact avant de toucher"));

            Assert.That(impacts, Has.Count.EqualTo(1), coup + " ne rend pas son impact une fois");
            Assert.That(controle.CoupsPortes, Is.EqualTo(1));
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(1));
            AssertLaLigne(impacts[0], coup);
            Assert.That(impacts[0].eclaire, Is.False, "un coup porté éclaire le héros");

            // L'éclat est posé au bord du mannequin, du côté du héros.
            var centre = mannequin.GetComponent<Collider>().bounds.center;
            var herosAuCentre = controle.Corps.bounds.center;
            Assert.That(Horizontale(impacts[0].placeDeLEclat, centre), Is.EqualTo(mannequin.Rayon).Within(0.01f), "l'éclat n'est pas au bord du mannequin");
            Assert.That(Horizontale(impacts[0].placeDeLEclat, herosAuCentre), Is.LessThan(Horizontale(centre, herosAuCentre)), "l'éclat n'est pas du côté du héros");
        }

        // Chaque coup de la suite, enchaîné sur le précédent, puis le coup de dash rendent leur propre ligne, celle de la
        // donnée : le troisième coup claque plus fort que le premier.
        [Test]
        public void ChaqueCoupDeLaSuiteEtLeCoupDeDashRendentLeurLigne()
        {
            var mannequin = PoserLeHerosEtUnMannequin();
            Assert.That(r.suiteDeLAttaque[2].impact.arret, Is.GreaterThan(r.suiteDeLAttaque[0].impact.arret), "le troisième coup n'arrête pas plus que le premier : le test ne distingue pas les lignes");
            for (int rang = 0; rang < r.suiteDeLAttaque.Length; rang++)
            {
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le coup " + (rang + 1) + " est refusé");
                Assert.That(controle.Automate.AttaqueEnCours.rang, Is.EqualTo(rang));
                for (int i = 0; i < 1000 && impacts.Count == rang; i++) controle.Avancer(PAS);
                Assert.That(impacts, Has.Count.EqualTo(rang + 1), "le coup " + (rang + 1) + " ne rend pas son impact");
                Assert.That(impacts[rang].coup, Is.EqualTo(CoupRendu.Attaque));
                Assert.That(impacts[rang].ligne, Is.EqualTo(r.suiteDeLAttaque[rang].impact), "le coup " + (rang + 1) + " ne rend pas sa ligne");
                for (int i = 0; i < 1000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) controle.Avancer(PAS);
            }
            FinirLeGeste();
            controle.Avancer(r.delaiDeLaSuite + r.fenetreDuCoupDeDash);

            // Le dash part, et l'attaque pressée à la même image le coupe : le coup de dash, d'où le héros se tient.
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque qui coupe le dash n'est pas le coup de dash");
            int avant = impacts.Count;
            for (int i = 0; i < 1000 && impacts.Count == avant; i++) controle.Avancer(PAS);
            Assert.That(impacts, Has.Count.EqualTo(avant + 1), "le coup de dash ne rend pas son impact");
            Assert.That(impacts[avant].ligne, Is.EqualTo(r.coupDeDash.impact), "le coup de dash ne rend pas sa ligne");
            Assert.That(mannequin.CoupsRecus, Is.EqualTo(r.suiteDeLAttaque.Length + 1));
        }

        // Le coup bloqué (parade hors du temps) et le coup renvoyé (parade sur le temps) sont résolus par un vrai ennemi, qui
        // frappe : le héros pare à l'écart voulu du temps de la frappe. Rend l'issue du coup, qui doit être la seule.
        IssueDuCoup JouerLaParade(long ecart)
        {
            PoserLeHeros();
            PoserLeMorceau();
            PoserLEnnemi();
            long echantillonsParTemps = (long)Math.Round(60.0 / temps.tempo * FREQUENCE);
            long frappe = (TEMPS_DU_DEBUT + reglagesDeLEnnemi.tempsDAnnonce) * echantillonsParTemps;
            long debut = TEMPS_DU_DEBUT * echantillonsParTemps - echantillonsParTemps / 2;
            long fin = frappe + (long)Math.Round(0.3 * FREQUENCE) + Math.Max(0, ecart);
            long presse = frappe + ecart;
            var images = new SortedSet<long>();
            for (long e = debut; e <= fin; e += PAS_DE_L_IMAGE) images.Add(e);
            images.Add(presse);

            long precedente = debut;
            foreach (long image in images)
            {
                PoserLHorlogeAuxEchantillons(image);
                float dt = (float)(image - precedente) / FREQUENCE;
                precedente = image;
                if (image == presse) Assert.That(controle.Commander(ActionDuHeros.Parade), Is.True, "la parade est refusée");
                controle.Avancer(dt);
                ennemi.Avancer(dt);
                if (image == debut)
                {
                    Assert.That(ennemi.Automate.Etat, Is.EqualTo(EtatDeLEnnemi.Annonce), "l'ennemi n'annonce pas son coup : le test ne prouve rien");
                    var ou = controle.transform.position;
                    Assert.That(ennemi.Automate.Attaque.Touche(new Vector2(ou.x, ou.z), controle.Corps.radius), Is.True,
                        "la zone ne couvre pas le héros : le test ne prouve rien");
                }
            }
            Assert.That(issues, Has.Count.EqualTo(1), "le coup ne s'est pas résolu une fois");
            return issues[0];
        }

        [Test]
        public void UnCoupBloqueRendSaLigneAuBordDuHerosDuCoteDeLEnnemi()
        {
            long demiTemps = (long)Math.Round(60.0 / temps.tempo * FREQUENCE) / 2;
            Assert.That(JouerLaParade(-demiTemps), Is.EqualTo(IssueDuCoup.Bloque), "la parade hors du temps ne bloque pas");
            Assert.That(impacts, Has.Count.EqualTo(1), "le coup bloqué ne rend pas son impact une fois");
            var s = impacts[0];
            AssertLaLigne(s, CoupRendu.Bloque);
            var heros = controle.Corps.bounds.center;
            var autre = ennemi.CorpsDeLEnnemi.bounds.center;
            Assert.That(Horizontale(s.placeDeLEclat, heros), Is.EqualTo(controle.Corps.radius).Within(0.01f), "l'éclat du coup bloqué n'est pas au bord du héros");
            Assert.That(Horizontale(s.placeDeLEclat, heros), Is.LessThan(Horizontale(s.placeDeLEclat, autre)), "l'éclat du coup bloqué est plus près de l'ennemi que du héros");
            Assert.That(Mathf.Sign(s.placeDeLEclat.x - heros.x), Is.EqualTo(Mathf.Sign(autre.x - heros.x)), "l'éclat n'est pas du côté de l'ennemi");
        }

        [Test]
        public void UnCoupRenvoyeRendSaLigneAuBordDeLEnnemi()
        {
            Assert.That(JouerLaParade(0), Is.EqualTo(IssueDuCoup.Renvoye), "la parade sur le temps ne renvoie pas");
            Assert.That(impacts, Has.Count.EqualTo(1), "le coup renvoyé ne rend pas son impact une fois");
            var s = impacts[0];
            AssertLaLigne(s, CoupRendu.Renvoye);
            var heros = controle.Corps.bounds.center;
            var autre = ennemi.CorpsDeLEnnemi.bounds.center;
            Assert.That(Horizontale(s.placeDeLEclat, autre), Is.EqualTo(ennemi.Rayon).Within(0.01f), "l'éclat du coup renvoyé n'est pas au bord de l'ennemi");
            Assert.That(Horizontale(s.placeDeLEclat, autre), Is.LessThan(Horizontale(s.placeDeLEclat, heros)), "l'éclat du coup renvoyé est plus près du héros que de l'ennemi");
        }

        [Test]
        public void UnCoupRecuRendSaSecousseSansArretNiEclatEtEclaireLeHeros()
        {
            PoserLeHeros();
            Assert.That(r.impactDuCoupRecu.sansArret, Is.True, "le coup reçu a un arrêt : le test ne prouve rien");
            Assert.That(eclat.enabled, Is.False);
            controle.Recevoir(1);

            Assert.That(impacts, Has.Count.EqualTo(1), "le coup reçu ne rend pas son impact une fois");
            AssertLaLigne(impacts[0], CoupRendu.Recu);
            Assert.That(controle.Arret.EnCours, Is.False, "le coup reçu arrête l'image");
            Assert.That(eclat.enabled, Is.False, "le coup reçu allume l'éclat");
            Assert.That(impacts[0].eclaire, Is.True, "le héros n'est pas éclairé à l'annonce du coup reçu");
            Assert.That(controle.Eclaire, Is.True);
            Assert.That(controle.Tremblement.Amplitude, Is.EqualTo(r.impactDuCoupRecu.amplitudeDeLaSecousse).Within(1e-5f));
        }

        // ------------------------------- (b) les plafonds

        // Pose `ligne` dans les réglages d'essai : pour l'attaque, sur le premier coup de la suite.
        void PoserLaLigne(CoupRendu coup, ImpactDUnCoup ligne)
        {
            switch (coup)
            {
                case CoupRendu.Attaque: r.suiteDeLAttaque[0].impact = ligne; break;
                case CoupRendu.Speciale: r.impactDeLaSpeciale = ligne; break;
                case CoupRendu.Ultime: r.impactDeLUltime = ligne; break;
                case CoupRendu.Bloque: r.impactDuCoupBloque = ligne; break;
                case CoupRendu.Renvoye: r.impactDuCoupRenvoye = ligne; break;
                default: r.impactDuCoupRecu = ligne; break;
            }
        }

        // Rouge d'abord : une ligne réglée au-delà des plafonds (arrêt 1 s, secousse 2 m, éclat 20 m) est ramenée à chacun.
        [Test]
        public void UneLigneRegleeAuDelaDesPlafondsEstBornee()
        {
            Assert.That(r.arretSurImageMaximal, Is.GreaterThan(0));
            Assert.That(r.amplitudeMaximaleDuTremblement, Is.GreaterThan(0));
            Assert.That(r.tailleMaximaleDesEffets, Is.GreaterThan(0));
            int vus = 0;
            foreach (var coup in LES_SIX_COUPS)
            {
                RangerLaScene();
                var ligne = Ligne(r, coup);
                ligne.sansArret = false;
                ligne.arret = 1;
                ligne.amplitudeDeLaSecousse = 2;
                ligne.tailleDeLEclat = Mathf.Max(ligne.tailleDeLEclat, 20);
                if (ligne.AUnEclat) ligne.dureeDeLEclat = Mathf.Max(ligne.dureeDeLEclat, 0.1f);
                PoserLaLigne(coup, ligne);
                Assert.That(ligne.arret, Is.GreaterThan(r.arretSurImageMaximal));
                Assert.That(ligne.amplitudeDeLaSecousse, Is.GreaterThan(r.amplitudeMaximaleDuTremblement));
                Assert.That(ligne.tailleDeLEclat, Is.GreaterThan(r.tailleMaximaleDesEffets));

                var mannequin = PoserLeHerosEtUnMannequin();
                var s = Rendre(coup, mannequin);
                Assert.That(s.arretEnCours, Is.True, coup + " n'arrête pas l'image");
                Assert.That(s.arret, Is.LessThanOrEqualTo(r.arretSurImageMaximal), "l'arrêt de " + coup + " passe son plafond");
                Assert.That(s.arret, Is.EqualTo(r.arretSurImageMaximal).Within(1e-5f), "l'arrêt de " + coup + " n'est pas ramené au plafond");
                Assert.That(s.amplitude, Is.LessThanOrEqualTo(r.amplitudeMaximaleDuTremblement), "la secousse de " + coup + " passe son plafond");
                Assert.That(s.amplitude, Is.EqualTo(r.amplitudeMaximaleDuTremblement).Within(1e-5f), "la secousse de " + coup + " n'est pas ramenée au plafond");
                if (ligne.AUnEclat)
                {
                    Assert.That(s.eclatAllume, Is.True, coup + " n'allume pas son éclat");
                    Assert.That(s.taille, Is.LessThanOrEqualTo(r.tailleMaximaleDesEffets), "l'éclat de " + coup + " passe son plafond");
                    Assert.That(s.taille, Is.EqualTo(r.tailleMaximaleDesEffets).Within(1e-5f), "l'éclat de " + coup + " n'est pas ramené au plafond");
                }
                vus++;
            }
            Assert.That(vus, Is.EqualTo(Enum.GetValues(typeof(CoupRendu)).Length).And.EqualTo(6), "chaque coup n'a pas été joué");
        }

        [Test]
        public void AucuneLigneLivreePasseUnPlafond()
        {
            var livre = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(livre, Is.Not.Null);
            int vues = 0;
            foreach (var (nom, ligne) in LignesDImpact(livre))
            {
                if (!ligne.sansArret)
                    Assert.That(ligne.arret, Is.LessThanOrEqualTo(livre.arretSurImageMaximal), "l'arrêt de " + nom + " passe le plafond");
                Assert.That(ligne.amplitudeDeLaSecousse, Is.LessThanOrEqualTo(livre.amplitudeMaximaleDuTremblement), "la secousse de " + nom + " passe le plafond");
                if (ligne.AUnEclat)
                    Assert.That(ligne.tailleDeLEclat, Is.LessThanOrEqualTo(livre.tailleMaximaleDesEffets), "l'éclat de " + nom + " passe le plafond");
                vues++;
            }
            Assert.That(vues, Is.EqualTo(NombreDeLignesAttendues(livre)), "toutes les lignes n'ont pas été lues : le contrôle ne prouve rien");
        }

        [Test]
        public void DeuxCoupsDeSuiteNeSAdditionnentPas()
        {
            var mannequin = PoserLeHerosEtUnMannequin();
            var premier = Rendre(CoupRendu.Attaque, mannequin);
            float a = Ligne(r, CoupRendu.Attaque).arret;
            float b = r.impactDuCoupRenvoye.arret;
            Assert.That(premier.arret, Is.EqualTo(a).Within(1e-5f), "le premier arrêt n'est pas celui du premier coup de la suite : le test ne prouve rien");
            Assert.That(b, Is.GreaterThan(a), "le coup renvoyé n'arrête pas plus longtemps que le premier coup de la suite : le test ne prouve rien");

            var second = Rendre(CoupRendu.Renvoye, mannequin);
            Assert.That(second.arret, Is.LessThanOrEqualTo(Mathf.Max(a, b) + 1e-6f), "deux impacts de suite s'additionnent");
            Assert.That(second.arret, Is.LessThan(a + b - 1e-4f), "deux impacts de suite s'additionnent");

            var troisieme = Rendre(CoupRendu.Bloque, mannequin);
            Assert.That(troisieme.arret, Is.LessThanOrEqualTo(Mathf.Max(a, b) + 1e-6f), "un troisième impact s'ajoute aux deux autres");

            // Deux fois le même coup, à la même image : un seul arrêt.
            RangerLaScene();
            mannequin = PoserLeHerosEtUnMannequin();
            Rendre(CoupRendu.Bloque, mannequin);
            var encore = Rendre(CoupRendu.Bloque, mannequin);
            Assert.That(encore.arret, Is.EqualTo(r.impactDuCoupBloque.arret).Within(1e-5f), "le même coup deux fois double l'arrêt");
        }

        [Test]
        public void UnePressionAccepteeLeveLArret()
        {
            var mannequin = PoserLeHerosEtUnMannequin();
            Rendre(CoupRendu.Attaque, mannequin);
            Assert.That(controle.Arret.EnCours, Is.True, "l'arrêt n'est pas en cours : le test ne prouve rien");
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé pendant le coup");
            Assert.That(controle.Arret.EnCours, Is.False, "une pression acceptée ne lève pas l'arrêt");
            Assert.That(controle.Arret.Restant, Is.EqualTo(0));
        }

        [Test]
        public void LEclatEstBlancEtAttenue()
        {
            var matiere = AssetDatabase.LoadAssetAtPath<Material>("Assets/Larsen/Rendu/Eclat.mat");
            Assert.That(matiere, Is.Not.Null, "la matière de l'éclat n'est pas à Assets/Larsen/Rendu/Eclat.mat");
            Assert.That(matiere.HasProperty("_BaseColor"), Is.True, "la matière de l'éclat n'a pas de _BaseColor");
            var couleur = matiere.GetColor("_BaseColor");
            Assert.That(couleur.r, Is.EqualTo(1).Within(1e-4f), "l'éclat n'est pas blanc");
            Assert.That(couleur.g, Is.EqualTo(1).Within(1e-4f), "l'éclat n'est pas blanc");
            Assert.That(couleur.b, Is.EqualTo(1).Within(1e-4f), "l'éclat n'est pas blanc");
            Assert.That(r.opaciteMaximaleDesEffets, Is.GreaterThan(0), "le plafond d'opacité n'est pas réglé : le test ne prouve rien");
            Assert.That(couleur.a, Is.GreaterThan(0), "l'éclat est invisible");
            Assert.That(couleur.a, Is.LessThanOrEqualTo(r.opaciteMaximaleDesEffets), "l'éclat est plus opaque que le plafond des effets");
        }

        // ------------------------------- (c) le temps ne change rien

        [Test]
        public void LeTempsNeChangeRienALaLigneDUnCoup()
        {
            var vus = new List<(Instantane s, bool surLeTemps, float degats, bool? jugeParLeMannequin)>();
            foreach (bool sur in new[] { true, false })
            {
                RangerLaScene();
                var mannequin = PoserLeHerosEtUnMannequin();
                PoserLeMorceau();
                PoserLHorloge(TEMPS_VISE, sur ? 0 : DureeDUnTemps * 500);
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
                var geste = gestes[gestes.Count - 1];
                Assert.That(geste.Juge, Is.True, "le geste n'a pas été jugé : le test ne prouve rien");
                Assert.That(geste.SurLeTemps, Is.EqualTo(sur), "le jugement du geste n'est pas celui voulu : le test ne prouve rien");
                JusquALaTouche();
                Assert.That(impacts, Has.Count.EqualTo(1));
                AssertLaLigne(impacts[0], CoupRendu.Attaque);
                vus.Add((impacts[0], sur, mannequin.DerniersDegats, mannequin.DernierSurLeTemps));
            }
            Assert.That(vus, Has.Count.EqualTo(2), "les deux coups n'ont pas été joués");
            Assert.That(vus[0].jugeParLeMannequin, Is.True);
            Assert.That(vus[1].jugeParLeMannequin, Is.False);
            Assert.That(vus[0].degats, Is.GreaterThan(vus[1].degats), "le jugement n'a pas différé sur les dégâts : le test ne prouve rien");

            Assert.That(vus[0].s.coup, Is.EqualTo(vus[1].s.coup));
            Assert.That(vus[0].s.ligne, Is.EqualTo(vus[1].s.ligne), "le temps change la ligne rendue");
            Assert.That(vus[0].s.arret, Is.EqualTo(vus[1].s.arret), "le temps change l'arrêt");
            Assert.That(vus[0].s.amplitude, Is.EqualTo(vus[1].s.amplitude), "le temps change la secousse");
            Assert.That(vus[0].s.duree, Is.EqualTo(vus[1].s.duree));
            Assert.That(vus[0].s.taille, Is.EqualTo(vus[1].s.taille), "le temps change l'éclat");
        }

        // ------------------------------- (d) s'arrêter en la durée de l'arrêt

        // Le plus long chemin que le héros glisse, stick lâché à pleine course : l'aire de l'arrêt, plus la tolérance.
        float GlissadeMaximale => r.vitesseDeMarche * r.DureeDeLArret / 2 + 1e-4f;

        // Les images qu'il faut pour que l'arrêt soit fini à `dt` par image, plus une.
        int ImagesDeLArret(float dt) => Mathf.CeilToInt(r.DureeDeLArret / dt) + 1;

        // Le stick lâché, le héros glisse au plus l'aire de l'arrêt, puis ne bouge plus : il s'arrête en la durée de
        // l'arrêt, à toute cadence.
        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        public void LeHerosSArreteEnSaDureeQuandLeStickEstLache(int images)
        {
            PoserLeHeros();
            float dt = 1f / images;
            controle.Automate.Diriger(Vector2.up);
            var depart = controle.transform.position;
            for (int i = 0; i < 5; i++) controle.Avancer(dt);
            Assert.That(Vector3.Distance(depart, controle.transform.position), Is.GreaterThan(0.01f), "le héros ne court pas : le test ne prouve rien");

            controle.Automate.Diriger(Vector2.zero);
            var ici = controle.transform.position;
            for (int i = 0; i < ImagesDeLArret(dt); i++) controle.Avancer(dt);
            Assert.That(Vector3.Distance(ici, controle.transform.position), Is.LessThanOrEqualTo(GlissadeMaximale), "le héros glisse plus que l'aire de l'arrêt après le stick lâché, à " + images + " images/s");
            var arrete = controle.transform.position;
            for (int i = 0; i < 3; i++) controle.Avancer(dt);
            Assert.That(Vector3.Distance(arrete, controle.transform.position), Is.LessThan(1e-5f), "le héros glisse encore après la durée de l'arrêt, à " + images + " images/s");
        }

        [TestCase(30)]
        [TestCase(60)]
        [TestCase(144)]
        // Le stick lâché pendant un arrêt sur image : le héros ne bouge pas tant que l'arrêt dure, puis glisse au plus
        // l'aire de l'arrêt et ne bouge plus.
        public void LeHerosSArreteEnSaDureeQuandLeStickEstLachePendantUnArretSurImage(int images)
        {
            PoserLeHeros();
            float dt = 1f / images;
            controle.Automate.Diriger(Vector2.up);
            var depart = controle.transform.position;
            for (int i = 0; i < 5; i++) controle.Avancer(dt);
            Assert.That(Vector3.Distance(depart, controle.transform.position), Is.GreaterThan(0.01f), "le héros ne court pas : le test ne prouve rien");

            // L'arrêt sur image dure deux images au moins et finit en cours d'image, avec le stick lâché depuis.
            controle.Arret.Declencher(Mathf.Max(0.1f, 2.5f * dt));
            Assert.That(controle.Arret.EnCours, Is.True);
            controle.Automate.Diriger(Vector2.zero);
            var ici = controle.transform.position;
            int pendant = 0;
            for (int i = 0; i < 400; i++)
            {
                controle.Avancer(dt);
                if (!controle.Arret.EnCours) break;
                pendant++;
                Assert.That(Vector3.Distance(ici, controle.transform.position), Is.LessThan(1e-5f), "le héros bouge après le stick lâché pendant l'arrêt, à " + images + " images/s, image " + i);
            }
            Assert.That(pendant, Is.GreaterThan(0), "aucune image ne s'est jouée pendant l'arrêt : le test ne prouve rien");
            Assert.That(controle.Arret.EnCours, Is.False, "l'arrêt ne finit pas");
            for (int i = 0; i < ImagesDeLArret(dt); i++) controle.Avancer(dt);
            Assert.That(Vector3.Distance(ici, controle.transform.position), Is.LessThanOrEqualTo(GlissadeMaximale), "le héros glisse plus que l'aire de l'arrêt après l'arrêt sur image, le stick lâché");
            var arrete = controle.transform.position;
            for (int i = 0; i < 3; i++) controle.Avancer(dt);
            Assert.That(Vector3.Distance(arrete, controle.transform.position), Is.LessThan(1e-5f), "le héros repart après l'arrêt, le stick lâché");
        }

        // ------------------------------- (e) le tableau des impacts

        static string SectionDuHeros()
        {
            string chemin = ReglesDuHerosTests.CheminDesRegles;
            Assert.That(System.IO.File.Exists(chemin), Is.True, "docs/REGLES.md est introuvable à " + chemin);
            string section = ReglesDuHerosTests.Section(System.IO.File.ReadAllText(chemin));
            Assert.That(section, Is.Not.Null, "docs/REGLES.md n'a pas de section « Le héros »");
            return section;
        }

        const string NOMBRE = @"(\d+(?:[.,]\d+)?)";

        // Le tableau « Les impacts » de la section : le champ entre backticks de la première colonne → la ligne que les cases
        // disent (l'arrêt ou « aucun », la secousse, l'éclat ou « aucun », le son, la force ou « aucune », la part du recul ou
        // « sans objet »). Une case
        // illisible est une erreur de format, qui nomme la ligne. Sans tableau, rien n'est lu.
        internal static Dictionary<string, ImpactDUnCoup> TableauDesImpacts(string section)
        {
            var tableau = new Dictionary<string, ImpactDUnCoup>();
            bool dedans = false;
            foreach (var brute in section.Split('\n'))
            {
                string texte = brute.Trim();
                if (!texte.StartsWith("|"))
                {
                    if (dedans) break;
                    continue;
                }
                var cases = texte.Trim('|').Split('|').Select(c => c.Trim()).ToArray();
                if (!dedans)
                {
                    dedans = cases.Length == 7 && cases[0] == "coup" && cases[1] == "arrêt sur image" && cases[5] == "force" && cases[6] == "part du recul";
                    continue;
                }
                if (cases[0].StartsWith("---")) continue;
                if (cases.Length != 7) throw new FormatException("la ligne « " + texte + " » n'a pas sept cases");

                var champ = Regex.Match(cases[0], "`([^`]+)`");
                if (!champ.Success) throw new FormatException("la ligne « " + texte + " » n'a pas de champ entre backticks");
                string nom = champ.Groups[1].Value;
                if (tableau.ContainsKey(nom)) throw new FormatException("le champ `" + nom + "` est écrit deux fois dans le tableau des impacts");

                var ligne = new ImpactDUnCoup();
                if (cases[1] == "aucun") ligne.sansArret = true;
                else
                {
                    var arret = Regex.Match(cases[1], "^" + NOMBRE + " s$");
                    if (!arret.Success) throw new FormatException("`" + nom + "` : l'arrêt « " + cases[1] + " » n'est ni « aucun » ni un nombre de secondes");
                    ligne.arret = ReglesDuHerosTests.Nombre(arret.Groups[1].Value);
                }

                var secousse = Regex.Match(cases[2], "^" + NOMBRE + " m en " + NOMBRE + " s$");
                if (!secousse.Success) throw new FormatException("`" + nom + "` : la secousse « " + cases[2] + " » n'est pas « N m en N s »");
                ligne.amplitudeDeLaSecousse = ReglesDuHerosTests.Nombre(secousse.Groups[1].Value);
                ligne.dureeDeLaSecousse = ReglesDuHerosTests.Nombre(secousse.Groups[2].Value);

                if (cases[3].StartsWith("aucun")) ligne.eclat = PlaceDeLEclat.Aucun;
                else
                {
                    var forme = Regex.Match(cases[3], "^" + NOMBRE + " m, " + NOMBRE + " s, sur (la cible|le héros|l'ennemi)$");
                    if (!forme.Success) throw new FormatException("`" + nom + "` : l'éclat « " + cases[3] + " » n'est pas « aucun » ni « N m, N s, sur la cible, le héros ou l'ennemi »");
                    ligne.tailleDeLEclat = ReglesDuHerosTests.Nombre(forme.Groups[1].Value);
                    ligne.dureeDeLEclat = ReglesDuHerosTests.Nombre(forme.Groups[2].Value);
                    string place = forme.Groups[3].Value;
                    ligne.eclat = place == "la cible" ? PlaceDeLEclat.SurLaCible : place == "le héros" ? PlaceDeLEclat.SurLeHeros : PlaceDeLEclat.SurLEnnemi;
                }

                var son = Regex.Match(cases[4], "^`([^`]+)`, volume " + NOMBRE + ", hauteur " + NOMBRE + ", (.+)$");
                if (!son.Success) throw new FormatException("`" + nom + "` : le son « " + cases[4] + " » n'est pas « `banque`, volume N, hauteur N, repli »");
                ligne.banque = son.Groups[1].Value;
                ligne.volume = ReglesDuHerosTests.Nombre(son.Groups[2].Value);
                ligne.hauteur = ReglesDuHerosTests.Nombre(son.Groups[3].Value);
                (ligne.repli, ligne.hauteurDuRepli) = LireLeRepli(son.Groups[4].Value, "`" + nom + "`");

                if (cases[5] == "coup") ligne.force = ForceDuCoup.Coup;
                else if (cases[5] == "coup fort") ligne.force = ForceDuCoup.CoupFort;
                else if (cases[5] == "aucune" || cases[5].StartsWith("aucune :")) ligne.force = ForceDuCoup.SansForce;
                else throw new FormatException("`" + nom + "` : la force « " + cases[5] + " » n'est ni « coup », ni « coup fort », ni « aucune »");

                if (cases[6] == "sans objet") ligne.partDuRecul = 0;
                else
                {
                    var part = Regex.Match(cases[6], "^" + NOMBRE + "$");
                    if (!part.Success) throw new FormatException("`" + nom + "` : la part du recul « " + cases[6] + " » n'est ni un nombre ni « sans objet »");
                    ligne.partDuRecul = ReglesDuHerosTests.Nombre(part.Groups[1].Value);
                }

                tableau.Add(nom, ligne);
            }
            return tableau;
        }

        // Le repli qu'une case dit : « sans repli » (aucun, hauteur 0), ou « repli `banque` à N » ; « `banque` à N » seul dans
        // une colonne du repli. Une case illisible est une erreur de format, qui nomme `qui`.
        internal static (string repli, float hauteur) LireLeRepli(string texte, string qui)
        {
            if (texte == "sans repli") return (null, 0);
            var repli = Regex.Match(texte, "^(?:repli )?`([^`]+)` à " + NOMBRE + "$");
            if (!repli.Success) throw new FormatException(qui + " : le repli « " + texte + " » n'est ni « sans repli » ni « repli `banque` à N »");
            return (repli.Groups[1].Value, ReglesDuHerosTests.Nombre(repli.Groups[2].Value));
        }

        static bool Egal(float a, float b) => Mathf.Abs(a - b) <= 1e-4f;

        // Les lignes d'impact de `reglages`, avec le nom que le tableau leur donne : les champs de tête de type
        // `ImpactDUnCoup` (`impactDeLaSpeciale`…), puis chaque coup de la suite (`suiteDeLAttaque[0].impact`…) et le coup
        // de dash (`coupDeDash.impact`).
        static List<(string nom, ImpactDUnCoup ligne)> LignesDImpact(ReglagesDuHeros reglages)
        {
            var lignes = ChampsDImpactDeTete()
                .Select(f => (f.Name, (ImpactDUnCoup)f.GetValue(reglages)))
                .ToList();
            var suite = reglages.suiteDeLAttaque ?? new CoupDeLaSuite[0];
            for (int i = 0; i < suite.Length; i++)
                lignes.Add(("suiteDeLAttaque[" + i + "].impact", suite[i].impact));
            lignes.Add(("coupDeDash.impact", reglages.coupDeDash.impact));
            return lignes;
        }

        // Les champs de tête de `ReglagesDuHeros` qui portent une ligne d'impact : les champs publics de ce type.
        static List<FieldInfo> ChampsDImpactDeTete() =>
            typeof(ReglagesDuHeros).GetFields(BindingFlags.Public | BindingFlags.Instance).Where(f => f.FieldType == typeof(ImpactDUnCoup)).ToList();

        // Le nombre de lignes qu'un tableau doit avoir : les champs de tête, un par coup de la suite et le coup de dash.
        static int NombreDeLignesAttendues(ReglagesDuHeros reglages) =>
            ChampsDImpactDeTete().Count + (reglages.suiteDeLAttaque?.Length ?? 0) + 1;

        // Les fautes entre le tableau lu et l'asset : une ligne d'impact sans ligne, une ligne pour un champ qui n'existe
        // pas, une case qui diffère de l'asset, une ligne de l'asset qui n'est pas réglée. Chaque faute nomme la ligne.
        static List<string> FautesDuTableauDesImpacts(Dictionary<string, ImpactDUnCoup> tableau, ReglagesDuHeros reglages)
        {
            var fautes = new List<string>();
            var lignes = LignesDImpact(reglages);
            if (lignes.Count == 0) fautes.Add("aucune ligne d'impact lue dans les réglages : le contrôle ne prouve rien");
            if (tableau.Count == 0) fautes.Add("le tableau des impacts est vide : le contrôle ne prouve rien");

            foreach (var (champ, asset) in lignes)
            {
                string nom = "`" + champ + "`";
                if (!asset.EstReglee) fautes.Add("la ligne " + nom + " de l'asset n'est pas réglée");
                if (!tableau.TryGetValue(champ, out var dit))
                {
                    fautes.Add("la ligne " + nom + " manque dans le tableau des impacts");
                    continue;
                }
                if (dit.sansArret != asset.sansArret) fautes.Add(nom + " : l'arrêt du tableau " + (dit.sansArret ? "est « aucun »" : "est " + dit.arret) + ", celui de l'asset " + (asset.sansArret ? "est « aucun »" : "est " + asset.arret));
                else if (!dit.sansArret && !Egal(dit.arret, asset.arret)) fautes.Add(nom + " : l'arrêt du tableau est " + dit.arret + ", celui de l'asset " + asset.arret);
                if (!Egal(dit.amplitudeDeLaSecousse, asset.amplitudeDeLaSecousse)) fautes.Add(nom + " : l'amplitude de la secousse du tableau est " + dit.amplitudeDeLaSecousse + ", celle de l'asset " + asset.amplitudeDeLaSecousse);
                if (!Egal(dit.dureeDeLaSecousse, asset.dureeDeLaSecousse)) fautes.Add(nom + " : la durée de la secousse du tableau est " + dit.dureeDeLaSecousse + ", celle de l'asset " + asset.dureeDeLaSecousse);
                if (dit.eclat != asset.eclat) fautes.Add(nom + " : la place de l'éclat du tableau est " + dit.eclat + ", celle de l'asset " + asset.eclat);
                else if (asset.AUnEclat)
                {
                    if (!Egal(dit.tailleDeLEclat, asset.tailleDeLEclat)) fautes.Add(nom + " : la taille de l'éclat du tableau est " + dit.tailleDeLEclat + ", celle de l'asset " + asset.tailleDeLEclat);
                    if (!Egal(dit.dureeDeLEclat, asset.dureeDeLEclat)) fautes.Add(nom + " : la durée de l'éclat du tableau est " + dit.dureeDeLEclat + ", celle de l'asset " + asset.dureeDeLEclat);
                }
                if (dit.banque != asset.banque) fautes.Add(nom + " : la banque du tableau est « " + dit.banque + " », celle de l'asset « " + asset.banque + " »");
                if (!Egal(dit.volume, asset.volume)) fautes.Add(nom + " : le volume du tableau est " + dit.volume + ", celui de l'asset " + asset.volume);
                if (!Egal(dit.hauteur, asset.hauteur)) fautes.Add(nom + " : la hauteur du tableau est " + dit.hauteur + ", celle de l'asset " + asset.hauteur);
                if ((dit.repli ?? "") != (asset.repli ?? "")) fautes.Add(nom + " : le repli du tableau est « " + dit.repli + " », celui de l'asset « " + asset.repli + " »");
                else if (asset.Son.ARepli && !Egal(dit.hauteurDuRepli, asset.hauteurDuRepli)) fautes.Add(nom + " : la hauteur du repli du tableau est " + dit.hauteurDuRepli + ", celle de l'asset " + asset.hauteurDuRepli);
                if (dit.force != asset.force) fautes.Add(nom + " : la force du tableau est " + dit.force + ", celle de l'asset " + asset.force);
                if (!Egal(dit.partDuRecul, asset.partDuRecul)) fautes.Add(nom + " : la part du recul du tableau est " + dit.partDuRecul + ", celle de l'asset " + asset.partDuRecul);
            }
            foreach (var nom in tableau.Keys)
                if (!lignes.Any(l => l.nom == nom)) fautes.Add("la ligne `" + nom + "` du tableau des impacts ne répond à aucun champ des réglages");
            return fautes;
        }

        static ReglagesDuHeros AssetLivre()
        {
            var asset = AssetDatabase.LoadAssetAtPath<ReglagesDuHeros>(HerosTests.CHEMIN_DU_REGLAGE);
            Assert.That(asset, Is.Not.Null, "le réglage du héros n'est pas à " + HerosTests.CHEMIN_DU_REGLAGE);
            return asset;
        }

        [Test]
        public void LeTableauDesImpactsEstCeluiDeLAsset()
        {
            var tableau = TableauDesImpacts(SectionDuHeros());
            var asset = AssetLivre();
            int attendues = NombreDeLignesAttendues(asset);
            Assert.That(tableau.Count, Is.GreaterThanOrEqualTo(attendues), "le tableau des impacts n'a pas ses " + attendues + " lignes : " + string.Join(" / ", tableau.Keys));
            var fautes = FautesDuTableauDesImpacts(tableau, asset);
            Assert.That(fautes, Is.Empty, "le tableau des impacts de docs/REGLES.md dit autre chose que l'asset :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void LeTableauLitAucunPourLeCoupRecu()
        {
            var tableau = TableauDesImpacts(SectionDuHeros());
            Assert.That(tableau.ContainsKey("impactDuCoupRecu"), Is.True, "le tableau n'a pas la ligne du coup reçu : " + string.Join(" / ", tableau.Keys));
            var recu = tableau["impactDuCoupRecu"];
            Assert.That(recu.sansArret, Is.True, "« aucun » n'est pas lu comme « aucun arrêt »");
            Assert.That(recu.eclat, Is.EqualTo(PlaceDeLEclat.Aucun), "« aucun » n'est pas lu comme « aucun éclat »");
            Assert.That(tableau["suiteDeLAttaque[0].impact"].eclat, Is.EqualTo(PlaceDeLEclat.SurLaCible));
            Assert.That(tableau["impactDuCoupBloque"].eclat, Is.EqualTo(PlaceDeLEclat.SurLeHeros));
            Assert.That(tableau["impactDuCoupRenvoye"].eclat, Is.EqualTo(PlaceDeLEclat.SurLEnnemi));
        }

        // Rouge d'abord : une case changée dans le texte, ou dans le tableau lu, est vue, et la faute nomme la ligne.
        [Test]
        public void UnTableauFausseEstVu()
        {
            string section = SectionDuHeros();
            var asset = AssetLivre();
            Assert.That(FautesDuTableauDesImpacts(TableauDesImpacts(section), asset), Is.Empty, "le tableau livré a des fautes : le contrôle ne prouve rien");

            string faux = section.Replace("| 0,05 s |", "| 0,06 s |");
            Assert.That(faux, Is.Not.EqualTo(section), "la case de l'arrêt du premier coup de la suite n'est pas dans le tableau : le contrôle ne prouve rien");
            Assert.That(FautesDuTableauDesImpacts(TableauDesImpacts(faux), asset), Has.Some.Contain("suiteDeLAttaque[0].impact"), "un arrêt faux dans le texte n'est pas vu");

            var lu = TableauDesImpacts(section);
            var ligne = lu["impactDuCoupRenvoye"];
            ligne.hauteur += 0.5f;
            lu["impactDuCoupRenvoye"] = ligne;
            var fautes = FautesDuTableauDesImpacts(lu, asset);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("impactDuCoupRenvoye"), "la faute ne nomme pas la ligne");
        }

        // Rouge d'abord : un repli changé, ou sa hauteur, dans le tableau lu, est vu et nommé.
        [Test]
        public void UnRepliFauxDansLeTableauEstVu()
        {
            var asset = AssetLivre();
            Assert.That(asset.impactDeLaSpeciale.Son.ARepli, Is.True, "la spéciale livrée n'a pas de repli : le contrôle ne prouve rien");
            var lu = TableauDesImpacts(SectionDuHeros());
            var ligne = lu["impactDeLaSpeciale"];
            ligne.repli = HabilleurStudio.SON_DASH;
            lu["impactDeLaSpeciale"] = ligne;
            Assert.That(FautesDuTableauDesImpacts(lu, asset), Has.Some.Matches<string>(f => f.Contains("impactDeLaSpeciale") && f.Contains("repli")), "un repli faux n'est pas vu");

            lu = TableauDesImpacts(SectionDuHeros());
            ligne = lu["impactDeLaSpeciale"];
            ligne.hauteurDuRepli += 0.1f;
            lu["impactDeLaSpeciale"] = ligne;
            var fautes = FautesDuTableauDesImpacts(lu, asset);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("hauteur du repli"), "une hauteur de repli fausse n'est pas vue");
        }

        [Test]
        public void UnTableauSansLaLigneDuCoupRecuEstVu()
        {
            var tableau = TableauDesImpacts(SectionDuHeros());
            Assert.That(tableau.Remove("impactDuCoupRecu"), Is.True, "le tableau n'a pas la ligne du coup reçu : le contrôle ne prouve rien");
            Assert.That(FautesDuTableauDesImpacts(tableau, AssetLivre()), Has.Some.Matches<string>(f => f.Contains("impactDuCoupRecu") && f.Contains("manque")), "une ligne manquante n'est pas vue");
        }

        [Test]
        public void UneLigneEnTropEstVue()
        {
            var tableau = TableauDesImpacts(SectionDuHeros());
            tableau["impactDeLaFantaisie"] = tableau["suiteDeLAttaque[0].impact"];
            Assert.That(FautesDuTableauDesImpacts(tableau, AssetLivre()), Has.Some.Contain("impactDeLaFantaisie"), "une ligne pour un champ qui n'existe pas n'est pas vue");
        }

        [Test]
        public void UneLigneDeLAssetToutAZeroEstVueCommeNonReglee()
        {
            var tableau = TableauDesImpacts(SectionDuHeros());
            r.impactDuCoupBloque = default;
            Assert.That(r.impactDuCoupBloque.sansArret, Is.False);
            Assert.That(r.impactDuCoupBloque.eclat, Is.Not.EqualTo(PlaceDeLEclat.Aucun));
            Assert.That(r.impactDuCoupBloque.EstReglee, Is.False, "une ligne à zéro est réglée : le contrôle ne prouve rien");
            var fautes = FautesDuTableauDesImpacts(tableau, r);
            Assert.That(fautes, Has.Some.Matches<string>(f => f.Contains("impactDuCoupBloque") && f.Contains("n'est pas réglée")), "une ligne à zéro n'est pas vue comme non réglée :\n" + string.Join("\n", fautes));
        }

        [Test]
        public void LAssetLivreARegleSesSixLignes()
        {
            var asset = AssetLivre();
            int vues = 0;
            foreach (var coup in LES_SIX_COUPS)
            {
                Assert.That(Ligne(asset, coup).EstReglee, Is.True, "la ligne de " + coup + " n'est pas réglée");
                vues++;
            }
            Assert.That(vues, Is.EqualTo(6));
            Assert.That(ChampsDImpactDeTete(), Has.Count.EqualTo(5), "les réglages n'ont pas cinq champs d'impact de tête");
            Assert.That(asset.suiteDeLAttaque, Is.Not.Null.And.Not.Empty, "les réglages n'ont aucun coup de suite : le contrôle ne prouve rien");
            var lignes = LignesDImpact(asset);
            Assert.That(lignes, Has.Count.EqualTo(NombreDeLignesAttendues(asset)), "les réglages n'ont pas une ligne par champ de tête, par coup de la suite et pour le coup de dash");
            foreach (var (nom, ligne) in lignes)
                Assert.That(ligne.EstReglee, Is.True, "la ligne `" + nom + "` n'est pas réglée");
        }

        // ------------------------------- (e bis) la force de chaque coup

        // Les deux premiers coups de la suite et le coup de dash sont des coups, le troisième coup de la suite, la spéciale et
        // l'ultime des coups forts ; les coups que le héros ne porte pas sont sans force.
        [Test]
        public void ChaqueLigneDeLAssetDitSaForce()
        {
            var asset = AssetLivre();
            Assert.That(Ligne(asset, CoupRendu.Attaque).force, Is.EqualTo(ForceDuCoup.Coup), "le premier coup de la suite n'est pas un coup");
            Assert.That(asset.suiteDeLAttaque, Has.Length.EqualTo(3), "la suite n'a pas trois coups : le contrôle ne prouve rien");
            Assert.That(asset.suiteDeLAttaque[1].impact.force, Is.EqualTo(ForceDuCoup.Coup), "le deuxième coup de la suite n'est pas un coup");
            Assert.That(asset.suiteDeLAttaque[2].impact.force, Is.EqualTo(ForceDuCoup.CoupFort), "le troisième coup de la suite n'est pas un coup fort");
            Assert.That(asset.coupDeDash.impact.force, Is.EqualTo(ForceDuCoup.Coup), "le coup de dash n'est pas un coup");
            Assert.That(asset.ImpactDe(CoupRendu.Speciale).force, Is.EqualTo(ForceDuCoup.CoupFort), "la spéciale n'est pas un coup fort");
            Assert.That(asset.ImpactDe(CoupRendu.Ultime).force, Is.EqualTo(ForceDuCoup.CoupFort), "l'ultime n'est pas un coup fort");
            foreach (var coup in new[] { CoupRendu.Bloque, CoupRendu.Renvoye, CoupRendu.Recu })
                Assert.That(asset.ImpactDe(coup).force, Is.EqualTo(ForceDuCoup.SansForce), coup + " n'est pas déclaré sans force");
        }

        // Rouge d'abord : une force changée dans le texte, dans le tableau lu ou dans l'asset est vue et nomme sa ligne ; une
        // force non réglée laisse la ligne non réglée ; une force illisible est une erreur de format.
        [Test]
        public void UneForceFausseEstVue()
        {
            string section = SectionDuHeros();
            Assert.That(FautesDuTableauDesImpacts(TableauDesImpacts(section), r), Is.Empty, "le tableau livré a des fautes : le contrôle ne prouve rien");

            // Le troisième coup de la suite a le même repli et la même force que la spéciale : seule sa ligne est changée.
            string faux = DansLaLigne(section, "`impactDeLaSpeciale`", "à 0,85 | coup fort |", "à 0,85 | coup |");
            Assert.That(faux, Is.Not.EqualTo(section), "la case de la force de la spéciale n'est pas dans le tableau : le contrôle ne prouve rien");
            var fautes = FautesDuTableauDesImpacts(TableauDesImpacts(faux), r);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("impactDeLaSpeciale").And.Contain("force"), "une force fausse dans le texte n'est pas vue");

            var lu = TableauDesImpacts(section);
            var ligne = lu["impactDuCoupRenvoye"];
            ligne.force = ForceDuCoup.CoupFort;
            lu["impactDuCoupRenvoye"] = ligne;
            fautes = FautesDuTableauDesImpacts(lu, r);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("impactDuCoupRenvoye"), "la faute ne nomme pas la ligne");

            r.suiteDeLAttaque[0].impact.force = ForceDuCoup.CoupFort;
            fautes = FautesDuTableauDesImpacts(TableauDesImpacts(section), r);
            Assert.That(fautes, Has.Some.Matches<string>(f => f.Contains("suiteDeLAttaque[0].impact") && f.Contains("force")), "une force changée dans l'asset n'est pas vue :\n" + string.Join("\n", fautes));

            r.suiteDeLAttaque[0].impact.force = ForceDuCoup.NonReglee;
            Assert.That(r.suiteDeLAttaque[0].impact.EstReglee, Is.False, "une ligne sans force réglée est réglée");
            string illisible = section.Replace("à 0,85 | coup fort |", "à 0,85 | fort |");
            Assert.That(illisible, Is.Not.EqualTo(section), "la case de la force du troisième coup et de la spéciale n'est pas dans le tableau : le contrôle ne prouve rien");
            Assert.That(() => TableauDesImpacts(illisible), Throws.TypeOf<FormatException>(), "une force illisible n'est pas une erreur de format");
        }

        // Les deux premiers coups de la suite et le coup de dash repoussent de leur part du recul, chacune plus grande que la
        // précédente et sous le plafond ; une ligne qui ne repousse pas n'en a pas.
        [Test]
        public void ChaqueLigneQuiRepousseDitSaPartDuReculSousLePlafond()
        {
            var asset = AssetLivre();
            Assert.That(asset.partMaximaleDuRecul, Is.GreaterThan(0), "le plafond de la part du recul n'est pas réglé");
            float premier = asset.suiteDeLAttaque[0].impact.partDuRecul;
            float deuxieme = asset.suiteDeLAttaque[1].impact.partDuRecul;
            float dash = asset.coupDeDash.impact.partDuRecul;
            Assert.That(premier, Is.GreaterThan(0), "le premier coup de la suite ne repousse pas");
            Assert.That(deuxieme, Is.GreaterThan(premier), "le deuxième coup ne repousse pas plus loin que le premier");
            Assert.That(dash, Is.GreaterThan(deuxieme), "le coup de dash ne repousse pas plus loin que le deuxième coup");
            foreach (var (nom, ligne) in LignesDImpact(asset))
            {
                if (ligne.force == ForceDuCoup.Coup) Assert.That(ligne.partDuRecul, Is.LessThanOrEqualTo(asset.partMaximaleDuRecul), nom + " passe le plafond de la part du recul");
                else Assert.That(ligne.partDuRecul, Is.EqualTo(0), nom + " ne repousse pas mais règle une part du recul");
            }
        }

        // Rouge d'abord : une ligne de coup sans part du recul n'est pas réglée ; une part changée dans le texte, ou dans
        // l'asset, est vue et nomme sa ligne ; une part illisible est une erreur de format. Le plafond borne une part réglée
        // au-delà.
        [Test]
        public void UnePartDuReculAbsenteOuFausseEstVue()
        {
            string section = SectionDuHeros();
            Assert.That(FautesDuTableauDesImpacts(TableauDesImpacts(section), r), Is.Empty, "le tableau livré a des fautes : le contrôle ne prouve rien");

            string faux = DansLaLigne(section, "`suiteDeLAttaque[1].impact`", "| coup | 1,2 |", "| coup | 1 |");
            Assert.That(faux, Is.Not.EqualTo(section), "la case de la part du recul du deuxième coup n'est pas dans le tableau : le contrôle ne prouve rien");
            var fautes = FautesDuTableauDesImpacts(TableauDesImpacts(faux), r);
            Assert.That(fautes, Has.Count.EqualTo(1), string.Join("\n", fautes));
            Assert.That(fautes[0], Does.Contain("suiteDeLAttaque[1].impact").And.Contain("part du recul"), "une part fausse dans le texte n'est pas vue");

            Assert.That(() => TableauDesImpacts(DansLaLigne(section, "`coupDeDash.impact`", "| coup | 1,6 |", "| coup | loin |")), Throws.TypeOf<FormatException>(), "une part illisible n'est pas une erreur de format");

            r.coupDeDash.impact.partDuRecul = 0;
            Assert.That(r.coupDeDash.impact.EstReglee, Is.False, "une ligne de coup sans part du recul est réglée");
            Assert.That(r.coupDeDash.EstRegle, Is.False, "un coup de dash sans part du recul est réglé");
            Assert.That(r.Fautes(), Has.Some.Contain("coup de dash"), "des réglages dont le coup de dash ne repousse de rien passent");
            fautes = FautesDuTableauDesImpacts(TableauDesImpacts(section), r);
            Assert.That(fautes, Has.Some.Matches<string>(f => f.Contains("coupDeDash.impact") && f.Contains("n'est pas réglée")), "une ligne de coup sans part du recul n'est pas vue :\n" + string.Join("\n", fautes));

            var ligne = r.suiteDeLAttaque[0].impact;
            ligne.partDuRecul = r.partMaximaleDuRecul * 3;
            Assert.That(r.PartDuReculBornee(ligne), Is.EqualTo(r.partMaximaleDuRecul), "une part réglée au-delà du plafond n'est pas ramenée");
            ligne.partDuRecul = r.partMaximaleDuRecul / 2;
            Assert.That(r.PartDuReculBornee(ligne), Is.EqualTo(r.partMaximaleDuRecul / 2), "une part sous le plafond est changée");

            var fort = r.suiteDeLAttaque[2].impact;
            Assert.That(fort.force, Is.EqualTo(ForceDuCoup.CoupFort), "le troisième coup n'est pas un coup fort : le test ne prouve rien");
            fort.partDuRecul = 0;
            Assert.That(fort.EstReglee, Is.True, "un coup fort sans part du recul n'est pas réglé : la part y est sans objet");
        }

        // `texte` où `ancien` est remplacé par `nouveau` dans la seule ligne qui contient `repere`.
        static string DansLaLigne(string texte, string repere, string ancien, string nouveau)
        {
            var lignes = texte.Split('\n');
            int cible = Array.FindIndex(lignes, l => l.Contains(repere));
            Assert.That(cible, Is.GreaterThanOrEqualTo(0), "aucune ligne ne contient " + repere);
            lignes[cible] = lignes[cible].Replace(ancien, nouveau);
            return string.Join("\n", lignes);
        }

        // Un vrai ennemi, sans morceau, à `distance` du héros et à `angle` degrés de son regard (vers +z).
        ControleDeLEnnemi PoserUnEnnemi(float distance, float angle)
        {
            var corps = new GameObject("Ennemi d'essai");
            aDetruire.Add(corps);
            corps.AddComponent<MeshFilter>();
            corps.AddComponent<MeshRenderer>();
            var cible = corps.AddComponent<ControleDeLEnnemi>();
            cible.reglages = reglagesDeLEnnemi;
            cible.heros = controle;
            cible.CorpsDeLEnnemi.enabled = false;
            cible.transform.position = controle.transform.position + new Vector3(Mathf.Sin(angle * Mathf.Deg2Rad), 0, Mathf.Cos(angle * Mathf.Deg2Rad)) * distance;
            cible.CorpsDeLEnnemi.enabled = true;
            Physics.SyncTransforms();
            return cible;
        }

        // Chaque coup porté arrive à l'ennemi touché avec la force de sa ligne et son sens : au sol, du héros vers l'ennemi,
        // de longueur 1. L'ultime touche un ennemi sur le côté : son sens n'est pas le regard du héros.
        [TestCase(CoupRendu.Attaque, 0f)]
        [TestCase(CoupRendu.Speciale, 0f)]
        [TestCase(CoupRendu.Ultime, 90f)]
        public void UnCoupPorteSaForceEtSonSensJusquALEnnemi(CoupRendu coup, float angle)
        {
            PoserLeHeros();
            float portee = coup == CoupRendu.Attaque ? r.suiteDeLAttaque[0].portee : coup == CoupRendu.Speciale ? r.porteeDeLaSpeciale : r.rayonDeLUltime;
            Assert.That(portee, Is.GreaterThan(0), "la portée de " + coup + " n'est pas réglée");
            var cible = PoserUnEnnemi(portee * 0.8f, angle);
            Assert.That(cible.DerniereForce, Is.EqualTo(ForceDuCoup.SansForce), "l'ennemi a une force avant tout coup");
            Assert.That(cible.DernierSens, Is.EqualTo(Vector2.zero), "l'ennemi a un sens avant tout coup");

            Lancer(coup);
            JusquALaTouche();

            var attendue = Ligne(r, coup).force;
            Assert.That(attendue, Is.Not.EqualTo(ForceDuCoup.SansForce).And.Not.EqualTo(ForceDuCoup.NonReglee), "la ligne de " + coup + " n'a pas de force : le test ne prouve rien");
            Assert.That(cible.DerniereForce, Is.EqualTo(attendue), coup + " n'arrive pas avec la force de sa ligne");
            var sens = cible.DernierSens;
            var cote = new Vector2(Mathf.Sin(angle * Mathf.Deg2Rad), Mathf.Cos(angle * Mathf.Deg2Rad));
            Assert.That(sens.magnitude, Is.EqualTo(1).Within(1e-4f), "le sens de " + coup + " n'est pas de longueur 1");
            Assert.That(Vector2.Dot(sens, cote), Is.GreaterThan(0.95f), "le sens de " + coup + " (" + sens + ") ne va pas du héros vers l'ennemi (" + cote + ")");
            if (angle != 0) Assert.That(Vector2.Dot(sens, controle.Automate.Regard.normalized), Is.LessThan(0.5f), "le sens de " + coup + " est le regard du héros, pas sa direction vers l'ennemi");
        }

        // ------------------------------- (e ter) le recul selon le coup

        // Le héros enchaîne la suite entière puis un coup de dash sur un mannequin devant lui ; rend, pour chaque coup, le nom de
        // sa ligne, sa ligne et ce que le coup a donné au corps touché.
        List<(string nom, ImpactDUnCoup ligne, CoupPorte porte)> LaSuiteEtLeCoupDeDash()
        {
            PoserLeHeros();
            PoserUnMannequin(r.suiteDeLAttaque[0].portee * 0.8f, 0);
            var portes = new List<(string nom, ImpactDUnCoup ligne, CoupPorte porte)>();
            for (int rang = 0; rang <= r.suiteDeLAttaque.Length; rang++)
            {
                bool dash = rang == r.suiteDeLAttaque.Length;
                if (rang > 0)
                {
                    for (int i = 0; i < 2000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) controle.Avancer(PAS);
                    Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Recuperation), "le coup " + rang + " ne récupère pas : le test ne prouve rien");
                }
                if (dash) Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash est refusé");
                int avant = controle.CoupsPortes;
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "l'attaque est refusée");
                Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.EqualTo(dash), dash ? "l'attaque au sortir du dash n'est pas le coup de dash" : "le coup de dash part dans la suite");
                if (!dash) Assert.That(controle.Automate.RangDansLaSuite, Is.EqualTo(rang), "la suite ne lance pas le coup " + (rang + 1));
                for (int i = 0; i < 2000 && controle.CoupsPortes == avant; i++) controle.Avancer(PAS);
                Assert.That(controle.CoupsPortes, Is.GreaterThan(avant), (dash ? "le coup de dash" : "le coup " + (rang + 1)) + " ne touche pas le mannequin : le test ne prouve rien");
                portes.Add(dash ? ("coupDeDash", r.coupDeDash.impact, controle.DernierCoupPorte) : ("suiteDeLAttaque[" + rang + "]", r.suiteDeLAttaque[rang].impact, controle.DernierCoupPorte));
            }
            return portes;
        }

        // Le recul qu'un automate de `reglage`, éveillé loin du héros, fait sous `porte` donné dans le sens +x : ses pas
        // tant que le coup le déplace, à 60 images par seconde. L'arrêt n'y entre pas : il a ses tests.
        static EnnemisEncaissentTests.ReleveDuRecul Recul(ReglagesDeLEnnemi reglage, CoupPorte porte)
        {
            var ennemi = new Ennemi(reglage);
            ennemi.Eveiller();
            var ici = Vector2.zero;
            var heros = Vector2.left * (reglage.porteeDeDeclenchement + 50);
            ennemi.Encaisser(1, null, 0, porte.force, Vector2.right, porte.partDuRecul, 0);
            var releve = new EnnemisEncaissentTests.ReleveDuRecul();
            const float image = 1f / 60;
            for (int i = 0; i < 10000 && ennemi.Repousse; i++)
            {
                var pas = ennemi.Avancer(image, ici, heros, null, 0, 0);
                ici += pas.Deplacement;
                releve.Pas.Add((image, pas.Deplacement));
            }
            Assert.That(ennemi.Repousse, Is.False, "le coup déplace l'ennemi sans fin");
            return releve;
        }

        // Chaque coup de la suite et le coup de dash donnent au corps touché la part du recul de leur ligne et son arrêt, sous
        // leurs plafonds ; le pillard recule de cette part fois son recul (0,5, 0,6 et 0,8 m livrés), le troisième coup le
        // projette de sa distance de coup fort, et le porte-bouclier ne bouge pas.
        [Test]
        public void LePillardReculeDeLaPartDeLaLigneDeChaqueCoupFoisSonRecul()
        {
            var portes = LaSuiteEtLeCoupDeDash();
            Assert.That(portes, Has.Count.EqualTo(r.suiteDeLAttaque.Length + 1), "chaque coup n'a pas été joué");
            var lourd = TroisEnnemisTests.CatalogueLivre().Trouver("lourd");
            Assert.That(lourd.sansRecul, Is.True, "le porte-bouclier livré recule : le test ne prouve rien");
            var distances = new List<float>();
            foreach (var (nom, ligne, porte) in portes)
            {
                Assert.That(porte.force, Is.EqualTo(ligne.force), nom + " ne donne pas la force de sa ligne");
                Assert.That(porte.partDuRecul, Is.EqualTo(Mathf.Min(ligne.partDuRecul, r.partMaximaleDuRecul)).Within(1e-6f), nom + " ne donne pas la part de sa ligne");
                Assert.That(porte.arret, Is.EqualTo(ligne.sansArret ? 0 : Mathf.Min(ligne.arret, r.arretSurImageMaximal)).Within(1e-6f), nom + " ne donne pas l'arrêt de sa ligne");
                bool fort = ligne.force == ForceDuCoup.CoupFort;
                float attendue = fort ? reglagesDeLEnnemi.distanceDuCoupFort : porte.partDuRecul * reglagesDeLEnnemi.distanceDuRecul;
                float duree = fort ? reglagesDeLEnnemi.dureeDuCoupFort : reglagesDeLEnnemi.dureeDuRecul;
                var releve = Recul(reglagesDeLEnnemi, porte);
                var fautes = EnnemisEncaissentTests.FautesDuRecul(releve, Vector2.right, attendue, duree);
                Assert.That(fautes, Is.Empty, nom + " sur le pillard :\n" + string.Join("\n", fautes));
                if (!fort) distances.Add(releve.Total.magnitude);
                if (!fort) Assert.That(Recul(lourd, porte).Pas, Is.Empty, nom + " déplace le porte-bouclier");
            }
            Assert.That(distances, Has.Count.EqualTo(3), "la suite et le coup de dash n'ont pas trois coups qui repoussent : le test ne prouve rien");
            Assert.That(distances[1], Is.GreaterThan(distances[0] + 1e-3f), "le deuxième coup ne repousse pas plus loin que le premier");
            Assert.That(distances[2], Is.GreaterThan(distances[1] + 1e-3f), "le coup de dash ne repousse pas plus loin que le deuxième coup");
        }

        // Rouge d'abord : une part réglée au-delà du plafond est ramenée au plafond avant d'arriver au corps touché, qui recule
        // du plafond fois son recul, pas de la part réglée.
        [Test]
        public void UnePartRegleeAuDelaDuPlafondArriveRameneeAuCorps()
        {
            r.suiteDeLAttaque[0].impact.partDuRecul = r.partMaximaleDuRecul * 3;
            PoserLeHeros();
            PoserUnMannequin(r.suiteDeLAttaque[0].portee * 0.8f, 0);
            Lancer(CoupRendu.Attaque);
            JusquALaTouche();
            var porte = controle.DernierCoupPorte;
            Assert.That(porte.partDuRecul, Is.EqualTo(r.partMaximaleDuRecul).Within(1e-6f), "la part réglée au-delà du plafond n'est pas ramenée");
            var releve = Recul(reglagesDeLEnnemi, porte);
            Assert.That(EnnemisEncaissentTests.FautesDuRecul(releve, Vector2.right, r.partMaximaleDuRecul * reglagesDeLEnnemi.distanceDuRecul, reglagesDeLEnnemi.dureeDuRecul), Is.Empty,
                "le pillard ne recule pas du plafond fois son recul");
            Assert.That(EnnemisEncaissentTests.FautesDuRecul(releve, Vector2.right, r.suiteDeLAttaque[0].impact.partDuRecul * reglagesDeLEnnemi.distanceDuRecul, reglagesDeLEnnemi.dureeDuRecul), Is.Not.Empty,
                "le recul de la part réglée passe : le contrôle ne distingue pas le plafond");
        }

        // ------------------------------- (f) les sons

        // Un catalogue d'essai qui a `impact` (deux variations) et `parade`, mais pas `coup_recu`, plus une variation sous
        // chaque clé de `enPlus`, et un habilleur qui suit le héros.
        void PoserLHabilleur(params string[] enPlus)
        {
            var catalogue = ScriptableObject.CreateInstance<CatalogueDesAssetsStudio>();
            aDetruire.Add(catalogue);
            var impact1 = AudioClip.Create("impact_1", 1024, 1, FREQUENCE, false);
            var impact2 = AudioClip.Create("impact_2", 1024, 1, FREQUENCE, false);
            var parade = AudioClip.Create("parade_1", 1024, 1, FREQUENCE, false);
            aDetruire.Add(impact1);
            aDetruire.Add(impact2);
            aDetruire.Add(parade);
            Assert.That(catalogue.Assigner("sfx:impact", new Object[] { impact1, impact2 }, out string erreur), Is.True, erreur);
            Assert.That(catalogue.Assigner("sfx:parade", new Object[] { parade }, out erreur), Is.True, erreur);
            foreach (string cle in enPlus)
            {
                var clip = AudioClip.Create(cle + "_1", 1024, 1, FREQUENCE, false);
                aDetruire.Add(clip);
                Assert.That(catalogue.Assigner("sfx:" + cle, new Object[] { clip }, out erreur), Is.True, erreur);
            }
            Assert.That(catalogue.ClipsSon(HabilleurStudio.SON_COUP_RECU), Is.Empty, "le catalogue d'essai a coup_recu : le test ne prouve rien");

            var hote = new GameObject("Habilleur d'essai");
            aDetruire.Add(hote);
            habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            habilleur.Suivre(controle);
        }

        [TestCase(CoupRendu.Attaque)]
        [TestCase(CoupRendu.Speciale)]
        [TestCase(CoupRendu.Ultime)]
        public void UnCoupPorteFaitPartirImpactUneFoisALImageDeLaTouche(CoupRendu coup)
        {
            PoserLeHerosEtUnMannequin();
            PoserLHabilleur();
            var ligne = Ligne(r, coup);
            // Le catalogue d'essai n'a que `impact` pour les coups portés : la ligne joue sa banque si c'est elle, son repli
            // sinon, à la hauteur de ce qui joue.
            bool sienne = ligne.banque == HabilleurStudio.SON_IMPACT;
            Assert.That(sienne || ligne.repli == HabilleurStudio.SON_IMPACT, Is.True, "la ligne de " + coup + " ne joue impact ni par sa banque ni par son repli : le test ne prouve rien");
            float hauteur = sienne ? ligne.hauteur : ligne.hauteurDuRepli;

            Lancer(coup);
            JusquALaTouche(() => Assert.That(habilleur.Joues(HabilleurStudio.SON_IMPACT), Is.EqualTo(0), "le son de " + coup + " part avant le coup"));
            Assert.That(habilleur.Joues(HabilleurStudio.SON_IMPACT), Is.EqualTo(1), "le son de " + coup + " ne part pas à l'image du coup");
            var claquements = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == ligne.banque).ToList();
            Assert.That(claquements, Has.Count.EqualTo(1), "le claquement de " + coup + " ne part pas une fois");
            var parti = claquements[0];
            Assert.That(parti.cle, Is.EqualTo(HabilleurStudio.SON_IMPACT));
            Assert.That(parti.volume, Is.EqualTo(ligne.volume), "le volume de " + coup + " n'est pas celui de sa ligne");
            Assert.That(parti.hauteur, Is.EqualTo(hauteur), "la hauteur de " + coup + " n'est pas celle de ce qui joue");

            FinirLeGeste();
            Assert.That(habilleur.Joues(HabilleurStudio.SON_IMPACT), Is.EqualTo(1), "le coup de " + coup + " fait repartir son son");
        }

        // Le claquement de chaque coup de la suite, du coup de dash et de la spéciale, quand le catalogue a `impact_lourd` et
        // `coup_de_dash` : le troisième coup et la spéciale claquent de `impact_lourd`, le coup de dash de `coup_de_dash`, à
        // la hauteur de leur ligne. Sans elles, un catalogue d'essai les joue sur leur repli, `impact`, à la hauteur du repli :
        // le repli reste dans la donnée pour un son qu'on refait. Les deux premiers coups claquent de `impact`.
        [Test]
        public void ChaqueCoupClaqueDeSaBanqueQuandElleEstLivreeSinonDeSonRepli([Values] bool livrees)
        {
            var mannequin = PoserLeHerosEtUnMannequin();
            if (livrees) PoserLHabilleur(HabilleurStudio.SON_IMPACT_LOURD, HabilleurStudio.SON_COUP_DE_DASH);
            else PoserLHabilleur();
            var lignes = PorterChaqueCoup(mannequin);

            // Les sons partis par les lignes d'impact, dans l'ordre : un claquement par coup.
            var claquements = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne != HabilleurStudio.SON_LAME).ToList();
            Assert.That(claquements, Has.Count.EqualTo(lignes.Count), "chaque coup ne fait pas partir un claquement : " + string.Join(", ", claquements.Select(s => s.cle)));
            for (int i = 0; i < lignes.Count; i++)
            {
                var ligne = lignes[i];
                bool sienne = ligne.banque == HabilleurStudio.SON_IMPACT || livrees;
                string qui = "le claquement " + (i + 1) + " (" + ligne.banque + ")";
                Assert.That(claquements[i].banqueDeLaLigne, Is.EqualTo(ligne.banque), qui + " ne vient pas de sa ligne");
                Assert.That(claquements[i].cle, Is.EqualTo(sienne ? ligne.banque : ligne.repli), qui + " ne joue pas " + (sienne ? "sa banque" : "son repli"));
                Assert.That(claquements[i].hauteur, Is.EqualTo(sienne ? ligne.hauteur : ligne.hauteurDuRepli), qui + " n'est pas à la hauteur de ce qui joue");
                Assert.That(claquements[i].volume, Is.EqualTo(ligne.volume), qui + " n'est pas au volume de sa ligne");
            }
        }

        // Avec le catalogue du Studio tel qu'il est livré, chaque coup claque de sa banque à lui, à la hauteur de sa ligne et
        // jamais de son repli : le troisième coup et la spéciale de `impact_lourd`, le coup de dash de `coup_de_dash`, les deux
        // premiers coups de `impact`. Aucun son parti ne vient d'une banque autre que celle de sa ligne, le sifflement
        // joue `lame` et non `dash`.
        [Test]
        public void ChaqueCoupClaqueDeSaBanqueDuCatalogueLivreSansAucunRepli()
        {
            var mannequin = PoserLeHerosEtUnMannequin();
            var livre = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            Assert.That(livre, Is.Not.Null, "le catalogue du Studio n'est pas livré");
            foreach (string banque in new[] { HabilleurStudio.SON_IMPACT, HabilleurStudio.SON_IMPACT_LOURD, HabilleurStudio.SON_COUP_DE_DASH, HabilleurStudio.SON_LAME })
                Assert.That(livre.ClipsSon(banque).Any(c => c != null), Is.True, "le catalogue livré n'a aucun clip pour " + banque + " : le test ne prouve rien");
            var hote = new GameObject("Habilleur du catalogue livré");
            aDetruire.Add(hote);
            habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = livre;
            habilleur.Suivre(controle);
            var lignes = PorterChaqueCoup(mannequin);

            // Le dash pressé fait partir son propre son : le catalogue livré a sa banque, que le catalogue d'essai n'a pas.
            var claquements = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne != HabilleurStudio.SON_LAME && s.banqueDeLaLigne != HabilleurStudio.SON_DASH).ToList();
            Assert.That(claquements, Has.Count.EqualTo(lignes.Count), "chaque coup ne fait pas partir un claquement : " + string.Join(", ", claquements.Select(s => s.cle)));
            for (int i = 0; i < lignes.Count; i++)
            {
                var ligne = lignes[i];
                string qui = "le claquement " + (i + 1) + " (" + ligne.banque + ")";
                Assert.That(claquements[i].cle, Is.EqualTo(ligne.banque), qui + " ne joue pas sa banque");
                Assert.That(claquements[i].hauteur, Is.EqualTo(ligne.hauteur), qui + " n'est pas à la hauteur de sa ligne");
                Assert.That(claquements[i].volume, Is.EqualTo(ligne.volume), qui + " n'est pas au volume de sa ligne");
            }
            Assert.That(claquements.Select(s => s.cle), Is.EqualTo(new[]
            {
                HabilleurStudio.SON_IMPACT, HabilleurStudio.SON_IMPACT, HabilleurStudio.SON_IMPACT_LOURD, HabilleurStudio.SON_COUP_DE_DASH, HabilleurStudio.SON_IMPACT_LOURD,
            }), "les coups ne claquent pas : impact, impact, impact_lourd, coup_de_dash, impact_lourd");
            var sifflements = habilleur.SonsPartis.Where(s => s.banqueDeLaLigne == HabilleurStudio.SON_LAME).ToList();
            Assert.That(sifflements, Is.Not.Empty, "aucun sifflement ne part : le test ne prouve rien");
            Assert.That(habilleur.SonsPartis.All(s => s.cle == s.banqueDeLaLigne), Is.True, "un son joue un repli : " + string.Join(", ", habilleur.SonsPartis.Where(s => s.cle != s.banqueDeLaLigne).Select(s => s.banqueDeLaLigne + " -> " + s.cle)));
        }

        // Porte la suite entière, le coup de dash puis la spéciale sur `mannequin` ; rend la ligne d'impact de chacun, dans
        // l'ordre. Le héros et l'habilleur sont déjà posés.
        List<ImpactDUnCoup> PorterChaqueCoup(Mannequin mannequin)
        {
            Assert.That(r.suiteDeLAttaque[2].impact.banque, Is.EqualTo(HabilleurStudio.SON_IMPACT_LOURD), "le troisième coup ne nomme pas impact_lourd");
            Assert.That(r.impactDeLaSpeciale.banque, Is.EqualTo(HabilleurStudio.SON_IMPACT_LOURD), "la spéciale ne nomme pas impact_lourd");
            Assert.That(r.coupDeDash.impact.banque, Is.EqualTo(HabilleurStudio.SON_COUP_DE_DASH), "le coup de dash ne nomme pas coup_de_dash");

            var lignes = new List<ImpactDUnCoup>();
            for (int rang = 0; rang < r.suiteDeLAttaque.Length; rang++)
            {
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "le coup " + (rang + 1) + " est refusé");
                for (int i = 0; i < 1000 && impacts.Count == rang; i++) controle.Avancer(PAS);
                Assert.That(impacts, Has.Count.EqualTo(rang + 1), "le coup " + (rang + 1) + " ne rend pas son impact");
                lignes.Add(r.suiteDeLAttaque[rang].impact);
                for (int i = 0; i < 1000 && controle.Automate.Etat != EtatDuHeros.Recuperation; i++) controle.Avancer(PAS);
            }
            FinirLeGeste();
            controle.Avancer(r.delaiDeLaSuite + r.fenetreDuCoupDeDash);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True);
            Assert.That(controle.Automate.AttaqueEnCours.duDash, Is.True, "l'attaque qui coupe le dash n'est pas le coup de dash");
            int avant = impacts.Count;
            for (int i = 0; i < 1000 && impacts.Count == avant; i++) controle.Avancer(PAS);
            Assert.That(impacts, Has.Count.EqualTo(avant + 1), "le coup de dash ne rend pas son impact");
            lignes.Add(r.coupDeDash.impact);
            FinirLeGeste();
            controle.Placer(mannequin.transform.position - Vector3.forward * (r.porteeDeLaSpeciale * 0.5f));
            Physics.SyncTransforms();
            Assert.That(controle.Commander(ActionDuHeros.Speciale, Vector2.up), Is.True, "la spéciale est refusée");
            avant = impacts.Count;
            for (int i = 0; i < 1000 && impacts.Count == avant; i++) controle.Avancer(PAS);
            Assert.That(impacts, Has.Count.EqualTo(avant + 1), "la spéciale ne rend pas son impact");
            lignes.Add(r.impactDeLaSpeciale);
            return lignes;
        }

        [TestCase(CoupRendu.Bloque, IssueDuCoup.Bloque)]
        [TestCase(CoupRendu.Renvoye, IssueDuCoup.Renvoye)]
        public void UnCoupBloqueOuRenvoyeFaitPartirParadeAuVolumeDeSaLigne(CoupRendu coup, IssueDuCoup issue)
        {
            var mannequin = PoserLeHerosEtUnMannequin();
            PoserLHabilleur();
            var ligne = Ligne(r, coup);
            Assert.That(ligne.banque, Is.EqualTo(HabilleurStudio.SON_PARADE), "la ligne de " + coup + " n'a pas la banque parade : le test ne prouve rien");

            controle.Defendre(issue, mannequin);
            Assert.That(habilleur.Joues(HabilleurStudio.SON_PARADE), Is.EqualTo(1), coup + " ne fait pas partir parade");
            Assert.That(habilleur.SonsPartis, Has.Count.EqualTo(1));
            var parti = habilleur.SonsPartis[habilleur.SonsPartis.Count - 1];
            Assert.That(parti.cle, Is.EqualTo(HabilleurStudio.SON_PARADE));
            Assert.That(parti.volume, Is.EqualTo(ligne.volume), "le volume de " + coup + " n'est pas celui de sa ligne");
            Assert.That(parti.hauteur, Is.EqualTo(ligne.hauteur), "la hauteur de " + coup + " n'est pas celle de sa ligne");
        }

        [Test]
        public void UnUltimeQuiToucheTroisMannequinsNeFaitPartirQuUnSonEtUnImpact()
        {
            PoserLeHeros();
            var trois = new[] { PoserUnMannequin(3, 0), PoserUnMannequin(3, 120), PoserUnMannequin(3, 240) };
            PoserLHabilleur();
            Lancer(CoupRendu.Ultime);
            JusquALaTouche();
            FinirLeGeste();

            Assert.That(controle.CoupsPortes, Is.EqualTo(3), "l'ultime ne touche pas les trois mannequins");
            foreach (var mannequin in trois) Assert.That(mannequin.CoupsRecus, Is.EqualTo(1));
            Assert.That(impacts, Has.Count.EqualTo(1), "l'ultime rend son impact plus d'une fois");
            Assert.That(habilleur.Joues(HabilleurStudio.SON_IMPACT), Is.EqualTo(1), "l'ultime fait partir plus d'un son");
            Assert.That(habilleur.SonsPartis, Has.Count.EqualTo(1));
        }

        // Un geste ne sonne qu'une fois : l'ultime lancé dans le vide, hors du temps, ne fait partir que la banque `ultime`
        // du catalogue livré, et le héros ne porte aucune source audio qui puisse en faire partir un second.
        [Test]
        public void LUltimeLanceDansLeVideNeFaitPartirQuUnSonCeluiDeSaBanque()
        {
            var catalogue = Resources.Load<CatalogueDesAssetsStudio>(CatalogueDesAssetsStudio.NOM_RESSOURCE);
            Assert.That(catalogue, Is.Not.Null, "le catalogue du Studio n'est pas livré");
            Assert.That(catalogue.ClipsSon(HabilleurStudio.SON_ULTIME), Is.Not.Empty, "la banque ultime est vide : le test ne prouve rien");
            PoserLeHeros();
            var hote = new GameObject("Habilleur d'essai");
            aDetruire.Add(hote);
            habilleur = hote.AddComponent<HabilleurStudio>();
            habilleur.catalogue = catalogue;
            habilleur.Suivre(controle);

            Lancer(CoupRendu.Ultime);
            FinirLeGeste();

            Assert.That(gestes.Count(g => g.Action == ActionDuHeros.Ultime), Is.EqualTo(1), "l'ultime n'est pas jugé une fois : le test ne prouve rien");
            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.False, "l'ultime est sur le temps : le test ne prouve rien");
            Assert.That(controle.CoupsPortes, Is.EqualTo(0), "l'ultime lancé dans le vide touche une cible");
            Assert.That(impacts, Is.Empty, "l'ultime lancé dans le vide rend un impact");
            Assert.That(habilleur.SonsPartis, Has.Count.EqualTo(1), "l'ultime fait partir plus d'un son, ou aucun");
            var parti = habilleur.SonsPartis[0];
            Assert.That(parti.cle, Is.EqualTo(HabilleurStudio.SON_ULTIME), "le son de l'ultime ne vient pas de la banque ultime");
            Assert.That(parti.famille, Is.EqualTo(FamilleDuSon.Coups), "le son de l'ultime ne part pas dans la famille des coups");
            Assert.That(controle.GetComponentsInChildren<AudioSource>(true), Is.Empty, "le héros porte une source audio : un second son partirait de lui");
        }

        [Test]
        public void UneBanqueAbsenteLaisseLeCoupMuetEtSeDitUneFoisAuJournal()
        {
            PoserLeHeros();
            PoserLHabilleur();
            Assert.That(r.impactDuCoupRecu.banque, Is.EqualTo(HabilleurStudio.SON_COUP_RECU));

            Assert.That(r.impactDuCoupRecu.Son.ARepli, Is.False, "le coup reçu a un repli : le test ne prouve rien");
            LogAssert.Expect(LogType.Log, HabilleurStudio.PHRASE_BANQUE_VIDE + HabilleurStudio.SON_COUP_RECU + HabilleurStudio.SANS_REPLI);
            controle.Recevoir(1);
            controle.Recevoir(1);
            LogAssert.NoUnexpectedReceived();

            Assert.That(controle.CoupsRecus, Is.EqualTo(2), "les deux coups ne sont pas reçus : le test ne prouve rien");
            Assert.That(impacts, Has.Count.EqualTo(2));
            Assert.That(habilleur.Joues(HabilleurStudio.SON_COUP_RECU), Is.EqualTo(0));
            Assert.That(habilleur.SonsPartis.Count(s => s.cle == HabilleurStudio.SON_COUP_RECU), Is.EqualTo(0), "un coup reçu sans banque fait partir un son");
        }
    }
}
