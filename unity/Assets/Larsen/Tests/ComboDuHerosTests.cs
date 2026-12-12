using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Larsen.Tests
{
    // Le combo du héros en scène : il monte d'un par geste pressé sur le temps et pas hors du temps, retombe sur un coup
    // reçu, et s'érode en temps du morceau, au même compte quelle que soit la cadence des images. Sans morceau, rien ne
    // monte ; avant son premier échantillon, rien ne s'érode. Il n'ouvre aucune couche : des gestes justes qui ne
    // touchent rien laissent le morceau à sa première couche, quel que soit le combo. À la masse, masse, dash et masse
    // sur trois temps de suite font monter le combo de trois.
    // L'horloge audio est posée là où le test la veut. Le héros et le morceau sont posés loin de l'arène et détruits
    // après chaque test. Tous les chiffres viennent des réglages livrés.
    public class ComboDuHerosTests
    {
        static readonly Vector3 AILLEURS = new Vector3(-300, 0, -300);
        // Le temps du morceau où les gestes commencent : assez loin du départ pour que rien ne tombe avant.
        const int PREMIER_TEMPS = 8;

        // Une horloge audio arrêtée, que le test pose où il veut.
        sealed class SourceAudioPosee : ISourceAudio
        {
            public double TempsDsp { get; set; }
            public int Frequence { get; }
            public SourceAudioPosee(int frequence) { Frequence = frequence; }
        }

        ReglagesDuHeros reglagesDuHeros;
        ReglagesDuTemps temps;
        ReglagesDesCouches couches;
        ControleDuHeros controle;
        HorlogeDuMorceau horloge;
        ComboDuHeros combo;
        SourceAudioPosee source;
        readonly List<GameObject> poses = new List<GameObject>();
        readonly List<GesteDuHeros> gestes = new List<GesteDuHeros>();

        double DureeDUnTemps => 60.0 / temps.tempo;

        void Poser(bool demarrer = true)
        {
            reglagesDuHeros = HerosTests.ReglageLivre();
            temps = HorlogeDuMorceauTests.ReglagesLivres();
            couches = CouchesEnSceneTests.CouchesLivrees();

            var heros = Poser(new GameObject("Héros d'essai"));
            controle = heros.AddComponent<ControleDuHeros>();
            controle.reglages = reglagesDuHeros;
            controle.Placer(AILLEURS + Vector3.up);
            controle.UnGesteEstJuge += gestes.Add;

            var morceau = Poser(new GameObject("Morceau d'essai", typeof(AudioSource)));
            horloge = morceau.AddComponent<HorlogeDuMorceau>();
            horloge.reglages = temps;
            horloge.couches = couches;
            horloge.UtiliserLesPreferences(new PreferencesDuTemps(temps, null));
            // L'horloge audio est posée par le test, sans musique entendue : des sources qui ne jouent pas, pour que le
            // recalage ne la ramène pas sur la position d'une vraie source.
            horloge.FabriqueDesSorties = (c, audio) => new SortieMuette();
            source = new SourceAudioPosee(48000) { TempsDsp = 10 };
            if (demarrer) Assert.That(horloge.Demarrer(source), Is.True);
            controle.horloge = horloge;

            combo = Poser(new GameObject("Combo d'essai")).AddComponent<ComboDuHeros>();
            combo.heros = controle;
            combo.horloge = horloge;
            combo.reglages = couches;
            combo.Brancher();
        }

        [TearDown]
        public void Ranger()
        {
            foreach (var objet in poses)
                if (objet != null) Object.DestroyImmediate(objet);
            poses.Clear();
            gestes.Clear();
            foreach (var reglage in new Object[] { reglagesDuHeros, temps, couches })
                if (reglage != null) Object.DestroyImmediate(reglage);
        }

        GameObject Poser(GameObject objet)
        {
            poses.Add(objet);
            return objet;
        }

        // Pose l'horloge audio `ecartMs` après le temps `t` du morceau.
        void PoserLHorloge(double t, double ecartMs = 0) => source.TempsDsp = horloge.Depart + t * DureeDUnTemps + ecartMs / 1000;

        // Un dash pressé à l'instant de l'horloge, mené jusqu'au bout : le héros est libre pour le geste suivant.
        void Dasher()
        {
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash ne part pas");
            controle.Avancer(reglagesDuHeros.dureeDuDash * 2);
            combo.Actualiser();
        }

        // `n` gestes sur le temps, à partir du temps `premier` : rend le temps du dernier.
        long GestesJustes(int n, long premier = PREMIER_TEMPS)
        {
            for (int i = 0; i < n; i++)
            {
                PoserLHorloge(premier + i);
                Dasher();
            }
            return premier + n - 1;
        }

        [Test]
        public void LeComboMonteDUnParGesteSurLeTemps()
        {
            Poser();
            for (int i = 0; i < 6; i++)
            {
                PoserLHorloge(PREMIER_TEMPS + i);
                Dasher();
                Assert.That(combo.Valeur, Is.EqualTo(i + 1), "après le geste " + i);
            }
            Assert.That(gestes, Has.Count.EqualTo(6));
            Assert.That(gestes.TrueForAll(g => g.SurLeTemps), Is.True);
        }

        // La masse se joue un temps sur deux, avec la place d'un dash entre deux coups : masse sur un temps, dash sur le
        // suivant (il coupe la récupération de la masse), masse sur le troisième. Les trois gestes partent sur le temps et le
        // combo monte de trois ; la masse pressée sur le temps du dash est refusée, sans rien changer au combo. La masse est
        // gelée hors du build : elle se prend dans le fichier d'objets à genres gardé (`ObjetsAGenres.txt`).
        [Test]
        public void EntreDeuxCoupsDeMasseUnDashSurLeTempsFaitMonterLeCombo()
        {
            Poser();
            var porteur = Poser(new GameObject("Équipement d'essai"));
            var equipement = porteur.AddComponent<EquipementDuHeros>();
            var fichier = new TextAsset(ArmesDuHerosTests.TexteAGenres());
            equipement.fichier = fichier;
            try
            {
                var masse = equipement.Butin.Trouver("masse-de-ferraille");
                Assert.That(masse, Is.Not.Null.And.Property("Genre").Not.Null, "la masse de ferraille n'a pas de genre : le test ne prouve rien");
                equipement.Echanger(masse.Emplacement, masse);
                controle.equipement = equipement;

                PoserLHorloge(PREMIER_TEMPS);
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "la masse ne part pas");
                Assert.That(controle.Automate.AttaqueEnCours.enchaine, Is.False, "l'attaque partie n'est pas celle de la masse : le test ne prouve rien");
                combo.Actualiser();
                var a = controle.Automate.AttaqueEnCours;
                controle.Avancer((float)DureeDUnTemps);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Recuperation), "un temps après la masse, le héros n'est pas dans sa récupération : le test ne prouve rien");

                PoserLHorloge(PREMIER_TEMPS + 1);
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.False, "la masse se presse sur le temps suivant : elle enchaîne");
                Assert.That(combo.Valeur, Is.EqualTo(1), "la masse refusée change le combo");
                Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True, "le dash ne sort pas de la récupération de la masse");
                combo.Actualiser();
                controle.Avancer((float)DureeDUnTemps);
                Assert.That(controle.Automate.Etat, Is.EqualTo(EtatDuHeros.Libre));

                PoserLHorloge(PREMIER_TEMPS + 2);
                Assert.That(controle.Commander(ActionDuHeros.Attaque, Vector2.up), Is.True, "la masse ne part pas après le dash");
                combo.Actualiser();

                Assert.That(gestes, Has.Count.EqualTo(3), "trois gestes ne sont pas partis");
                Assert.That(gestes.TrueForAll(g => g.SurLeTemps), Is.True, "un geste n'est pas sur le temps");
                Assert.That(gestes.ConvertAll(g => g.Action), Is.EqualTo(new[] { ActionDuHeros.Attaque, ActionDuHeros.Dash, ActionDuHeros.Attaque }));
                Assert.That(combo.Valeur, Is.EqualTo(3), "le combo ne monte pas de trois sur masse, dash, masse sur le temps");
                Assert.That(a.Duree, Is.GreaterThan((float)DureeDUnTemps), "la masse tient en un temps : le dash entre deux coups ne prouve rien");
            }
            finally
            {
                Object.DestroyImmediate(fichier);
            }
        }

        // ------------------------------- la pause

        // Combo monté, combat suspendu pendant 60 s d'horloge audio, lue image par image : à la reprise le combo n'a pas
        // bougé, et l'érosion reprend après le reste de son délai, au temps près.
        [Test]
        public void CombatSuspenduLeComboNeSErodePasEtLErosionReprendOuElleEnEtait()
        {
            Poser();
            const int GESTES = 6;
            long dernier = GestesJustes(GESTES);
            Assert.That(combo.Valeur, Is.EqualTo(GESTES));

            // Deux temps passent en combat, puis la pause s'ouvre.
            const int TEMPS_AVANT_LA_PAUSE = 2;
            Assert.That(TEMPS_AVANT_LA_PAUSE, Is.LessThan(couches.tempsAvantLErosion), "l'érosion commencerait avant la pause");
            PoserLHorloge(dernier + TEMPS_AVANT_LA_PAUSE, 10);
            combo.Actualiser();
            controle.SuspendreLeCombat(true);
            int tempsDeLaPause = (int)Math.Round(60 / DureeDUnTemps);
            for (int t = 0; t <= tempsDeLaPause * 2; t++)
            {
                PoserLHorloge(dernier + TEMPS_AVANT_LA_PAUSE + t / 2.0, 10);
                combo.Actualiser();
                Assert.That(combo.Valeur, Is.EqualTo(GESTES), "le combo s'érode pendant la pause, au temps " + t / 2.0);
            }

            // La reprise : rien n'est dû pour les temps passés en pause.
            long reprise = dernier + TEMPS_AVANT_LA_PAUSE + tempsDeLaPause;
            controle.SuspendreLeCombat(false);
            combo.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(GESTES), "la reprise fait payer d'un coup les temps de la pause");

            // Le délai reprend où il en était : il restait `tempsAvantLErosion` − 2 temps avant la première érosion.
            int reste = couches.tempsAvantLErosion - TEMPS_AVANT_LA_PAUSE;
            PoserLHorloge(reprise + reste, 10);
            combo.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(GESTES), "l'érosion reprend avant le reste de son délai");
            PoserLHorloge(reprise + reste + 2, 10);
            combo.Actualiser();
            Assert.That(combo.Valeur, Is.LessThan(GESTES), "après la pause, le combo ne s'érode plus jamais");
            Assert.That(combo.Valeur, Is.GreaterThanOrEqualTo(GESTES - 2 * couches.erosionParTemps - couches.erosionParTemps), "l'érosion a repris de plus d'un temps trop tôt");
        }

        // Le même montage sans suspendre le combat : le combo tombe à zéro. La preuve du gel peut donc échouer.
        [Test]
        public void LeMemeTempsPasseSansPauseVideLeCombo()
        {
            Poser();
            const int GESTES = 6;
            long dernier = GestesJustes(GESTES);
            int temps = (int)Math.Round(60 / DureeDUnTemps);
            for (int t = 0; t <= temps * 2; t++)
            {
                PoserLHorloge(dernier + 2 + t / 2.0, 10);
                combo.Actualiser();
            }
            Assert.That(combo.Valeur, Is.EqualTo(0), "soixante secondes sans geste juste ne vident pas le combo");
        }

        // Un geste juste après une pause compte comme sans elle : il monte le combo d'un et repousse l'érosion.
        [Test]
        public void ApresUnePauseUnGesteJusteMonteLeComboEtRepousseLErosion()
        {
            Poser();
            long dernier = GestesJustes(3);
            controle.SuspendreLeCombat(true);
            PoserLHorloge(dernier + 1, 10);
            combo.Actualiser();
            PoserLHorloge(dernier + 41, 10);
            combo.Actualiser();
            controle.SuspendreLeCombat(false);
            PoserLHorloge(dernier + 42);
            Dasher();
            Assert.That(combo.Valeur, Is.EqualTo(4), "le geste juste d'après la pause ne monte pas le combo d'un");
            PoserLHorloge(dernier + 42 + couches.tempsAvantLErosion, 10);
            combo.Actualiser();
            Assert.That(combo.Valeur, Is.EqualTo(4), "le geste juste d'après la pause ne repousse pas l'érosion");
        }

        [Test]
        public void UnGesteHorsDuTempsNeChangeRien()
        {
            Poser();
            GestesJustes(3);
            PoserLHorloge(PREMIER_TEMPS + 3, DureeDUnTemps * 1000 / 2);
            Dasher();

            Assert.That(gestes[3].Juge, Is.True, "le geste hors du temps n'a pas été jugé : le test ne prouve rien");
            Assert.That(gestes[3].SurLeTemps, Is.False);
            Assert.That(combo.Valeur, Is.EqualTo(3), "un geste hors du temps retire ou ajoute");
        }

        [Test]
        public void UnCoupRecuFaitRetomberLeCombo()
        {
            Poser();
            GestesJustes(10);
            controle.Recevoir(1);
            Assert.That(combo.Valeur, Is.EqualTo(Math.Max(0, 10 - couches.chuteSurUnCoup)));
            controle.Recevoir(1);
            Assert.That(combo.Valeur, Is.EqualTo(Math.Max(0, 10 - 2 * couches.chuteSurUnCoup)), "le combo ne descend pas sous zéro");
        }

        // Après le dernier geste juste, l'horloge avance image par image jusqu'à trois temps après le délai de l'érosion :
        // le combo a perdu trois pas, à 7 ms par image comme à 33 ms, et rien avant la fin du délai.
        [TestCase(7.0)]
        [TestCase(33.0)]
        public void LeComboSErodeEnTempsDuMorceauQuelleQueSoitLaCadence(double imageMs)
        {
            Poser();
            long dernier = GestesJustes(9);
            Assert.That(combo.Valeur, Is.EqualTo(9));

            double finDuDelai = dernier + couches.tempsAvantLErosion + 0.9;
            double fin = dernier + couches.tempsAvantLErosion + 3.1;
            double t = dernier;
            bool delaiVu = false;
            while (t < fin)
            {
                t += imageMs / 1000 / DureeDUnTemps;
                PoserLHorloge(t);
                combo.Actualiser();
                if (!delaiVu && t >= finDuDelai)
                {
                    Assert.That(combo.Valeur, Is.EqualTo(9), "le combo s'érode avant la fin du délai");
                    delaiVu = true;
                }
            }
            Assert.That(delaiVu, Is.True);
            Assert.That(combo.Valeur, Is.EqualTo(Math.Max(0, 9 - 3 * couches.erosionParTemps)));
        }

        // Une source qui ne joue rien : l'horloge ne se recale pas sur elle.
        sealed class SortieMuette : ISortieDuMorceau
        {
            public long Position => 0;
            public bool Joue => false;
            public void Programmer(AudioClip clip, double depart) { }
            public void Arreter() { }
        }

        // Une source qui dit jouer telle position de sa boucle, là où le test la pose.
        sealed class SortiePosee : ISortieDuMorceau
        {
            public long Position { get; set; }
            public bool Joue { get; private set; }
            public void Programmer(AudioClip clip, double depart) => Joue = true;
            public void Arreter() => Joue = false;
        }

        // La musique entendue a un quart de boucle de retard sur l'horloge, comme après une pause : le combo fait recaler
        // le morceau avant de lire son temps, sans attendre que le morceau passe le premier dans l'image.
        [Test]
        public void LeComboLitLeMorceauUneFoisRecale()
        {
            Poser(demarrer: false);
            var sorties = new List<SortiePosee>();
            horloge.FabriqueDesSorties = (c, audio) =>
            {
                var sortie = new SortiePosee();
                sorties.Add(sortie);
                return sortie;
            };
            Assert.That(horloge.Demarrer(source), Is.True);
            PoserLHorloge(PREMIER_TEMPS);
            long longueur = horloge.Clip.samples;
            sorties[0].Position = ((horloge.EchantillonsJoues - longueur / 4) % longueur + longueur) % longueur;
            double depart = horloge.Depart;

            combo.Actualiser();

            Assert.That(horloge.Depart, Is.Not.EqualTo(depart), "le combo a lu le morceau sans le recaler");
            Assert.That(horloge.EchantillonsJoues % longueur, Is.EqualTo(sorties[0].Position).Within(1), "l'horloge ne suit pas la musique entendue");
        }

        // Une pression juste, 20 ms après le premier temps érodé : qu'une image du combo ait lu ce temps avant elle ou non,
        // le combo est le même. Le héros passe avant le combo (`Dasher`), l'ordre où le geste compte sans lecture.
        [TestCase(true)]
        [TestCase(false)]
        public void UnGesteJusteApresLeDelaiNeDependPasDesImagesQuiLePrecedent(bool imageAvantLaPression)
        {
            Poser();
            long dernier = GestesJustes(9);
            long premierErode = dernier + couches.tempsAvantLErosion + 1;

            PoserLHorloge(premierErode);
            if (imageAvantLaPression) combo.Actualiser();
            PoserLHorloge(premierErode, 20);
            Dasher();

            Assert.That(gestes[gestes.Count - 1].SurLeTemps, Is.True, "la pression n'est pas jugée sur le temps : le test ne prouve rien");
            Assert.That(combo.Valeur, Is.EqualTo(Math.Min(couches.comboMaximal, 9 - couches.erosionParTemps + 1)),
                "le combo dépend de ce qu'une image a lu avant le geste");
        }

        [Test]
        public void SansMorceauRienNeMonte()
        {
            Poser(demarrer: false);
            Assert.That(controle.Commander(ActionDuHeros.Dash), Is.True);
            controle.Avancer(reglagesDuHeros.dureeDuDash * 2);
            for (int i = 0; i < 50; i++) combo.Actualiser();

            Assert.That(gestes[0].Juge, Is.False);
            Assert.That(combo.Valeur, Is.EqualTo(0));
            Assert.That(horloge.PlanDesCouches, Is.Null);
        }

        [Test]
        public void AvantLePremierEchantillonRienNeSErode()
        {
            Poser();
            GestesJustes(5);
            source.TempsDsp = horloge.Depart - 0.1;
            Assert.That(horloge.Commence, Is.False);
            for (int i = 0; i < 100; i++) combo.Actualiser();

            Assert.That(combo.Valeur, Is.EqualTo(5));
        }

        // Rouge d'abord : des dashs pressés sur le temps, qui ne touchent rien, montent le combo au-delà du dernier seuil
        // des couches, et le morceau reste à sa première couche, l'intensité nulle : le combo n'ouvre plus rien.
        [Test]
        public void LeComboNOuvreAucuneCouche()
        {
            Poser();
            var plan = horloge.PlanDesCouches;
            Assert.That(plan, Is.Not.Null);
            int gestesJustes = couches.seuils[couches.seuils.Length - 1] + 2;
            for (int i = 0; i < gestesJustes; i++)
            {
                GestesJustes(1, PREMIER_TEMPS + i);
                Assert.That(plan.CouchesVoulues, Is.EqualTo(1), "après " + (i + 1) + " gestes justes, le combo ouvre une couche");
            }
            Assert.That(combo.Valeur, Is.EqualTo(Math.Min(gestesJustes, couches.comboMaximal)), "le combo ne monte pas : le test ne prouve rien");
            Assert.That(combo.Valeur, Is.GreaterThanOrEqualTo(couches.seuils[couches.seuils.Length - 1]), "le combo n'atteint pas le dernier seuil : le test ne prouve rien");
            Assert.That(combo.Intensite.Valeur, Is.EqualTo(0), "un geste qui ne touche rien fait monter l'intensité");
        }
    }
}
